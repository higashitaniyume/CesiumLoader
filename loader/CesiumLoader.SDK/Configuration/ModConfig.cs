using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
namespace CesiumLoader.SDK.Configuration
{
    /// <summary>运行期外部修改配置（如游戏内模组设置）的落盘与通知结果。</summary>
    public enum ConfigApplyOutcome
    {
        AppliedAndSaved = 0,
        AppliedMemoryOnly = 1,
        Failed = 2
    }

    /// <summary>
    /// 每个 mod 独立的配置: <c>mods\{ModId}\config.json</c>。
    ///
    /// 用法:
    /// <code>
    /// var cfg = ModConfig.ForMod(ModContext.Current);   // 或 ModBase 子类的 Config 属性
    /// float speed = cfg.GetFloat("speed", 20f);
    /// cfg.Set("speed", 35f);
    /// cfg.Save();
    /// </code>
    ///
    /// 特点:
    ///  - 零第三方依赖(内部用 <see cref="CesiumJson"/>)。
    ///  - 文件缺失/损坏时不抛异常: 用默认值继续跑, 并把损坏文件备份为 config.json.bak。
    ///  - 支持 int/long/float/double/bool/string/enum/嵌套简单对象/List。
    /// </summary>
    public sealed class ModConfig
    {
        /// <summary>
        /// 配置项说明的保留键。值是一个对象: <c>{ "键名": { "zh-Hans": "...", "en": "..." } }</c>，
        /// 也允许某个键直接写字符串表示所有语言共用。它不是业务配置:
        /// <see cref="All"/> / <see cref="Count"/> 不包含它，Toys 保存表单时也会原样保留。
        /// </summary>
        public const string CommentsKey = "_comments";

        private static readonly Dictionary<string, ModConfig> _cache =
            new Dictionary<string, ModConfig>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _cacheLock = new object();

        private readonly object _lock = new object();
        private readonly object _ioLock = new object();
        private Dictionary<string, object> _data = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly Dictionary<string, object> _defaults = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly Dictionary<string, ConfigFieldMeta> _metas = new Dictionary<string, ConfigFieldMeta>(StringComparer.Ordinal);
        private bool _dirty;
        private string _lastLoadedText;
        private string _lastFailedText;
        private long _revision;

        /// <summary>配置版本号(每次从磁盘加载新内容或保存修改时递增)。</summary>
        public long Revision
        {
            get { lock (_lock) { return _revision; } }
        }

        /// <summary>当前是否有运行期订阅者监听了 <see cref="Changed"/>。</summary>
        public bool HasChangedSubscribers
        {
            get { return Changed != null; }
        }

        /// <summary>配置从磁盘重载成功时触发; Set/Save 不触发, 避免回调自触发。</summary>
        public event Action<ModConfig> Changed;

        private ModConfig(string modId, string path)
        {
            ModId = string.IsNullOrEmpty(modId) ? "Unknown" : modId;
            Path = path;
        }

        /// <summary>所属 mod 标识。</summary>
        public string ModId { get; private set; }

        /// <summary>配置文件绝对路径(无法定位目录时为 null)。</summary>
        public string Path { get; private set; }

        /// <summary>是否有未保存的修改。</summary>
        public bool IsDirty { get { lock (_lock) { return _dirty; } } }

        /// <summary>全部业务键值(只读快照, 不含保留键 <see cref="CommentsKey"/>)。</summary>
        public IReadOnlyDictionary<string, object> All
        {
            get
            {
                lock (_lock)
                {
                    var snapshot = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (var pair in _data)
                    {
                        if (string.Equals(pair.Key, CommentsKey, StringComparison.Ordinal)) continue;
                        snapshot[pair.Key] = pair.Value;
                    }
                    return snapshot;
                }
            }
        }

        // =====================================================================
        // 构造
        // =====================================================================

        /// <summary>取(或创建)指定 mod 的配置, 首次调用时自动从磁盘加载。</summary>
        public static ModConfig ForMod(ModContext context)
        {
            if (context == null) return ForModId("Unknown");
            return ForModId(context.ModId, context.Directory);
        }

        /// <summary>按 ModId 取配置。</summary>
        public static ModConfig ForModId(string modId, string modDirectory = null)
        {
            if (string.IsNullOrEmpty(modId)) modId = "Unknown";

            lock (_cacheLock)
            {
                ModConfig existing;
                if (_cache.TryGetValue(modId, out existing)) return existing;

                string path = ResolvePath(modId, modDirectory);
                var config = new ModConfig(modId, path);
                _cache[modId] = config;
                config.Load();
                return config;
            }
        }

        /// <summary>清空缓存(测试用)。</summary>
        public static void ClearCache()
        {
            lock (_cacheLock) { _cache.Clear(); }
        }

        private static string ResolvePath(string modId, string modDirectory)
        {
            try
            {
                // 4.0.0 起只有一处配置：模组目录里的 config.json（mods\<ModId>\config.json）。
                // 旧版集中放配置的 <加载器目录>\configs 已废弃（加载器启动时把它改名 configs.bak），
                // 这里绝不再回退到它 —— 否则用户在废弃目录里的改动会静默失效。
                if (!string.IsNullOrEmpty(modDirectory) && !IsModsRoot(modDirectory))
                    return System.IO.Path.Combine(modDirectory, "config.json");

                // 旧平铺布局（mods\X.dll）的上下文目录就是 mods 根：落到 mods\<ModId>\config.json，
                // 免得几个平铺模组共用 mods\config.json 互相覆盖。
                return System.IO.Path.Combine(
                    CesiumLoader.SDK.IO.Path.GetModDirectory(modId), "config.json");
            }
            catch { return null; }
        }

        /// <summary>
        /// <paramref name="modDirectory"/> 是否就是 mods 根目录（旧平铺布局的 ModContext.Directory）。
        /// </summary>
        private static bool IsModsRoot(string modDirectory)
        {
            try
            {
                string modsRoot = CesiumLoader.SDK.IO.Path.ModsDirectory;
                if (string.IsNullOrEmpty(modsRoot)) return false;
                return string.Equals(
                    System.IO.Path.GetFullPath(modDirectory).TrimEnd('\\', '/'),
                    System.IO.Path.GetFullPath(modsRoot).TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // =====================================================================
        // 读
        // =====================================================================

        /// <summary>是否包含某个键。</summary>
        public bool Has(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock) { return _data.ContainsKey(key); }
        }

        /// <summary>业务键数量(不含保留键 <see cref="CommentsKey"/>)。</summary>
        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _data.ContainsKey(CommentsKey) ? _data.Count - 1 : _data.Count;
                }
            }
        }

        /// <summary>读值(类型不匹配时返回默认值, 不抛异常)。</summary>
        public T Get<T>(string key, T defaultValue = default(T))
        {
            if (string.IsNullOrEmpty(key)) return defaultValue;
            object raw;
            lock (_lock)
            {
                if (!_data.TryGetValue(key, out raw)) return defaultValue;
            }

            T value;
            return TryConvert(raw, out value) ? value : defaultValue;
        }

        /// <summary>
        /// 严格转换: 只有确实能转成 T 才返回 true。
        /// 不能依赖 CesiumJson.ToObject —— 它对 "12x" → int 会给出 0, 于是调用方传入的
        /// 默认值(例如 GetInt("label", 42) 里的 42)会被 0 悄悄顶掉, 表现为"配置读出来是 0"。
        /// </summary>
        private static bool TryConvert<T>(object raw, out T value)
        {
            value = default(T);
            if (raw == null) return false;

            Type target = typeof(T);

            try
            {
                if (raw is T) { value = (T)raw; return true; }

                string text = raw as string;
                if (text != null)
                {
                    if (target == typeof(string)) { value = (T)(object)text; return true; }

                    if (target == typeof(int))
                    {
                        int v;
                        if (!int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
                        value = (T)(object)v; return true;
                    }
                    if (target == typeof(long))
                    {
                        long v;
                        if (!long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
                        value = (T)(object)v; return true;
                    }
                    if (target == typeof(float))
                    {
                        float v;
                        if (!float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
                        value = (T)(object)v; return true;
                    }
                    if (target == typeof(double))
                    {
                        double v;
                        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
                        value = (T)(object)v; return true;
                    }
                    if (target == typeof(bool))
                    {
                        bool v;
                        if (!bool.TryParse(text, out v)) return false;
                        value = (T)(object)v; return true;
                    }
                    if (target.IsEnum)
                    {
                        try
                        {
                            if (Enum.IsDefined(target, text)) { value = (T)Enum.Parse(target, text, true); return true; }
                        }
                        catch { }
                        return false;
                    }
                }

                object converted = CesiumJson.ToObject(raw, target);
                if (converted != null && target.IsInstanceOfType(converted)) { value = (T)converted; return true; }
                return false;
            }
            catch { return false; }
        }

        /// <summary>读值, 键不存在或类型转换失败均返回 false。</summary>
        public bool TryGet<T>(string key, out T value)
        {
            value = default(T);
            if (string.IsNullOrEmpty(key)) return false;
            object raw;
            lock (_lock)
            {
                if (!_data.TryGetValue(key, out raw)) return false;
            }
            return TryConvert(raw, out value);
        }

        /// <summary>读 int。</summary>
        public int GetInt(string key, int defaultValue = 0) { return Get(key, defaultValue); }

        /// <summary>读 float。</summary>
        public float GetFloat(string key, float defaultValue = 0f) { return Get(key, defaultValue); }

        /// <summary>读 double。</summary>
        public double GetDouble(string key, double defaultValue = 0d) { return Get(key, defaultValue); }

        /// <summary>读 bool。</summary>
        public bool GetBool(string key, bool defaultValue = false) { return Get(key, defaultValue); }

        /// <summary>读 string。</summary>
        public string GetString(string key, string defaultValue = null) { return Get(key, defaultValue); }

        /// <summary>读枚举(大小写不敏感)。</summary>
        public TEnum GetEnum<TEnum>(string key, TEnum defaultValue = default(TEnum)) where TEnum : struct
        {
            return Get(key, defaultValue);
        }

        // =====================================================================
        // 写
        // =====================================================================

        /// <summary>设置值(标记为脏; 需要 Save 才落盘)。</summary>
        public void Set<T>(string key, T value)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_lock)
            {
                _data[key] = CesiumJson.ToDictionary(new Wrapper<T> { Value = value })["Value"];
                _dirty = true;
            }
        }

        /// <summary>若键不存在则设置默认值(标记为脏), 返回是否新设了默认值。同时在内存记录该键默认值。</summary>
        public bool SetDefault<T>(string key, T defaultValue)
        {
            if (string.IsNullOrEmpty(key)) return false;
            object normalized = CesiumJson.ToDictionary(new Wrapper<T> { Value = defaultValue })["Value"];
            lock (_lock)
            {
                _defaults[key] = normalized;
                if (_data.ContainsKey(key)) return false;
                _data[key] = normalized;
                _dirty = true;
                return true;
            }
        }

        /// <summary>
        /// 补默认值并写入多语言说明: 键已存在时保留用户的值，只补/更新说明。
        /// 返回是否新增了键或改动了说明；推荐在 mod 初始化末尾调用 <see cref="SaveIfDirty"/>。
        /// </summary>
        public bool SetDefault<T>(string key, T defaultValue, ConfigDoc doc)
        {
            bool added = SetDefault(key, defaultValue);
            bool described = Describe(key, doc);
            return added || described;
        }

        /// <summary>补默认值、写入多语言说明，并登记可选界面元数据（不落盘）。</summary>
        public bool SetDefault<T>(string key, T defaultValue, ConfigDoc doc, ConfigFieldMeta meta)
        {
            bool changed = SetDefault(key, defaultValue, doc);
            if (meta != null) DescribeMeta(key, meta);
            return changed;
        }

        /// <summary>登记配置项的界面元数据（仅驻留内存，不标脏、不写入 config.json）。</summary>
        public void DescribeMeta(string key, ConfigFieldMeta meta)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_lock)
            {
                if (meta == null) _metas.Remove(key);
                else _metas[key] = meta;
            }
        }

        /// <summary>读取指定配置项的界面元数据（未登记返回 null）。</summary>
        public ConfigFieldMeta GetFieldMeta(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (_lock)
            {
                ConfigFieldMeta meta;
                return _metas.TryGetValue(key, out meta) ? meta : null;
            }
        }

        /// <summary>全部已登记的界面元数据只读快照。</summary>
        public IReadOnlyDictionary<string, ConfigFieldMeta> AllFieldMeta
        {
            get
            {
                lock (_lock)
                {
                    return new Dictionary<string, ConfigFieldMeta>(_metas, StringComparer.Ordinal);
                }
            }
        }

        /// <summary>查询已通过 <see cref="SetDefault{T}(string, T)"/> 记录的默认值。</summary>
        public bool TryGetDefault(string key, out object value)
        {
            value = null;
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                return _defaults.TryGetValue(key, out value);
            }
        }

        /// <summary>已记录的默认值只读快照。</summary>
        public IReadOnlyDictionary<string, object> Defaults
        {
            get
            {
                lock (_lock)
                {
                    return new Dictionary<string, object>(_defaults, StringComparer.Ordinal);
                }
            }
        }

        /// <summary>按语言读取 <c>_comments</c> 中的字段说明（自动做语言归一与回退）。</summary>
        public string GetComment(string key, string language = null)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            object rawEntry = null;
            lock (_lock)
            {
                object rawComments;
                if (!_data.TryGetValue(CommentsKey, out rawComments)) return string.Empty;
                var comments = rawComments as IDictionary<string, object>;
                if (comments == null || !comments.TryGetValue(key, out rawEntry) || rawEntry == null)
                    return string.Empty;
            }

            string shorthand = rawEntry as string;
            if (shorthand != null) return shorthand.Trim();

            var map = rawEntry as IDictionary<string, object>;
            if (map == null || map.Count == 0) return string.Empty;

            string norm = ConfigDoc.NormalizeLanguage(language);
            string[] order;
            if (norm == ConfigDoc.TraditionalChinese)
                order = new[] { ConfigDoc.TraditionalChinese, ConfigDoc.SimplifiedChinese, ConfigDoc.English, ConfigDoc.Japanese };
            else if (norm == ConfigDoc.English)
                order = new[] { ConfigDoc.English, ConfigDoc.SimplifiedChinese, ConfigDoc.TraditionalChinese, ConfigDoc.Japanese };
            else if (norm == ConfigDoc.Japanese)
                order = new[] { ConfigDoc.Japanese, ConfigDoc.English, ConfigDoc.SimplifiedChinese, ConfigDoc.TraditionalChinese };
            else
                order = new[] { ConfigDoc.SimplifiedChinese, ConfigDoc.TraditionalChinese, ConfigDoc.English, ConfigDoc.Japanese };

            for (int i = 0; i < order.Length; i++)
            {
                object val;
                if (map.TryGetValue(order[i], out val))
                {
                    string txt = val as string;
                    if (!string.IsNullOrWhiteSpace(txt)) return txt.Trim();
                }
            }

            foreach (var pair in map)
            {
                string txt = pair.Value as string;
                if (!string.IsNullOrWhiteSpace(txt)) return txt.Trim();
            }

            return string.Empty;
        }

        /// <summary>
        /// 写入/更新某个配置项的多语言说明。已有说明的其他语言会保留，只覆盖本次提供的语言。
        /// 返回说明是否真的发生变化(没有变化不会标脏，也不会触发保存)。
        /// </summary>
        public bool Describe(string key, ConfigDoc doc)
        {
            if (string.IsNullOrEmpty(key) || doc == null || doc.IsEmpty) return false;

            lock (_lock)
            {
                object rawComments;
                _data.TryGetValue(CommentsKey, out rawComments);
                var comments = rawComments as IDictionary<string, object>;
                if (comments == null)
                {
                    // 保留键被写成非对象时无法合并: 重建一份，避免整份配置因此不可用。
                    comments = new Dictionary<string, object>(StringComparer.Ordinal);
                    _data[CommentsKey] = comments;
                }

                object rawEntry;
                comments.TryGetValue(key, out rawEntry);
                var entry = rawEntry as IDictionary<string, object>;
                if (entry == null)
                {
                    entry = new Dictionary<string, object>(StringComparer.Ordinal);
                    // 旧写法: "key": "所有语言共用的一句说明" —— 展开成四种语言再合并。
                    string shorthand = rawEntry as string;
                    if (!string.IsNullOrWhiteSpace(shorthand))
                    {
                        entry[ConfigDoc.SimplifiedChinese] = shorthand;
                        entry[ConfigDoc.TraditionalChinese] = shorthand;
                        entry[ConfigDoc.English] = shorthand;
                        entry[ConfigDoc.Japanese] = shorthand;
                    }
                    comments[key] = entry;
                }

                bool changed = false;
                foreach (var pair in doc.ToPairs())
                {
                    object existing;
                    if (entry.TryGetValue(pair.Key, out existing)
                        && string.Equals(existing as string, pair.Value, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    entry[pair.Key] = pair.Value;
                    changed = true;
                }

                if (changed) _dirty = true;
                return changed;
            }
        }

        /// <summary>删除键。</summary>
        public bool Remove(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                bool removed = _data.Remove(key);
                if (removed) _dirty = true;
                return removed;
            }
        }

        /// <summary>清空全部键。</summary>
        public void Clear()
        {
            lock (_lock)
            {
                _data.Clear();
                _dirty = true;
            }
        }

        // =====================================================================
        // 落盘
        // =====================================================================

        /// <summary>从磁盘重新加载(丢弃未保存修改)。</summary>
        public bool Reload()
        {
            lock (_lock)
            {
                _data = new Dictionary<string, object>(StringComparer.Ordinal);
                _dirty = false;
            }
            bool ok = Load();
            if (ok)
            {
                InvokeChanged();
            }
            return ok;
        }

        private void InvokeChanged()
        {
            var handler = Changed;
            if (handler == null) return;
            var list = handler.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try { ((Action<ModConfig>)list[i])(this); }
                catch (Exception e) { SdkLog.Error(ModId, "配置变更事件异常: " + e.Message); }
            }
        }

        /// <summary>从磁盘加载; 文件不存在时返回 false 且保持为空(不报错)。</summary>
        public bool Load()
        {
            try
            {
                if (string.IsNullOrEmpty(Path) || !File.Exists(Path)) return false;

                string text = File.ReadAllText(Path);
                object parsed;
                if (!CesiumJson.TryDeserialize(text, out parsed))
                {
                    SdkLog.Warn(ModId, "config.json 解析失败, 使用默认值; 原文件备份为 .bak");
                    TryBackup();
                    return false;
                }

                var map = parsed as Dictionary<string, object>;
                if (map == null)
                {
                    SdkLog.Warn(ModId, "config.json 顶层不是 JSON 对象, 忽略");
                    return false;
                }

                lock (_lock)
                {
                    _data = map;
                    _dirty = false;
                    _lastLoadedText = text;
                    _lastFailedText = null;
                    _revision++;
                }
                SdkLog.Debug(ModId, "已加载配置: " + Path + " (" + map.Count + " 项)");
                return true;
            }
            catch (Exception e)
            {
                SdkLog.Warn(ModId, "读配置失败: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 检查磁盘配置文件是否变化; 若内容变化且解析成功则重载, 更新 Revision 并触发 Changed 事件。
        /// 若解析失败则保留当前配置不变(绝不破坏磁盘文件)。
        /// </summary>
        public bool ReloadIfChanged()
        {
            string text;
            if (!TryReadPendingExternalChange(out text)) return false;
            return ApplyExternalText(text);
        }

        /// <summary>
        /// 在任意线程(如后台轮询线程)读取磁盘文本并与当前已加载快照比对;
        /// 未变化返回 false(避免主线程同步文件 I/O 卡顿)。
        /// </summary>
        internal bool TryReadPendingExternalChange(out string text)
        {
            text = null;
            try
            {
                if (string.IsNullOrEmpty(Path) || !File.Exists(Path)) return false;

                try { text = File.ReadAllText(Path); }
                catch { return false; }

                lock (_lock)
                {
                    if (string.Equals(text, _lastLoadedText, StringComparison.Ordinal))
                        return false;
                    // 同一份坏内容只警告一次; 用户继续编辑出新的坏内容时才会再提示。
                    if (string.Equals(text, _lastFailedText, StringComparison.Ordinal))
                        return false;
                }
                return true;
            }
            catch (Exception e)
            {
                SdkLog.Warn(ModId, "热重载检查异常: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// 在调用线程(通常为主线程)应用后台读取到的外部配置文本并触发 Changed 事件。
        /// </summary>
        internal bool ApplyExternalText(string text)
        {
            if (text == null) return false;
            try
            {
                lock (_lock)
                {
                    if (string.Equals(text, _lastLoadedText, StringComparison.Ordinal))
                        return false;
                    if (string.Equals(text, _lastFailedText, StringComparison.Ordinal))
                        return false;
                }

                object parsed;
                if (!CesiumJson.TryDeserialize(text, out parsed))
                {
                    lock (_lock) { _lastFailedText = text; }
                    SdkLog.Warn(ModId, "外部修改的 config.json 解析失败, 保留当前配置不变");
                    return false;
                }

                var map = parsed as Dictionary<string, object>;
                if (map == null)
                {
                    lock (_lock) { _lastFailedText = text; }
                    SdkLog.Warn(ModId, "外部修改的 config.json 顶层不是 JSON 对象, 忽略");
                    return false;
                }

                lock (_lock)
                {
                    _data = map;
                    _dirty = false;
                    _lastLoadedText = text;
                    _lastFailedText = null;
                    _revision++;
                }

                SdkLog.Info(ModId, "已热重载配置: " + Path + " (版本 " + _revision + ", " + map.Count + " 项)");
                InvokeChanged();
                return true;
            }
            catch (Exception e)
            {
                SdkLog.Warn(ModId, "热重载检查异常: " + e.Message);
                return false;
            }
        }

        /// <summary>轮询已缓存的全部配置, 热重载有变更的配置。</summary>
        public static void PollAllChanged()
        {
            ModConfig[] configs;
            lock (_cacheLock)
            {
                if (_cache.Count == 0) return;
                configs = new ModConfig[_cache.Count];
                _cache.Values.CopyTo(configs, 0);
            }

            for (int i = 0; i < configs.Length; i++)
            {
                try { configs[i].ReloadIfChanged(); }
                catch { }
            }
        }

        /// <summary>导出当前配置为格式化 JSON 文本（业务键在前，_comments 在末尾）。</summary>
        public string ExportJson()
        {
            lock (_lock)
            {
                object comments;
                if (_data.TryGetValue(CommentsKey, out comments) && _data.Count > 1)
                {
                    // 说明放文件末尾: 用户打开 config.json 时先看到可编辑的值。
                    var ordered = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (var pair in _data)
                    {
                        if (string.Equals(pair.Key, CommentsKey, StringComparison.Ordinal)) continue;
                        ordered[pair.Key] = pair.Value;
                    }
                    ordered[CommentsKey] = comments;
                    return CesiumJson.SerializePretty(ordered);
                }
                return CesiumJson.SerializePretty(_data);
            }
        }

        /// <summary>保存到磁盘; 返回是否成功。</summary>
        public bool Save()
        {
            try
            {
                if (string.IsNullOrEmpty(Path)) return false;

                string json = ExportJson();

                // 串行化落盘并使用线程唯一临时文件名，避免并发 Save 撞同一个 .tmp 文件
                lock (_ioLock)
                {
                    string dir = System.IO.Path.GetDirectoryName(Path);
                    if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);

                    string tmp = Path + ".tmp." + System.Threading.Thread.CurrentThread.ManagedThreadId;
                    File.WriteAllText(tmp, json);
                    if (File.Exists(Path)) File.Delete(Path);
                    File.Move(tmp, Path);
                }

                lock (_lock)
                {
                    _dirty = false;
                    _lastLoadedText = json;
                    _lastFailedText = null;
                    _revision++;
                }
                SdkLog.Debug(ModId, "已保存配置: " + Path);
                return true;
            }
            catch (Exception e)
            {
                SdkLog.Error(ModId, "保存配置失败: " + e.Message);
                return false;
            }
        }

        /// <summary>有修改时才保存。</summary>
        public bool SaveIfDirty()
        {
            if (!IsDirty) return true;
            return Save();
        }

        /// <summary>
        /// 从外部编辑界面（如游戏内模组设置）批量写入标量/配置项：
        /// 立即更新内存、递增 Revision、同步触发 <see cref="Changed"/>，并在要求持久化时优先保留注释原地落盘，
        /// 同时同步 <c>_lastLoadedText</c> 避免后台轮询重复触发重载。
        /// </summary>
        public ConfigApplyOutcome ApplyExternalValues(
            IReadOnlyDictionary<string, object> updates,
            bool persist = true,
            bool invokeChanged = true)
        {
            if (updates == null || updates.Count == 0) return ConfigApplyOutcome.Failed;

            var accepted = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var pair in updates)
            {
                if (string.IsNullOrEmpty(pair.Key) || string.Equals(pair.Key, CommentsKey, StringComparison.Ordinal))
                    continue;
                accepted[pair.Key] = NormalizeValue(pair.Value);
            }
            if (accepted.Count == 0) return ConfigApplyOutcome.Failed;

            lock (_lock)
            {
                foreach (var pair in accepted)
                {
                    _data[pair.Key] = pair.Value;
                }
                _revision++;
                _dirty = !persist;
            }

            ConfigApplyOutcome outcome = ConfigApplyOutcome.AppliedAndSaved;
            if (persist)
            {
                if (!TryPersistPatchedOrSave(accepted))
                {
                    outcome = ConfigApplyOutcome.AppliedMemoryOnly;
                }
            }

            if (invokeChanged)
            {
                InvokeChanged();
            }

            return outcome;
        }

        /// <summary>外部编辑界面修改单个配置项的便捷入口。</summary>
        public ConfigApplyOutcome ApplyExternalValue(string key, object value, bool persist = true, bool invokeChanged = true)
        {
            if (string.IsNullOrEmpty(key) || string.Equals(key, CommentsKey, StringComparison.Ordinal))
                return ConfigApplyOutcome.Failed;

            var single = new Dictionary<string, object>(1, StringComparer.Ordinal)
            {
                { key, value }
            };
            return ApplyExternalValues(single, persist, invokeChanged);
        }

        private bool TryPersistPatchedOrSave(Dictionary<string, object> updates)
        {
            try
            {
                if (string.IsNullOrEmpty(Path)) return false;

                lock (_ioLock)
                {
                    if (File.Exists(Path))
                    {
                        string raw = File.ReadAllText(Path);
                        string patched;
                        if (JsonScalarPatcher.TryPatchTopLevelScalars(raw, updates, out patched)
                            && WriteTextWithFallback(Path, patched))
                        {
                            lock (_lock)
                            {
                                _dirty = false;
                                _lastLoadedText = patched;
                                _lastFailedText = null;
                            }
                            return true;
                        }
                    }

                    string json = ExportJson();
                    if (WriteTextWithFallback(Path, json))
                    {
                        lock (_lock)
                        {
                            _dirty = false;
                            _lastLoadedText = json;
                            _lastFailedText = null;
                        }
                        return true;
                    }
                    return false;
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn(ModId, "实时保存配置失败（保留本局内存修改）: " + e.Message);
                return false;
            }
        }

        private static bool WriteTextWithFallback(string path, string content)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string tmp = path + ".tmp." + System.Threading.Thread.CurrentThread.ManagedThreadId;
                try
                {
                    File.WriteAllText(tmp, content);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    return true;
                }
                catch
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    // 安卓 2750 ext_data_rw 目录可能禁止新建/重命名文件但允许覆写已有文件，回退直接写入
                    File.WriteAllText(path, content);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static object NormalizeValue(object value)
        {
            if (value == null) return null;
            if (value is Enum) return value.ToString();
            if (value is bool || value is string || value is int || value is long ||
                value is float || value is double || value is decimal ||
                value is byte || value is sbyte || value is short || value is ushort ||
                value is uint || value is ulong)
            {
                return value;
            }
            return CesiumJson.ToDictionary(new Wrapper<object> { Value = value })["Value"];
        }

        private void TryBackup()
        {
            try
            {
                if (string.IsNullOrEmpty(Path) || !File.Exists(Path)) return;
                string bak = Path + ".bak";
                if (File.Exists(bak)) File.Delete(bak);
                File.Move(Path, bak);
            }
            catch { }
        }

        /// <summary>用于把任意值规整成 JSON 节点的小包装。</summary>
        private sealed class Wrapper<TValue>
        {
            public TValue Value;
        }

        /// <summary>诊断用文本。</summary>
        public override string ToString()
        {
            return "ModConfig[" + ModId + "] " + Count + " 项" + (IsDirty ? " (未保存)" : "") +
                   (string.IsNullOrEmpty(Path) ? "" : " @" + Path);
        }

        internal static string FormatInvariant(double v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
