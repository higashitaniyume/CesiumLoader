using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CesiumLoader.ContentPatcher
{
    public sealed class ContentPackManifest
    {
        public string Format { get; set; } = "1.0";
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Author { get; set; } = "";
        public string Version { get; set; } = "1.0.0";
        public string Description { get; set; } = "";
        public string MinimumSdkVersion { get; set; } = "";
        public List<ContentPackDependency> Dependencies { get; set; } = new List<ContentPackDependency>();
        public Dictionary<string, ContentConfigSchemaEntry> ConfigSchema { get; set; } = new Dictionary<string, ContentConfigSchemaEntry>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class ContentPackDependency
    {
        public string Id { get; set; } = "";
        public bool IsRequired { get; set; } = true;
    }

    public sealed class ContentConfigSchemaEntry
    {
        public string AllowValues { get; set; } = "";
        public string Default { get; set; } = "";
        public bool AllowMultiple { get; set; }
        public string Description { get; set; } = "";
    }

    public static class ContentPackRules
    {
        public const int MaxIncludeDepth = 8;
        public const int MaxArchiveEntries = 8192;
        public const long MaxArchiveEntryBytes = 128L * 1024 * 1024;
        private static readonly Regex SafeIdRegex = new Regex("^[A-Za-z0-9._-]{1,120}$", RegexOptions.Compiled);

        public static bool IsValidPackId(string id)
        {
            return !string.IsNullOrWhiteSpace(id)
                && SafeIdRegex.IsMatch(id)
                && id != "."
                && id != ".."
                && !id.Contains("..");
        }

        public static string NormalizeRelativePath(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative))
                throw new ArgumentException("相对路径不能为空");
            if (relative.IndexOf(':') >= 0 || relative.StartsWith("/", StringComparison.Ordinal) || relative.StartsWith("\\", StringComparison.Ordinal))
                throw new ArgumentException("资源路径不允许为绝对路径或包含盘符: " + relative);

            string norm = relative.Replace('\\', '/').Trim();
            while (norm.StartsWith("./", StringComparison.Ordinal))
                norm = norm.Substring(2);

            string[] parts = norm.Split('/');
            var clean = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0 || part == ".") continue;
                if (part == "..")
                    throw new ArgumentException("资源路径不允许包含上级目录跳转 (..): " + relative);
                clean.Add(part);
            }

            if (clean.Count == 0)
                throw new ArgumentException("无效的资源相对路径: " + relative);

            return string.Join("/", clean);
        }

        public static void ValidateManifest(ContentPackManifest m, string fallbackId)
        {
            if (m == null) throw new InvalidOperationException("manifest.json 为空或格式无效");
            if (string.IsNullOrWhiteSpace(m.Id)) m.Id = fallbackId ?? "";
            if (!IsValidPackId(m.Id))
                throw new InvalidOperationException("内容包 Id 无效（仅支持字母/数字/点/下划线/短横线）: " + m.Id);
            if (string.IsNullOrWhiteSpace(m.Name)) m.Name = m.Id;
            if (m.Dependencies == null) m.Dependencies = new List<ContentPackDependency>();
            if (m.ConfigSchema == null) m.ConfigSchema = new Dictionary<string, ContentConfigSchemaEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
