using System;
using System.IO;
using System.Text;

namespace CesiumOverlayMod
{
    // A zero-byte file can be left by an interrupted save. Never treat a failed
    // read or a nonempty file with an unknown version as an empty configuration.
    internal static class ScreenKeyFile
    {
        private static string Read(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Length > ScreenKeyOptions.MaxBytes) return null;
                    using (var reader = new StreamReader(stream, Encoding.UTF8, false))
                        return reader.ReadToEnd();
                }
            }
            catch (FileNotFoundException) { return ""; }
            catch (DirectoryNotFoundException) { return ""; }
        }

        internal static ScreenKeyOptions Load(string path)
        {
            string raw = Read(path);
            if (raw == "") raw = Read(path + ".bak");
            return ScreenKeyOptions.Parse(raw);
        }

        internal static void Save(string path, ScreenKeyOptions options)
        {
            string text = options.Encode();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".overlay-tmp";
            File.WriteAllText(temp, text);
            if (File.ReadAllText(temp) != text) throw new IOException("Incomplete screen key settings");

            // File.Replace is unavailable in some Android players. Keep a verified
            // copy across the delete/move gap and never truncate the live file.
            string backup = path + ".bak";
            File.WriteAllText(backup, text);
            if (File.ReadAllText(backup) != text) throw new IOException("Incomplete screen key backup");
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }
    }
}
