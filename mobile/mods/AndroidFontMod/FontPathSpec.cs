using System;
using System.Globalization;

namespace FontMod
{
    internal static class FontPathSpec
    {
        internal static bool TryParse(string value, int defaultFaceIndex, out string path, out int faceIndex)
        {
            path = (value ?? "").Trim().Trim('"');
            faceIndex = defaultFaceIndex;
            int suffix = path.LastIndexOf('#');
            if (suffix >= 0)
            {
                if (!int.TryParse(path.Substring(suffix + 1), NumberStyles.None, CultureInfo.InvariantCulture, out faceIndex))
                    return false;
                path = path.Substring(0, suffix).TrimEnd().TrimEnd('"');
            }
            return path.Length > 0 && faceIndex >= 0;
        }

        internal static string Format(string path, int faceIndex)
        {
            return path + "#" + faceIndex.ToString(CultureInfo.InvariantCulture);
        }

        internal static bool IsPath(string value)
        {
            return value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0;
        }
    }
}
