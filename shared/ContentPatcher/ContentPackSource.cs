using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>内容包只读文件抽象（统一散文件夹与单文件 .zip/.cskin 流式读取）。</summary>
    public interface IContentPackSource : IDisposable
    {
        string SourceName { get; }
        bool IsArchive { get; }
        bool Exists(string relativePath);
        byte[] ReadBytes(string relativePath);
        string ReadText(string relativePath);
        IEnumerable<string> ListFiles(string prefix = "");
        /// <summary>若底层是物理磁盘文件且可直接供原生解码器（如 CRI Player.SetFile）读取，返回绝对路径；否则返回 null。</summary>
        string TryGetPhysicalPath(string relativePath);
    }

    public sealed class DirectoryContentPackSource : IContentPackSource
    {
        private readonly string _root;
        private readonly string _fullRoot;

        public string SourceName { get; }
        public bool IsArchive => false;

        public DirectoryContentPackSource(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("目录路径不能为空");
            _root = Path.GetFullPath(directoryPath);
            _fullRoot = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            SourceName = Path.GetFileName(_root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        public string ResolveSafePath(string relativePath)
        {
            string norm = ContentPackRules.NormalizeRelativePath(relativePath);
            string full = Path.GetFullPath(Path.Combine(_root, norm.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(_fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("路径越界: " + relativePath);
            return full;
        }

        public bool Exists(string relativePath)
        {
            try { return File.Exists(ResolveSafePath(relativePath)); }
            catch { return false; }
        }

        public byte[] ReadBytes(string relativePath)
        {
            string path = ResolveSafePath(relativePath);
            return File.ReadAllBytes(path);
        }

        public string ReadText(string relativePath)
        {
            string path = ResolveSafePath(relativePath);
            return File.ReadAllText(path, Encoding.UTF8);
        }

        public IEnumerable<string> ListFiles(string prefix = "")
        {
            if (!Directory.Exists(_root)) yield break;
            string normPrefix = string.IsNullOrWhiteSpace(prefix) ? "" : ContentPackRules.NormalizeRelativePath(prefix).TrimEnd('/') + "/";
            foreach (string file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
            {
                string full = Path.GetFullPath(file);
                if (!full.StartsWith(_fullRoot, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = full.Substring(_fullRoot.Length).Replace('\\', '/');
                if (normPrefix.Length == 0 || rel.StartsWith(normPrefix, StringComparison.OrdinalIgnoreCase))
                    yield return rel;
            }
        }

        public string TryGetPhysicalPath(string relativePath)
        {
            try
            {
                string path = ResolveSafePath(relativePath);
                return File.Exists(path) ? path : null;
            }
            catch { return null; }
        }

        public void Dispose() { }
    }
}
