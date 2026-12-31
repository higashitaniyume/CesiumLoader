using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using UnityEngine.SceneManagement;

[assembly: ModManifest(
    "Content Patcher",
    "1.8.0",
    "CesiumLoader",
    "通用声明式资源补丁引擎：读取内容包目录，统一覆盖 2D 贴图/动态立绘、3D 出生格/动态战斗舞台/特效图集与粒子、配表文本、条件静音与音频、人物动作与棋盘触发、斩杀 KO 特效及 .usm 视频",
    Permissions = ModPermission.ReadGameState | ModPermission.UI | ModPermission.ModifyGameState | ModPermission.FileWrite,
    SdkVersion = "5.1.0",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]

namespace ContentPatcherMod
{
    public sealed class ModEntry : ModBase
    {
        public override string Name => "Content Patcher";
        public override string Version => "1.8.0";

        private readonly BattleContextTracker _battleContext = new BattleContextTracker();
        private TextureApplier _textures;
        private AnimatedTextureApplier _animatedTextures;
        private BornLandApplier _bornLands;
        private VfxTextureApplier _vfxTextures;
        private VfxAnimApplier _vfxAnims;
        private BattleStageApplier _battleStages;
        private BoardAnimTriggerApplier _boardTriggers;
        private KoVfxApplier _koVfx;
        private DataApplier _data;
        private AudioApplier _audio;
        private VideoApplier _video;
        private CharacterAnimApplier _anims;
        private readonly List<IContentPackSource> _openSources = new List<IContentPackSource>();
        private ContentPatcherSettings _settings = new ContentPatcherSettings();
        private bool _initialized;
        private long _nextCacheCheckTicks;

        public static void Main()
        {
            SdkManifest.ExportSidecar();
            Run(new ModEntry(), tag: "ContentPatcher");
        }

        private List<PlannedPatch> _startupPlan;
        private int _startupPackCount;

        // 启动门前提前注册音频规则（Windows 与 Android 均适用），让登录界面 BGM 也能生效；
        // 初始化阶段直接复用本次计划，避免重复重建音频规则导致大厅曲目从头重播。
        public override void OnLoad()
        {
            try
            {
                if (Config != null && ContentPatcherConfigDocs.Apply(Config))
                {
                    Config.SaveIfDirty();
                }

                var plan = CreatePlan(out _startupPackCount);
                if (plan == null) return;
                _battleContext.Start();
                _audio = new AudioApplier(Log, () => _battleContext.Current);
                _audio.Install(plan);
                _startupPlan = plan;
            }
            catch (Exception ex)
            {
                Log.Warn("提前加载音频失败，初始化时重试: " + ex.Message);
                UnloadAppliersAndSources();
            }
        }

        public override void OnInitialize()
        {
            AssetGateway.EnsureRuntimeHooks();
            _battleContext.Start();
            _animatedTextures = new AnimatedTextureApplier(Log);
            _textures = new TextureApplier(Log);
            _bornLands = new BornLandApplier(Log);
            _vfxAnims = new VfxAnimApplier(Log, () => _battleContext.Current);
            _vfxTextures = new VfxTextureApplier(Log, () => _battleContext.Current, id => _vfxAnims != null && _vfxAnims.IsRendererOwned(id));
            _battleStages = new BattleStageApplier(Log, () => _battleContext.Current);
            _boardTriggers = new BoardAnimTriggerApplier(Log, () => _battleContext.Current);
            _koVfx = new KoVfxApplier(Log, () => _battleContext.Current);
            _data = new DataApplier(Log);
            _audio ??= new AudioApplier(Log, () => _battleContext.Current);
            _video = new VideoApplier(Log);
            _anims = new CharacterAnimApplier(Log);
            _video.HasBlockingPhaseAnim = () => _anims != null && _anims.HasActiveIncompletePhaseOverride();
            _video.OnForegroundVideoEnded = key => _anims?.NotifyForegroundVideoEnded(key);

            if (Config != null)
            {
                if (ContentPatcherConfigDocs.Apply(Config)) Config.SaveIfDirty();
            }

            if (_startupPlan != null)
            {
                ApplyPlan(_startupPlan, _startupPackCount);
                _startupPlan = null;
            }
            else ReloadAllPacks();
            _initialized = true;
        }

        public override void OnConfigChanged()
        {
            if (!_initialized) return;
            Log.Info("检测到配置变更，正在重新规划并热重载内容包...");
            ReloadAllPacks();
        }

        public override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _battleContext.Reset();
            _animatedTextures?.SyncCache(forceStageOverride: true);
            _textures?.SyncCache(forceStageOverride: true);
            _bornLands?.OnSceneChanged(unloaded: false);
            _vfxAnims?.OnSceneChanged(unloaded: false);
            _vfxTextures?.OnSceneChanged(unloaded: false);
            _battleStages?.OnSceneChanged(unloaded: false);
            _boardTriggers?.OnSceneChanged(unloaded: false);
            _koVfx?.OnSceneChanged(unloaded: false);
            _anims?.OnSceneChanged(unloaded: false);
            _video?.OnSceneChanged();
            _video?.ScanVisibleCards();
        }

        public override void OnSceneUnloaded(Scene scene)
        {
            _battleContext.Reset();
            _bornLands?.OnSceneChanged(unloaded: true);
            _vfxAnims?.OnSceneChanged(unloaded: true);
            _vfxTextures?.OnSceneChanged(unloaded: true);
            _battleStages?.OnSceneChanged(unloaded: true);
            _boardTriggers?.OnSceneChanged(unloaded: true);
            _koVfx?.OnSceneChanged(unloaded: true);
            _anims?.OnSceneChanged(unloaded: true);
            _video?.OnSceneChanged();
        }

        public override void OnUpdate()
        {
            if (!_initialized || !_settings.Enabled) return;
            _battleContext.RefreshFromMainThread();
            _anims?.OnUpdateFrame();
        }

        public override void OnLateUpdate()
        {
            if (!_initialized || !_settings.Enabled) return;

            _battleContext.RefreshFromMainThread();
            _anims?.StepFrame();
            _bornLands?.StepFrame();
            _vfxAnims?.StepFrame();
            _vfxTextures?.StepFrame();
            _battleStages?.StepFrame();
            _boardTriggers?.StepFrame();
            _koVfx?.StepFrame();
            _animatedTextures?.StepFrame();
            // 动态卡面仅对已追踪可见卡牌每帧同步解码桥材质，低频扫描新增卡牌并自动暂停空闲解码桥
            _video?.StepFrame();

            long now = DateTime.UtcNow.Ticks;
            if (now >= _nextCacheCheckTicks)
            {
                _nextCacheCheckTicks = now + TimeSpan.TicksPerMillisecond * 1000;
                _textures?.SyncCache();
            }
        }

        private void ReloadAllPacks()
        {
            UnloadAppliersAndSources();
            var plan = CreatePlan(out int count);
            if (plan == null) return;
            _audio.Install(plan);
            ApplyPlan(plan, count);
        }

        private List<PlannedPatch> CreatePlan(out int count)
        {
            count = 0;
            _settings = LoadSettings();
            if (!_settings.Enabled)
            {
                Log.Info("ContentPatcher 已在 config.json 中禁用。");
                return null;
            }

            string packsDir = SdkPath.ContentPacksDirectory;
            if (!Directory.Exists(packsDir))
            {
                try { Directory.CreateDirectory(packsDir); } catch { }
                Log.Info("内容包目录为空: " + packsDir);
                return null;
            }

            var discovered = DiscoverPacks(packsDir);
            var sorted = ContentPackPlanner.SortPacks(discovered, out var warnings, out var skipped);
            for (int i = 0; i < warnings.Count; i++) Log.Warn(warnings[i]);
            if (skipped.Count > 0) Log.Info($"已跳过 {skipped.Count} 个不满足依赖或重复的内容包");

            var baseTokens = BuildRuntimeTokens();
            var planWarnings = new List<string>();
            var plan = ContentPackPlanner.BuildPlan(
                sorted,
                baseTokens,
                json => CesiumJson.Deserialize<ContentPatchDocument>(json),
                planWarnings);
            for (int i = 0; i < planWarnings.Count; i++) Log.Warn(planWarnings[i]);

            if (_settings.DebugLogging)
            {
                // 用户显式开启 DebugLogging 时直接以 Info 级别输出，避免默认 logLevel=Info 过滤掉调试信息
                int limit = Math.Min(plan.Count, 100);
                for (int i = 0; i < limit; i++)
                    Log.Info($"[DBG] [Plan #{i}] {plan[i].Pack.Manifest.Id} -> {plan[i].Action} {plan[i].Target} ({plan[i].FromFile})");
                if (plan.Count > limit)
                    Log.Info($"[DBG] [Plan] 其余 {plan.Count - limit} 条规则已省略");
            }

            count = sorted.Count;
            return plan;
        }

        private void ApplyPlan(List<PlannedPatch> plan, int count)
        {
            _data.Install(plan);
            _animatedTextures.Install(plan);
            _textures.Install(plan, _settings.DebugLogging, _animatedTextures.RegisteredKeys);
            _bornLands.Install(plan);
            _vfxAnims.Install(plan);
            _vfxTextures.Install(plan);
            _battleStages.Install(plan);
            _boardTriggers.Install(plan);
            _koVfx.Install(plan);
            _audio.AttachGateway();
            _video.Install(plan, _settings.EnableUsmCardVideos, _settings.CardVideoSelfOnly);
            _anims.Install(
                plan,
                _settings.FixCharacterFlicker,
                _settings.PrewarmCharacterAnims,
                _settings.CompressCharacterAtlases);

            Log.Info($"ContentPatcher 已加载 {count} 个内容包，应用 {plan.Count} 条补丁规则 (ILHooks={AssetGateway.IsIlHooksAttached}, NativeHooks={AssetGateway.IsNativeHooksActive})");
        }

        private List<LoadedContentPack> DiscoverPacks(string packsDir)
        {
            var result = new List<LoadedContentPack>();
            var disabled = new HashSet<string>(_settings.DisabledPacks ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

            foreach (string dir in Directory.GetDirectories(packsDir))
            {
                string folderName = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(folderName) || folderName.StartsWith(".", StringComparison.Ordinal)) continue;
                try
                {
                    var src = new DirectoryContentPackSource(dir);
                    if (!TryLoadPackFromSource(src, folderName, disabled, out var loaded))
                    {
                        src.Dispose();
                        continue;
                    }
                    _openSources.Add(src);
                    result.Add(loaded);
                }
                catch (Exception ex)
                {
                    Log.Warn($"加载目录内容包失败 ({folderName}): {ex.Message}");
                }
            }

            foreach (string file in Directory.GetFiles(packsDir))
            {
                string ext = Path.GetExtension(file);
                if (!string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".cskin", StringComparison.OrdinalIgnoreCase))
                    continue;

                Log.Warn($"跳过未解压的内容包压缩文件 ({Path.GetFileName(file)}): 请解压为子文件夹后放入 content-packs/");
            }

            return result;
        }

        private bool TryLoadPackFromSource(
            IContentPackSource src,
            string fallbackId,
            HashSet<string> disabled,
            out LoadedContentPack loaded)
        {
            loaded = null;
            if (!src.Exists("manifest.json") || !src.Exists("content.json"))
                return false;

            var manifest = CesiumJson.Deserialize<ContentPackManifest>(src.ReadText("manifest.json"));
            ContentPackRules.ValidateManifest(manifest, fallbackId);
            if (disabled.Contains(manifest.Id))
            {
                Log.Info($"内容包已停用，跳过: {manifest.Id}");
                return false;
            }

            var doc = CesiumJson.Deserialize<ContentPatchDocument>(src.ReadText("content.json"));
            if (doc == null) return false;

            Dictionary<string, string> userOverrides = null;
            _settings.PackOptions?.TryGetValue(manifest.Id, out userOverrides);
            var effective = ContentPackPlanner.ResolvePackConfig(manifest, userOverrides);

            loaded = new LoadedContentPack
            {
                Source = src,
                Manifest = manifest,
                Document = doc,
                EffectiveConfig = effective
            };
            return true;
        }

        private ContentPatcherSettings LoadSettings()
        {
            if (Config == null) return new ContentPatcherSettings();
            var settings = new ContentPatcherSettings
            {
                Enabled = Config.Get("Enabled", true),
                FixCharacterFlicker = Config.Get("FixCharacterFlicker", true),
                EnableUsmCardVideos = Config.Get("EnableUsmCardVideos", true),
                CardVideoSelfOnly = Config.Get("CardVideoSelfOnly", false),
                PrewarmCharacterAnims = Config.Get("PrewarmCharacterAnims", true),
                CompressCharacterAtlases = Config.Get("CompressCharacterAtlases", false),
                DebugLogging = Config.Get("DebugLogging", false),
                DisabledPacks = Config.Get("DisabledPacks", new List<string>()) ?? new List<string>(),
                PackOptions = Config.Get("PackOptions", new Dictionary<string, Dictionary<string, string>>())
                    ?? new Dictionary<string, Dictionary<string, string>>()
            };
            // 确保默认字段落盘，方便用户在 Toys 或编辑器里直接开关
            Config.Set("Enabled", settings.Enabled);
            Config.Set("FixCharacterFlicker", settings.FixCharacterFlicker);
            Config.Set("EnableUsmCardVideos", settings.EnableUsmCardVideos);
            Config.Set("CardVideoSelfOnly", settings.CardVideoSelfOnly);
            Config.Set("PrewarmCharacterAnims", settings.PrewarmCharacterAnims);
            Config.Set("CompressCharacterAtlases", settings.CompressCharacterAtlases);
            Config.Set("DebugLogging", settings.DebugLogging);
            Config.Set("DisabledPacks", settings.DisabledPacks);
            Config.Set("PackOptions", settings.PackOptions);
            Config.SaveIfDirty();
            return settings;
        }

        private static ContentTokenContext BuildRuntimeTokens()
        {
            var ctx = new ContentTokenContext();
            string platform = MobilePlatform.IsAndroid ? "Android" : (MobilePlatform.IsIOS ? "iOS" : "Windows");
            ctx.Set("Platform", platform);
            ctx.Set("Language", DetectGameLanguage());
            return ctx;
        }

        private static string DetectGameLanguage()
        {
            try
            {
                var langType = CesiumLoader.SDK.Runtime.RuntimeAssemblyService.FindType("Core.GameSettings");
                var prop = langType?.GetProperty("CurrentLanguage") ?? langType?.GetProperty("Language");
                object val = prop?.GetValue(null, null);
                if (val != null) return val.ToString();
            }
            catch { }
            return "Simplified";
        }

        private void UnloadAppliersAndSources()
        {
            _anims?.Dispose();
            _koVfx?.Dispose();
            _boardTriggers?.Dispose();
            _battleStages?.Dispose();
            _vfxTextures?.Dispose();
            _vfxAnims?.Dispose();
            _bornLands?.Dispose();
            _video?.Dispose();
            _audio?.Dispose();
            _textures?.Dispose();
            _animatedTextures?.Dispose();
            _data?.Dispose();
            for (int i = 0; i < _openSources.Count; i++)
            {
                try { _openSources[i].Dispose(); } catch { }
            }
            _openSources.Clear();
        }

        public override void OnUnload()
        {
            _startupPlan = null;
            _initialized = false;
            UnloadAppliersAndSources();
            _battleContext.Dispose();
        }
    }
}
