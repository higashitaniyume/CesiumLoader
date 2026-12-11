using System;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Updates;
using UnityEngine;

namespace UpdateNoticeMod
{
    /// <summary>入口：只做一件事 —— 起生命周期控制器。</summary>
    public static class ModEntry
    {
        public static void Main()
        {
            ModBase.Run(new UpdateNoticeController());
        }
    }

    /// <summary>
    /// 加载器更新提示。
    ///
    /// 数据来自原生加载器写好的 <c>&lt;loader&gt;\update\state.json</c>（见 CesiumLoader 的
    /// <c>update/update.h</c>）：<b>模组自己不联网</b>，只负责在游戏里把结论显示出来，
    /// 并把「打开发布页」转成一个本地 UDP 请求交给加载器执行。
    ///
    /// 行为：
    ///   - 启动后读一次状态文件；发现新版本时在左上角弹一个吐司，5 秒后自动收回（可配置关闭）；
    ///     点吐司打开详情面板，点 × 立即收回；同一版本每次启动只弹一次；
    ///   - 之后每 10 秒看一次状态文件，加载器后台检查完成（或玩家在控制台 update check）会跟上，
    ///     检查到更新的版本时再弹一次吐司；
    ///   - 热键（默认 F8）随时开关详情面板；Esc 关闭；
    ///   - 「忽略此版本」把版本号写进本模组 config.json，该版本不再自动弹；
    ///     换新版本后会重新提示。
    ///   - 测试开关 testToast：不等真实更新，用假的新版本演示提示条与详情面板；
    ///     开着时热键改为「重播提示条」，「忽略此版本」不写配置。
    ///
    /// 刻意不做的事：不在游戏里下载/替换 version.dll（正在被进程占用，风险远大于收益）。
    /// 面板只提示 + 跳发布页，安装仍由 Toys 或手动解压完成。
    /// </summary>
    public sealed class UpdateNoticeController : ModBase
    {
        public override string Name { get { return "加载器更新提示"; } }
        public override string Version { get { return "1.2.0"; } }
        public override string Author { get { return "CesiumLoader"; } }

        /// <summary>状态文件轮询间隔（秒）。文件 < 2 KB，读一次的成本可以忽略。</summary>
        private const double PollSeconds = 10.0;

        /// <summary>开局头几秒不弹：登录/加载动画还在跑，突然盖一层 UI 很突兀。</summary>
        private const double AutoPromptGraceSeconds = 8.0;

        private bool _enabled = true;
        private bool _autoShow = true;
        private bool _showNotes = true;
        private string _ignoredVersion = "";
        private KeyCode _toggleKey = KeyCode.F8;
        private bool _testToast;

        /// <summary>测试开关刚被打开（或启动时就开着）：等过了开场缓冲就弹一次演示提示条。</summary>
        private bool _testPending;
        private bool _initialized;

        private UpdatePanel _panel;
        private UpdateToast _toast;
        private UpdateCheckState _state;
        private DateTime _nextPoll = DateTime.MinValue;
        private DateTime _startedUtc;
        /// <summary>本次启动已经弹过吐司的版本号：同一版本只弹一次。</summary>
        private string _toastedVersion = "";

        /// <summary>详情面板是玩家自己打开的（F8 / 点吐司）：画布丢了要补显示。</summary>
        private bool _panelRequested;

        /// <summary>玩家自己关掉了面板（Esc / F8 / 稍后再看 / 忽略）：之后不再自动补显示。</summary>
        private bool _dismissed;

        public override void OnInitialize()
        {
            _startedUtc = DateTime.UtcNow;
            LoadConfig();
            _initialized = true;

            _panel = new UpdatePanel(Log, OpenReleasePage, IgnoreVersion, RequestCheckNow, Dismiss);
            _toast = new UpdateToast(Log, ShowPanel);
            var context = Context;
            if (context != null)
            {
                context.RegisterCleanup(() =>
                {
                    try { if (_panel != null) _panel.Dispose(); } catch { }
                    try { if (_toast != null) _toast.Dispose(); } catch { }
                });
            }

            if (!_enabled)
            {
                Log.Info("配置里 enabled=false：不弹任何更新提示（改 true 立即生效）");
                return;
            }

            if (!UpdateCheck.IsAvailable)
            {
                // 旧版加载器没有这个通道：状态文件仍然能读，只是「打开发布页」要玩家自己复制链接。
                Log.Warn("更新通道不可用：" + UpdateCheck.UnavailableReason);
            }
            Log.Info("已就绪：状态文件 " + UpdateCheck.StatePath + "，热键 " + _toggleKey);
        }

        public override void OnConfigChanged()
        {
            LoadConfig();
        }

        public override void OnUpdate()
        {
            if (!_enabled)
            {
                if (_toast != null && _toast.IsVisible) _toast.HideNow();
                return;
            }
            PollState();
            HandleKeys();
            MaybeAutoPrompt();
            MaybeTestToast();
            if (_toast != null) _toast.Tick();
        }

        public override void OnUnload()
        {
            try { if (_panel != null) _panel.Dispose(); } catch { }
            try { if (_toast != null) _toast.Dispose(); } catch { }
        }

        // =====================================================================
        // 配置
        // =====================================================================

        private void LoadConfig()
        {
            var config = Config;
            if (config == null) return;

            var changed = UpdateNoticeConfigDocs.Apply(config);
            _enabled = config.GetBool("enabled", true);
            _autoShow = config.GetBool("autoShow", true);
            _showNotes = config.GetBool("showReleaseNotes", true);
            _ignoredVersion = (config.GetString("ignoredVersion", "") ?? "").Trim();
            _toggleKey = ParseKey(config.GetString("toggleKey", "F8"), KeyCode.F8);

            var wasTest = _testToast;
            _testToast = config.GetBool("testToast", false);
            if (_testToast && (!wasTest || !_initialized))
            {
                _testPending = true;
                Log.Info("测试模式已开启：马上演示一次提示条，按 " + _toggleKey + " 可重播（测完记得在配置里关掉 testToast）");
            }
            else if (!_testToast)
            {
                _testPending = false;
            }

            if (changed) config.SaveIfDirty();
        }

        private static KeyCode ParseKey(string text, KeyCode fallback)
        {
            if (string.IsNullOrEmpty(text)) return fallback;
            text = text.Trim();
            if (text == "`" || text == "~" || text == "·") return KeyCode.BackQuote;

            KeyCode parsed;
            if (Enum.TryParse(text, true, out parsed) && parsed != KeyCode.None) return parsed;
            return fallback;
        }

        // =====================================================================
        // 状态
        // =====================================================================

        private void PollState()
        {
            var now = DateTime.UtcNow;
            if (now < _nextPoll) return;
            _nextPoll = now.AddSeconds(PollSeconds);

            UpdateCheckState state;
            if (!UpdateCheck.TryGetState(out state) || state == null) return;

            var unchanged = _state != null &&
                            string.Equals(_state.Status, state.Status, StringComparison.Ordinal) &&
                            string.Equals(_state.LatestVersion, state.LatestVersion, StringComparison.Ordinal);
            _state = state;
            if (!unchanged) LogState(state);

            // 该显示、但画布被场景切换带走了：补显示一次（用户主动关掉的不补）。
            if (_panelRequested && !_dismissed && _panel != null && _panel.NeedsRebuild)
            {
                Log.Info("面板画布已失效，重新显示一次");
                ShowPanel();
            }
        }

        private void LogState(UpdateCheckState state)
        {
            if (state.HasUpdate)
            {
                Log.Info("发现新版本 " + state.LatestVersion + "（当前 " + state.CurrentVersion + "）· " +
                         (string.IsNullOrEmpty(state.ReleaseUrl) ? "无发布页地址" : state.ReleaseUrl));
            }
            else if (state.IsError)
            {
                Log.Warn("更新检查失败：" + (string.IsNullOrEmpty(state.Error) ? "未知错误" : state.Error));
            }
            else if (state.IsUpToDate)
            {
                Log.Info("已是最新（" + state.CurrentVersion + "）");
            }
            else if (state.IsDisabled)
            {
                Log.Info("加载器配置里关闭了自动检查（updateCheckEnabled=false）");
            }
        }

        /// <summary>
        /// 收到更新就在左上角弹吐司（5 秒自动收回，不挡操作），所以不再需要「启动 90 秒后就不弹」的限制：
        /// 对局中途检查完成也只是角落里滑出一条提示。同一版本每次启动只弹一次。
        /// </summary>
        private void MaybeAutoPrompt()
        {
            if (!_autoShow || _toast == null) return;
            if (_state == null || !_state.HasUpdate) return;

            var version = _state.LatestVersion ?? "";
            if (string.Equals(version, _toastedVersion, StringComparison.OrdinalIgnoreCase)) return;
            if (IsIgnored(version)) return;
            if ((DateTime.UtcNow - _startedUtc).TotalSeconds < AutoPromptGraceSeconds) return;

            _toastedVersion = version;
            if (_panel != null && _panel.IsVisible) return;   // 详情面板开着，就不再叠一条

            _toast.Show("加载器有新版本可用",
                _state.CurrentVersion + "  →  " + version + "  ·  点击查看详情");
            Log.Info("吐司提示新版本 " + version + "（" + UpdateToast.VisibleSeconds + " 秒后自动收回）");
        }

        // =====================================================================
        // 测试模式
        // =====================================================================

        private void MaybeTestToast()
        {
            if (!_testPending || !_testToast) return;
            if ((DateTime.UtcNow - _startedUtc).TotalSeconds < AutoPromptGraceSeconds) return;
            _testPending = false;
            ShowTestToast();
        }

        private void ShowTestToast()
        {
            if (_toast == null) return;
            if (_panel != null && _panel.IsVisible) return;

            var fake = BuildTestState();
            _toast.Show("加载器有新版本可用",
                fake.CurrentVersion + "  →  " + fake.LatestVersion + "  ·  点击查看详情（测试）");
            Log.Info("测试模式：演示提示条 " + fake.CurrentVersion + " → " + fake.LatestVersion);
        }

        /// <summary>
        /// 假的「有新版本」状态：当前版本取真实检查结果（没有就用 0.0.0），最新版本把末位 +1。
        /// 发布页仍指向真实地址，点「打开发布页」不会跳到奇怪的地方。
        /// </summary>
        private UpdateCheckState BuildTestState()
        {
            if (_state == null) UpdateCheck.TryGetState(out _state);
            var current = _state != null && !string.IsNullOrEmpty(_state.CurrentVersion) ? _state.CurrentVersion : "0.0.0";
            var latest = BumpPatch(current);
            return new UpdateCheckState
            {
                Status = "update-available",
                CurrentVersion = current,
                LatestVersion = latest,
                ReleaseTag = "modloader-" + latest,
                ReleaseDate = DateTime.UtcNow.ToString("yyyy-MM-dd"),
                ReleaseNotes = "这是 testToast 测试模式生成的演示数据，并没有真的新版本。\n测完请在配置里关掉 testToast。",
                ReleaseUrl = _state != null && !string.IsNullOrEmpty(_state.ReleaseUrl) ? _state.ReleaseUrl : UpdateCheck.FallbackReleasePage
            };
        }

        private static string BumpPatch(string version)
        {
            var parts = (version ?? "").Split('.');
            int last;
            if (parts.Length > 0 && int.TryParse(parts[parts.Length - 1], out last))
            {
                parts[parts.Length - 1] = (last + 1).ToString();
                return string.Join(".", parts);
            }
            return version + "-test";
        }

        private bool IsIgnored(string version)
        {
            return !string.IsNullOrEmpty(_ignoredVersion) && !string.IsNullOrEmpty(version) &&
                   string.Equals(_ignoredVersion, version, StringComparison.OrdinalIgnoreCase);
        }

        // =====================================================================
        // 输入
        // =====================================================================

        private void HandleKeys()
        {
            if (_panel == null || !InputService.IsAvailable) return;
            if (InputService.IsKeyboardCaptured) return;   // 别的模组正在独占键盘时不抢

            if (InputService.IsKeyPressed(_toggleKey))
            {
                if (_testToast && !_panel.IsVisible)
                {
                    ShowTestToast();   // 测试模式：热键重播提示条（点提示条再看详情面板）
                    return;
                }
                if (_panel.IsVisible)
                {
                    _dismissed = true;
                    _panel.Hide();
                }
                else
                {
                    ShowPanel();
                }
                return;
            }

            if (_panel.IsVisible && InputService.IsKeyPressed(KeyCode.Escape))
            {
                _dismissed = true;
                _panel.Hide();
            }
        }

        // =====================================================================
        // 动作
        // =====================================================================

        private void ShowPanel()
        {
            if (_panel == null) return;

            if (_state == null) UpdateCheck.TryGetState(out _state);
            var state = _testToast ? BuildTestState() : _state;
            if (state == null)
            {
                Log.Info("还没有检查结果（加载器可能关了更新检查，或检查尚未完成）");
                return;
            }

            if (_toast != null) _toast.HideNow();
            _dismissed = false;
            _panelRequested = true;
            var allowIgnore = state.HasUpdate && !IsIgnored(state.LatestVersion);
            _panel.Show(state, allowIgnore, _showNotes);
        }

        private void Dismiss()
        {
            _dismissed = true;
            if (_panel != null) _panel.Hide();
        }

        private void RequestCheckNow()
        {
            if (_panel != null) _panel.Hide();
            _nextPoll = DateTime.MinValue;   // 下一帧就去读状态文件

            if (UpdateCheck.RequestCheck())
            {
                Log.Info("已请求加载器重新检查更新（忽略冷却）");
            }
            else
            {
                Log.Warn("无法请求重新检查：" + UpdateCheck.UnavailableReason);
            }
        }

        private void OpenReleasePage()
        {
            var url = _state != null ? _state.ReleaseUrl : "";
            if (string.IsNullOrEmpty(url)) url = UpdateCheck.FallbackReleasePage;

            if (UpdateCheck.OpenReleasePage())
            {
                Log.Info("已在默认浏览器打开发布页：" + url);
            }
            else
            {
                Log.Warn("打不开浏览器（更新通道不可用？）。发布页：" + url);
            }
        }

        private void IgnoreVersion()
        {
            if (_testToast)
            {
                Log.Info("测试模式：「忽略此版本」不写配置，只关闭面板");
                _dismissed = true;
                if (_panel != null) _panel.Hide();
                return;
            }
            if (_state == null || !_state.HasUpdate) return;

            _ignoredVersion = _state.LatestVersion;
            var config = Config;
            if (config != null)
            {
                config.Set("ignoredVersion", _ignoredVersion);
                config.SaveIfDirty();
            }
            Log.Info("已忽略版本 " + _ignoredVersion + "（该版本不再自动弹出；改 config.json 的 ignoredVersion 可恢复）");
            _dismissed = true;
            if (_panel != null) _panel.Hide();
        }
    }
}
