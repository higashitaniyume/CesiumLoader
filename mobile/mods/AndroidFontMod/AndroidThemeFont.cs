using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;

namespace FontMod
{
    internal sealed class AndroidThemeFont
    {
        private const string ChineseSample = "永和九年岁在癸丑暮春之初会于会稽山阴之兰亭";
        private const string LatinSample = "AaBb0123";
        private const string SystemXml = "/system/etc/fonts.xml";
        private const string ProductXml = "/product/etc/fonts_customization.xml";
        private const int SampleBytes = 65536;

        internal string Source = "none";
        internal string SourcePath = "";
        internal string CopiedPath = "";
        internal string CjkFallbackPath;
        internal int FaceIndex;
        internal bool Applied;
        internal string Error = "";

        private int _sdkInt;
        private int _cjkFallbackFace;
        private string _axes = "";
        private int _weight;
        private bool _latinSeparate;
        private string _probePath = "";
        private string _lightIdentity = "";
        private string _identity;
        private string[] _fallbacks = Array.Empty<string>();

        internal static AndroidThemeFont Resolve(FontSettings settings, string modRoot, string loaderRoot, ModLogger log)
        {
            var result = new AndroidThemeFont();
            long started = DateTime.UtcNow.Ticks;
            try { result.ResolveSettings(settings, modRoot, loaderRoot, log); }
            catch (Exception e) { result.AddError("resolve: " + AndroidFontJava.Error(e), log); }
            log?.Info("安卓字体解析: source=" + result.Source + ", face=" + result.FaceIndex + ", "
                + ElapsedMs(started) + "ms");
            return result;
        }

        private void ResolveSettings(FontSettings settings, string modRoot, string loaderRoot, ModLogger log)
        {
            AndroidFontJava java = null;
            try
            {
                java = new AndroidFontJava();
                using (IDisposable version = java.Class("android.os.Build$VERSION"))
                    _sdkInt = java.StaticField<int>(version, "SDK_INT");
            }
            catch (Exception e) { AddError("SDK_INT: " + AndroidFontJava.Error(e), log); }

            if (settings.Enabled && settings.HasManualTarget)
            {
                Source = "manual";
                if (!string.IsNullOrEmpty(settings.FontPath))
                {
                    ResolvedFontFile manual = FontFileResolver.Resolve(settings.FontPath, "", "", modRoot, loaderRoot,
                        null, null, null, settings.FontFaceIndex);
                    SourcePath = manual == null ? settings.FontPath : manual.FilePath;
                    FaceIndex = manual == null ? settings.FontFaceIndex : manual.FaceIndex;
                    if (manual == null) AddError("找不到手动字体或字面编号无效: " + settings.FontPath, log);
                }
            }
            else if (settings.ShouldFollowTheme)
            {
                if (_sdkInt >= 31)
                {
                    try { ResolveShaped(java, loaderRoot, log); }
                    catch (Exception e) { AddError("shaper: " + AndroidFontJava.Error(e), log); }
                }

                if (Source != "shaper")
                {
                    Probe(settings.ThemeFontProbePaths, java, true, out string path, out string probe, out string metadata);
                    if (path != null)
                    {
                        Source = "probe";
                        SourcePath = path;
                        _probePath = probe;
                        _identity = metadata;
                    }
                    if (_lightIdentity.Length == 0) _lightIdentity = "probe:" + metadata;
                }

                settings.EffectivePath = Source == "shaper" ? CopiedPath : SourcePath;
                settings.EffectiveFaceIndex = FaceIndex;
                settings.ThemeIdentity = _identity;
            }

            if (!settings.HasTarget) return;
            var fallbacks = new List<string>();
            if (CjkFallbackPath != null) fallbacks.Add(FontPathSpec.Format(CjkFallbackPath, _cjkFallbackFace));
            foreach (string raw in (settings.FallbackFonts ?? "").Split(','))
            {
                string entry = raw.Trim();
                if (entry.Length == 0) continue;
                if (FontPathSpec.IsPath(entry))
                {
                    ResolvedFontFile file = FontFileResolver.Resolve(entry, "", "", modRoot, loaderRoot, null, null, null);
                    if (file == null) continue;
                    entry = FontPathSpec.Format(file.FilePath, file.FaceIndex);
                }
                if (!fallbacks.Contains(entry)) fallbacks.Add(entry);
            }
            if (settings.SystemFallback)
            {
                AddSystemFallbacks(fallbacks, SystemXml, "/system/fonts", log);
                AddSystemFallbacks(fallbacks, ProductXml, "/product/fonts", log);
            }
            _fallbacks = fallbacks.ToArray();
            settings.EffectiveFallbackFonts = string.Join(",", _fallbacks);
        }

        internal bool HasChanged(FontSettings settings, ModLogger log)
        {
            try
            {
                var java = new AndroidFontJava();
                if (_sdkInt >= 31)
                {
                    try
                    {
                        using (IDisposable paint = Paint(java))
                        using (IDisposable shaper = java.Class("android.graphics.text.TextRunShaper"))
                        {
                            string current = LightIdentity(java, shaper, paint);
                            if (_lightIdentity != current) return true;
                            if (Source == "shaper") return false;
                        }
                    }
                    catch (Exception e) { log?.Debug("主题字体身份检测失败: " + AndroidFontJava.Error(e)); }
                }
                Probe(settings.ThemeFontProbePaths, java, false, out _, out _, out string metadata);
                string previous = Source == "probe" ? _identity : "";
                return previous != metadata;
            }
            catch (Exception e)
            {
                log?.Debug("主题字体检测失败: " + AndroidFontJava.Error(e));
                return false;
            }
        }

        private void ResolveShaped(AndroidFontJava java, string root, ModLogger log)
        {
            using (IDisposable paint = Paint(java))
            using (IDisposable shaper = java.Class("android.graphics.text.TextRunShaper"))
            using (ShapedFont chinese = PickFont(java, shaper, paint, ChineseSample))
            using (ShapedFont latin = PickFont(java, shaper, paint, LatinSample))
            {
                _lightIdentity = LightIdentity(java, shaper, paint);
                if (chinese == null && latin == null) throw new InvalidOperationException("No shaped fonts");

                ShapedFont primary = chinese ?? latin;
                bool latinOnly = chinese != null && latin != null && chinese.Identity != latin.Identity
                    && latin.Path.Length > 0 && !IsSystemPath(latin.Path);
                if (latinOnly) primary = latin;

                string copied = Copy(java, primary, root, log);
                Source = "shaper";
                SourcePath = primary.Path;
                CopiedPath = copied;
                FaceIndex = primary.FaceIndex;
                _axes = primary.Axes;
                _weight = primary.Weight;
                _identity = FontPathSpec.Format(copied, FaceIndex);
                _latinSeparate = latinOnly;
                if (latinOnly)
                {
                    try
                    {
                        CjkFallbackPath = Copy(java, chinese, root, log);
                        _cjkFallbackFace = chinese.FaceIndex;
                        _identity += "|" + FontPathSpec.Format(CjkFallbackPath, _cjkFallbackFace);
                    }
                    catch (Exception e) { AddError("CJK fallback: " + AndroidFontJava.Error(e), log); }
                }
            }
        }

        private static IDisposable Paint(AndroidFontJava java)
        {
            IDisposable paint = java.New("android.graphics.Paint");
            try
            {
                java.CallVoid(paint, "setTextSize", 48f);
                using (IDisposable typeface = java.Class("android.graphics.Typeface"))
                using (IDisposable defaultTypeface = java.StaticObjectField(typeface, "DEFAULT"))
                using (IDisposable oldTypeface = java.CallObject(paint, "setTypeface", defaultTypeface))
                { }
                using (IDisposable locale = java.Class("java.util.Locale"))
                using (IDisposable chinese = java.CallStaticObject(locale, "forLanguageTag", "zh-Hans-CN"))
                    java.CallVoid(paint, "setTextLocale", chinese);
                return paint;
            }
            catch
            {
                paint.Dispose();
                throw;
            }
        }

        private static string LightIdentity(AndroidFontJava java, IDisposable shaper, IDisposable paint)
        {
            using (ShapedFont chinese = PickFont(java, shaper, paint, "永"))
            using (ShapedFont latin = PickFont(java, shaper, paint, "A"))
                return "shaper:" + (chinese?.Identity ?? "") + "|" + (latin?.Identity ?? "");
        }

        private static ShapedFont PickFont(AndroidFontJava java, IDisposable shaper, IDisposable paint, string text)
        {
            var candidates = new List<ShapedFont>();
            try
            {
                char[] chars = text.ToCharArray();
                using (IDisposable glyphs = java.CallStaticObject(shaper, "shapeTextRun", chars,
                    0, chars.Length, 0, chars.Length, 0f, 0f, false, paint))
                {
                    int count = java.Call<int>(glyphs, "glyphCount");
                    for (int i = 0; i < count; i++)
                    {
                        IDisposable font = java.CallObject(glyphs, "getFont", i);
                        if (font == null) continue;
                        try
                        {
                            var candidate = new ShapedFont(java, font);
                            ShapedFont known = candidates.Find(f => f.Identity == candidate.Identity);
                            if (known == null)
                            {
                                candidates.Add(candidate);
                                font = null;
                            }
                            else known.Count++;
                        }
                        finally { font?.Dispose(); }
                    }
                }

                ShapedFont chosen = null;
                foreach (ShapedFont candidate in candidates)
                {
                    if (chosen == null || candidate.Count > chosen.Count) chosen = candidate;
                }
                if (chosen != null) candidates.Remove(chosen);
                return chosen;
            }
            finally
            {
                foreach (ShapedFont candidate in candidates) candidate.Dispose();
            }
        }

        private sealed class ShapedFont : IDisposable
        {
            internal readonly IDisposable Font;
            internal readonly string Path;
            internal readonly int Capacity;
            internal readonly int FaceIndex;
            internal readonly string Identity;
            internal string Axes = "";
            internal int Weight;
            internal int Count = 1;

            internal ShapedFont(AndroidFontJava java, IDisposable font)
            {
                Font = font;
                using (IDisposable file = java.CallObject(font, "getFile"))
                    Path = file == null ? "" : java.Call<string>(file, "getAbsolutePath") ?? "";
                using (IDisposable buffer = java.CallObject(font, "getBuffer"))
                    Capacity = java.Call<int>(buffer, "capacity");
                FaceIndex = java.Call<int>(font, "getTtcIndex");
                Identity = Path + "|" + Capacity + "|" + FaceIndex;
            }

            public void Dispose() => Font.Dispose();
        }

        private string Copy(AndroidFontJava java, ShapedFont font, string root, ModLogger log)
        {
            long start = DateTime.UtcNow.Ticks;
            try
            {
                using (IDisposable style = java.CallObject(font.Font, "getStyle"))
                    font.Weight = java.Call<int>(style, "getWeight");
                font.Axes = ReadAxes(java, font.Font);
            }
            catch (Exception e) { AddError("font metadata: " + AndroidFontJava.Error(e), log); }

            using (IDisposable original = java.CallObject(font.Font, "getBuffer"))
            using (IDisposable buffer = java.CallObject(original, "duplicate"))
            {
                try
                {
                    if (font.Capacity < 4) throw new InvalidOperationException("Font buffer too short");
                    using (IDisposable rewind = java.CallObject(buffer, "rewind")) { }
                    // A duplicated ByteBuffer starts in big-endian byte order.
                    uint signature = unchecked((uint)java.Call<int>(buffer, "getInt", 0));
                    string extension = TtcFace.FontExtension(signature) ?? ".ttf";
                    string metadata = font.Identity + "|" + font.Axes;
                    try { metadata += "|" + SampleDigest(java, buffer, font.Capacity); }
                    catch (Exception e) { AddError("buffer sample: " + AndroidFontJava.Error(e), log); }

                    string path = Path.Combine(AndroidFontCache.DirectoryPath(root), java.HashMetadata(metadata) + extension);
                    bool existed = File.Exists(path);
                    using (IDisposable clear = java.CallObject(buffer, "clear")) { }
                    AndroidFontCache.CopyBuffer(java, buffer, path);
                    log?.Info("主题字体缓存: " + (existed ? "命中 " : "写入 ") + path + ", "
                        + font.Capacity + " bytes, " + ElapsedMs(start) + "ms");
                    return path;
                }
                catch
                {
                    log?.Info("主题字体缓存失败耗时: " + font.Capacity + " bytes, " + ElapsedMs(start) + "ms");
                    throw;
                }
            }
        }

        private static string SampleDigest(AndroidFontJava java, IDisposable buffer, int size)
        {
            int sample = Math.Min(size, SampleBytes);
            using (IDisposable digest = java.NewDigest())
            {
                using (IDisposable clear = java.CallObject(buffer, "clear")) { }
                using (IDisposable limit = java.CallObject(buffer, "limit", sample)) { }
                java.CallVoid(digest, "update", buffer);
                using (IDisposable restore = java.CallObject(buffer, "limit", size)) { }
                using (IDisposable tail = java.CallObject(buffer, "position", size - sample)) { }
                java.CallVoid(digest, "update", buffer);
                return AndroidFontJava.Hex(java.Call<sbyte[]>(digest, "digest"));
            }
        }

        private static string ReadAxes(AndroidFontJava java, IDisposable font)
        {
            // Use Java reflection for the array so HybridCLR does not have to instantiate a Java-object-array generic.
            using (IDisposable axes = java.CallObject(font, "getAxes"))
            {
                if (axes == null) return "";
                var values = new List<string>();
                using (IDisposable array = java.Class("java.lang.reflect.Array"))
                {
                    int count = java.CallStatic<int>(array, "getLength", axes);
                    for (int i = 0; i < count; i++)
                    {
                        using (IDisposable axis = java.CallStaticObject(array, "get", axes, i))
                        {
                            string tag = java.Call<string>(axis, "getTag");
                            float value = java.Call<float>(axis, "getStyleValue");
                            values.Add(tag + "=" + value.ToString("R", CultureInfo.InvariantCulture));
                        }
                    }
                }
                values.Sort(StringComparer.Ordinal);
                return string.Join(",", values.ToArray());
            }
        }

        private static void Probe(string paths, AndroidFontJava java, bool validateAllBytes,
            out string path, out string probePath, out string metadata)
        {
            path = null;
            probePath = "";
            metadata = "";
            foreach (string raw in (paths ?? "").Split(','))
            {
                string probe = raw.Trim();
                if (probe.Length == 0) continue;
                try
                {
                    if (Directory.Exists(probe))
                    {
                        string[] files = Directory.GetFiles(probe);
                        Array.Sort(files, CompareProbeFiles);
                        foreach (string candidate in files)
                        {
                            if (TryProbeFile(candidate, java, validateAllBytes, out metadata))
                            {
                                path = candidate;
                                probePath = probe;
                                return;
                            }
                        }
                    }
                    else if (TryProbeFile(probe, java, validateAllBytes, out metadata))
                    {
                        path = probe;
                        probePath = probe;
                        return;
                    }
                }
                catch { } // App UID cannot read many ROM theme directories.
            }
        }

        private static int CompareProbeFiles(string left, string right)
        {
            bool leftRegular = Path.GetFileName(left).IndexOf("Regular", StringComparison.OrdinalIgnoreCase) >= 0;
            bool rightRegular = Path.GetFileName(right).IndexOf("Regular", StringComparison.OrdinalIgnoreCase) >= 0;
            int regular = rightRegular.CompareTo(leftRegular);
            return regular == 0 ? StringComparer.Ordinal.Compare(left, right) : regular;
        }

        private static bool TryProbeFile(string path, AndroidFontJava java, bool validateAllBytes, out string metadata)
        {
            metadata = "";
            try
            {
                string extension = Path.GetExtension(path);
                if (!extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".otf", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".ttc", StringComparison.OrdinalIgnoreCase)) return false;
                if (!File.Exists(path)) return false;
                if (validateAllBytes || java == null)
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    if (bytes.Length < 4 || TtcFace.FontExtension(TtcFace.ReadUInt32(bytes, 0)) == null)
                        return false;
                }
                else
                {
                    using (IDisposable file = java.New("java.io.RandomAccessFile", path, "r"))
                    {
                        try
                        {
                            uint signature = unchecked((uint)java.Call<int>(file, "readInt"));
                            if (TtcFace.FontExtension(signature) == null) return false;
                        }
                        finally { java.CallVoid(file, "close"); }
                    }
                }

                metadata = path;
                if (java != null)
                {
                    try
                    {
                        using (IDisposable file = java.New("java.io.File", path))
                            metadata += "|" + java.Call<long>(file, "length") + "|" + java.Call<long>(file, "lastModified");
                    }
                    catch { } // A readable font remains usable if stat metadata is unavailable.
                }
                return true;
            }
            catch { return false; }
        }

        private void AddSystemFallbacks(List<string> fallbacks, string xmlPath, string directory, ModLogger log)
        {
            try
            {
                if (!File.Exists(xmlPath)) return;
                string xml = Encoding.UTF8.GetString(File.ReadAllBytes(xmlPath));
                foreach (string entry in AndroidFontsXml.Parse(xml, directory))
                {
                    if (FontPathSpec.TryParse(entry, 0, out string path, out _) &&
                        File.Exists(path) && !fallbacks.Contains(entry))
                        fallbacks.Add(entry);
                }
            }
            catch (Exception e) { AddError(xmlPath + ": " + AndroidFontJava.Error(e), log); }
        }

        internal bool WriteStatus(string root, ModLogger log)
        {
            if (string.IsNullOrEmpty(root)) return false;
            try
            {
                var status = new Dictionary<string, object>
                {
                    ["time"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    ["sdkInt"] = _sdkInt,
                    ["source"] = Source,
                    ["srcPath"] = SourcePath,
                    ["copiedPath"] = CopiedPath,
                    ["faceIndex"] = FaceIndex,
                    ["axes"] = _axes,
                    ["weight"] = _weight,
                    ["systemPartition"] = IsSystemPath(SourcePath),
                    ["latinSeparate"] = _latinSeparate,
                    ["probePath"] = _probePath,
                    ["fallbacks"] = _fallbacks,
                    ["applied"] = Applied,
                    ["error"] = Error,
                };
                AndroidFontCache.WriteText(new AndroidFontJava(),
                    Path.Combine(root, "data", "AndroidFontMod-status.json"), CesiumJson.Serialize(status));
                return true;
            }
            catch (Exception e)
            {
                log?.Debug("写入 FontMod 安卓状态失败: " + AndroidFontJava.Error(e));
                return false;
            }
        }

        internal void AddError(string error, ModLogger log)
        {
            if (Error.Length != 0) Error += "; ";
            Error += error;
            log?.Warn(error);
        }

        private static bool IsSystemPath(string path) =>
            path.StartsWith("/system/", StringComparison.Ordinal) || path.StartsWith("/product/", StringComparison.Ordinal);

        private static long ElapsedMs(long start) => (DateTime.UtcNow.Ticks - start) / TimeSpan.TicksPerMillisecond;
    }
}
