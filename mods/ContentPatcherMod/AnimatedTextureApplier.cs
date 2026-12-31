using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 AnimatedTexture:&lt;Key&gt;（如左下角动态大立绘 UT_Hero_Card_120）：
    /// 1) 支持散帧 PNG 列表（Frames）与图集（AtlasFile + AtlasData / Cols/Rows）；
    /// 2) 严格保证每一帧 Texture2D.name == assetKey（满足 FairyGUI.GLoader.onExternalLoadSuccess 校验）；
    /// 3) 保持 NTexture.destroyMethod = DestroyMethod.None，仅在 _materialManagers.Count &gt; 0 时原地安全切换
    ///    NTexture._nativeTexture 并调用 RefreshMaterials()，零销毁抖动、离屏零 GPU 刷写。
    /// </summary>
    internal sealed class AnimatedTextureApplier : IDisposable
    {
        private sealed class AnimatedRule
        {
            public string AssetKey;
            public PlannedPatch Patch;
            public float Fps;
            public bool Loop;
            public CharacterAnimSpeedMode SpeedMode;
            public float? MaxSpeedMultiplier;
            public float Scale = 1f;
            public int InheritedWidth;
            public int InheritedHeight;
            public float DisplayWidth;
            public float DisplayHeight;
            public List<Texture2D> Frames;
            public NTexture SharedNTexture;
            public int CurrentFrameIndex = -1;
            public double ElapsedSec;
            public double LastWallSec;
            public float LastUnityTime;
            public bool Loaded;
            public bool LoadFailed;
        }

        private static readonly FieldInfo NTextureNativeField =
            typeof(NTexture).GetField("_nativeTexture", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo NTextureMaterialManagersField =
            typeof(NTexture).GetField("_materialManagers", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo NTextureOriginalSizeField =
            typeof(NTexture).GetField("_originalSize", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo NTextureRegionField =
            typeof(NTexture).GetField("_region", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo NTextureRefreshMaterialsMethod =
            typeof(NTexture).GetMethod("RefreshMaterials", BindingFlags.NonPublic | BindingFlags.Instance);

        private readonly Dictionary<string, AnimatedRule> _rules = new Dictionary<string, AnimatedRule>(StringComparer.Ordinal);
        private readonly Dictionary<string, NTexture> _activeTextures = new Dictionary<string, NTexture>(StringComparer.Ordinal);
        private readonly List<Texture2D> _ownedUnityTextures = new List<Texture2D>();
        private readonly List<NTexture> _ownedNTextures = new List<NTexture>();
        private readonly HashSet<string> _refreshedScratch = new HashSet<string>(StringComparer.Ordinal);
        private readonly ModLogger _log;

        private IDisposable _subPre;
        private long _nextStageCheckTicks;
        private const long StageCheckIntervalTicks = TimeSpan.TicksPerSecond * 2;

        public AnimatedTextureApplier(ModLogger log)
        {
            _log = log;
        }

        public ICollection<string> RegisteredKeys => _rules.Keys;
        public bool HasRules => _rules.Count > 0;

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            var staticTexturePatches = new Dictionary<string, PlannedPatch>(StringComparer.Ordinal);
            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrEmpty(p.Target) || !p.Target.StartsWith("Texture:", StringComparison.OrdinalIgnoreCase)) continue;
                string key = p.Target.Substring("Texture:".Length).Trim();
                if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(p.FromFile))
                    staticTexturePatches[key] = p;
            }

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (!AnimatedTextureLogic.TryParseTarget(p.Target, out string assetKey)) continue;
                if (!SpriteSequenceLoader.HasValidSource(p)) continue;

                float? maxSpeed = p.Entry?.MaxSpeedMultiplier.HasValue == true && p.Entry.MaxSpeedMultiplier.Value > 0f
                    ? p.Entry.MaxSpeedMultiplier
                    : null;
                float scale = p.Entry != null && p.Entry.Scale > 0f ? p.Entry.Scale : 1f;
                int inheritedW = 0, inheritedH = 0;
                if (Math.Abs(scale - 1f) <= 0.0001f && staticTexturePatches.TryGetValue(assetKey, out var staticPatch))
                {
                    TryReadStaticPngSize(staticPatch, out inheritedW, out inheritedH);
                }

                _rules[assetKey] = new AnimatedRule
                {
                    AssetKey = assetKey,
                    Patch = p,
                    Fps = p.Entry != null && p.Entry.Fps > 0f ? p.Entry.Fps : 12f,
                    Loop = p.Entry == null || p.Entry.Loop,
                    SpeedMode = CharacterAnimLogic.ResolveSpeedMode(
                        p.Entry?.SpeedMode,
                        p.Entry?.UseUnscaledTime,
                        p.Entry?.RespectTimeScale,
                        p.Entry?.RespectBattleSpeed,
                        CharacterAnimSpeedMode.WallClock),
                    MaxSpeedMultiplier = maxSpeed,
                    Scale = scale,
                    InheritedWidth = inheritedW,
                    InheritedHeight = inheritedH,
                    LastWallSec = GetWallSeconds(),
                    LastUnityTime = GetUnityTimeSafe()
                };
            }

            if (!HasRules) return;
            _subPre = AssetGateway.AddTextureInterceptor(OnBeforeTextureLoad);
            SyncCache(forceStageOverride: true);
            _log.Info($"AnimatedTextureApplier 就绪: {_rules.Count} 项动态 UI 贴图规则");
        }

        public void SyncCache(bool forceStageOverride = false)
        {
            if (!HasRules) return;

            _refreshedScratch.Clear();
            var cache = AssetGateway.GetTextureCache();
            foreach (var kv in _rules)
            {
                var rule = kv.Value;
                if (rule.LoadFailed) continue;
                var nTex = EnsureLoaded(rule);
                if (nTex == null) continue;
                _activeTextures[kv.Key] = nTex;

                if (cache != null && (!cache.TryGetValue(kv.Key, out var existing) || !ReferenceEquals(existing, nTex)))
                {
                    if (AssetGateway.InjectTextureCache(kv.Key, nTex))
                        _refreshedScratch.Add(kv.Key);
                }
            }

            if (forceStageOverride && _activeTextures.Count > 0)
            {
                AssetGateway.ApplyVisibleLoaderOverrides(_activeTextures);
            }
            else if (_refreshedScratch.Count > 0)
            {
                AssetGateway.RefreshVisibleLoaders(_refreshedScratch, reloadIfUncached: false);
            }
            _refreshedScratch.Clear();
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks >= _nextStageCheckTicks)
            {
                _nextStageCheckTicks = nowTicks + StageCheckIntervalTicks;
                SyncCache(forceStageOverride: true);
            }

            double wallNow = GetWallSeconds();
            float unityNow = GetUnityTimeSafe();
            float ts = GetTimeScaleSafe();

            foreach (var kv in _rules)
            {
                var rule = kv.Value;
                if (!rule.Loaded || rule.LoadFailed || rule.SharedNTexture == null || rule.SharedNTexture.disposed)
                    continue;
                if (rule.Frames == null || rule.Frames.Count <= 1)
                    continue;

                // 仅当当前 NTexture 有活跃 MaterialManager 正在绘制时才推进刷新 GPU 材质，避免离屏空耗
                if (!HasActiveMaterialManagers(rule.SharedNTexture))
                {
                    rule.LastWallSec = wallNow;
                    rule.LastUnityTime = unityNow;
                    continue;
                }

                double dt = CharacterAnimLogic.ComputeDeltaSec(
                    rule.SpeedMode,
                    wallNow - rule.LastWallSec,
                    unityNow - rule.LastUnityTime,
                    ts,
                    ts,
                    isPaused: false,
                    rule.MaxSpeedMultiplier);
                rule.LastWallSec = wallNow;
                rule.LastUnityTime = unityNow;
                if (dt > 0.0) rule.ElapsedSec += dt;

                int idx = CharacterAnimLogic.ComputeFrameIndex(
                    rule.Frames.Count,
                    rule.Fps,
                    rule.Loop,
                    fixFlicker: true,
                    origIdx: -1,
                    elapsedSec: rule.ElapsedSec);
                if (idx < 0 || idx >= rule.Frames.Count || idx == rule.CurrentFrameIndex)
                    continue;

                var frameTex = rule.Frames[idx];
                if (!SpriteSequenceLoader.IsUnityObjectAlive(frameTex)) continue;

                SwapNativeTextureSafe(rule.SharedNTexture, frameTex, rule.AssetKey, rule.DisplayWidth, rule.DisplayHeight);
                rule.CurrentFrameIndex = idx;
            }
        }

        private bool OnBeforeTextureLoad(TextureAssetContext ctx)
        {
            if (ctx == null || string.IsNullOrEmpty(ctx.Url)) return false;
            if (!_rules.TryGetValue(ctx.Url, out var rule) || rule.LoadFailed) return false;

            var nTex = EnsureLoaded(rule);
            if (nTex == null) return false;
            _activeTextures[ctx.Url] = nTex;
            ctx.ResultNTexture = nTex;
            ctx.Handled = true;
            return true;
        }

        private NTexture EnsureLoaded(AnimatedRule rule)
        {
            if (rule.Loaded)
                return rule.SharedNTexture != null && !rule.SharedNTexture.disposed ? rule.SharedNTexture : null;

            rule.Loaded = true;
            try
            {
                var frames = SpriteSequenceLoader.LoadStandaloneFrameTextures(rule.Patch, rule.AssetKey, _log, _ownedUnityTextures);
                if (frames == null || frames.Count == 0)
                {
                    rule.LoadFailed = true;
                    return null;
                }

                var first = frames[0];
                int frameW = GetTextureWidthSafe(first);
                int frameH = GetTextureHeightSafe(first);
                AnimatedTextureLogic.ComputeLogicalDisplaySize(
                    frameW,
                    frameH,
                    rule.Scale,
                    rule.InheritedWidth,
                    rule.InheritedHeight,
                    out float dispW,
                    out float dispH);

                var nTex = new NTexture(first);
                nTex.destroyMethod = DestroyMethod.None;
                ApplyLogicalSizeSafe(nTex, dispW, dispH);

                rule.DisplayWidth = dispW;
                rule.DisplayHeight = dispH;
                rule.Frames = frames;
                rule.SharedNTexture = nTex;
                rule.CurrentFrameIndex = 0;
                rule.ElapsedSec = 0.0;
                rule.LastWallSec = GetWallSeconds();
                rule.LastUnityTime = GetUnityTimeSafe();
                _ownedNTextures.Add(nTex);
                if (frameW > 0 && frameH > 0 && (Math.Abs(dispW - frameW) > 0.5f || Math.Abs(dispH - frameH) > 0.5f))
                {
                    _log.Info($"AnimatedTexture 逻辑尺寸映射 ({rule.AssetKey}): {frameW}x{frameH} -> {dispW:0}x{dispH:0}");
                }
                return nTex;
            }
            catch (Exception ex)
            {
                rule.LoadFailed = true;
                _log.Warn($"AnimatedTexture 初始化失败 ({rule.AssetKey}): {ex.Message}");
                return null;
            }
        }

        private static bool HasActiveMaterialManagers(NTexture nTex)
        {
            if (nTex == null || NTextureMaterialManagersField == null) return false;
            try
            {
                var dict = NTextureMaterialManagersField.GetValue(nTex) as IDictionary;
                return dict != null && dict.Count > 0;
            }
            catch { return false; }
        }

        private static void TryReadStaticPngSize(PlannedPatch staticPatch, out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                if (staticPatch?.Pack?.Source == null || string.IsNullOrEmpty(staticPatch.FromFile)) return;
                if (!staticPatch.FromFile.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return;
                string rel = ContentPackRules.NormalizeRelativePath(staticPatch.FromFile);
                byte[] bytes = staticPatch.Pack.Source.ReadBytes(rel);
                AnimatedTextureLogic.TryReadPngDimensions(bytes, out width, out height);
            }
            catch { }
        }

        private static void ApplyLogicalSizeSafe(NTexture nTex, float dispW, float dispH)
        {
            if (nTex == null || dispW <= 0f || dispH <= 0f) return;
            try
            {
                if (NTextureOriginalSizeField != null)
                    NTextureOriginalSizeField.SetValue(nTex, new Vector2(dispW, dispH));
                if (NTextureRegionField != null)
                    NTextureRegionField.SetValue(nTex, new Rect(0f, 0f, dispW, dispH));
            }
            catch { }
        }

        private static void SwapNativeTextureSafe(NTexture nTex, Texture2D frameTex, string assetKey, float dispW, float dispH)
        {
            try
            {
                // 确保 Texture2D.name 始终与 FairyGUI GLoader.url 一致，避免 GLoader 校验拒绝渲染
                SetObjectNameRaw(frameTex, assetKey);

                if (NTextureNativeField != null)
                {
                    NTextureNativeField.SetValue(nTex, frameTex);
                    float w = dispW > 0f ? dispW : GetTextureWidthRaw(frameTex);
                    float h = dispH > 0f ? dispH : GetTextureHeightRaw(frameTex);
                    if (NTextureOriginalSizeField != null)
                        NTextureOriginalSizeField.SetValue(nTex, new Vector2(w, h));
                    if (NTextureRegionField != null)
                        NTextureRegionField.SetValue(nTex, new Rect(0f, 0f, w, h));
                    if (HasActiveMaterialManagers(nTex))
                        NTextureRefreshMaterialsMethod?.Invoke(nTex, null);
                }
                else
                {
                    nTex.destroyMethod = DestroyMethod.None;
                    nTex.Reload(frameTex, null);
                    ApplyLogicalSizeSafe(nTex, dispW, dispH);
                }
            }
            catch { }
        }

        public void Dispose()
        {
            _subPre?.Dispose();
            _subPre = null;

            var cache = AssetGateway.GetTextureCache();
            if (cache != null && _rules.Count > 0)
            {
                var removed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var kv in _rules)
                {
                    if (kv.Value.SharedNTexture != null
                        && cache.TryGetValue(kv.Key, out var cur)
                        && ReferenceEquals(cur, kv.Value.SharedNTexture))
                    {
                        cache.Remove(kv.Key);
                        removed.Add(kv.Key);
                    }
                }
                if (removed.Count > 0)
                    AssetGateway.RefreshVisibleLoaders(removed, reloadIfUncached: true);
            }

            _rules.Clear();
            _activeTextures.Clear();

            for (int i = 0; i < _ownedNTextures.Count; i++)
            {
                try
                {
                    var nt = _ownedNTextures[i];
                    if (nt != null && !nt.disposed)
                    {
                        nt.destroyMethod = DestroyMethod.None;
                        nt.Dispose();
                    }
                }
                catch { }
            }
            _ownedNTextures.Clear();

            for (int i = 0; i < _ownedUnityTextures.Count; i++)
                SpriteSequenceLoader.DestroyUnityObjectSafe(_ownedUnityTextures[i]);
            _ownedUnityTextures.Clear();
            _nextStageCheckTicks = 0;
        }

        private static double GetWallSeconds() => DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;

        private static float GetUnityTimeSafe()
        {
            try { return GetUnityTimeRaw(); }
            catch { return 0f; }
        }

        private static float GetTimeScaleSafe()
        {
            try { return GetTimeScaleRaw(); }
            catch { return 1f; }
        }

        private static int GetTextureWidthSafe(Texture2D tex)
        {
            try { return GetTextureWidthRaw(tex); }
            catch { return 0; }
        }

        private static int GetTextureHeightSafe(Texture2D tex)
        {
            try { return GetTextureHeightRaw(tex); }
            catch { return 0; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetUnityTimeRaw() => Time.time;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetTimeScaleRaw() => Time.timeScale;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetObjectNameRaw(UnityEngine.Object obj, string name) => obj.name = name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureWidthRaw(Texture2D tex) => tex.width;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureHeightRaw(Texture2D tex) => tex.height;
    }
}
