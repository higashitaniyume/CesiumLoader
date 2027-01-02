using System;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using Core;
using ModSettingsMod.Core;
using ModSettingsMod.Integration;
using ModSettingsMod.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ModSettingsMod
{
    public static class ModEntry
    {
        public static void Main()
        {
            SdkManifest.ExportSidecar();
            ModBase.Run(new ModSettingsController(), ModHost.DefaultDelayMs, "ModSettingsMod");
        }
    }

    public sealed class ModSettingsController : ModBase
    {
        private bool _enabled = true;
        private KeyCode _toggleKey = KeyCode.F7;
        private bool _injectNativeSettings = true;
        private string _languageSetting = "auto";
        private bool _isDark;
        private float _opacity = 0.92f;
        private float _peekOpacity = 0.78f;
        private float _fontScale = 1.0f;
        private string _peekSide = "right";
        private bool _isTouchDevice;
        private bool _wasTextFocusedLastFrame;

        private SessionEditTracker _tracker;
        private SettingsWindow _window;
        private NativeSettingsHook _nativeHook;
        private IDisposable _bridgeRegistration;
        private DateTime _lastPollUtc = DateTime.MinValue;
        private string _cachedGameLang = ConfigDoc.SimplifiedChinese;

        public override string Name => "ModSettingsMod";
        public override string Version => "1.0.1";
        public override string Author => "CesiumLoader";
        public override string Description => "游戏内实时模组配置中心（支持热生效、分组检索、透视停靠预览与双端适配）";

        public override void OnInitialize()
        {
            _isTouchDevice = DetectTouchPlatform();
            LoadConfig(isInitial: true);

            _tracker = new SessionEditTracker();
            _window = new SettingsWindow(Context, _tracker, nextTheme =>
            {
                if (Config != null)
                {
                    ModHost.ApplyExternalConfig(Context, "theme", nextTheme, persist: true);
                }
            });
            _nativeHook = new NativeSettingsHook(Log, () => OpenWindow(null));
            _bridgeRegistration = ModSettingsBridge.Register(OpenWindow, Context);

            Log.Info("模组设置中心已就绪: toggleKey=" + _toggleKey + ", theme=" + (_isDark ? "dark" : "light")
                + ", nativeEntry=" + _injectNativeSettings + ", touch=" + _isTouchDevice);
        }

        public override void OnConfigChanged()
        {
            LoadConfig(isInitial: false);
            var loc = BuildLocalization();

            if (!_enabled)
            {
                _window?.Close();
                _nativeHook?.Release();
                return;
            }

            _window?.RefreshAppearance(_isDark, _opacity, _peekOpacity, _fontScale, _peekSide, _isTouchDevice, loc);
        }

        public override void OnUpdate()
        {
            if (!_enabled) return;

            // 1. 现实时间 500ms 防抖批量写盘（免疫 SpeedHackMod 变速）
            _tracker?.TickDebounce();

            // 2. 游戏语言变化检测（低频每 1 秒）
            DateTime now = DateTime.UtcNow;
            if ((now - _lastPollUtc).TotalMilliseconds >= 1000)
            {
                _lastPollUtc = now;
                string gameLang = ReadGameLanguageSafe();
                if (!string.Equals(gameLang, _cachedGameLang, StringComparison.Ordinal))
                {
                    _cachedGameLang = gameLang;
                    if (string.Equals(_languageSetting, "auto", StringComparison.OrdinalIgnoreCase) && _window != null && _window.IsOpen)
                    {
                        _window.RefreshAppearance(_isDark, _opacity, _peekOpacity, _fontScale, _peekSide, _isTouchDevice, BuildLocalization());
                    }
                }
            }

            var loc = BuildLocalization();

            // 3. 原生设置界面入口注入
            _nativeHook?.Tick(_injectNativeSettings, loc.Get("native_entry"));

            // 4. 快捷键录制中：优先消费按键（Esc 仅取消录制，不关闭整窗）
            if (_window != null && _window.TickKeyCapture())
            {
                _wasTextFocusedLastFrame = FairyGuiHelper.IsAnyTextInputFocused();
                return;
            }

            // 5. 快捷键唤出/收起（防打字误触）
            bool textFocused = FairyGuiHelper.IsAnyTextInputFocused();
            bool suppressText = textFocused || _wasTextFocusedLastFrame;
            if (!_isTouchDevice && _toggleKey != KeyCode.None && !suppressText && InputService.IsKeyPressed(_toggleKey))
            {
                if (_window != null && _window.IsOpen) _window.Close();
                else OpenWindow(null);
                _wasTextFocusedLastFrame = textFocused;
                return;
            }

            // 6. 普通模式下 Esc 优先收起下拉框，再关闭设置面板（避免刚取消输入框焦点同帧误关窗口）
            if (_window != null && _window.IsOpen && !suppressText && InputService.IsKeyPressed(KeyCode.Escape))
            {
                if (_window.IsDropdownOpen)
                    _window.CloseDropdownPopup();
                else if (!_window.IsPeekMode)
                    _window.Close();
            }

            _wasTextFocusedLastFrame = textFocused;
        }

        public override void OnSceneUnloaded(Scene scene)
        {
            _tracker?.FlushAll();
            _window?.Close();
            _nativeHook?.Release();
        }

        public override void OnUnload()
        {
            try { _bridgeRegistration?.Dispose(); } catch { }
            _bridgeRegistration = null;
            try { _nativeHook?.Release(); } catch { }
            _nativeHook = null;
            try { _tracker?.FlushAll(); } catch { }
            try { _window?.Dispose(); } catch { }
            _window = null;
        }

        private bool OpenWindow(string modId)
        {
            if (!_enabled || _window == null) return false;
            _cachedGameLang = ReadGameLanguageSafe();
            _window.Open(modId, _isDark, _opacity, _peekOpacity, _fontScale, _peekSide, _isTouchDevice, BuildLocalization());
            return _window.IsOpen;
        }

        private void LoadConfig(bool isInitial)
        {
            if (Config == null) return;
            if (isInitial)
            {
                ModSettingsConfigDocs.Populate(Config);
                Config.SaveIfDirty();
            }

            _enabled = Config.GetBool("enabled", true);
            string keyStr = Config.GetString("toggleKey", "F7");
            _toggleKey = KeyCaptureMapper.TryParseKeyCode(keyStr, out KeyCode parsedKey) ? parsedKey : KeyCode.F7;
            _injectNativeSettings = Config.GetBool("injectNativeSettings", true);
            _languageSetting = Config.GetString("language", "auto") ?? "auto";
            string theme = Config.GetString("theme", "light") ?? "light";
            _isDark = string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase);
            _opacity = Mathf.Clamp(Config.GetFloat("opacity", 0.92f), 0.35f, 1.0f);
            _peekOpacity = Mathf.Clamp(Config.GetFloat("peekOpacity", 0.78f), 0.30f, 1.0f);
            _fontScale = Mathf.Clamp(Config.GetFloat("fontScale", 1.0f), 0.85f, 1.50f);
            _peekSide = string.Equals(Config.GetString("peekSide", "right"), "left", StringComparison.OrdinalIgnoreCase) ? "left" : "right";
        }

        private SettingsLocalization BuildLocalization()
        {
            string lang = string.Equals(_languageSetting, "auto", StringComparison.OrdinalIgnoreCase)
                ? _cachedGameLang
                : _languageSetting;
            return new SettingsLocalization(lang);
        }

        private static bool DetectTouchPlatform()
        {
            try { return RawIsMobilePlatform(); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool RawIsMobilePlatform()
        {
            return Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer;
        }

        private string ReadGameLanguageSafe()
        {
            try { return RawReadGameLanguage(); }
            catch { return _cachedGameLang; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string RawReadGameLanguage()
        {
            switch (GameSettings.GetLanguagesType())
            {
                case LanguageType.SimplifiedChinese: return ConfigDoc.SimplifiedChinese;
                case LanguageType.TraditionalChinese: return ConfigDoc.TraditionalChinese;
                case LanguageType.English: return ConfigDoc.English;
                case LanguageType.Japanese: return ConfigDoc.Japanese;
                default: return ConfigDoc.SimplifiedChinese;
            }
        }
    }
}
