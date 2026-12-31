using System;
using System.Collections.Generic;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Logging;
using Cysharp.Threading.Tasks;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 Texture / Card 类型的 Load（整图替换）与 EditImage（局部像素拼贴/覆盖）。
    /// 双端协同：通过 AssetGateway 拦截异步加载，同时维护 TextureManager._cachedTextureDict 以兼容 Windows 无 IL 织入场景。
    /// </summary>
    internal sealed class TextureApplier : IDisposable
    {
        private sealed class LoadRule
        {
            public string AssetKey;
            public PlannedPatch Patch;
            public NTexture CachedTexture;
        }

        private sealed class EditRule
        {
            public string AssetKey;
            public PlannedPatch Patch;
        }

        private readonly Dictionary<string, LoadRule> _loads = new Dictionary<string, LoadRule>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<EditRule>> _edits = new Dictionary<string, List<EditRule>>(StringComparer.Ordinal);
        private readonly Dictionary<string, NTexture> _composited = new Dictionary<string, NTexture>(StringComparer.Ordinal);
        private readonly Dictionary<string, NTexture> _activeTextures = new Dictionary<string, NTexture>(StringComparer.Ordinal);
        private readonly HashSet<string> _failedLoadKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _editingInFlight = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<NTexture> _ownedTextures = new List<NTexture>();
        private readonly List<Texture2D> _ownedUnityTextures = new List<Texture2D>();
        private readonly HashSet<string> _refreshedKeysScratch = new HashSet<string>(StringComparer.Ordinal);
        private readonly ModLogger _log;

        private const int CacheFallbackMissThreshold = 3;
        private const long SteadyStageOverrideIntervalTicks = 10L * TimeSpan.TicksPerSecond;
        private const long CompatStageOverrideIntervalTicks = 2L * TimeSpan.TicksPerSecond;
        private const long PostSceneFollowUpDelayTicks = 2L * TimeSpan.TicksPerSecond;
        private bool _debugLogging;
        private bool _loggedInitialSyncSummary;
        private bool _loggedCacheUnavailable;
        private bool _loggedStageDirectOverride;
        private int _cacheMissStreak;
        private long _nextStageOverrideTicks;
        private long _pendingPostSceneOverrideTicks;

        private IDisposable _subPre;
        private IDisposable _subPost;

        public TextureApplier(ModLogger log)
        {
            _log = log;
        }

        public void Install(IList<PlannedPatch> plan, bool debugLogging = false, ICollection<string> excludedKeys = null)
        {
            Dispose();
            _debugLogging = debugLogging;

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!TryResolveTextureTarget(p.Target, out string assetKey)) continue;
                if (excludedKeys != null && excludedKeys.Contains(assetKey)) continue;

                if (string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(p.FromFile)) continue;
                    _loads[assetKey] = new LoadRule { AssetKey = assetKey, Patch = p };
                }
                else if (string.Equals(p.Action, "EditImage", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(p.FromFile)) continue;
                    if (!_edits.TryGetValue(assetKey, out var list))
                    {
                        list = new List<EditRule>();
                        _edits[assetKey] = list;
                    }
                    list.Add(new EditRule { AssetKey = assetKey, Patch = p });
                }
            }

            if (_loads.Count == 0 && _edits.Count == 0) return;

            _subPre = AssetGateway.AddTextureInterceptor(OnBeforeTextureLoad);
            _subPost = AssetGateway.AddTexturePostProcessor(OnAfterTextureLoaded);

            // 预注入 Load 纹理（保证 Windows 端 TextureManager.AsyncLoad 直接命中缓存）
            SyncCache(isInitial: true, forceStageOverride: true);
            // 预触发 EditImage 纹理合成（仅针对配置了局部修改的少数键）
            foreach (var key in _edits.Keys)
            {
                if (_loads.ContainsKey(key)) continue;
                EnsureEditCompositedAsync(key).Forget();
            }

            _log.Info($"TextureApplier 就绪: {_loads.Count} 项 Load, {_edits.Count} 项 EditImage");
        }

        /// <summary>
        /// 在 TextureManager 被游戏清空（如切场景）后，按需重新把自定义纹理挂回缓存，并仅刷新实际发生变更的 Key；
        /// 若 TextureManager 缓存持续不可用或被第三方补丁绕过，自动回退为对可见 GLoader 舞台直刷。
        /// 常态下跳过每 1 秒一次的全树 GRoot.inst 深度遍历，仅在初始化、切场（含切场后 2s 补扫）、
        /// 检测到外部补丁/绕过或 10s 低频安全巡检时执行全舞台直刷。
        /// </summary>
        public void SyncCache(bool isInitial = false, bool forceStageOverride = false)
        {
            if (_loads.Count == 0 && _composited.Count == 0) return;

            bool cacheReady = AssetGateway.TryGetTextureCache(out var cache, out string cacheReason);
            if (!cacheReady || cache == null)
            {
                _cacheMissStreak++;
                if (isInitial)
                {
                    if (_debugLogging)
                        _log.Info($"[DBG] TextureApplier 初始化时纹理缓存暂不可用 ({cacheReason})，将等待后续同步或回退舞台直刷");
                    return;
                }

                if (_cacheMissStreak < CacheFallbackMissThreshold)
                    return;

                if (!_loggedCacheUnavailable)
                {
                    _loggedCacheUnavailable = true;
                    _log.Warn($"TextureManager 纹理缓存持续不可用 ({cacheReason})，已切换至 GLoader 舞台直刷兜底");
                }

                long fallbackStartTicks = DateTime.UtcNow.Ticks;
                EnsureLoadTexturesBuilt();
                EmitInitialSyncSummaryIfNeeded(cacheAvailable: false, fallbackStartTicks);

                int fallbackApplied = AssetGateway.ApplyVisibleLoaderOverrides(_activeTextures);
                if (fallbackApplied > 0 && _debugLogging)
                    _log.Info($"[DBG] TextureApplier 舞台直刷兜底已替换 {fallbackApplied} 个可见 GLoader");
                return;
            }

            _cacheMissStreak = 0;
            long startTicks = DateTime.UtcNow.Ticks;
            if (forceStageOverride && !isInitial)
            {
                _pendingPostSceneOverrideTicks = startTicks + PostSceneFollowUpDelayTicks;
            }

            _refreshedKeysScratch.Clear();
            foreach (var kv in _loads)
            {
                if (_failedLoadKeys.Contains(kv.Key)) continue;
                var nTex = GetOrBuildLoadTexture(kv.Value);
                if (nTex == null)
                {
                    _failedLoadKeys.Add(kv.Key);
                    continue;
                }
                _activeTextures[kv.Key] = nTex;
                if (cache.TryGetValue(kv.Key, out var existing) && ReferenceEquals(existing, nTex))
                    continue;
                if (AssetGateway.InjectTextureCache(kv.Key, nTex))
                    _refreshedKeysScratch.Add(kv.Key);
            }

            foreach (var kv in _composited)
            {
                if (kv.Value == null || kv.Value.disposed) continue;
                _activeTextures[kv.Key] = kv.Value;
                if (!cache.TryGetValue(kv.Key, out var existing) || !ReferenceEquals(existing, kv.Value))
                {
                    if (AssetGateway.InjectTextureCache(kv.Key, kv.Value))
                        _refreshedKeysScratch.Add(kv.Key);
                }
            }

            bool hadRefreshedKeys = _refreshedKeysScratch.Count > 0;
            bool shouldApplyDirectOverride = false;
            if (_activeTextures.Count > 0)
            {
                bool hasCompatRisk = _loggedStageDirectOverride || HasForeignPatchEnvironment();
                bool duePostScene = _pendingPostSceneOverrideTicks > 0 && startTicks >= _pendingPostSceneOverrideTicks;
                if (duePostScene) _pendingPostSceneOverrideTicks = 0;

                if (isInitial || forceStageOverride || duePostScene || startTicks >= _nextStageOverrideTicks)
                {
                    shouldApplyDirectOverride = true;
                    _nextStageOverrideTicks = startTicks + (hasCompatRisk ? CompatStageOverrideIntervalTicks : SteadyStageOverrideIntervalTicks);
                }
            }

            if (shouldApplyDirectOverride)
            {
                // ApplyVisibleLoaderOverrides 已覆盖全部 _activeTextures（含本轮重注入的键），
                // 避免在同一 tick 内连续两遍遍历整棵 GRoot.inst 节点树。
                _refreshedKeysScratch.Clear();
                int directReplaced = AssetGateway.ApplyVisibleLoaderOverrides(_activeTextures);
                if (directReplaced > 0)
                {
                    if (!_loggedStageDirectOverride)
                    {
                        _loggedStageDirectOverride = true;
                        _log.Info($"TextureApplier 舞台直刷兜底已接管 {directReplaced} 个可见 GLoader（可能存在晚绑定或外部补丁绕过纹理缓存）");
                    }
                    else if (_debugLogging)
                    {
                        _log.Info($"[DBG] TextureApplier 舞台直刷覆盖 {directReplaced} 个可见 GLoader");
                    }
                }
            }
            else if (hadRefreshedKeys)
            {
                AssetGateway.RefreshVisibleLoaders(_refreshedKeysScratch, reloadIfUncached: false);
                _refreshedKeysScratch.Clear();
            }

            EmitInitialSyncSummaryIfNeeded(cacheAvailable: true, startTicks);
        }

        private static bool HasForeignPatchEnvironment()
        {
            var report = CesiumLoader.SDK.Diagnostics.RuntimeCompatibilityProbe.LatestReport;
            return report != null
                && (report.ForeignRuntimePatchTypes.Count > 0 || report.ForeignFrameworkAssemblies.Count > 0);
        }

        private void EnsureLoadTexturesBuilt()
        {
            foreach (var kv in _loads)
            {
                if (_failedLoadKeys.Contains(kv.Key)) continue;
                var nTex = GetOrBuildLoadTexture(kv.Value);
                if (nTex == null)
                {
                    _failedLoadKeys.Add(kv.Key);
                    continue;
                }
                _activeTextures[kv.Key] = nTex;
            }
            foreach (var kv in _composited)
            {
                if (kv.Value != null && !kv.Value.disposed)
                    _activeTextures[kv.Key] = kv.Value;
            }
        }

        private void EmitInitialSyncSummaryIfNeeded(bool cacheAvailable, long startTicks)
        {
            if (_loggedInitialSyncSummary || _loads.Count == 0) return;
            _loggedInitialSyncSummary = true;
            long elapsedMs = Math.Max(0L, (DateTime.UtcNow.Ticks - startTicks) / TimeSpan.TicksPerMillisecond);
            int loadedCount = 0;
            foreach (var kv in _loads)
            {
                if (kv.Value.CachedTexture != null && !kv.Value.CachedTexture.disposed)
                    loadedCount++;
            }

            if (loadedCount == 0)
            {
                _log.Warn($"TextureApplier 首次贴图同步失败: 0/{_loads.Count} 项成功 (失败 {_failedLoadKeys.Count} 项, 缓存={cacheAvailable}, 耗时 {elapsedMs}ms)，请检查上方 [ASSETS] 警告");
            }
            else if (_failedLoadKeys.Count > 0 || _debugLogging || !cacheAvailable)
            {
                _log.Info($"TextureApplier 首次贴图同步完成: {loadedCount}/{_loads.Count} 项生效 (失败 {_failedLoadKeys.Count} 项, 缓存={cacheAvailable}, 耗时 {elapsedMs}ms)");
            }
            else
            {
                _log.Info($"TextureApplier 首次贴图同步完成: {loadedCount}/{_loads.Count} 项生效 (缓存=True, 耗时 {elapsedMs}ms)");
            }
        }

        private bool OnBeforeTextureLoad(TextureAssetContext ctx)
        {
            if (ctx == null || string.IsNullOrEmpty(ctx.Url)) return false;

            if (_composited.TryGetValue(ctx.Url, out var comp) && comp != null && !comp.disposed)
            {
                ctx.ResultNTexture = comp;
                ctx.Handled = true;
                return true;
            }

            if (_loads.TryGetValue(ctx.Url, out var rule) && !_failedLoadKeys.Contains(ctx.Url))
            {
                var nTex = GetOrBuildLoadTexture(rule);
                if (nTex != null)
                {
                    _activeTextures[ctx.Url] = nTex;
                    ctx.ResultNTexture = nTex;
                    ctx.Handled = true;
                    return true;
                }
                _failedLoadKeys.Add(ctx.Url);
            }
            return false;
        }

        private void OnAfterTextureLoaded(TextureLoadedContext ctx)
        {
            if (ctx == null || string.IsNullOrEmpty(ctx.Url) || !(ctx.NTexture is NTexture nTex)) return;
            if (!_edits.TryGetValue(ctx.Url, out var editRules) || editRules.Count == 0) return;

            NTexture result = ApplyEdits(ctx.Url, nTex.nativeTexture, editRules);
            if (result != null)
            {
                ctx.NTexture = result;
                ctx.Modified = true;
            }
        }

        private async UniTaskVoid EnsureEditCompositedAsync(string assetKey)
        {
            if (_editingInFlight.Contains(assetKey)) return;
            _editingInFlight.Add(assetKey);
            try
            {
                if (AssetGateway.TryGetCachedTexture(assetKey, out var cached) && cached?.nativeTexture != null)
                {
                    if (_edits.TryGetValue(assetKey, out var rules))
                    {
                        var edited = ApplyEdits(assetKey, cached.nativeTexture, rules);
                        if (edited != null)
                        {
                            AssetGateway.InjectTextureCache(assetKey, edited);
                            AssetGateway.RefreshVisibleLoaders(assetKey);
                        }
                    }
                    return;
                }

                var handle = await AddressableHelper.LoadAssetAsync<Texture>(assetKey);
                if (handle.IsValid() && handle.Result != null && _edits.TryGetValue(assetKey, out var list))
                {
                    var edited = ApplyEdits(assetKey, handle.Result, list);
                    if (edited != null)
                    {
                        AssetGateway.InjectTextureCache(assetKey, edited);
                        AssetGateway.RefreshVisibleLoaders(assetKey);
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Debug($"EditImage 预合成跳过 ({assetKey}): {ex.Message}");
            }
            finally
            {
                _editingInFlight.Remove(assetKey);
            }
        }

        private NTexture GetOrBuildLoadTexture(LoadRule rule)
        {
            if (rule.CachedTexture != null && !rule.CachedTexture.disposed)
                return rule.CachedTexture;

            try
            {
                byte[] bytes = rule.Patch.Pack.Source.ReadBytes(rule.Patch.FromFile);
                bool hasEdits = _edits.ContainsKey(rule.AssetKey);
                NTexture nTex = AssetGateway.CreateNTexture(bytes, rule.AssetKey, readable: hasEdits);
                if (nTex == null) return null;

                _ownedTextures.Add(nTex);
                if (nTex.nativeTexture is Texture2D t2d) _ownedUnityTextures.Add(t2d);

                if (hasEdits && _edits.TryGetValue(rule.AssetKey, out var edits))
                {
                    var edited = ApplyEdits(rule.AssetKey, nTex.nativeTexture, edits);
                    if (edited != null)
                    {
                        rule.CachedTexture = edited;
                        return edited;
                    }
                }

                rule.CachedTexture = nTex;
                return nTex;
            }
            catch (Exception ex)
            {
                _log.Warn($"读取贴图失败 ({rule.Patch.Pack.Manifest.Id} -> {rule.Patch.FromFile}): {ex.Message}");
                return null;
            }
        }

        private NTexture ApplyEdits(string assetKey, Texture baseTex, List<EditRule> rules)
        {
            if (baseTex == null || rules == null || rules.Count == 0) return null;
            Texture current = baseTex;
            Texture2D latestGenerated = null;

            for (int i = 0; i < rules.Count; i++)
            {
                var p = rules[i].Patch;
                try
                {
                    byte[] overlayBytes = p.Pack.Source.ReadBytes(p.FromFile);
                    var overlayN = AssetGateway.CreateNTexture(overlayBytes, "overlay_" + assetKey, readable: true);
                    if (!(overlayN?.nativeTexture is Texture2D overlayTex)) continue;

                    Texture2D croppedOverlay = overlayTex;
                    bool createdCrop = false;
                    try
                    {
                        if (p.Entry.FromArea != null && p.Entry.FromArea.Width > 0 && p.Entry.FromArea.Height > 0)
                        {
                            croppedOverlay = CropTopOrigin(overlayTex, p.Entry.FromArea);
                            createdCrop = croppedOverlay != null && !ReferenceEquals(croppedOverlay, overlayTex);
                        }

                        ImagePatchRect? toRect = null;
                        if (p.Entry.ToArea != null && p.Entry.ToArea.Width > 0 && p.Entry.ToArea.Height > 0)
                            toRect = new ImagePatchRect(p.Entry.ToArea.X, p.Entry.ToArea.Y, p.Entry.ToArea.Width, p.Entry.ToArea.Height);

                        var mode = string.Equals(p.Entry.PatchMode, "Replace", StringComparison.OrdinalIgnoreCase)
                            ? ImagePatchMode.Replace
                            : ImagePatchMode.Overlay;

                        Texture2D next = AssetGateway.CompositeTexture(current, croppedOverlay, toRect, mode, assetKey);
                        if (next != null)
                        {
                            if (latestGenerated != null) DestroyUnityObjectRaw(latestGenerated);
                            latestGenerated = next;
                            current = next;
                        }
                    }
                    finally
                    {
                        if (createdCrop && croppedOverlay != null) DestroyUnityObjectRaw(croppedOverlay);
                        if (!overlayN.disposed)
                        {
                            overlayN.destroyMethod = DestroyMethod.Destroy;
                            overlayN.Dispose();
                        }
                    }
                }
                catch (Exception ex)
                {
                    _log.Warn($"EditImage 应用失败 ({p.Pack.Manifest.Id} -> {p.FromFile}): {ex.Message}");
                }
            }

            if (latestGenerated == null) return null;
            _ownedUnityTextures.Add(latestGenerated);
            var finalN = new NTexture(latestGenerated);
            finalN.destroyMethod = DestroyMethod.None;
            _ownedTextures.Add(finalN);
            _composited[assetKey] = finalN;
            return finalN;
        }

        private static Texture2D CropTopOrigin(Texture2D src, ContentAreaRect area)
        {
            int x = Math.Max(0, Math.Min(src.width - 1, area.X));
            int w = Math.Max(1, Math.Min(src.width - x, area.Width));
            int h = Math.Max(1, Math.Min(src.height - Math.Max(0, area.Y), area.Height));
            int unityY = Math.Max(0, src.height - area.Y - h);
            var pixels = src.GetPixels(x, unityY, w, h);
            var dst = new Texture2D(w, h, TextureFormat.RGBA32, false);
            dst.SetPixels(pixels);
            dst.Apply(false, false);
            return dst;
        }

        private static bool TryResolveTextureTarget(string target, out string assetKey)
        {
            assetKey = null;
            if (string.IsNullOrWhiteSpace(target)) return false;

            if (target.StartsWith("Texture:", StringComparison.OrdinalIgnoreCase))
            {
                assetKey = target.Substring("Texture:".Length).Trim();
                return assetKey.Length > 0;
            }
            if (target.StartsWith("Card:", StringComparison.OrdinalIgnoreCase))
            {
                string id = target.Substring("Card:".Length).Trim();
                if (id.Length == 0) return false;
                assetKey = id.StartsWith("UT_", StringComparison.OrdinalIgnoreCase) ? id : "UT_HandCard_" + id;
                return true;
            }
            if (target.StartsWith("CardSfw:", StringComparison.OrdinalIgnoreCase))
            {
                string id = target.Substring("CardSfw:".Length).Trim();
                if (id.Length == 0) return false;
                assetKey = "UT_HandCard_" + id + "_sfw";
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            _subPre?.Dispose();
            _subPre = null;
            _subPost?.Dispose();
            _subPost = null;

            var cache = AssetGateway.GetTextureCache();
            if (cache != null)
            {
                var removedKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var key in _loads.Keys)
                {
                    if (cache.TryGetValue(key, out var cur) && _ownedTextures.Contains(cur))
                    {
                        cache.Remove(key);
                        removedKeys.Add(key);
                    }
                }
                foreach (var key in _composited.Keys)
                {
                    if (cache.TryGetValue(key, out var cur) && _ownedTextures.Contains(cur))
                    {
                        cache.Remove(key);
                        removedKeys.Add(key);
                    }
                }
                if (removedKeys.Count > 0)
                    AssetGateway.RefreshVisibleLoaders(removedKeys, reloadIfUncached: true);
            }

            _loads.Clear();
            _edits.Clear();
            _composited.Clear();
            _activeTextures.Clear();
            _failedLoadKeys.Clear();
            _editingInFlight.Clear();
            _loggedInitialSyncSummary = false;
            _loggedCacheUnavailable = false;
            _loggedStageDirectOverride = false;
            _cacheMissStreak = 0;
            _nextStageOverrideTicks = 0;
            _pendingPostSceneOverrideTicks = 0;

            for (int i = 0; i < _ownedTextures.Count; i++)
            {
                try
                {
                    var nt = _ownedTextures[i];
                    if (nt != null && !nt.disposed)
                    {
                        nt.destroyMethod = DestroyMethod.Destroy;
                        nt.Dispose();
                    }
                }
                catch { }
            }
            _ownedTextures.Clear();

            for (int i = 0; i < _ownedUnityTextures.Count; i++)
            {
                try
                {
                    if (_ownedUnityTextures[i] != null) DestroyUnityObjectRaw(_ownedUnityTextures[i]);
                }
                catch { }
            }
            _ownedUnityTextures.Clear();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);
    }
}
