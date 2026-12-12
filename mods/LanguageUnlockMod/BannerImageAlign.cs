using System;
using Google.Protobuf.Collections;

namespace LanguageUnlockMod
{
    /// <summary>横幅与商店推荐图按简 / 英 / 日 / 繁排列，与设置下拉框的顺序不同。</summary>
    internal static class BannerImageAlign
    {
        private static int Slot(LanguageType language)
        {
            switch (language)
            {
                case LanguageType.SimplifiedChinese: return 0;
                case LanguageType.English: return 1;
                case LanguageType.Japanese: return 2;
                case LanguageType.TraditionalChinese: return 3;
                default: return -1;
            }
        }

        internal static int Align(RepeatedField<string> images,
            LanguageType nativeLanguage = LanguageType.SimplifiedChinese, Func<string, bool> available = null)
        {
            int slot = Slot(nativeLanguage);
            if (images == null || images.Count < 4 || slot < 0) return 0;

            string fallback = images[slot];
            if (string.IsNullOrEmpty(fallback)) return 0;

            int changed = 0;
            for (int i = 0; i < 4; i++)
            {
                string key = images[i];
                if (key == fallback || (!string.IsNullOrEmpty(key) && available != null && available(key))) continue;
                images[i] = fallback;
                changed++;
            }
            return changed;
        }
    }
}
