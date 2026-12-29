using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Logging;
using Core;
using Cysharp.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace LanguageUnlockMod
{
    /// <summary>
    /// 语言切换在游戏侧的落点：
    ///  - <c>Settings.Languages</c>   设置界面下拉框的数据来源（客户端配置里本来就有 4 条）
    ///  - <c>Settings.LanguageDict</c> 只被 <c>UIManager.LoadFairyGUIContent</c> 用来找界面文案包
    ///  - <c>TranslationHelper.strings</c> FairyGUI 的界面文案表，由 <c>UIPackage.SetStringsSource</c> 写入
    ///
    /// 锁区客户端仅有原生语言的界面文案包，直接切语言会让 <c>LoadFairyGUIContent</c> 抛异常卡在登录。
    /// 这里把目标语言的 LanguageDict 条目摘掉：加载函数找不到条目会打一条日志直接 return，
    /// 于是我们自己写入的 TranslationHelper.strings 不会被覆盖，登录流程也不会中断。
    /// </summary>
    internal static class LanguageRuntime
    {
        private sealed class EntrySpec
        {
            internal LanguageType Language;
            internal int DataIndex;
            internal int DescriptionId;
            internal string FileContentKey;
            internal string Simplified;
            internal string English;
            internal string Japanese;
            internal string Traditional;
        }

        private static readonly EntrySpec[] Specs =
        {
            new EntrySpec
            {
                Language = LanguageType.English, DataIndex = 0, DescriptionId = 1410, FileContentKey = "English",
                Simplified = "英文", English = "English", Japanese = "英語", Traditional = "英文"
            },
            new EntrySpec
            {
                Language = LanguageType.Japanese, DataIndex = 1, DescriptionId = 1422, FileContentKey = "Japanese",
                Simplified = "日文", English = "Japanese", Japanese = "日本語", Traditional = "日文"
            },
            new EntrySpec
            {
                Language = LanguageType.SimplifiedChinese, DataIndex = 2, DescriptionId = 1440,
                FileContentKey = "Simplified Chinese",
                Simplified = "简体中文", English = "Simplified Chinese", Japanese = "簡体字中国語", Traditional = "簡體中文"
            },
            new EntrySpec
            {
                Language = LanguageType.TraditionalChinese, DataIndex = 3, DescriptionId = 1441,
                FileContentKey = "Traditional Chinese",
                Simplified = "繁体中文", English = "Traditional Chinese", Japanese = "繁体字中国語", Traditional = "繁體中文"
            }
        };

        /// <summary>补齐客户端配置里可能缺失的语言条目与文案（该版本 4 条都在，这里只做兜底）。</summary>
        internal static void EnsureLanguageEntries(Action<string> warn)
        {
            SettingsConfigure settings = StaticConfigure.Settings;
            if (settings == null) return;

            for (int i = 0; i < Specs.Length; i++)
            {
                EntrySpec spec = Specs[i];
                if (!Contains(settings, spec.Language))
                {
                    var entry = new SettingsLanguageConfigure();
                    bool ok = Reflective.Set(entry, "LanguageType", spec.Language)
                              && Reflective.Set(entry, "DataIndex", spec.DataIndex)
                              && Reflective.Set(entry, "DescriptionID", spec.DescriptionId)
                              && Reflective.Set(entry, "FileContentKey", spec.FileContentKey);
                    if (ok)
                    {
                        settings.Languages.Add(entry);
                        if (warn != null) warn("补回语言条目: " + LanguageCodes.DisplayName(spec.Language));
                    }
                    else if (warn != null)
                    {
                        warn("无法创建语言条目: " + spec.Language);
                    }
                }

                EnsureLabel(spec, warn);
            }
        }

        private static bool Contains(SettingsConfigure settings, LanguageType language)
        {
            var languages = settings.Languages;
            for (int i = 0; i < languages.Count; i++)
            {
                if (languages[i] != null && languages[i].LanguageType == language) return true;
            }
            return false;
        }

        private static void EnsureLabel(EntrySpec spec, Action<string> warn)
        {
            STRSettingsConfigure strings = StaticConfigure.STRSettings;
            if (strings == null) return;
            if (strings.LocalDict.ContainsKey(spec.DescriptionId)) return;

            var row = new STRSettingsLocalConfigure();
            bool ok = Reflective.Set(row, "Id", spec.DescriptionId)
                      && Reflective.Set(row, "Simplified", spec.Simplified)
                      && Reflective.Set(row, "English", spec.English)
                      && Reflective.Set(row, "Japanese", spec.Japanese)
                      && Reflective.Set(row, "Traditional", spec.Traditional);
            if (ok)
            {
                strings.LocalDict[spec.DescriptionId] = row;
            }
            else if (warn != null)
            {
                warn("无法写入语言文案: " + spec.DescriptionId);
            }
        }

        // 同一时刻只摘除当前外语的条目。切换失败时保留上一种语言的加载状态。
        private static readonly Dictionary<LanguageType, SettingsLanguageConfigure> Hidden =
            new Dictionary<LanguageType, SettingsLanguageConfigure>();
        private static SettingsConfigure _settings;

        internal static bool HideLanguageDictionaryEntry(LanguageType language, LanguageType nativeLanguage)
        {
            SettingsConfigure settings = StaticConfigure.Settings;
            if (settings == null || language == nativeLanguage) return false;
            if (!ReferenceEquals(_settings, settings))
            {
                RestoreLanguageDictionaryEntry();
                _settings = settings;
            }
            if (!settings.LanguageDict.TryGetValue((int)language, out var entry)) return false;
            Hidden[language] = entry;
            return settings.LanguageDict.Remove((int)language);
        }

        internal static void RestoreLanguageDictionaryEntry(LanguageType language = LanguageType.None)
        {
            if (_settings == null) return;
            foreach (var pair in Hidden)
            {
                if (language != LanguageType.None && language != pair.Key) continue;
                int key = (int)pair.Key;
                if (!_settings.LanguageDict.ContainsKey(key)) _settings.LanguageDict[key] = pair.Value;
            }
            if (language == LanguageType.None) Hidden.Clear();
            else Hidden.Remove(language);
            if (Hidden.Count == 0) _settings = null;
        }

        /// <summary>把目标语言的 FairyGUI 界面文案写进 TranslationHelper。</summary>
        internal static bool ApplyStrings(LanguageData data, LanguageType language, out string error)
        {
            error = null;

            string xml = data.GetXml(language, out error);
            if (string.IsNullOrEmpty(xml)) return false;

            try
            {
                FairyGUI.UIPackage.SetStringsSource(new FairyGUI.Utils.XML(xml));
                return true;
            }
            catch (Exception e)
            {
                error = "解析界面文案失败: " + e.Message;
                return false;
            }
        }

        // 直接查询已初始化的 Addressables 定位器，避免为每个图片键发出加载请求。
        internal static async UniTask<int> AlignLocalizedImagesAsync(LanguageType nativeLanguage, ModLogger log)
        {
            await UniTask.Yield();
            var cache = new Dictionary<string, bool>(StringComparer.Ordinal);
            bool probeFailed = false;
            bool Available(string key)
            {
                if (cache.TryGetValue(key, out bool found)) return found;
                if (probeFailed) return false;
                try
                {
                    foreach (var locator in Addressables.ResourceLocators)
                    {
                        IList<IResourceLocation> locations;
                        if (locator.Locate(key, null, out locations) && locations != null && locations.Count > 0)
                            return cache[key] = true;
                    }
                }
                catch (Exception e)
                {
                    probeFailed = true;
                    log.Warn("无法查询图片目录，回退到原生素材: " + e.Message);
                }
                return cache[key] = false;
            }

            int changed = 0;
            var banner = StaticConfigure.Banner;
            if (banner != null)
            {
                foreach (var info in banner.Infos)
                {
                    if (info == null) continue;
                    changed += BannerImageAlign.Align(info.BannerImages, nativeLanguage, Available);
                    changed += BannerImageAlign.Align(info.BannerImagesSFW, nativeLanguage, Available);
                }
            }
            var products = StaticConfigure.ProductRecommendation;
            if (products != null)
            {
                foreach (var info in products.Banners)
                {
                    if (info == null) continue;
                    changed += BannerImageAlign.Align(info.BannerImages, nativeLanguage, Available);
                    changed += BannerImageAlign.Align(info.BannerImagesSfw, nativeLanguage, Available);
                }
            }
            return changed;
        }

        /// <summary>设置界面下拉框里某一项显示的文本；配置缺失时退回语言名。</summary>
        internal static string Label(SettingsLanguageConfigure entry)
        {
            if (entry == null) return string.Empty;
            string text = string.Empty;
            try { text = UI.UIHelper.GetLocal(entry.DescriptionID, UI.UIStringType.Settings); }
            catch { }
            if (string.IsNullOrEmpty(text)) return LanguageCodes.DisplayName(entry.LanguageType);
            return text;
        }
    }
}
