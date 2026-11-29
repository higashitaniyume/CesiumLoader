using System;
using System.Collections.Generic;
using System.IO;

namespace CardSkinMod
{
    // 只在后台读取静态卡图的压缩数据。Unity 纹理由 CardTextureLoader 在主线程创建。
    internal sealed class CardSkinStartupImages
    {
        private const int MaxFiles = 128;
        private const int MaxBytes = 16 * 1024 * 1024;

        private sealed class Image
        {
            internal long WriteTicks;
            internal byte[] Bytes;
        }

        private readonly Dictionary<string, Image> _images = new Dictionary<string, Image>(StringComparer.Ordinal);
        internal int Count => _images.Count;

        internal static CardSkinStartupImages Read(CardSkinModel model)
        {
            var result = new CardSkinStartupImages();
            int remaining = MaxBytes;
            foreach (string file in model.AssetKeyFiles.Values)
            {
                if (remaining == 0 || result.Count >= MaxFiles) break;
                if (result._images.ContainsKey(file)) continue;

                try
                {
                    long ticks = File.GetLastWriteTimeUtc(file).Ticks;
                    byte[] bytes = ReadWithinBudget(file, remaining);
                    if (bytes == null || File.GetLastWriteTimeUtc(file).Ticks != ticks) continue;

                    result._images.Add(file, new Image { WriteTicks = ticks, Bytes = bytes });
                    remaining -= bytes.Length;
                }
                catch { }
            }
            return result;
        }

        // 只通过 Stream 读取。平台缺少读取 API 时，卡图仍会走原来的加载路径。
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static byte[] ReadWithinBudget(string file, int budget)
        {
            using (Stream stream = File.OpenRead(file))
            {
                long length = stream.Length;
                if (length <= 0 || length > budget) return null;

                byte[] bytes = new byte[(int)length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) return null;
                    offset += count;
                }
                return bytes;
            }
        }

        internal byte[] Take(string file)
        {
            Image image;
            if (!_images.TryGetValue(file, out image)) return null;
            _images.Remove(file);
            try { return File.GetLastWriteTimeUtc(file).Ticks == image.WriteTicks ? image.Bytes : null; }
            catch { return null; }
        }
    }
}

