using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using UnityEngine;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 全屏加载界面(<see cref="BootLoadingOverlay"/>)的玩家可配置参数。
    ///
    /// 唯一配置文件: <c>&lt;加载器目录&gt;\boot-overlay.json</c>(首次启动自动生成带注释的默认文件)。
    /// 读取优先级: 环境变量 &gt; boot-overlay.json &gt; doorstop_config.json 的旧键(bootOverlayEnabled /
    /// bootOverlayWaitForClick) &gt; 内置默认值。环境变量 <c>CESIUM_BOOT_OVERLAY</c> /
    /// <c>CESIUM_BOOT_OVERLAY_WAIT_CLICK</c> 永远优先, 便于排障脚本临时覆盖。
    ///
    /// 生效时机: 背景不透明度、四个主题色、开关、自动进入、小人显示与高度每帧读取, 保存即生效
    /// (Toys 写文件后切回游戏即可看到); 行数 / 行距 / 横幅高度 / 按钮文案只在构建界面时读取(重启生效)。
    /// </summary>
    public sealed class BootOverlaySettings
    {
        /// <summary>配置文件名(位于加载器根目录)。</summary>
        public const string FileName = "boot-overlay.json";

        /// <summary>总开关的环境变量名。</summary>
        public const string EnabledEnvName = "CESIUM_BOOT_OVERLAY";

        /// <summary>完载后是否等待点击的环境变量名。</summary>
        public const string WaitForClickEnvName = "CESIUM_BOOT_OVERLAY_WAIT_CLICK";

        private const string DefaultBackgroundHex = "#FBB8D9";
        private const string DefaultBannerHex = "#F5A8CF";
        private const string DefaultProgressHex = "#F2579E";
        private const string DefaultAccentHex = "#F0478F";

        // ---------- 开关 ----------

        /// <summary>是否启用全屏加载界面(当前在代码中硬编码为 false, 忽略配置文件与环境变量)。</summary>
        public bool Enabled = false;

        /// <summary>加载完成后是否停留并等待玩家点击「进入游戏」; 默认 false = 自动进入。</summary>
        public bool WaitForClick = false;

        /// <summary>自动进入前在完成画面停留的秒数(仅 WaitForClick=false 时生效)。</summary>
        public float AutoEnterHoldSeconds = 0.24f;

        // ---------- 外观 ----------

        /// <summary>背景不透明度 0..1(只影响背景色块, 不影响文字与时间轴)。</summary>
        public float BackgroundOpacity = 0.95f;

        /// <summary>背景色(#RRGGBB 或 #RRGGBBAA; alpha 以 BackgroundOpacity 为准)。</summary>
        public string BackgroundColor = DefaultBackgroundHex;

        /// <summary>底部进度条横幅底色。</summary>
        public string BannerColor = DefaultBannerHex;

        /// <summary>进度条填充色。</summary>
        public string ProgressColor = DefaultProgressHex;

        /// <summary>时间轴 / 边框强调色。</summary>
        public string AccentColor = DefaultAccentHex;

        /// <summary>时间轴可见行数。</summary>
        public int TimelineRows = 9;

        /// <summary>时间轴行距(像素)。</summary>
        public float RowSpacing = 78f;

        /// <summary>底部横幅高度(像素, 构建界面时生效)。</summary>
        public float BannerHeight = 96f;

        /// <summary>退场淡出时长(秒)。</summary>
        public float ExitFadeSeconds = 0.32f;

        /// <summary>进度条插值速度(每秒)。</summary>
        public float ProgressLerpSpeed = 2.5f;

        /// <summary>「进入游戏」按钮文案。</summary>
        public string EnterText = "进入游戏";

        /// <summary>「退出」按钮文案。</summary>
        public string QuitText = "退出";

        /// <summary>确认进入的快捷键(逗号分隔, 支持 Enter / KeypadEnter / Space)。</summary>
        public string EnterKeys = "Enter,Space";

        // ---------- 进度条上的走路小人 ----------

        /// <summary>是否显示进度条上的角色走路动画。</summary>
        public bool MascotEnabled = true;

        /// <summary>抽签模式: random(每次启动随机一个角色皮肤) / fixed(固定 MascotKey) / off。</summary>
        public string MascotMode = "random";

        /// <summary>MascotMode=fixed 时使用的 Addressables 动画键(留空 = 官方默认角色)。</summary>
        public string MascotKey = "";

        /// <summary>小人显示高度(像素)。</summary>
        public float MascotHeightPx = 172f;

        /// <summary>是否水平镜像(游戏原生走路精灵默认朝左, 镜像后朝右行进)。</summary>
        public bool MascotFlip = true;

        /// <summary>走路播放速度倍率。</summary>
        public float MascotSpeed = 1f;

        /// <summary>单个候选动画的加载超时(毫秒)。</summary>
        public int MascotLoadTimeoutMs = 3000;

        /// <summary>最多尝试几个候选(失败自动换下一个)。</summary>
        public int MascotMaxAttempts = 3;

        /// <summary>避开最近抽到过的角色数(0 = 不避重)。</summary>
        public int MascotAvoidRecentCount = 10;

        /// <summary>小人淡入时长(秒)。</summary>
        public float MascotFadeSeconds = 0.25f;

        /// <summary>解析后的背景色(alpha 已替换为 BackgroundOpacity)。</summary>
        internal Color BackgroundValue { get; private set; }

        /// <summary>解析后的横幅色。</summary>
        internal Color BannerValue { get; private set; }

        /// <summary>解析后的进度条色。</summary>
        internal Color ProgressValue { get; private set; }

        /// <summary>解析后的强调色。</summary>
        internal Color AccentValue { get; private set; }

        /// <summary>配置文件完整路径(解析时刻的加载器目录, 可能为空)。</summary>
        public string SourcePath { get; private set; }

        // =====================================================================
        // 加载 / 保存
        // =====================================================================

        private const int ReloadCheckEveryTicks = 60;   // 约每 60 次访问(≈1 秒)检查一次文件是否变化

        private static readonly object _sync = new object();
        private static BootOverlaySettings _current;
        private static string _currentPath;
        private static string _currentRaw;
        private static int _accessTicks;
        private static bool _warnedInvalidFile;

        /// <summary>
        /// 当前生效的设置。首次访问时读取配置文件(不存在则写出默认文件);
        /// 之后按文件时间戳自动热重载, 因此价格极低, 可每帧调用。
        /// </summary>
        public static BootOverlaySettings Current
        {
            get
            {
                lock (_sync)
                {
                    if (_current == null)
                    {
                        _current = LoadOrCreate(out _currentPath, out _currentRaw);
                    }
                    else if (++_accessTicks >= ReloadCheckEveryTicks)
                    {
                        _accessTicks = 0;
                        TryReloadLocked();
                    }
                    return _current;
                }
            }
        }

        /// <summary>当前设置的配置文件路径(加载器目录未就绪时为空)。</summary>
        public static string CurrentPath
        {
            get
            {
                lock (_sync) { return _current != null ? _current.SourcePath : null; }
            }
        }

        /// <summary>丢弃缓存, 下一次访问重新读取(测试与排障用)。</summary>
        internal static void ResetForTesting()
        {
            lock (_sync)
            {
                _current = null;
                _currentPath = null;
                _currentRaw = null;
                _accessTicks = 0;
                _warnedInvalidFile = false;
            }
        }

        private static void TryReloadLocked()
        {
            if (string.IsNullOrEmpty(_currentPath) || !File.Exists(_currentPath)) return;

            // 先比字节内容再解析: 读文件本身很便宜, 但把每帧的解析开销也省掉
            string raw = ReadTextSafely(_currentPath);
            if (raw == null || string.Equals(raw, _currentRaw, StringComparison.Ordinal)) return;

            BootOverlaySettings fresh = Parse(raw, _currentPath);
            if (fresh == null) return;
            _currentRaw = raw;
            _current = fresh;
        }

        private static BootOverlaySettings LoadOrCreate(out string path, out string raw)
        {
            path = null;
            raw = null;

            try
            {
                if (!IsRuntimeLoaderDirectory()) return BuildFallback(null);

                string loaderDir = CesiumLoader.SDK.IO.Path.LoaderDirectory;
                if (!string.IsNullOrEmpty(loaderDir))
                {
                    path = System.IO.Path.Combine(loaderDir, FileName);
                    if (!File.Exists(path)) WriteDefaultFile(path);

                    raw = ReadTextSafely(path);
                    BootOverlaySettings parsed = Parse(raw, path);
                    if (parsed != null) return parsed;
                    raw = null;
                }
            }
            catch
            {
                // 加载器目录不可用(离线单测 / 早期启动)时退回默认值
            }

            return BuildFallback(path);
        }

        private static BootOverlaySettings BuildFallback(string path)
        {
            BootOverlaySettings fallback = new BootOverlaySettings();
            fallback.SourcePath = path;
            fallback.ApplyLegacyDoorstopOverrides();
            fallback.ApplyEnvironmentOverrides();
            fallback.Normalize();
            return fallback;
        }

        /// <summary>
        /// 只有真正由加载器启动(注入了 CESIUM_* 目录环境变量)时才读写磁盘上的配置文件。
        /// 离线单测 / 命令行宿主里 <see cref="CesiumLoader.SDK.IO.Path.LoaderDirectory"/> 会退回
        /// <c>%LocalAppData%\AstralParty_ModLoader</c>, 在那里凭空生成配置会污染开发者机器。
        /// </summary>
        private static bool IsRuntimeLoaderDirectory()
        {
            return !string.IsNullOrEmpty(ReadEnv("CESIUM_LOADER_DIR"))
                || !string.IsNullOrEmpty(ReadEnv("CESIUM_MODS_DIR"))
                || !string.IsNullOrEmpty(ReadEnv("CESIUM_SDK_DIR"));
        }

        private static string ReadTextSafely(string path)
        {
            try { return File.ReadAllText(path); }
            catch { return null; }
        }

        /// <summary>解析配置文本(容忍 // 注释与损坏值; 无法解析时返回 null)。</summary>
        internal static BootOverlaySettings Parse(string json, string sourcePath)
        {
            if (string.IsNullOrEmpty(json)) return null;

            IDictionary<string, object> map;
            try
            {
                string stripped = StripComments(json);
                map = CesiumJson.Deserialize(stripped) as IDictionary<string, object>;
            }
            catch
            {
                map = null;
            }

            if (map == null)
            {
                if (!_warnedInvalidFile)
                {
                    _warnedInvalidFile = true;
                    SdkLog.Warn("BOOTCFG", "加载界面配置无法解析, 已使用默认值: " + (sourcePath ?? FileName));
                }
                return null;
            }

            var settings = new BootOverlaySettings();
            settings.SourcePath = sourcePath;

            settings.Enabled = CesiumJson.GetBool(map, "enabled", settings.Enabled);
            settings.WaitForClick = CesiumJson.GetBool(map, "waitForClick", settings.WaitForClick);
            settings.AutoEnterHoldSeconds = CesiumJson.GetFloat(map, "autoEnterHoldSeconds", settings.AutoEnterHoldSeconds);

            settings.BackgroundOpacity = CesiumJson.GetFloat(map, "backgroundOpacity", settings.BackgroundOpacity);
            settings.BackgroundColor = CesiumJson.GetString(map, "backgroundColor", settings.BackgroundColor);
            settings.BannerColor = CesiumJson.GetString(map, "bannerColor", settings.BannerColor);
            settings.ProgressColor = CesiumJson.GetString(map, "progressColor", settings.ProgressColor);
            settings.AccentColor = CesiumJson.GetString(map, "accentColor", settings.AccentColor);

            settings.TimelineRows = CesiumJson.GetInt(map, "timelineRows", settings.TimelineRows);
            settings.RowSpacing = CesiumJson.GetFloat(map, "rowSpacing", settings.RowSpacing);
            settings.BannerHeight = CesiumJson.GetFloat(map, "bannerHeight", settings.BannerHeight);
            settings.ExitFadeSeconds = CesiumJson.GetFloat(map, "exitFadeSeconds", settings.ExitFadeSeconds);
            settings.ProgressLerpSpeed = CesiumJson.GetFloat(map, "progressLerpSpeed", settings.ProgressLerpSpeed);

            settings.EnterText = CesiumJson.GetString(map, "enterText", settings.EnterText);
            settings.QuitText = CesiumJson.GetString(map, "quitText", settings.QuitText);
            settings.EnterKeys = CesiumJson.GetString(map, "enterKeys", settings.EnterKeys);

            settings.MascotEnabled = CesiumJson.GetBool(map, "mascotEnabled", settings.MascotEnabled);
            settings.MascotMode = CesiumJson.GetString(map, "mascotMode", settings.MascotMode);
            settings.MascotKey = CesiumJson.GetString(map, "mascotKey", settings.MascotKey);
            settings.MascotHeightPx = CesiumJson.GetFloat(map, "mascotHeightPx", settings.MascotHeightPx);
            settings.MascotFlip = CesiumJson.GetBool(map, "mascotFlip", settings.MascotFlip);
            settings.MascotSpeed = CesiumJson.GetFloat(map, "mascotSpeed", settings.MascotSpeed);
            settings.MascotLoadTimeoutMs = CesiumJson.GetInt(map, "mascotLoadTimeoutMs", settings.MascotLoadTimeoutMs);
            settings.MascotMaxAttempts = CesiumJson.GetInt(map, "mascotMaxAttempts", settings.MascotMaxAttempts);
            settings.MascotAvoidRecentCount = CesiumJson.GetInt(map, "mascotAvoidRecentCount", settings.MascotAvoidRecentCount);
            settings.MascotFadeSeconds = CesiumJson.GetFloat(map, "mascotFadeSeconds", settings.MascotFadeSeconds);

            settings.ApplyLegacyDoorstopOverrides();
            settings.ApplyEnvironmentOverrides();
            settings.Normalize();
            return settings;
        }

        /// <summary>把缺失的配置文件写成带行内注释的默认值(只在文件不存在时调用)。</summary>
        private static void WriteDefaultFile(string path)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string text = BuildDefaultFileText();

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, text);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e)
            {
                SdkLog.Warn("BOOTCFG", "写出默认加载界面配置失败: " + e.Message);
            }
        }

        /// <summary>
        /// 默认配置文本。写成带 <c>//</c> 注释的 JSON(读取时会被 <see cref="StripComments"/> 去掉),
        /// 玩家可以直接在记事本里改, 不用再去翻文档。
        /// </summary>
        internal static string BuildDefaultFileText()
        {
            var s = new BootOverlaySettings();
            var sb = new System.Text.StringBuilder(4096);
            sb.AppendLine("{");
            sb.AppendLine("  // ===== 加载界面总开关 =====");
            sb.AppendLine("  // 关闭后不显示全屏加载界面，模组照常加载并直接进入游戏。");
            sb.AppendLine("  // 环境变量 CESIUM_BOOT_OVERLAY=0 永远优先于本文件（排障用）。");
            sb.AppendLine("  \"enabled\": " + Json(s.Enabled) + ",");
            sb.AppendLine("  // 加载完成后是否等待点击「进入游戏」；false = 自动进入。");
            sb.AppendLine("  // 环境变量 CESIUM_BOOT_OVERLAY_WAIT_CLICK=0 同样优先。");
            sb.AppendLine("  \"waitForClick\": " + Json(s.WaitForClick) + ",");
            sb.AppendLine("  // 自动进入前在完成画面停留的秒数（仅 waitForClick=false 时生效）。");
            sb.AppendLine("  \"autoEnterHoldSeconds\": " + Json(s.AutoEnterHoldSeconds) + ",");
            sb.AppendLine();
            sb.AppendLine("  // ===== 外观 =====");
            sb.AppendLine("  // 背景不透明度 0~1（只影响背景色块，文字与时间轴不受影响）。0 = 完全透出游戏画面。");
            sb.AppendLine("  \"backgroundOpacity\": " + Json(s.BackgroundOpacity) + ",");
            sb.AppendLine("  // 颜色支持 #RRGGBB 或 #RRGGBBAA；背景色的透明度以 backgroundOpacity 为准。");
            sb.AppendLine("  \"backgroundColor\": " + Json(s.BackgroundColor) + ",");
            sb.AppendLine("  \"bannerColor\": " + Json(s.BannerColor) + ",");
            sb.AppendLine("  \"progressColor\": " + Json(s.ProgressColor) + ",");
            sb.AppendLine("  \"accentColor\": " + Json(s.AccentColor) + ",");
            sb.AppendLine("  // 时间轴同时显示的行数（3~14）与行距（像素）。");
            sb.AppendLine("  \"timelineRows\": " + Json(s.TimelineRows) + ",");
            sb.AppendLine("  \"rowSpacing\": " + Json(s.RowSpacing) + ",");
            sb.AppendLine("  // 底部横幅高度（像素，重启游戏生效）。");
            sb.AppendLine("  \"bannerHeight\": " + Json(s.BannerHeight) + ",");
            sb.AppendLine("  // 退场淡出时长（秒）与进度条插值速度。");
            sb.AppendLine("  \"exitFadeSeconds\": " + Json(s.ExitFadeSeconds) + ",");
            sb.AppendLine("  \"progressLerpSpeed\": " + Json(s.ProgressLerpSpeed) + ",");
            sb.AppendLine();
            sb.AppendLine("  // ===== 完成页按钮 =====");
            sb.AppendLine("  \"enterText\": " + Json(s.EnterText) + ",");
            sb.AppendLine("  \"quitText\": " + Json(s.QuitText) + ",");
            sb.AppendLine("  // 确认进入的快捷键（逗号分隔，支持 Enter / KeypadEnter / Space）。");
            sb.AppendLine("  \"enterKeys\": " + Json(s.EnterKeys) + ",");
            sb.AppendLine();
            sb.AppendLine("  // ===== 进度条上的角色走路动画 =====");
            sb.AppendLine("  // 是否显示。");
            sb.AppendLine("  \"mascotEnabled\": " + Json(s.MascotEnabled) + ",");
            sb.AppendLine("  // 抽签模式：random = 每次启动从所有角色皮肤里随机抽一个；");
            sb.AppendLine("  //           fixed  = 固定使用 mascotKey；off = 不显示。");
            sb.AppendLine("  \"mascotMode\": " + Json(s.MascotMode) + ",");
            sb.AppendLine("  // fixed 模式使用的 Addressables 动画键，例如 Hero107_04_Walk_PC。留空 = 官方默认角色。");
            sb.AppendLine("  \"mascotKey\": " + Json(s.MascotKey) + ",");
            sb.AppendLine("  // 显示高度（像素）、是否水平镜像、播放速度倍率（0.25~2）、淡入时长（秒）。");
            sb.AppendLine("  \"mascotHeightPx\": " + Json(s.MascotHeightPx) + ",");
            sb.AppendLine("  \"mascotFlip\": " + Json(s.MascotFlip) + ",");
            sb.AppendLine("  \"mascotSpeed\": " + Json(s.MascotSpeed) + ",");
            sb.AppendLine("  \"mascotFadeSeconds\": " + Json(s.MascotFadeSeconds) + ",");
            sb.AppendLine("  // 单个候选的加载超时（毫秒）与最多尝试几个；全部失败会回退官方默认角色。");
            sb.AppendLine("  \"mascotLoadTimeoutMs\": " + Json(s.MascotLoadTimeoutMs) + ",");
            sb.AppendLine("  \"mascotMaxAttempts\": " + Json(s.MascotMaxAttempts) + ",");
            sb.AppendLine("  // 避开最近抽到过的角色数（0 = 不避重）。");
            sb.AppendLine("  \"mascotAvoidRecentCount\": " + Json(s.MascotAvoidRecentCount));
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string Json(bool value) { return value ? "true" : "false"; }

        private static string Json(int value) { return value.ToString(CultureInfo.InvariantCulture); }

        private static string Json(float value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }

        private static string Json(string value)
        {
            if (value == null) return "null";
            var sb = new System.Text.StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        // =====================================================================
        // 旧键 / 环境变量 / 归一化
        // =====================================================================

        internal void ApplyLegacyDoorstopOverrides()
        {
            try
            {
                if (!IsRuntimeLoaderDirectory()) return;

                string doorstop = CesiumLoader.SDK.IO.Path.GetLoaderPath("doorstop_config.json");
                if (string.IsNullOrEmpty(doorstop) || !File.Exists(doorstop)) return;

                var dict = CesiumJson.Deserialize(StripComments(File.ReadAllText(doorstop))) as IDictionary<string, object>;
                if (dict == null) return;

                object raw;
                if (dict.TryGetValue("bootOverlayEnabled", out raw) && raw != null)
                {
                    bool parsed;
                    if (TryParseBool(raw, out parsed)) Enabled = parsed;
                }
                if (dict.TryGetValue("bootOverlayWaitForClick", out raw) && raw != null)
                {
                    bool parsed;
                    if (TryParseBool(raw, out parsed)) WaitForClick = parsed;
                }
            }
            catch { }
        }

        internal void ApplyEnvironmentOverrides()
        {
            bool parsed;
            string raw = ReadEnv(EnabledEnvName);
            if (TryParseBoolText(raw, out parsed)) Enabled = parsed;

            raw = ReadEnv(WaitForClickEnvName);
            if (TryParseBoolText(raw, out parsed)) WaitForClick = parsed;
        }

        /// <summary>越界值夹紧到安全范围, 非法颜色回退默认色; 加载界面总开关硬编码禁用。</summary>
        internal void Normalize()
        {
            Enabled = false;
            AutoEnterHoldSeconds = Clamp(AutoEnterHoldSeconds, 0f, 5f);
            BackgroundOpacity = Clamp(BackgroundOpacity, 0f, 1f);
            TimelineRows = Math.Max(3, Math.Min(14, TimelineRows));
            RowSpacing = Clamp(RowSpacing, 40f, 160f);
            BannerHeight = Clamp(BannerHeight, 40f, 240f);
            ExitFadeSeconds = Clamp(ExitFadeSeconds, 0.05f, 2f);
            ProgressLerpSpeed = Clamp(ProgressLerpSpeed, 0.2f, 30f);

            MascotHeightPx = Clamp(MascotHeightPx, 64f, 640f);
            MascotSpeed = Clamp(MascotSpeed, 0.25f, 2f);
            MascotLoadTimeoutMs = Math.Max(500, Math.Min(10000, MascotLoadTimeoutMs));
            MascotMaxAttempts = Math.Max(1, Math.Min(6, MascotMaxAttempts));
            MascotAvoidRecentCount = Math.Max(0, Math.Min(50, MascotAvoidRecentCount));
            MascotFadeSeconds = Clamp(MascotFadeSeconds, 0f, 2f);

            MascotMode = NormalizeMode(MascotMode);
            if (string.IsNullOrWhiteSpace(EnterText)) EnterText = "进入游戏";
            if (string.IsNullOrWhiteSpace(QuitText)) QuitText = "退出";

            BackgroundValue = ParseColor(BackgroundColor, DefaultBackgroundHex, BackgroundOpacity);
            BannerValue = ParseColor(BannerColor, DefaultBannerHex, -1f);
            ProgressValue = ParseColor(ProgressColor, DefaultProgressHex, -1f);
            AccentValue = ParseColor(AccentColor, DefaultAccentHex, -1f);
        }

        private static string NormalizeMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return "random";
            switch (mode.Trim().ToLowerInvariant())
            {
                case "fixed": return "fixed";
                case "off":
                case "none":
                case "disabled": return "off";
                default: return "random";
            }
        }

        /// <summary>解析 #RRGGBB / #RRGGBBAA 颜色; alphaOverride &gt;= 0 时覆盖 alpha。</summary>
        internal static Color ParseColor(string hex, string fallbackHex, float alphaOverride)
        {
            Color color;
            if (!TryParseColor(hex, out color)) TryParseColor(fallbackHex, out color);
            if (alphaOverride >= 0f) color.a = Clamp01(alphaOverride);
            return color;
        }

        private static bool TryParseColor(string hex, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return false;

            int r, g, b;
            int a = 255;
            if (!int.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return false;
            if (!int.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)) return false;
            if (!int.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return false;
            if (s.Length == 8 &&
                !int.TryParse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a)) return false;

            color = new Color(r / 255f, g / 255f, b / 255f, a / 255f);
            return true;
        }

        private static string ReadEnv(string name)
        {
            try { return Environment.GetEnvironmentVariable(name); }
            catch { return null; }
        }

        private static bool TryParseBool(object raw, out bool value)
        {
            if (raw is bool b) { value = b; return true; }
            string s = raw as string;
            if (!string.IsNullOrEmpty(s)) return TryParseBoolText(s, out value);
            value = false;
            return false;
        }

        internal static bool TryParseBoolText(string raw, out bool value)
        {
            value = false;
            if (string.IsNullOrEmpty(raw)) return false;
            switch (raw.Trim().ToLowerInvariant())
            {
                case "0":
                case "false":
                case "off":
                case "no":
                case "disable":
                case "disabled":
                    value = false;
                    return true;
                case "1":
                case "true":
                case "on":
                case "yes":
                case "enable":
                case "enabled":
                    value = true;
                    return true;
                default:
                    return false;
            }
        }

        private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
        private static float Clamp(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }

        /// <summary>去掉 JSON 里的 // 行注释(不误伤字符串内的 //)。</summary>
        internal static string StripComments(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new System.Text.StringBuilder(text.Length);
            bool inString = false;
            bool escaped = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; sb.Append(c); continue; }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n' && text[i] != '\r') i++;
                    if (i < text.Length) sb.Append(text[i]);
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
