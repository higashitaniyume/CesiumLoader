using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;

namespace FontMod
{
    internal sealed class ResolvedFontFile
    {
        internal string FilePath;
        internal int FaceIndex;
        internal string MatchedBy;
        internal bool ExplicitPath;
    }

    /// <summary>
    /// 把配置里的本地字体路径或系统/用户字体名解析为磁盘上的 .ttf / .otf / .ttc 路径与 faceIndex，
    /// 同时提供用户目录（%LOCALAPPDATA%\Microsoft\Windows\Fonts）家族名枚举，用于导出完整的 Toys 字体清单。
    /// </summary>
    internal static class FontFileResolver
    {
        internal sealed class FontFaceRecord
        {
            public FontFaceRecord() { }

            public string FilePath;
            public int FaceIndex;
            public List<string> Names;
            public List<string> RawFamilyNames;
            public List<string> Styles;
        }

        private static readonly string[] StyleSuffixes =
        {
            "ExtraLight", "ExtraBold", "DemiBold", "SemiBold", "UltraLight", "UltraBold",
            "Regular", "Normal", "Medium", "Light", "Bold", "Thin", "Black", "Heavy", "Italic", "Oblique",
            "细体", "常规", "中等", "粗体", "特粗", "极细"
        };

        internal sealed class FontFileCache
        {
            private sealed class Entry
            {
                public Entry() { }

                // JSON 数值读取会损失 Int64 精度，文件时间戳以字符串保存。
                public string LastWriteTicks;
                public List<FontFaceRecord> Faces;
            }

            private readonly Func<string, long> _readLastWriteTicks;
            private readonly Action<string, string> _writeIndex;
            private readonly object _lock = new object();
            private readonly Dictionary<string, Entry> _entries =
                new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

            internal FontFileCache(Func<string, long> readLastWriteTicks = null, Action<string, string> writeIndex = null)
            {
                _readLastWriteTicks = readLastWriteTicks ?? (path => AndroidFontCache.LastModified(new AndroidFontJava(), path));
                _writeIndex = writeIndex ?? ((path, text) => AndroidFontCache.WriteText(new AndroidFontJava(), path, text));
            }

            internal List<FontFaceRecord> Read(string path, out bool reused)
            {
                long lastWriteTicks = GetLastWriteTicks(path);
                string stamp = lastWriteTicks.ToString();
                if (lastWriteTicks != 0)
                {
                    lock (_lock)
                    {
                        Entry cached;
                        if (_entries.TryGetValue(path, out cached) && cached.LastWriteTicks == stamp)
                        {
                            reused = true;
                            return cached.Faces;
                        }
                    }
                }

                // 读盘和解析都在锁外。预加载未读完时，调用方仍可直接读取当前文件。
                var faces = new List<FontFaceRecord>();
                ParseFontFile(path, faces);

                if (lastWriteTicks != 0 && lastWriteTicks == GetLastWriteTicks(path))
                {
                    lock (_lock)
                    {
                        _entries[path] = new Entry { LastWriteTicks = stamp, Faces = faces };
                    }
                }

                reused = false;
                return faces;
            }

            internal int Restore(string path)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return 0;

                string text = Encoding.UTF8.GetString(File.ReadAllBytes(path));
                if (text.Length > 8 * 1024 * 1024) return 0;
                var snapshot = CesiumJson.Deserialize<Dictionary<string, Entry>>(text);
                if (snapshot == null) return 0;

                int restored = 0;
                lock (_lock)
                {
                    foreach (var pair in snapshot)
                    {
                        Entry entry = pair.Value;
                        if (entry == null || entry.Faces == null || string.IsNullOrEmpty(entry.LastWriteTicks) ||
                            _entries.ContainsKey(pair.Key)) continue;

                        bool valid = true;
                        foreach (FontFaceRecord face in entry.Faces)
                        {
                            if (face != null && face.FilePath == pair.Key && face.FaceIndex >= 0 &&
                                face.FaceIndex < 64 && face.Names != null && face.RawFamilyNames != null &&
                                face.Styles != null) continue;
                            valid = false;
                            break;
                        }
                        if (!valid) continue;

                        _entries.Add(pair.Key, entry);
                        restored++;
                    }
                }
                return restored;
            }

            internal void Save(string path, IEnumerable<string> files)
            {
                if (string.IsNullOrEmpty(path)) return;

                var snapshot = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
                lock (_lock)
                {
                    foreach (string file in files)
                    {
                        Entry entry;
                        if (_entries.TryGetValue(file, out entry)) snapshot.Add(file, entry);
                    }
                }
                if (snapshot.Count == 0) return;

                _writeIndex(path, CesiumJson.Serialize(snapshot));
            }

            private long GetLastWriteTicks(string path)
            {
                try { return _readLastWriteTicks(path); }
                catch { return 0; }
            }
        }

        private static readonly FontFileCache FontFiles = new FontFileCache();
        private static int _preloadStarted;
        private static string _cacheFile;
        private static List<FontFaceRecord> _cachedRecords;

        // 后台预加载线程已解析好的字面结果与文件清单。主线程建索引时若路径全都覆盖到，
        // 直接接管这批结果即可，不必再对同一批文件逐个取文件时间戳（576 次 stat ≈ 200ms+）。
        private static readonly object _preloadLock = new object();
        private static List<FontFaceRecord> _preloadRecords;
        private static HashSet<string> _preloadPaths;

        internal static void StartLocalFontPreload(bool includeSystemFonts, string cacheFile, ModLogger log)
        {
            if (Interlocked.Exchange(ref _preloadStarted, 1) != 0) return;

            _cacheFile = cacheFile;

            try
            {
                var worker = new Thread(() => PreloadLocalFonts(includeSystemFonts, cacheFile, log));
                worker.IsBackground = true;
                worker.Start();
            }
            catch (Exception ex)
            {
                if (log != null) log.Warn("无法启动字体文件后台预加载: " + ex.Message);
            }
        }

        private static void PreloadLocalFonts(bool includeSystemFonts, string cacheFile, ModLogger log)
        {
            try
            {
                if (log != null) log.Info("开始后台预加载本地字体文件");
                var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                AddFontsFromDirectory(files, GetUserFontDirectory());
                if (includeSystemFonts)
                    AddFontsFromDirectory(files, Environment.GetFolderPath(Environment.SpecialFolder.Fonts));

                try { FontFiles.Restore(cacheFile); }
                catch (Exception ex) { if (log != null) log.Debug("读取字体索引缓存失败: " + ex.Message); }

                int loadedFiles = 0;
                int cachedFiles = 0;
                var records = new List<FontFaceRecord>();
                foreach (string file in files)
                {
                    try
                    {
                        bool reused;
                        List<FontFaceRecord> faces = FontFiles.Read(file, out reused);
                        for (int i = 0; i < faces.Count; i++) records.Add(faces[i]);
                        loadedFiles++;
                        if (reused) cachedFiles++;
                    }
                    catch { }
                }

                lock (_preloadLock)
                {
                    _preloadRecords = records;
                    _preloadPaths = files;
                }

                if (loadedFiles > cachedFiles)
                {
                    try { FontFiles.Save(cacheFile, files); }
                    catch (Exception ex) { if (log != null) log.Debug("保存字体索引缓存失败: " + ex.Message); }
                }

                if (log != null) log.Info("字体文件后台预加载完成: " + loadedFiles + "/" + files.Count
                    + " 个文件，跨启动索引命中 " + cachedFiles + " 个");
            }
            catch (Exception ex)
            {
                if (log != null) log.Warn("字体文件后台预加载失败: " + ex.Message);
            }
        }

        private static string GetUserFontDirectory()
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrEmpty(localApp) ? null :
                Path.Combine(Path.Combine(localApp, "Microsoft"), Path.Combine("Windows", "Fonts"));
        }

        /// <summary>
        /// 枚举用户字体目录（%LOCALAPPDATA%\Microsoft\Windows\Fonts）下所有字体的代表家族名
        ///（优先 nameID=16 TypographicFamily，与 Toys 的 WPF 字体匹配逻辑完全对齐）。
        /// </summary>
        internal static List<string> CollectUserFontFamilyNames(string[] alreadyIncluded)
        {
            var result = new List<string>();
            try
            {
                var existingNorm = new HashSet<string>(StringComparer.Ordinal);
                if (alreadyIncluded != null)
                {
                    for (int i = 0; i < alreadyIncluded.Length; i++)
                    {
                        string norm = NormalizeName(alreadyIncluded[i]);
                        if (norm.Length > 0) existingNorm.Add(norm);
                    }
                }

                var userFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                AddFontsFromDirectory(userFiles, GetUserFontDirectory());

                var userRecords = new List<FontFaceRecord>();
                foreach (string f in userFiles)
                {
                    try { AppendFontFaces(f, userRecords); }
                    catch { }
                }

                for (int i = 0; i < userRecords.Count; i++)
                {
                    FontFaceRecord rec = userRecords[i];
                    if (rec.RawFamilyNames == null || rec.RawFamilyNames.Count == 0) continue;

                    bool alreadyCovered = false;
                    for (int j = 0; j < rec.RawFamilyNames.Count; j++)
                    {
                        if (existingNorm.Contains(NormalizeName(rec.RawFamilyNames[j])))
                        {
                            alreadyCovered = true;
                            break;
                        }
                    }
                    if (alreadyCovered) continue;

                    result.Add(rec.RawFamilyNames[0]);
                    for (int j = 0; j < rec.RawFamilyNames.Count; j++)
                    {
                        existingNorm.Add(NormalizeName(rec.RawFamilyNames[j]));
                    }
                }
            }
            catch
            {
            }
            return result;
        }

        internal static ResolvedFontFile Resolve(
            string explicitPath,
            string fontFamily,
            string fontStyle,
            string modRoot,
            string loaderRoot,
            Type fontType,
            Type fontEngineType,
            ModLogger log,
            int explicitFaceIndex = 0)
        {
            if (!string.IsNullOrEmpty(explicitPath))
            {
                if (!FontPathSpec.TryParse(explicitPath, explicitFaceIndex, out string path, out int faceIndex))
                {
                    log?.Warn("无效的字体路径或字面编号: " + explicitPath);
                    return null;
                }
                string full = ResolveExistingFile(path, modRoot, loaderRoot);
                if (full != null)
                {
                    var r = new ResolvedFontFile();
                    r.FilePath = full;
                    r.FaceIndex = faceIndex;
                    r.MatchedBy = "explicit fontPath";
                    r.ExplicitPath = true;
                    return r;
                }
                if (log != null) log.Warn("找不到配置的字体文件: " + explicitPath);
                return null;
            }

            if (string.IsNullOrEmpty(fontFamily)) return null;

            // 先走本地索引：索引构建已经几乎免费（后台预加载线程的结果直接接管），
            // 而 FontEngine.InitializeFontEngine + TryGetSystemFontReference 单次要约 180ms 主线程，
            // 用户目录字体必然查不到，却每次启动都要付这个代价。
            // 只有索引给出「精确族名匹配」（score >= ExactMatchScore）时才直接采用，
            // 否则仍回退到 FontEngine 的权威解析，行为与改造前一致。
            long tEngine = NowTicks();
            EnsureIndexBuilt(fontType, log);
            long tIndex = NowTicks();
            ResolvedFontFile indexed = MatchFromIndex(fontFamily, fontStyle, ExactMatchScore);
            if (indexed != null)
            {
                if (log != null)
                {
                    log.Debug("字体解析耗时明细: 索引精确命中=" + Ms(tEngine, NowTicks()) + "ms, 来源=" + indexed.MatchedBy);
                }
                return indexed;
            }
            long tMatch = NowTicks();

            ResolvedFontFile nativeMatch = TryResolveViaFontEngine(fontEngineType, fontFamily, fontStyle);
            if (nativeMatch != null)
            {
                if (log != null)
                {
                    log.Debug("字体解析耗时明细: 索引近似未采用=" + Ms(tEngine, tIndex) + "ms, 索引匹配=" + Ms(tIndex, tMatch) + "ms"
                        + ", FontEngine 命中=" + Ms(tMatch, NowTicks()) + "ms, 来源=" + nativeMatch.MatchedBy);
                }
                return nativeMatch;
            }

            ResolvedFontFile fallback = MatchFromIndex(fontFamily, fontStyle, 50);
            if (log != null)
            {
                log.Debug("字体解析耗时明细: 索引近似未采用=" + Ms(tEngine, tIndex) + "ms, 索引匹配=" + Ms(tIndex, tMatch) + "ms"
                    + ", FontEngine 未命中=" + Ms(tMatch, NowTicks()) + "ms"
                    + ", 结果=" + (fallback == null ? "未匹配" : fallback.MatchedBy));
            }
            return fallback;
        }

        private static string ResolveExistingFile(string rawPath, string modRoot, string loaderRoot)
        {
            try
            {
                string trimmed = rawPath.Trim().Trim('"');
                if (File.Exists(trimmed)) return Path.GetFullPath(trimmed);
                if (!Path.IsPathRooted(trimmed))
                {
                    if (!string.IsNullOrEmpty(modRoot))
                    {
                        string p1 = Path.Combine(modRoot, trimmed);
                        if (File.Exists(p1)) return Path.GetFullPath(p1);
                    }
                    if (!string.IsNullOrEmpty(loaderRoot))
                    {
                        string p2 = Path.Combine(loaderRoot, trimmed);
                        if (File.Exists(p2)) return Path.GetFullPath(p2);
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static ResolvedFontFile TryResolveViaFontEngine(Type fontEngineType, string family, string style)
        {
            if (fontEngineType == null) return null;
            try
            {
                MethodInfo init = fontEngineType.GetMethod(
                    "InitializeFontEngine", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (init != null) init.Invoke(null, null);

                MethodInfo tryGet = null;
                MethodInfo[] methods = fontEngineType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    if (!string.Equals(methods[i].Name, "TryGetSystemFontReference", StringComparison.Ordinal)) continue;
                    ParameterInfo[] ps = methods[i].GetParameters();
                    if (ps.Length == 3 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(string))
                    {
                        tryGet = methods[i];
                        break;
                    }
                }
                if (tryGet == null) return null;

                Type refType = tryGet.GetParameters()[2].ParameterType.GetElementType();
                if (refType == null) return null;

                var pairs = BuildFamilyStylePairs(family, style);
                for (int i = 0; i < pairs.Count; i++)
                {
                    object[] args = new object[] { pairs[i].Key, pairs[i].Value, Activator.CreateInstance(refType) };
                    object okObj = tryGet.Invoke(null, args);
                    if (okObj is bool && (bool)okObj && args[2] != null)
                    {
                        string fp = ReadStringFieldOrProp(args[2], "filePath");
                        int faceIdx = ReadIntFieldOrProp(args[2], "faceIndex", 0);
                        if (!string.IsNullOrEmpty(fp) && File.Exists(fp))
                        {
                            var r = new ResolvedFontFile();
                            r.FilePath = fp;
                            r.FaceIndex = faceIdx;
                            r.MatchedBy = "FontEngine(" + pairs[i].Key + "/" + pairs[i].Value + ")";
                            return r;
                        }
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        internal static List<KeyValuePair<string, string>> BuildFamilyStylePairs(string family, string explicitStyle)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (!string.IsNullOrEmpty(explicitStyle))
            {
                list.Add(new KeyValuePair<string, string>(family, explicitStyle));
            }
            list.Add(new KeyValuePair<string, string>(family, "Regular"));
            list.Add(new KeyValuePair<string, string>(family, ""));
            list.Add(new KeyValuePair<string, string>(family, "Normal"));
            list.Add(new KeyValuePair<string, string>(family, "Medium"));

            string trimmed = family.Trim();
            for (int i = 0; i < StyleSuffixes.Length; i++)
            {
                string suf = StyleSuffixes[i];
                if (trimmed.Length > suf.Length + 1
                    && trimmed.EndsWith(" " + suf, StringComparison.OrdinalIgnoreCase))
                {
                    string baseName = trimmed.Substring(0, trimmed.Length - suf.Length - 1).Trim();
                    list.Add(new KeyValuePair<string, string>(baseName, suf));
                }
            }
            return list;
        }

        private static void EnsureIndexBuilt(Type fontType, ModLogger log)
        {
            if (_cachedRecords != null) return;
            _cachedRecords = new List<FontFaceRecord>();

            var pathSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long tStart = NowTicks();
            long tOsPaths = tStart;
            int osPathCount = 0;

            if (fontType != null)
            {
                try
                {
                    MethodInfo m = fontType.GetMethod(
                        "GetPathsToOSFonts", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    if (m != null)
                    {
                        string[] paths = m.Invoke(null, null) as string[];
                        if (paths != null)
                        {
                            for (int i = 0; i < paths.Length; i++)
                            {
                                if (!string.IsNullOrEmpty(paths[i])) pathSet.Add(NormalizeFontPath(paths[i]));
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            tOsPaths = NowTicks();
            osPathCount = pathSet.Count;

            AddFontsFromDirectory(pathSet, Environment.GetFolderPath(Environment.SpecialFolder.Fonts));
            AddFontsFromDirectory(pathSet, GetUserFontDirectory());
            long tDirs = NowTicks();

            // 先接管后台预加载线程已经解析好的字面，只对没覆盖到的路径补解析。
            int reusedFiles = 0;
            List<FontFaceRecord> adoptedRecords = null;
            HashSet<string> adoptedPaths = null;
            lock (_preloadLock)
            {
                if (_preloadRecords != null && _preloadPaths != null)
                {
                    adoptedRecords = _preloadRecords;
                    adoptedPaths = _preloadPaths;
                    _preloadRecords = null;
                    _preloadPaths = null;
                }
            }

            if (adoptedRecords != null)
            {
                _cachedRecords.AddRange(adoptedRecords);
            }

            foreach (string file in pathSet)
            {
                if (adoptedPaths != null && adoptedPaths.Contains(file))
                {
                    reusedFiles++;
                    continue;
                }

                try
                {
                    if (AppendFontFaces(file, _cachedRecords)) reusedFiles++;
                }
                catch { }
            }

            long tAppend = NowTicks();

            // 主线程补扫出来的新字体必须写回索引缓存，否则下次启动还要重新解析一遍。
            if (reusedFiles < pathSet.Count) PersistIndex(pathSet);
            long tDone = NowTicks();

            if (log != null)
            {
                log.Info("已扫描本地系统与用户字体索引: " + pathSet.Count + " 个文件, "
                    + _cachedRecords.Count + " 个字面, 复用解析结果 " + reusedFiles + " 个文件");
                log.Debug("字体索引构建耗时明细: 系统路径=" + Ms(tStart, tOsPaths) + "ms(" + osPathCount + " 个)"
                    + ", 目录枚举=" + Ms(tOsPaths, tDirs) + "ms"
                    + ", 接管+补扫=" + Ms(tDirs, tAppend) + "ms"
                    + ", 写回缓存=" + Ms(tAppend, tDone) + "ms");
            }
        }

        private static long NowTicks()
        {
            return DateTime.UtcNow.Ticks;
        }

        private static long Ms(long fromTicks, long toTicks)
        {
            long delta = toTicks - fromTicks;
            if (delta < 0) delta = 0;
            return delta / 10000L;
        }

        /// <summary>
        /// 归一化字体路径写法：Font.GetPathsToOSFonts() 返回正斜杠，目录枚举返回反斜杠，
        /// 不归一化时同一文件会以两种拼写各解析一遍，并让索引缓存里出现重复条目。
        /// </summary>
        private static string NormalizeFontPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            string trimmed = path.Trim();
            if (trimmed.IndexOf('/') >= 0) trimmed = trimmed.Replace('/', '\\');
            return trimmed;
        }

        /// <summary>
        /// 把本轮解析到的字体写回索引缓存。此前只有后台预加载会写回，
        /// 导致 GetPathsToOSFonts() 引入的系统字体路径每次启动都要重新解析。
        /// </summary>
        private static void PersistIndex(HashSet<string> files)
        {
            if (string.IsNullOrEmpty(_cacheFile)) return;
            try { FontFiles.Save(_cacheFile, files); }
            catch { }
        }

        private static bool AppendFontFaces(string path, List<FontFaceRecord> output)
        {
            bool reused;
            List<FontFaceRecord> faces = FontFiles.Read(path, out reused);
            for (int i = 0; i < faces.Count; i++) output.Add(faces[i]);
            return reused;
        }

        private static void AddFontsFromDirectory(HashSet<string> set, string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    string ext = Path.GetExtension(files[i]);
                    if (string.Equals(ext, ".ttf", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ext, ".otf", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(ext, ".ttc", StringComparison.OrdinalIgnoreCase))
                    {
                        set.Add(NormalizeFontPath(files[i]));
                    }
                }
            }
            catch
            {
            }
        }

        /// <summary>族名精确命中（ScoreRecord 的 100 分档）所需要的分数，用于免掉 FontEngine 探测。</summary>
        internal const int ExactMatchScore = 100;

        private static ResolvedFontFile MatchFromIndex(string family, string explicitStyle, int minScore)
        {
            if (_cachedRecords == null || _cachedRecords.Count == 0) return null;

            string normTarget = NormalizeName(family);
            string normStyle = NormalizeName(explicitStyle);

            string splitBase = null;
            string splitStyle = null;
            string trimmed = family.Trim();
            for (int i = 0; i < StyleSuffixes.Length; i++)
            {
                string suf = StyleSuffixes[i];
                if (trimmed.Length > suf.Length + 1
                    && trimmed.EndsWith(" " + suf, StringComparison.OrdinalIgnoreCase))
                {
                    splitBase = NormalizeName(trimmed.Substring(0, trimmed.Length - suf.Length - 1));
                    splitStyle = NormalizeName(suf);
                    break;
                }
            }

            FontFaceRecord best = null;
            int bestScore = -1;

            for (int i = 0; i < _cachedRecords.Count; i++)
            {
                FontFaceRecord rec = _cachedRecords[i];
                int score = ScoreRecord(rec, normTarget, normStyle, splitBase, splitStyle);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = rec;
                }
            }

            if (best == null || bestScore < minScore) return null;

            var r = new ResolvedFontFile();
            r.FilePath = best.FilePath;
            r.FaceIndex = best.FaceIndex;
            r.MatchedBy = "OpenTypeNameTable(score=" + bestScore + ")";
            return r;
        }

        private static int ScoreRecord(
            FontFaceRecord rec,
            string normTarget,
            string normStyle,
            string splitBase,
            string splitStyle)
        {
            int best = -1;
            bool isRegular = IsRegularStyle(rec.Styles);

            for (int i = 0; i < rec.Names.Count; i++)
            {
                string n = rec.Names[i];
                if (string.Equals(n, normTarget, StringComparison.Ordinal))
                {
                    int s = 100;
                    if (!string.IsNullOrEmpty(normStyle))
                    {
                        if (HasStyle(rec.Styles, normStyle)) s += 30;
                    }
                    else if (isRegular)
                    {
                        s += 20;
                    }
                    if (rec.FaceIndex == 0) s += 2;
                    if (s > best) best = s;
                }
                else if (splitBase != null && string.Equals(n, splitBase, StringComparison.Ordinal))
                {
                    int s = 70;
                    if (HasStyle(rec.Styles, splitStyle)) s += 45;
                    if (s > best) best = s;
                }
            }

            string fileBase = NormalizeName(Path.GetFileNameWithoutExtension(rec.FilePath));
            if (string.Equals(fileBase, normTarget, StringComparison.Ordinal))
            {
                int s = 60 + (rec.FaceIndex == 0 ? 5 : 0);
                if (s > best) best = s;
            }

            return best;
        }

        private static bool IsRegularStyle(List<string> styles)
        {
            if (styles == null || styles.Count == 0) return true;
            for (int i = 0; i < styles.Count; i++)
            {
                string s = styles[i];
                if (s == "regular" || s == "normal" || s == "常规" || s == "标准") return true;
            }
            return false;
        }

        private static bool HasStyle(List<string> styles, string normStyle)
        {
            if (styles == null || string.IsNullOrEmpty(normStyle)) return false;
            for (int i = 0; i < styles.Count; i++)
            {
                if (string.Equals(styles[i], normStyle, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>
        /// 解析一个字体文件的 name 表。整文件一次性读入后用偏移索引，
        /// 不碰 FileStream / FileInfo / Seek —— 这些在 HybridCLR 热更侧没有保证。
        /// </summary>
        internal static void ParseFontFile(string filePath, List<FontFaceRecord> output)
        {
            byte[] data = File.ReadAllBytes(filePath);
            if (data.Length < 12) return;

            uint tag = ReadUInt32BE(data, 0);
            if (tag == 0x74746366) // 'ttcf'
            {
                uint numFonts = ReadUInt32BE(data, 8);
                if (numFonts == 0 || numFonts > 64) return;
                if (12L + numFonts * 4L > data.Length) return;

                for (int fi = 0; fi < (int)numFonts; fi++)
                {
                    uint sfntOffset = ReadUInt32BE(data, 12 + fi * 4);
                    FontFaceRecord rec = ParseSfntFace(data, filePath, fi, sfntOffset);
                    if (rec != null) output.Add(rec);
                }
            }
            else if (tag == 0x00010000 || tag == 0x4F54544F || tag == 0x74727565)
            {
                FontFaceRecord rec = ParseSfntFace(data, filePath, 0, 0);
                if (rec != null) output.Add(rec);
            }
        }

        private static FontFaceRecord ParseSfntFace(byte[] data, string filePath, int faceIndex, uint sfntOffset)
        {
            long faceStart = sfntOffset;
            if (faceStart < 0 || faceStart + 12 > data.Length) return null;

            int hdr = (int)faceStart;
            ushort numTables = ReadUInt16BE(data, hdr + 4);
            if (numTables == 0 || numTables > 128) return null;

            long dirStart = faceStart + 12;
            if (dirStart + numTables * 16L > data.Length) return null;

            int dir = (int)dirStart;
            uint nameOffset = 0;
            uint nameLength = 0;
            for (int i = 0; i < numTables; i++)
            {
                uint ttag = ReadUInt32BE(data, dir + i * 16);
                if (ttag == 0x6E616D65) // 'name'
                {
                    nameOffset = ReadUInt32BE(data, dir + i * 16 + 8);
                    nameLength = ReadUInt32BE(data, dir + i * 16 + 12);
                    break;
                }
            }
            if (nameOffset == 0 || nameLength < 6 || nameLength > 2 * 1024 * 1024) return null;
            if ((long)nameOffset + nameLength > data.Length) return null;

            int bufBase = (int)nameOffset;
            int bufLen = (int)nameLength;

            ushort count = ReadUInt16BE(data, bufBase + 2);
            ushort stringOffset = ReadUInt16BE(data, bufBase + 4);
            if (6L + count * 12L > bufLen) return null;

            var names = new List<string>();
            var rawFamilyNames = new List<string>();
            var styles = new List<string>();
            var seenNames = new HashSet<string>(StringComparer.Ordinal);
            var seenRawFamily = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenStyles = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < count; i++)
            {
                int ro = bufBase + 6 + i * 12;
                ushort platformId = ReadUInt16BE(data, ro);
                ushort encodingId = ReadUInt16BE(data, ro + 2);
                ushort langId = ReadUInt16BE(data, ro + 4);
                ushort nameId = ReadUInt16BE(data, ro + 6);
                ushort length = ReadUInt16BE(data, ro + 8);
                ushort offset = ReadUInt16BE(data, ro + 10);

                if (nameId != 1 && nameId != 2 && nameId != 4 && nameId != 6 && nameId != 16 && nameId != 17) continue;

                int strPos = stringOffset + offset;
                if (strPos < 0 || strPos + length > bufLen) continue;

                string decoded = DecodeNameString(data, bufBase + strPos, length, platformId, encodingId);
                if (string.IsNullOrEmpty(decoded)) continue;

                string norm = NormalizeName(decoded);
                if (norm.Length == 0) continue;

                if (nameId == 2 || nameId == 17)
                {
                    if (seenStyles.Add(norm)) styles.Add(norm);
                }
                else
                {
                    if (seenNames.Add(norm)) names.Add(norm);
                    if ((nameId == 1 || nameId == 16) && (platformId == 3 || platformId == 0))
                    {
                        if (langId == 0x0409 || langId == 0x0804 || langId == 0x0404 || rawFamilyNames.Count == 0)
                        {
                            if (seenRawFamily.Add(decoded))
                            {
                                if (nameId == 16) rawFamilyNames.Insert(0, decoded);
                                else rawFamilyNames.Add(decoded);
                            }
                        }
                    }
                }
            }

            if (names.Count == 0) return null;
            var rec = new FontFaceRecord();
            rec.FilePath = filePath;
            rec.FaceIndex = faceIndex;
            rec.Names = names;
            rec.RawFamilyNames = rawFamilyNames;
            rec.Styles = styles;
            return rec;
        }

        private static string DecodeNameString(byte[] data, int offset, int length, ushort platformId, ushort encodingId)
        {
            try
            {
                if (platformId == 3 || platformId == 0)
                {
                    return Encoding.BigEndianUnicode.GetString(data, offset, length).Trim('\0', ' ');
                }
                if (platformId == 1 && encodingId == 0)
                {
                    return Encoding.ASCII.GetString(data, offset, length).Trim('\0', ' ');
                }
            }
            catch
            {
            }
            return null;
        }

        internal static string NormalizeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c) || c == '-' || c == '_') continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static ushort ReadUInt16BE(byte[] b, int o)
        {
            return (ushort)((b[o] << 8) | b[o + 1]);
        }

        private static uint ReadUInt32BE(byte[] b, int o)
        {
            return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
        }

        private static string ReadStringFieldOrProp(object obj, string name)
        {
            Type t = obj.GetType();
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) return f.GetValue(obj) as string;
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return p.GetValue(obj, null) as string;
            return null;
        }

        private static int ReadIntFieldOrProp(object obj, string name, int fallback)
        {
            Type t = obj.GetType();
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.GetValue(obj) is int) return (int)f.GetValue(obj);
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.GetValue(obj, null) is int) return (int)p.GetValue(obj, null);
            return fallback;
        }
    }
}
