using System;
using System.Threading;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;

namespace FontMod
{
    public static class ModEntry
    {
        public static void Main()
        {
            try { ModBase.Run(new FontController()); }
            catch (Exception e)
            {
                try { SdkLog.Warn("AndroidFontMod", "启动字体模组失败: " + AndroidFontJava.Error(e)); }
                catch { }
            }
        }
    }

    public sealed class FontController : ModBase
    {
        private const double CheckIntervalSeconds = 0.5;
        private const int DeferredWarmupBudgetMs = 6;

        private readonly FontReplacement _replacement = new FontReplacement();
        private ModConfig _config;
        private long _configRevision = -1;
        private FontSettings _settings;
        private AndroidThemeFont _status;
        private string _loaderRoot;
        private string _modRoot;
        private double _nextCheck;
        private double _nextThemeCheck;
        private int _reloadPending;
        private bool _applyFaulted;
        private bool _buildFailureReported;
        private bool _trimPending;

        public override string Name => "手机字体（安卓）";
        public override string Version => "1.0.0";
        public override string Author => "CesiumLoader";
        public override string Description => "跟随 Android 手机主题字体或所选字库，替换游戏界面字体；在工具箱「自定义 → 字体」里选择。";

        public override void OnLoad()
        {
            try
            {
                _loaderRoot = CesiumLoader.SDK.IO.Path.LoaderRootDirectory;
                _modRoot = CesiumLoader.SDK.IO.Path.CurrentModDirectory;
            }
            catch (Exception e) { Report("读取字体配置目录", e); }
        }

        public override void OnInitialize()
        {
            try
            {
                _config = Config;
                FontSettings.EnsureDefaults(_config);
                FontConfigDocs.Apply(_config);
                if (_config != null)
                {
                    _config.Changed += OnDiskConfigChanged;
                    _config.SaveIfDirty();
                }
                Reload(NowSeconds(), false);
            }
            catch (Exception e) { Report("初始化字体配置", e); }
        }

        public override void OnUpdate()
        {
            try
            {
                double now = NowSeconds();
                if (Interlocked.Exchange(ref _reloadPending, 0) != 0 &&
                    (_config == null || _config.Revision != _configRevision))
                {
                    Reload(now, false);
                    return;
                }
                if (_settings == null || _status == null) return;
                if (!_applyFaulted)
                {
                    _replacement.FlushDynamicAtlases();
                    _replacement.PumpDeferredWarmup(Log, DeferredWarmupBudgetMs);
                }
                if (now < _nextCheck) return;
                _nextCheck = now + CheckIntervalSeconds;

                if (_settings.ShouldFollowTheme && _settings.ThemeCheckIntervalSeconds > 0 && now >= _nextThemeCheck)
                {
                    _nextThemeCheck = now + _settings.ThemeCheckIntervalSeconds;
                    if (_status.HasChanged(_settings, Log))
                    {
                        Reload(now, true);
                        return;
                    }
                }
                ApplySafely();
            }
            catch (Exception e) { Report("更新字体", e); }
        }

        public override void OnConfigChanged()
        {
            // The bootstrap polls configuration on a worker. Resolve Java fonts and touch Unity on the game thread.
            Interlocked.Exchange(ref _reloadPending, 1);
        }

        private void OnDiskConfigChanged(ModConfig config) => OnConfigChanged();

        public override void OnUnload()
        {
            try
            {
                if (_config != null) _config.Changed -= OnDiskConfigChanged;
                _replacement.Restore(Log);
                if (_status != null)
                {
                    _status.Applied = false;
                    _status.WriteStatus(_loaderRoot, Log);
                }
            }
            catch (Exception e) { Report("卸载字体", e); }
        }

        private void Reload(double now, bool themeChanged)
        {
            long revision = _config?.Revision ?? 0;
            FontSettings next = FontSettings.Read(_config);
            AndroidThemeFont status = AndroidThemeFont.Resolve(next, _modRoot, _loaderRoot, Log);
            bool retarget = _settings != null && (themeChanged || !next.SameAssetConfig(_settings));
            if (retarget) _replacement.Reset(Log);
            if (!retarget && _status != null && next.SameTarget(_settings)) status.Applied = _status.Applied;
            _settings = next;
            _status = status;
            _configRevision = revision;
            _applyFaulted = false;
            _buildFailureReported = false;
            _trimPending = true;
            _nextCheck = now + CheckIntervalSeconds;
            _nextThemeCheck = now + next.ThemeCheckIntervalSeconds;

            Log.Info("AndroidFontMod " + Version + ": " + next.DescribeTarget());
            if (!next.HasTarget) Log.Info("保持游戏默认字体。");
            status.WriteStatus(_loaderRoot, Log);
            ApplySafely();
        }

        private void ApplySafely()
        {
            if (!_settings.HasTarget || _applyFaulted)
            {
                TrimCache();
                return;
            }

            long started = DateTime.UtcNow.Ticks;
            try
            {
                bool changed = _replacement.Apply(_settings, _modRoot, _loaderRoot, Log);
                if (changed)
                {
                    bool applied = _replacement.HasReplacements;
                    if (_status.Applied != applied)
                    {
                        _status.Applied = applied;
                        _status.WriteStatus(_loaderRoot, Log);
                    }
                }
                if (_replacement.BuildFailed && !_buildFailureReported)
                {
                    _buildFailureReported = true;
                    _status.AddError("无法构建可用字体，详见游戏日志。", Log);
                    _status.WriteStatus(_loaderRoot, Log);
                }

                long elapsed = (DateTime.UtcNow.Ticks - started) / TimeSpan.TicksPerMillisecond;
                if (changed || elapsed >= 200) Log.Info("字体图集构建和应用: " + elapsed + "ms");
                if (changed || _replacement.MainSourcePath != null || _replacement.BuildFailed) TrimCache();
            }
            catch (Exception e)
            {
                _applyFaulted = true;
                try { _replacement.Reset(Log); }
                catch (Exception restore) { Report("回滚字体替换", restore); }
                _status.Applied = false;
                _status.AddError("应用字体失败: " + AndroidFontJava.Error(e), Log);
                _status.WriteStatus(_loaderRoot, Log);
                TrimCache();
            }
        }

        private void TrimCache()
        {
            if (!_trimPending || string.IsNullOrEmpty(_loaderRoot)) return;
            _trimPending = false;
            AndroidFontCache.Trim(_loaderRoot, Log, _replacement.MainSourcePath, _replacement.TitleSourcePath,
                _status.CjkFallbackPath, _status.CopiedPath);
        }

        private void Report(string phase, Exception e)
        {
            try { Log?.Warn(phase + ": " + AndroidFontJava.Error(e)); }
            catch { }
        }

        private static double NowSeconds() => DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;
    }
}
