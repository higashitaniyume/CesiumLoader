using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using CesiumLoader.SDK.Logging;

namespace FontMod
{
    internal static class AndroidFontCache
    {
        private static readonly Regex CacheName = new Regex(@"^[a-f0-9]{16}(?:-face[0-9]+)?\.(ttf|otf|ttc)$");

        internal static string DirectoryPath(string root)
        {
            if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("Loader root unavailable");
            return Path.Combine(root, "data", "fontmod", "theme");
        }

        internal static void CopyBuffer(AndroidFontJava java, IDisposable buffer, string target)
        {
            Cache(java, target, temporary =>
            {
                WriteSynced(java, temporary, stream =>
                {
                    using (IDisposable channel = java.CallObject(stream, "getChannel"))
                    {
                        while (java.Call<bool>(buffer, "hasRemaining"))
                        {
                            if (java.Call<int>(channel, "write", buffer) <= 0)
                                throw new IOException("Font buffer write did not progress");
                        }
                    }
                });
            });
        }

        internal static void WriteText(AndroidFontJava java, string path, string json)
        {
            EnsureDirectory(java, Path.GetDirectoryName(path));
            string temporary = TemporaryPath(path);
            try
            {
                File.WriteAllText(temporary, json);
                using (IDisposable file = java.New("java.io.RandomAccessFile", temporary, "rw"))
                {
                    try { Sync(java, file); }
                    finally { java.CallVoid(file, "close"); }
                }
                using (IDisposable os = java.Class("android.system.Os"))
                    java.CallStaticVoid(os, "rename", temporary, path);
            }
            finally { DeleteTemporary(temporary); }
        }

        internal static long LastModified(AndroidFontJava java, string path)
        {
            using (IDisposable file = java.New("java.io.File", path))
                return java.Call<long>(file, "lastModified");
        }

        internal static string ExtractFace(string filePath, int faceIndex, string root, ModLogger log)
        {
            long started = DateTime.UtcNow.Ticks;
            try
            {
                byte[] data = File.ReadAllBytes(filePath);
                if (!TtcFace.TryExtract(data, faceIndex, out byte[] face, out string extension)) return null;
                var java = new AndroidFontJava();
                string digest = java.HashFontBytes(face);
                string id = java.HashMetadata(filePath + "|" + digest);
                string target = Path.Combine(DirectoryPath(root), id + "-face" +
                    faceIndex.ToString(CultureInfo.InvariantCulture) + extension);
                Cache(java, target, temporary => WriteSynced(java, temporary, stream =>
                {
                    var chunk = new sbyte[65536];
                    for (int offset = 0; offset < face.Length; offset += chunk.Length)
                    {
                        int count = Math.Min(chunk.Length, face.Length - offset);
                        Buffer.BlockCopy(face, offset, chunk, 0, count);
                        java.CallVoid(stream, "write", chunk, 0, count);
                    }
                }));
                log?.Info("TTC 字面缓存: " + target + ", " + face.Length + " bytes, " +
                    (DateTime.UtcNow.Ticks - started) / TimeSpan.TicksPerMillisecond + "ms");
                return target;
            }
            catch (Exception e)
            {
                log?.Debug("TTC 字面提取失败: " + AndroidFontJava.Error(e));
                return null;
            }
        }

        internal static void Trim(string root, ModLogger log, params string[] keep)
        {
            try
            {
                string directory = DirectoryPath(root);
                if (!Directory.Exists(directory)) return;

                var java = new AndroidFontJava();
                var cached = new List<KeyValuePair<string, long>>();
                foreach (string path in Directory.GetFiles(directory))
                {
                    if (!CacheName.IsMatch(Path.GetFileName(path))) continue;
                    cached.Add(new KeyValuePair<string, long>(path, LastModified(java, path)));
                }

                cached.Sort((left, right) => right.Value.CompareTo(left.Value));
                var pinned = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in keep)
                {
                    if (pinned.Count == 3) break;
                    if (cached.Exists(item => item.Key == path)) pinned.Add(path);
                }
                int slots = 3 - pinned.Count;
                foreach (var item in cached)
                {
                    if (pinned.Contains(item.Key)) continue;
                    if (slots > 0) slots--;
                    else File.Delete(item.Key);
                }
            }
            catch (Exception e) { log?.Debug("清理主题字体缓存失败: " + AndroidFontJava.Error(e)); }
        }

        private static void Cache(AndroidFontJava java, string target, Action<string> writeTemporary)
        {
            if (!File.Exists(target))
            {
                EnsureDirectory(java, Path.GetDirectoryName(target));
                string temporary = TemporaryPath(target);
                try
                {
                    writeTemporary(temporary);
                    try { File.Move(temporary, target); }
                    catch (IOException) when (File.Exists(target)) { }
                }
                finally { DeleteTemporary(temporary); }
            }

            // Access time can be disabled by the filesystem. Record reuse with mtime.
            try
            {
                using (IDisposable file = java.New("java.io.File", target))
                    java.Call<bool>(file, "setLastModified", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
            catch { }
        }

        private static void EnsureDirectory(AndroidFontJava java, string path)
        {
            if (Directory.Exists(path)) return;
            using (IDisposable dir = java.New("java.io.File", path))
            {
                if (!java.Call<bool>(dir, "mkdirs") && !Directory.Exists(path))
                    throw new IOException("Cannot create font cache directory: " + path);
            }
        }

        private static void WriteSynced(AndroidFontJava java, string path, Action<IDisposable> write)
        {
            using (IDisposable stream = java.New("java.io.FileOutputStream", path))
            {
                try
                {
                    write(stream);
                    Sync(java, stream);
                }
                finally { java.CallVoid(stream, "close"); }
            }
        }

        private static void Sync(AndroidFontJava java, IDisposable file)
        {
            using (IDisposable descriptor = java.CallObject(file, "getFD"))
                java.CallVoid(descriptor, "sync");
        }

        private static string TemporaryPath(string path) => path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        private static void DeleteTemporary(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }
    }
}
