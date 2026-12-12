using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using Core;
using Cysharp.Threading.Tasks;
using Tools;

namespace LanguageUnlockMod
{
    /// <summary>为锁定语言的国服（PC / 安卓国服）与安卓日服接管设置下拉框，优先使用客户端内置翻译。</summary>
    public sealed class LanguageController : ModBase
    {
        private ModConfig _config;
        private LanguageData _data;
        private SettingsUi _ui;

        private bool _active;
        private bool _enabled = true;
        private bool _applying;
        private LanguageType _nativeLanguage;
        private LanguageType _selected;
        private SettingsConfigure _settings;
        private int _revision;
        private volatile bool _configDirty;
        private long _appliedConfigRevision = -1;
        private LanguageType _pending = LanguageType.None;
        private bool _pendingSave;
        private readonly HashSet<LanguageType> _merged = new HashSet<LanguageType>();

        public override string Name { get { return "多语言支持"; } }
        public override string Version { get { return "1.1.0"; } }
        public override string Author { get { return "CesiumLoader"; } }

        public override string Description
        {
            get { return "在国服（PC / 安卓国服）与安卓日服启用简中、英文、日文和繁中，默认保留原生语言。"; }
        }

        /// <summary>当前选中的语言（设置界面据此显示）。</summary>
        internal LanguageType Selected { get { return _selected; } }

        public override void OnInitialize()
        {
            try
            {
                if (!TryDetectLockedClient(out _nativeLanguage))
                {
                    Log.Info("客户端原生支持语言切换，模组不介入");
                    return;
                }

                _selected = _nativeLanguage;
                _config = Config;
                EnsureConfigDefaults();
                _data = new LanguageData(ResolveDirectory());
                _active = true;
                if (_config != null) _config.Changed += ConfigChangedOnAnyThread;
                ApplyConfig();
            }
            catch (Exception e)
            {
                Log.Error("初始化失败: " + e);
            }
        }

        public override void OnUpdate()
        {
            if (!_active) return;
            if (_configDirty) OnConfigChanged();
            if (_enabled)
            {
                EnsureEntries();
                _ui?.Tick();
            }
            if (!_applying && _pending != LanguageType.None && Ready(_pending))
            {
                LanguageType target = _pending;
                _pending = LanguageType.None;
                SwitchTo(target, _pendingSave).Forget();
            }
        }

        private void EnsureEntries()
        {
            if (StaticConfigure.Settings == null || StaticConfigure.STRSettings == null
                || ReferenceEquals(_settings, StaticConfigure.Settings)) return;
            _settings = StaticConfigure.Settings;
            _merged.Clear();
            LanguageRuntime.EnsureLanguageEntries(message => Log.Warn(message));
        }

        // Android 引导的后台 PollAllChanged 可能先于 ModHost 读到文件。
        // Changed 只标记更新，所有 Unity 操作留在主线程。
        private void ConfigChangedOnAnyThread(ModConfig config)
        {
            _configDirty = true;
        }

        private void ApplyConfig()
        {
            _configDirty = false;
            _appliedConfigRevision = _config?.Revision ?? -1;
            _revision++;
            _pending = LanguageType.None;
            _enabled = _config == null || _config.GetBool("enabled", true);
            if (_enabled)
            {
                EnsureEntries();
                if (_ui == null) _ui = new SettingsUi(this, Log);
            }
            else
            {
                _ui?.Release();
                _ui = null;
            }

            string value = _config?.GetString(LanguageCodes.ConfigKey, LanguageCodes.CodeAuto);
            if (!LanguageCodes.TryParseConfig(value, _nativeLanguage, out LanguageType target))
            {
                Log.Warn("配置里的 language 无效，使用原生语言");
                target = _nativeLanguage;
            }
            if (!_enabled) target = _nativeLanguage;
            Log.Info("目标语言: " + target + ", enabled=" + _enabled + ", 数据目录: " + _data.Root);
            if (target != _selected) SwitchTo(target, save: false).Forget();
        }

        public override void OnConfigChanged()
        {
            try
            {
                if (!_active) return;
                _configDirty = false;
                if (_config != null && _config.Revision != _appliedConfigRevision) ApplyConfig();
            }
            catch (Exception e)
            {
                Log.Warn("应用配置失败: " + e.Message);
            }
        }

        public override void OnUnload()
        {
            if (_config != null) _config.Changed -= ConfigChangedOnAnyThread;
            if (_ui != null)
            {
                _ui.Release();
                _ui = null;
            }
            _active = false;
            _pending = LanguageType.None;
            LanguageRuntime.RestoreLanguageDictionaryEntry();
        }

        // =====================================================================
        // 切换
        // =====================================================================

        /// <summary>设置页和 ClassicalChineseMod 的切换入口。</summary>
        internal void RequestSwitch(LanguageType target)
        {
            if (!_active || !_enabled || _applying) return;
            if (!LanguageCodes.IsSupported(target))
            {
                Log.Warn("不支持的语言: " + target);
                return;
            }
            SwitchTo(target, save: true).Forget();
        }

        private bool Ready(LanguageType target)
        {
            return target == _nativeLanguage || (StaticConfigure.Settings != null
                && StaticConfigure.STRSettings != null && StaticConfigure.Font != null);
        }

        private async UniTaskVoid SwitchTo(LanguageType target, bool save)
        {
            if (_applying || !Ready(target))
            {
                _pending = target;
                _pendingSave = save;
                return;
            }

            _pending = LanguageType.None;
            _applying = true;
            int revision = _revision;
            try
            {
                if (target == _nativeLanguage)
                {
                    LanguageRuntime.RestoreLanguageDictionaryEntry();
                }
                else
                {
                    if (!_data.HasXml(target))
                    {
                        Log.Error("缺少界面文案: " + target);
                        return;
                    }

                    int fonts = await FontProbe.EnsureAsync(target, _nativeLanguage, Log);
                    if (!_active || revision != _revision) return;
                    if (fonts > 0) Log.Warn(fonts + " 个字体回退到 " + _nativeLanguage);
                    int images = await LanguageRuntime.AlignLocalizedImagesAsync(_nativeLanguage, Log);
                    if (!_active || revision != _revision) return;
                    if (images > 0) Log.Info(images + " 个横幅或推荐图槽位回退到 " + _nativeLanguage);

                    if (!EnsureText(target)) return;

                    bool hidden = LanguageRuntime.HideLanguageDictionaryEntry(target, _nativeLanguage);
                    if (!LanguageRuntime.ApplyStrings(_data, target, out string error))
                    {
                        if (hidden) LanguageRuntime.RestoreLanguageDictionaryEntry(target);
                        Log.Error(error);
                        return;
                    }
                    if (_selected != target) LanguageRuntime.RestoreLanguageDictionaryEntry(_selected);
                }

                GameSettings.languageType = target;
                _selected = target;
                // 配置热更新和临时禁用均保留玩家的原值，包括 auto。
                if (save) SaveConfig();
                Log.Info("已切换语言: " + target);
                ReLogin();
            }
            catch (Exception e)
            {
                Log.Error("切换语言失败: " + e);
            }
            finally
            {
                _applying = false;
            }
        }

        private bool EnsureText(LanguageType target)
        {
            if (_merged.Contains(target)) return true;
            if (StrTableMerge.HasPopulatedColumn(target))
            {
                Log.Info("使用客户端内置正文: " + target);
            }
            else
            {
                if (!_data.HasPack(target))
                {
                    Log.Error("客户端缺少正文且没有可用的语言包: " + target);
                    return false;
                }
                LanguagePack pack = _data.GetPack(target, out string error);
                if (pack == null)
                {
                    Log.Error(error);
                    return false;
                }
                int written = StrTableMerge.ApplyAll(pack, target, _nativeLanguage);
                if (written == 0)
                {
                    Log.Error("未能写入正文: " + target);
                    return false;
                }
                Log.Info("已写入 " + written + " 条正文: " + target);
            }
            _merged.Add(target);
            return true;
        }

        private static void ReLogin()
        {
            try
            {
                SimpleSingletonProvider<GameManager>.inst.ReLogin().Forget();
            }
            catch (Exception e)
            {
                SdkLog.Error("LanguageUnlockMod", "重新登录失败: " + e.Message);
            }
        }

        // =====================================================================
        // 环境
        // =====================================================================

        private bool TryDetectLockedClient(out LanguageType nativeLanguage)
        {
            int country = -1;
            string version = null;
            try { country = GameSettings.COUNTRY; } catch { }
            try { version = GameSettings.ShowVersion; } catch { }
            nativeLanguage = LanguageCodes.NativeLanguage(country, version);
            Log.Info("COUNTRY=" + country + " (" + nativeLanguage + ")");
            return nativeLanguage != LanguageType.None;
        }

        private string ResolveDirectory()
        {
            try
            {
                ModContext context = CurrentContext();
                if (context != null && !string.IsNullOrEmpty(context.Directory)) return context.Directory;
            }
            catch { }

            try
            {
                string mods = Environment.GetEnvironmentVariable("CESIUM_MODS_DIR");
                if (!string.IsNullOrEmpty(mods)) return Path.Combine(mods, "LanguageUnlockMod");
            }
            catch { }

            return ".";
        }

        private ModContext CurrentContext()
        {
            try { return Context; }
            catch { return null; }
        }

        // =====================================================================
        // 配置
        // =====================================================================

        private void EnsureConfigDefaults()
        {
            if (_config == null) return;

            _config.SetDefault("enabled", true, ConfigDoc.Of(
                "总开关：关闭后恢复原生语言，并停止接管设置里的语言选项。",
                "總開關：關閉後恢復原生語言，並停止接管設定裡的語言選項。",
                "Master switch: when off, restore the native language and stop taking over the language selector.",
                "全体スイッチ：オフにすると元の言語に戻り、言語選択の引き継ぎを停止します。"));

            _config.SetDefault(LanguageCodes.ConfigKey, LanguageCodes.CodeAuto, ConfigDoc.Of(
                "当前语言：auto / zh / en / ja / tc。也可以在游戏「设置→屏幕→语言」里切换。",
                "目前語言：auto / zh / en / ja / tc。也可以在遊戲「設定→螢幕→語言」裡切換。",
                "Current language: auto / zh / en / ja / tc. You can also switch it in the in-game settings.",
                "現在の言語：auto / zh / en / ja / tc。ゲーム内の設定からも切り替えられます。"));

            _config.SaveIfDirty();
        }

        private void SaveConfig()
        {
            try
            {
                if (_config == null) return;
                _config.Set(LanguageCodes.ConfigKey, LanguageCodes.ConfigValue(_selected));
                _config.SaveIfDirty();
            }
            catch (Exception e)
            {
                Log.Warn("保存配置失败: " + e.Message);
            }
        }
    }
}
