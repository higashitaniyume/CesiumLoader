using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using CesiumLoader.SDK.Cameras;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Engine;
using CesiumLoader.SDK.Internals;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 加载界面走路小人的「角色 × 皮肤」候选池与抽签。
    ///
    /// 数据来源与口径(2026-11 实测):
    ///   - <c>Skin.bin</c> 的每个皮肤行有一个字段 13 存着角色资源基名, 形如
    ///     <c>Hero107</c> / <c>Hero107_04</c> / <c>Hero107_Max</c>(<c>_sfw</c> 变体存的是同名的另一个字段);
    ///   - 走路动画是**独立的 Addressable key**: <c>&lt;基名&gt;_Walk_PC</c>(移动端 <c>_Walk_Mobile</c>);
    ///   - 实测本机 PC catalog: 140 个皮肤基名 → 139 个走路 key, 唯一缺的是 <c>Hero307</c>(怪物);
    ///     反向也成立(catalog 里的 139 个走路 key 全部来自 Skin.bin)。
    /// 所以候选池 = 皮肤基名 ∩ 真实存在的走路 key, 不做任何猜测拼名。
    ///
    /// 池子的来源有两级:
    ///   1. 优先读游戏配表(StaticConfigure.Skin / Character), 主线程一次;
    ///   2. 配表未就绪时后台解析 Addressables 的 catalog 缓存(不碰 Unity API, 可在线程池里跑),
    ///      成功后写入 <c>&lt;加载器目录&gt;\boot-mascot-pool.json</c> 缓存, 下次启动直接用。
    /// </summary>
    internal static class BootMascotPool
    {
        internal const string PoolCacheFileName = "boot-mascot-pool.json";

        /// <summary>官方默认角色(雪地精灵·恋 的走路动画), 也是所有抽签失败时的兜底。</summary>
        internal const string DefaultMascotKey = "Hero107_04_Walk_PC";

        internal sealed class Candidate
        {
            public string Key;
            public int HeroId;
            public string SkinName;
        }

        private static readonly object _sync = new object();
        private static List<Candidate> _pool;
        private static int _resolving;
        private static int _awaitingRuntimeFallback;
        private static int _warnedResolveFailure;
        private static volatile string _cachedPersistentDataPath;

        /// <summary>当前池子(可能为空, 也可能仍在后台解析)。</summary>
        internal static List<Candidate> Current
        {
            get { lock (_sync) { return _pool; } }
        }

        /// <summary>池子的玩家可读描述(日志/诊断用)。</summary>
        internal static string Describe()
        {
            lock (_sync)
            {
                return _pool == null ? "未就绪" : (_pool.Count + " 项");
            }
        }

        /// <summary>池子是否还在等主线程兜底解析(由加载界面在主线程调用 <see cref="UseRuntimePool"/>)。</summary>
        internal static bool AwaitingRuntimeFallback
        {
            get { lock (_sync) { return _awaitingRuntimeFallback != 0 && _pool == null; } }
        }

        /// <summary>
        /// 主线程兜底: 用游戏自己的地址解析器(Addressables.ResourceLocators / get_Keys)
        /// 列出真实存在的走路 key。catalog 缓存不可用时由加载界面在主线程调用一次。
        /// 解析不出来就保持空池, 抽签会回退官方默认角色; 不会抛给调用方。
        /// </summary>
        internal static void UseRuntimePool()
        {
            lock (_sync)
            {
                if (_pool != null || _awaitingRuntimeFallback == 0) return;
                _awaitingRuntimeFallback = 0;
            }

            try
            {
                var keys = CollectRuntimeWalkKeys();
                if (keys == null || keys.Count == 0)
                {
                    WarnOnce("角色动画候选池不可用(游戏地址解析器也拿不到走路动画), 已回退官方默认角色");
                    return;
                }

                var pool = new List<Candidate>(keys.Count);
                for (int i = 0; i < keys.Count; i++)
                {
                    string key = keys[i];
                    if (string.IsNullOrEmpty(key)) continue;
                    pool.Add(new Candidate { Key = key, HeroId = ParseHeroId(key), SkinName = key });
                }
                pool.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));

                lock (_sync) { _pool = pool; }
                WriteCache(pool);
            }
            catch (Exception e)
            {
                WarnOnce("角色动画候选池运行时解析失败: " + e.Message);
            }
        }

        /// <summary>
        /// 通过 Addressables 的 locator 键表枚举走路 key(反射, 全程 try/catch)。
        /// 地址键表在 Addressables.InitializeAsync 完成后才可靠, 所以只调用一次、拿不到就走默认角色。
        /// </summary>
        private static List<string> CollectRuntimeWalkKeys()
        {
            var result = new List<string>();
            string suffix = MobilePlatform.IsMobile ? "_Walk_Mobile" : "_Walk_PC";

            Type addressablesType = FindType("UnityEngine.AddressableAssets.Addressables");
            if (addressablesType == null) return result;

            object locatorsValue = null;
            var locatorsProp = RuntimeAssemblyService.FindProperty(addressablesType, "ResourceLocators");
            if (locatorsProp != null)
            {
                try { locatorsValue = locatorsProp.GetValue(null, null); }
                catch { }
            }

            if (locatorsValue is System.Collections.IEnumerable locators)
            {
                foreach (object locator in locators)
                {
                    object keysValue = ReadMember(locator, "Keys");
                    var keys = keysValue as System.Collections.IEnumerable;
                    if (keys == null) continue;
                    foreach (object raw in keys)
                    {
                        string key = raw as string;
                        if (string.IsNullOrEmpty(key) || key.Length <= suffix.Length) continue;
                        if (!key.EndsWith(suffix, StringComparison.Ordinal)) continue;
                        if (!key.StartsWith("Hero", StringComparison.Ordinal)) continue;
                        result.Add(key);
                    }
                }
            }

            if (result.Count == 0) return result;

            // 去重
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<string>(result.Count);
            for (int i = 0; i < result.Count; i++)
            {
                if (seen.Add(result[i])) unique.Add(result[i]);
            }
            return unique;
        }

        /// <summary>
        /// 启动一次池子解析(幂等)。配表可用时在主线程同步解析完成;
        /// 否则先读缓存文件, 再在后台解析 catalog。任何失败都只记一次 Warn, 绝不影响启动。
        /// </summary>
        internal static void Ensure()
        {
            lock (_sync)
            {
                if (_pool != null || _resolving != 0) return;
                _resolving = 1;
            }

            bool done = false;
            try { done = TryResolveFromConfigTables(); }
            catch { }

            if (done)
            {
                lock (_sync) { _resolving = 0; }
                return;
            }

            List<Candidate> cached = null;
            try { cached = TryReadCache(); }
            catch { }

            if (cached != null && cached.Count > 0)
            {
                lock (_sync) { _pool = cached; _resolving = 0; }
                return;
            }

            // 在启动后台线程前于调用线程（主线程）预先捕获 persistentDataPath，避免后台线程跨线程调用 Unity ECall。
            if (string.IsNullOrEmpty(_cachedPersistentDataPath))
            {
                try { _cachedPersistentDataPath = UnityCall.PersistentDataPath(); }
                catch { }
            }

            try
            {
                var worker = new Thread(ResolveInBackground);
                worker.IsBackground = true;
                worker.Name = "CesiumBootMascotPool";
                worker.Start();
            }
            catch (Exception e)
            {
                lock (_sync) { _resolving = 0; }
                WarnOnce("角色动画候选池解析启动失败: " + e.Message);
            }
        }

        [ThreadStatic]
        private static System.Random _rng;

        /// <summary>
        /// 取一个 [0, maxExclusive) 的随机数。
        /// 不用 <c>UnityEngine.Random</c>: 它是 ECall, 在离线单测/非 Unity 宿主里会抛
        /// <c>SecurityException</c>, 而且我们这里也不需要 Unity 的全局种子控制。
        /// </summary>
        internal static int NextIndex(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;

            System.Random rng = _rng;
            if (rng == null)
            {
                rng = new System.Random(unchecked(Environment.TickCount * 397 ^ Guid.NewGuid().GetHashCode()));
                _rng = rng;
            }
            return rng.Next(maxExclusive);
        }

        /// <summary>
        /// 抽一个候选。avoidCount &gt; 0 时避开最近抽到过的角色(最多重抽 8 次)。
        /// 池子为空时返回 <see cref="DefaultMascotKey"/>。
        /// </summary>
        internal static string Pick(string avoidRecentSerialized, int avoidCount)
        {
            List<Candidate> pool = Current;
            if (pool == null || pool.Count == 0) return DefaultMascotKey;

            var recent = ParseRecent(avoidRecentSerialized);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int index = NextIndex(pool.Count);
                Candidate picked = pool[index];
                if (picked == null || string.IsNullOrEmpty(picked.Key)) continue;
                if (avoidCount <= 0 || recent.Count == 0) return picked.Key;

                bool blocked = false;
                int limit = Math.Min(avoidCount, recent.Count);
                for (int i = recent.Count - limit; i < recent.Count; i++)
                {
                    if (string.Equals(recent[i], picked.Key, StringComparison.Ordinal)) { blocked = true; break; }
                }
                if (!blocked) return picked.Key;
            }

            int fallback = NextIndex(pool.Count);
            return pool[fallback] != null ? pool[fallback].Key : DefaultMascotKey;
        }

        /// <summary>按角色号取一个固定候选(配置里只写了角色号时的便利入口)。</summary>
        internal static string PickForHero(int heroId)
        {
            List<Candidate> pool = Current;
            if (pool == null) return null;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].HeroId == heroId) return pool[i].Key;
            }
            return null;
        }

        internal static List<string> ParseRecent(string serialized)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(serialized)) return result;
            string[] parts = serialized.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                string key = parts[i] == null ? null : parts[i].Trim();
                if (!string.IsNullOrEmpty(key)) result.Add(key);
            }
            return result;
        }

        internal static string SerializeRecent(List<string> recent)
        {
            if (recent == null || recent.Count == 0) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < recent.Count; i++)
            {
                if (string.IsNullOrEmpty(recent[i])) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(recent[i]);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        /// <summary>测试钩子: 直接注入池子(跳过磁盘与配表)。</summary>
        internal static void SetPoolForTesting(List<string> walkKeys)
        {
            var pool = new List<Candidate>();
            if (walkKeys != null)
            {
                for (int i = 0; i < walkKeys.Count; i++)
                {
                    string key = walkKeys[i];
                    if (string.IsNullOrEmpty(key)) continue;
                    pool.Add(new Candidate { Key = key, HeroId = ParseHeroId(key), SkinName = key });
                }
            }
            lock (_sync)
            {
                _pool = pool;
                _resolving = 0;
            }
        }

        internal static void ResetForTesting()
        {
            lock (_sync)
            {
                _pool = null;
                _resolving = 0;
                _awaitingRuntimeFallback = 0;
                _warnedResolveFailure = 0;
            }
        }

        // =====================================================================
        // 解析: 配表
        // =====================================================================

        private static bool TryResolveFromConfigTables()
        {
            // 只读游戏已建好的配置单例, 绝不触发懒构造(启动早期会造出游戏不认识的半成品)
            Type staticConfigure = FindType("StaticConfigure");
            if (staticConfigure == null) return false;

            object skin = ReadStaticMember(staticConfigure, "Skin");
            if (skin == null) return false;

            // 皮肤行里能当「角色资源基名」用的字段:
            //   CharacterLabel   (field 13) 形如 Hero107_04 / Hero107_Max —— 就是走路动画 key 的前缀
            //                                 (实测 Skin.bin 里 139 个基名全在这个字段)
            //   Character        (field 7)  皮肤立绘的 **UI 图名**(UT_Hero_Card_107_04), 不是资源基名
            // 两个都试, 但只认符合 Hero<数字>[_<皮肤>|_Max] 形状的值, UI 图名会被 IsHeroBaseName 挡掉。
            string[] baseNameFields = { "CharacterLabel", "Character" };

            var found = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
            object standingDict = ReadMember(skin, "StandingPaintingDict");
            var groups = standingDict as System.Collections.IEnumerable;
            if (groups == null) return false;

            foreach (object pair in groups)
            {
                object group = ReadMember(pair, "Value");
                object items = ReadMember(group, "SkinStandingPaintingConfigureItems");
                var list = items as System.Collections.IEnumerable;
                if (list == null) continue;

                foreach (object item in list)
                {
                    string baseName = null;
                    for (int i = 0; i < baseNameFields.Length && baseName == null; i++)
                    {
                        string value = ReadMember(item, baseNameFields[i]) as string;
                        if (!string.IsNullOrEmpty(value) && value.StartsWith("Hero", StringComparison.Ordinal))
                            baseName = value;
                    }
                    if (string.IsNullOrEmpty(baseName) || !IsHeroBaseName(baseName)) continue;

                    var candidate = new Candidate
                    {
                        Key = baseName + WalkSuffix,
                        SkinName = baseName
                    };
                    candidate.HeroId = ParseHeroId(baseName);
                    found[baseName] = candidate;
                }
            }

            if (found.Count == 0) return false;

            // 配表给的是「角色皮肤基名」, 还要确认这个走路动画真的在 Addressables 里。
            // 权威答案是 catalog 缓存; 没有缓存时先用配表结果(运行期加载失败会换下一个候选)。
            List<Candidate> cached = TryReadCache();
            var verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (cached != null)
            {
                for (int i = 0; i < cached.Count; i++)
                {
                    if (cached[i] != null && !string.IsNullOrEmpty(cached[i].Key)) verified.Add(cached[i].Key);
                }
            }

            var pool = new List<Candidate>();
            foreach (var pair in found)
            {
                Candidate candidate = pair.Value;
                if (verified.Count > 0 && !verified.Contains(candidate.Key)) continue;
                pool.Add(candidate);
            }

            if (pool.Count == 0) return false;

            pool.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            lock (_sync) { _pool = pool; _resolving = 0; }

            if (verified.Count == 0)
            {
                // 还没被 catalog 校验过: 后台补一次校验(失败也只是不写缓存)
                try
                {
                    var worker = new Thread(() =>
                    {
                        try { VerifyAgainstCatalog(pool); }
                        catch { }
                    });
                    worker.IsBackground = true;
                    worker.Name = "CesiumBootMascotVerify";
                    worker.Start();
                }
                catch { }
            }
            return true;
        }

        /// <summary>
        /// 皮肤表里的资源基名形如 <c>Hero107</c> / <c>Hero107_04</c> / <c>Hero107_Max</c>;
        /// 排除 <c>Hero_Card_107</c> 这类 UI 图名(下划线后紧跟字母且不是 Max)。
        /// </summary>
        private static bool IsHeroBaseName(string value)
        {
            int length = value.Length;
            if (length <= 4) return false;

            int index = 4;   // 跳过 "Hero"
            int digits = 0;
            while (index < length && char.IsDigit(value[index])) { index++; digits++; }
            if (digits < 2) return false;
            if (index == length) return true;                       // Hero107

            if (value[index] == '_')
            {
                index++;
                if (index == length) return false;
                if (string.Compare(value, index, "Max", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
                    return index + 3 == length;
                int skinIndex = 0;
                while (index < length && char.IsDigit(value[index])) { index++; skinIndex++; }
                if (skinIndex < 2) return false;
                return index == length;                              // Hero107_04 / Hero107_Max
            }
            return false;
        }

        private static string WalkSuffix
        {
            get { return MobilePlatform.IsMobile ? "_Walk_Mobile" : "_Walk_PC"; }
        }

        /// <summary>测试钩子: 暴露皮肤表基名判定。</summary>
        internal static bool IsHeroBaseNameForTesting(string value) => IsHeroBaseName(value);

        private static Type FindType(string fullName)
        {
            try
            {
                return RuntimeAssemblyService.FindType(fullName);
            }
            catch { return null; }
        }

        private static object ReadStaticMember(Type type, string name)
        {
            try
            {
                var prop = RuntimeAssemblyService.FindProperty(type, name);
                if (prop != null && prop.GetIndexParameters().Length == 0) return prop.GetValue(null, null);
                var field = type.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                return field != null ? field.GetValue(null) : null;
            }
            catch { return null; }
        }

        private static object ReadMember(object target, string name)
        {
            if (target == null) return null;
            try
            {
                var prop = RuntimeAssemblyService.FindProperty(target.GetType(), name);
                if (prop != null) return prop.GetValue(target, null);
                var field = target.GetType().GetField(name,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                return field != null ? field.GetValue(target) : null;
            }
            catch { return null; }
        }

        // =====================================================================
        // 解析: catalog 缓存(后台线程, 不触碰 Unity API)
        // =====================================================================

        private static void ResolveInBackground()
        {
            if (CesiumLoader.SDK.Mods.ModHost.IsQuitting)
            {
                lock (_sync) { _resolving = 0; }
                return;
            }
            try
            {
                string catalogPath = ResolveCatalogPath();
                List<Candidate> fromCatalog = string.IsNullOrEmpty(catalogPath) ? null : ParseCatalogFile(catalogPath);
                if (fromCatalog != null && fromCatalog.Count > 0)
                {
                    lock (_sync) { _pool = fromCatalog; _resolving = 0; }
                    WriteCache(fromCatalog);
                    return;
                }

                // catalog 缓存没找到 / 解析不出 key 时的兜底: 用游戏自己的地址解析器列出真实存在的
                // 走路 key(只能主线程读游戏配表, 由加载界面构建后的第一帧在主线程触发, 见 UseRuntimePool)。
                lock (_sync) { _resolving = 0; _awaitingRuntimeFallback = 1; }
                WarnOnce(fromCatalog == null
                    ? "未找到 Addressables catalog 缓存, 角色动画池改用游戏配表解析"
                    : "Addressables catalog 里没有可用的角色走路动画, 角色动画池改用游戏配表解析");
            }
            catch (Exception e)
            {
                lock (_sync) { _resolving = 0; _awaitingRuntimeFallback = 1; }
                WarnOnce("角色动画候选池解析失败: " + e.Message);
            }
        }

        private static void VerifyAgainstCatalog(List<Candidate> pool)
        {
            string catalogPath = ResolveCatalogPath();
            if (string.IsNullOrEmpty(catalogPath)) return;

            var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Candidate> parsed = ParseCatalogFile(catalogPath);
            if (parsed != null)
            {
                for (int i = 0; i < parsed.Count; i++)
                {
                    if (parsed[i] != null && !string.IsNullOrEmpty(parsed[i].Key)) available.Add(parsed[i].Key);
                }
            }
            if (available.Count == 0) return;

            var kept = new List<Candidate>();
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] != null && available.Contains(pool[i].Key)) kept.Add(pool[i]);
            }
            if (kept.Count == 0) return;

            lock (_sync) { _pool = kept; }
            WriteCache(kept);
        }

        /// <summary>
        /// 找到 Addressables 的 catalog JSON。
        ///
        /// 桌面端布局是 <c>%USERPROFILE%\AppData\LocalLow\&lt;公司&gt;\&lt;产品&gt;\com.unity.addressables\</c>,
        /// 产品名形如 <c>AstralParty_CN</c> / <c>AstralParty_INT</c>(注意**公司那层不含 "Astral"**,
        /// 所以只能在产品那层匹配)。多开 profile 在 <c>&lt;产品&gt;_profiles\&lt;名&gt;</c> 下。
        /// 移动端在 <c>Application.persistentDataPath</c> 下。
        /// </summary>
        private static string ResolveCatalogPath()
        {
            var roots = new List<string>();

            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(appData))
                {
                    string localLow = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(appData.TrimEnd('\\', '/')) ?? appData, "LocalLow");

                    if (System.IO.Directory.Exists(localLow))
                    {
                        foreach (string companyDir in SafeDirectories(localLow))
                        {
                            // 两层: 公司 -> 产品。公司层不参与匹配(常见公司名是 feimo)。
                            foreach (string productDir in SafeDirectories(companyDir))
                            {
                                string productName = System.IO.Path.GetFileName(productDir);
                                if (!IsAstralProduct(productName)) continue;

                                CollectCatalogCandidates(productDir, roots);

                                // AstralParty_CN_profiles\<名> 里是各自完整的 LocalLow 布局
                                if (productName.EndsWith("_profiles", StringComparison.OrdinalIgnoreCase))
                                {
                                    foreach (string profileDir in SafeDirectories(productDir))
                                    {
                                        CollectCatalogCandidates(profileDir, roots);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                string dataPath = _cachedPersistentDataPath;
                if (!string.IsNullOrEmpty(dataPath))
                {
                    CollectCatalogCandidates(dataPath, roots);
                    foreach (string child in SafeDirectories(dataPath))
                    {
                        CollectCatalogCandidates(child, roots);
                    }
                }
            }
            catch { }

            if (roots.Count == 0) return null;

            // 多个 profile 时优先「目录名里带 CN、且修改时间最新」的那份
            roots.Sort(StringComparer.Ordinal);
            string best = roots[roots.Count - 1];
            for (int i = 0; i < roots.Count; i++)
            {
                if (roots[i].IndexOf("AstralParty_CN", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    best = roots[i];
                }
            }
            return best;
        }

        /// <summary>产品目录名是不是本游戏（<c>AstralParty_CN</c>、<c>AstralParty_INT</c>、<c>*_profiles</c>）。</summary>
        private static bool IsAstralProduct(string directoryName)
        {
            if (string.IsNullOrEmpty(directoryName)) return false;
            return directoryName.StartsWith("AstralParty", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>测试钩子: 暴露 <see cref="IsAstralProduct"/>。</summary>
        internal static bool IsAstralProductForTesting(string directoryName) => IsAstralProduct(directoryName);

        private static IEnumerable<string> SafeDirectories(string path)
        {
            try { return System.IO.Directory.GetDirectories(path); }
            catch { return new string[0]; }
        }

        private static void CollectCatalogCandidates(string root, List<string> results)
        {
            try
            {
                string dir = System.IO.Path.Combine(root, "com.unity.addressables");
                if (!System.IO.Directory.Exists(dir)) return;
                foreach (string file in System.IO.Directory.GetFiles(dir, "catalog_*.json"))
                {
                    results.Add(file);
                }
            }
            catch { }
        }

        /// <summary>解析 catalog: m_KeyDataString 是 base64(UTF-8, \0 分隔) 的完整 key 表。</summary>
        internal static List<Candidate> ParseCatalogFile(string path)
        {
            string json;
            try { json = System.IO.File.ReadAllText(path); }
            catch { return null; }

            string encoded = ExtractJsonString(json, "m_KeyDataString");
            if (string.IsNullOrEmpty(encoded)) return null;

            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); }
            catch { return null; }

            string text = Encoding.UTF8.GetString(bytes);
            string[] keys = text.Split('\0');

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pool = new List<Candidate>();
            string suffix = MobilePlatform.IsMobile ? "_Walk_Mobile" : "_Walk_PC";

            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                if (string.IsNullOrEmpty(key) || key.Length <= suffix.Length) continue;
                if (!key.EndsWith(suffix, StringComparison.Ordinal)) continue;
                if (!key.StartsWith("Hero", StringComparison.Ordinal)) continue;
                if (!seen.Add(key)) continue;

                pool.Add(new Candidate
                {
                    Key = key,
                    HeroId = ParseHeroId(key),
                    SkinName = key.Substring(0, key.Length - suffix.Length)
                });
            }

            pool.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return pool;
        }

        private static string ExtractJsonString(string json, string key)
        {
            int index = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (index < 0) return null;

            int colon = json.IndexOf(':', index);
            if (colon < 0) return null;

            int start = json.IndexOf('"', colon);
            if (start < 0) return null;

            int end = start + 1;
            while (end < json.Length)
            {
                char c = json[end];
                if (c == '\\') { end += 2; continue; }
                if (c == '"') break;
                end++;
            }
            if (end >= json.Length) return null;
            return json.Substring(start + 1, end - start - 1);
        }

        private static int ParseHeroId(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            int index = key.IndexOf('_');
            string numeric = index > 0 ? key.Substring(0, index) : key;
            if (numeric.StartsWith("Hero", StringComparison.Ordinal)) numeric = numeric.Substring(4);

            int value;
            if (int.TryParse(numeric, out value)) return value;
            return 0;
        }

        // =====================================================================
        // 池子缓存
        // =====================================================================

        private static List<Candidate> TryReadCache()
        {
            try
            {
                string path = CachePath();
                if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return null;

                string json = System.IO.File.ReadAllText(path);
                var map = CesiumJson.Deserialize(json) as IDictionary<string, object>;
                if (map == null) return null;

                var list = CesiumJson.GetList<object>(map, "keys");
                var pool = new List<Candidate>();
                for (int i = 0; i < list.Count; i++)
                {
                    string key = list[i] as string;
                    if (string.IsNullOrEmpty(key)) continue;
                    pool.Add(new Candidate { Key = key, HeroId = ParseHeroId(key), SkinName = key });
                }
                return pool.Count > 0 ? pool : null;
            }
            catch { return null; }
        }

        private static void WriteCache(List<Candidate> pool)
        {
            try
            {
                string path = CachePath();
                if (string.IsNullOrEmpty(path) || pool == null || pool.Count == 0) return;

                var keys = new List<object>(pool.Count);
                for (int i = 0; i < pool.Count; i++) keys.Add(pool[i].Key);

                var map = new Dictionary<string, object>
                {
                    ["version"] = 1,
                    ["suffix"] = WalkSuffix,
                    ["keys"] = keys
                };

                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);

                string tmp = path + ".tmp";
                System.IO.File.WriteAllText(tmp, CesiumJson.Serialize(map));
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                System.IO.File.Move(tmp, path);
            }
            catch { }
        }

        private static string CachePath()
        {
            try
            {
                string dir = CesiumLoader.SDK.IO.Path.LoaderDirectory;
                if (string.IsNullOrEmpty(dir)) return null;
                return System.IO.Path.Combine(dir, PoolCacheFileName);
            }
            catch { return null; }
        }

        private static void WarnOnce(string message)
        {
            if (Interlocked.CompareExchange(ref _warnedResolveFailure, 1, 0) != 0) return;
            try { SdkLog.Warn("BOOTUI", message); } catch { }
        }
    }
}
