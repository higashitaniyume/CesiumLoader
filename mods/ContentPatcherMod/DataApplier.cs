using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 Data:&lt;Table[/Id]&gt; 的 EditData 增量改写，并在卸载/热重载时无损回滚原值。
    /// 支持 StaticConfigure 下的本地化文本表（STRCard / STRCharacter / STRSkin / STRSkill 等）与配表字典。
    /// </summary>
    internal sealed class DataApplier : IDisposable
    {
        private sealed class UndoRecord
        {
            public object Target;
            public MemberInfo Member;
            public object Original;
            public object Applied;

            public void Restore()
            {
                try
                {
                    if (Member is PropertyInfo pi && pi.CanWrite)
                    {
                        if (Equals(pi.GetValue(Target, null), Applied))
                            pi.SetValue(Target, Original, null);
                    }
                    else if (Member is FieldInfo fi)
                    {
                        if (Equals(fi.GetValue(Target), Applied))
                            fi.SetValue(Target, Original);
                    }
                }
                catch { }
            }
        }

        private readonly List<UndoRecord> _undo = new List<UndoRecord>();
        private readonly ModLogger _log;
        private static readonly string[] AllLanguageProps = { "Simplified", "Traditional", "English", "Japanese", "Korean" };

        public DataApplier(ModLogger log)
        {
            _log = log;
        }

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            int appliedCount = 0;
            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "EditData", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(p.Target) || !p.Target.StartsWith("Data:", StringComparison.OrdinalIgnoreCase))
                    continue;

                string spec = p.Target.Substring("Data:".Length).Trim();
                if (spec.Length == 0) continue;

                string tableName;
                string recordId = null;
                int slash = spec.IndexOf('/');
                if (slash > 0)
                {
                    tableName = spec.Substring(0, slash).Trim();
                    recordId = spec.Substring(slash + 1).Trim();
                }
                else
                {
                    tableName = spec;
                }

                if (!TryResolveTableDict(tableName, out IDictionary dict))
                {
                    _log.Warn($"EditData 找不到配表字典: {tableName} (包 {p.Pack.Manifest.Id})");
                    continue;
                }

                if (!string.IsNullOrEmpty(recordId) && p.ResolvedFields != null && p.ResolvedFields.Count > 0)
                {
                    if (ApplyFieldsToRecord(dict, recordId, p.ResolvedFields))
                        appliedCount++;
                }

                if (p.ResolvedEntries != null && p.ResolvedEntries.Count > 0)
                {
                    foreach (var entry in p.ResolvedEntries)
                    {
                        if (ApplyFieldsToRecord(dict, entry.Key, entry.Value))
                            appliedCount++;
                    }
                }
            }

            if (appliedCount > 0)
                _log.Info($"DataApplier 已应用 {appliedCount} 条配表/文本记录补丁");
        }

        private bool ApplyFieldsToRecord(IDictionary dict, string rawId, Dictionary<string, object> fields)
        {
            object record = LookupRecord(dict, rawId);
            if (record == null)
            {
                _log.Debug($"EditData 记录不存在: id={rawId}");
                return false;
            }

            bool any = false;
            foreach (var kv in fields)
            {
                if (string.Equals(kv.Key, "AllLanguages", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string lang in AllLanguageProps)
                        any |= SetMember(record, lang, kv.Value);
                }
                else
                {
                    any |= SetMember(record, kv.Key, kv.Value);
                }
            }
            return any;
        }

        private static object LookupRecord(IDictionary dict, string rawId)
        {
            if (dict == null || string.IsNullOrEmpty(rawId)) return null;
            if (dict.Contains(rawId)) return dict[rawId];
            if (int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iKey) && dict.Contains(iKey))
                return dict[iKey];
            if (long.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lKey) && dict.Contains(lKey))
                return dict[lKey];
            return null;
        }

        private bool SetMember(object target, string memberName, object rawValue)
        {
            Type t = target.GetType();
            PropertyInfo pi = t.GetProperty(memberName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (pi != null && pi.CanWrite)
            {
                object converted = ConvertValue(rawValue, pi.PropertyType);
                object original = pi.GetValue(target, null);
                if (!Equals(original, converted))
                {
                    _undo.Add(new UndoRecord { Target = target, Member = pi, Original = original, Applied = converted });
                    pi.SetValue(target, converted, null);
                }
                return true;
            }

            FieldInfo fi = t.GetField(memberName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (fi != null && !fi.IsInitOnly)
            {
                object converted = ConvertValue(rawValue, fi.FieldType);
                object original = fi.GetValue(target);
                if (!Equals(original, converted))
                {
                    _undo.Add(new UndoRecord { Target = target, Member = fi, Original = original, Applied = converted });
                    fi.SetValue(target, converted);
                }
                return true;
            }

            _log.Debug($"EditData 找不到可写字段/属性 {t.Name}.{memberName}");
            return false;
        }

        private static object ConvertValue(object raw, Type targetType)
        {
            if (raw == null) return targetType.IsValueType ? Activator.CreateInstance(targetType) : null;
            if (targetType.IsInstanceOfType(raw)) return raw;
            if (targetType == typeof(string)) return Convert.ToString(raw, CultureInfo.InvariantCulture);
            if (targetType.IsEnum)
            {
                if (raw is string es) return Enum.Parse(targetType, es, true);
                return Enum.ToObject(targetType, Convert.ToInt32(raw, CultureInfo.InvariantCulture));
            }
            if (targetType == typeof(int)) return Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            if (targetType == typeof(uint)) return Convert.ToUInt32(raw, CultureInfo.InvariantCulture);
            if (targetType == typeof(long)) return Convert.ToInt64(raw, CultureInfo.InvariantCulture);
            if (targetType == typeof(float)) return Convert.ToSingle(raw, CultureInfo.InvariantCulture);
            if (targetType == typeof(double)) return Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            if (targetType == typeof(bool)) return Convert.ToBoolean(raw, CultureInfo.InvariantCulture);
            return Convert.ChangeType(raw, targetType, CultureInfo.InvariantCulture);
        }

        private static bool TryResolveTableDict(string tableName, out IDictionary dict)
        {
            dict = null;
            Type staticCfg = RuntimeAssemblyService.FindType("StaticConfigure");
            if (staticCfg == null) return false;

            PropertyInfo tableProp = staticCfg.GetProperty(tableName, BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase);
            if (tableProp == null && tableName.EndsWith("Configure", StringComparison.OrdinalIgnoreCase))
            {
                string trimmed = tableName.Substring(0, tableName.Length - "Configure".Length);
                tableProp = staticCfg.GetProperty(trimmed, BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase);
            }
            object tableObj = tableProp?.GetValue(null, null);
            if (tableObj == null) return false;

            // 常见配表字典属性名顺序
            Type tt = tableObj.GetType();
            foreach (string candidate in new[] { "LocalDict", "InfoDict", "Dict" })
            {
                var dp = tt.GetProperty(candidate, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (dp?.GetValue(tableObj, null) is IDictionary found)
                {
                    dict = found;
                    return true;
                }
            }

            foreach (var prop in tt.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (prop.Name.EndsWith("Dict", StringComparison.OrdinalIgnoreCase) &&
                    prop.GetValue(tableObj, null) is IDictionary found)
                {
                    dict = found;
                    return true;
                }
            }
            return false;
        }

        public void Dispose()
        {
            for (int i = _undo.Count - 1; i >= 0; i--)
                _undo[i].Restore();
            _undo.Clear();
        }
    }
}
