using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace LanguageUnlockMod
{
    /// <summary>
    /// 把语言数据包合并进游戏的 STR 配置表。
    ///
    /// 每张 STR 表都是 protobuf 生成的 <c>MapField&lt;int, STR*LocalConfigure&gt;</c>，
    /// 每个条目自带 Simplified / English / Japanese / Traditional 五列（韩语列暂无数据）。
    /// 属性只有 private set，这里用反射写入，与游戏自己的 MergeFrom 走同一批 setter。
    ///
    /// 数据包里没有的 Id 一律回退成客户端原生文本，避免新内容变成空白。
    /// </summary>
    internal static class StrTableMerge
    {
        private sealed class Accessor
        {
            internal PropertyInfo Key;
            internal PropertyInfo Value;
            internal PropertyInfo Fallback;
            internal PropertyInfo Target;
        }

        private static readonly Dictionary<Type, Dictionary<string, Accessor>> Cache =
            new Dictionary<Type, Dictionary<string, Accessor>>();

        private static IEnumerable<KeyValuePair<string, IEnumerable>> Tables()
        {
            var properties = typeof(StaticConfigure).GetProperties(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < properties.Length; i++)
            {
                PropertyInfo property = properties[i];
                if (!property.Name.StartsWith("STR", StringComparison.Ordinal)) continue;
                if (property.PropertyType == typeof(string)) continue;

                object table;
                try { table = property.GetValue(null); }
                catch { continue; }
                if (table == null) continue;    // 配置表还没加载

                PropertyInfo dictProperty = table.GetType().GetProperty("LocalDict");
                if (dictProperty == null) continue;

                object map;
                try { map = dictProperty.GetValue(table); }
                catch { continue; }
                if (map is IEnumerable rows)
                    yield return new KeyValuePair<string, IEnumerable>(property.Name, rows);
            }
        }

        // 每张表最多读取 16 行，避免只采到一张大表或登录时遍历全部正文。
        internal static bool HasPopulatedColumn(LanguageType target)
        {
            return HasPopulatedColumn(target, Tables());
        }

        internal static bool HasPopulatedColumn(LanguageType target, IEnumerable<KeyValuePair<string, IEnumerable>> tables)
        {
            string column = LanguageCodes.StrColumn(target);
            if (column == null) return false;
            int filled = 0, total = 0;
            foreach (var table in tables) Sample(table.Value, column, ref filled, ref total);
            return filled * 2 > total;
        }

        private static void Sample(IEnumerable map, string column, ref int filled, ref int total)
        {
            int limit = total + 16;
            Accessor accessor = null;
            foreach (object item in map)
            {
                if (item == null) continue;
                if (accessor == null) accessor = Resolve(item.GetType(), column, column);
                if (accessor == null) break;
                object entry = accessor.Value.GetValue(item);
                if (entry == null) continue;
                if (!string.IsNullOrWhiteSpace(Get(accessor.Target, entry))) filled++;
                if (++total >= limit) break;
            }
        }

        internal static int ApplyAll(LanguagePack pack, LanguageType language,
            LanguageType nativeLanguage = LanguageType.SimplifiedChinese)
        {
            string column = LanguageCodes.StrColumn(language);
            string fallback = LanguageCodes.StrColumn(nativeLanguage);
            if (column == null || fallback == null || column == fallback) return 0;

            int changed = 0;
            foreach (var table in Tables())
            {
                Dictionary<int, string> texts = null;
                if (pack != null) pack.Tables.TryGetValue(table.Key, out texts);
                changed += ApplyMap(table.Value, texts, column, fallback);
            }
            return changed;
        }

        /// <summary>缺少翻译时回退到原生列。</summary>
        internal static int ApplyMap(object mapField, Dictionary<int, string> texts, string targetColumn,
            string fallbackColumn = "Simplified")
        {
            if (mapField == null || string.IsNullOrEmpty(targetColumn)) return 0;

            int changed = 0;
            var enumerable = mapField as IEnumerable;
            if (enumerable == null) return 0;

            Accessor accessor = null;
            foreach (object item in enumerable)
            {
                if (item == null) continue;
                if (accessor == null) accessor = Resolve(item.GetType(), targetColumn, fallbackColumn);
                if (accessor == null) break;

                int id;
                try { id = (int)accessor.Key.GetValue(item); }
                catch { continue; }

                object entry;
                try { entry = accessor.Value.GetValue(item); }
                catch { continue; }
                if (entry == null) continue;

                string desired;
                if (texts == null || !texts.TryGetValue(id, out desired) || string.IsNullOrEmpty(desired))
                {
                    desired = Get(accessor.Fallback, entry);
                    if (desired == null) desired = string.Empty;
                }

                if (string.Equals(Get(accessor.Target, entry), desired, StringComparison.Ordinal)) continue;

                try
                {
                    // Android HybridCLR 裁掉了 SetValue(object, object)，显式传入索引参数。
                    accessor.Target.SetValue(entry, desired, null);
                    changed++;
                }
                catch { }
            }

            return changed;
        }

        private static string Get(PropertyInfo property, object entry)
        {
            try { return property.GetValue(entry) as string; }
            catch { return null; }
        }

        private static Accessor Resolve(Type pairType, string targetColumn, string fallbackColumn)
        {
            string cacheKey = targetColumn + ":" + fallbackColumn;
            Dictionary<string, Accessor> byColumn;
            if (Cache.TryGetValue(pairType, out byColumn))
            {
                Accessor cached;
                if (byColumn.TryGetValue(cacheKey, out cached)) return cached;
            }
            else
            {
                byColumn = new Dictionary<string, Accessor>(StringComparer.Ordinal);
                Cache[pairType] = byColumn;
            }

            try
            {
                PropertyInfo value = pairType.GetProperty("Value");
                PropertyInfo key = pairType.GetProperty("Key");
                if (value == null || key == null) return null;

                Type entryType = value.PropertyType;
                PropertyInfo fallback = entryType.GetProperty(fallbackColumn);
                PropertyInfo target = entryType.GetProperty(targetColumn);
                if (fallback == null || target == null) return null;

                var accessor = new Accessor
                {
                    Key = key,
                    Value = value,
                    Fallback = fallback,
                    Target = target
                };
                byColumn[cacheKey] = accessor;
                return accessor;
            }
            catch
            {
                return null;
            }
        }
    }
}

