using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    public sealed class AtlasFrame
    {
        public string Name { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int SourceWidth { get; set; }
        public int SourceHeight { get; set; }
        public int TrimOffsetX { get; set; }
        public int TrimOffsetY { get; set; }
        public float PivotX { get; set; } = 0.5f;
        public float PivotY { get; set; } = 0.1f;
        public bool HasPivot { get; set; }
        /// <summary>多页图集中的页码（从 0 开始，单页图集恒为 0）。</summary>
        public int Page { get; set; }
        /// <summary>可选单帧覆盖的图集文件名（留空则按 meta.pages[Page] 或规则默认 AtlasFile）。</summary>
        public string Image { get; set; } = "";
    }

    public static class AtlasParser
    {
        /// <summary>按固定网格切分雪碧图（无需外部 atlas JSON 也能直接切片播放）。</summary>
        public static List<AtlasFrame> BuildGridFrames(
            int textureWidth,
            int textureHeight,
            int cols,
            int rows,
            int cellWidth,
            int cellHeight,
            int frameCount,
            float pivotX = 0.5f,
            float pivotY = 0.1f)
        {
            var result = new List<AtlasFrame>();
            if (textureWidth <= 0 || textureHeight <= 0) return result;

            int c = cols > 0 ? cols : (cellWidth > 0 ? textureWidth / cellWidth : 0);
            int r = rows > 0 ? rows : (cellHeight > 0 ? textureHeight / cellHeight : 0);
            if (c <= 0 || r <= 0) return result;

            int cw = cellWidth > 0 ? cellWidth : textureWidth / c;
            int ch = cellHeight > 0 ? cellHeight : textureHeight / r;
            if (cw <= 0 || ch <= 0) return result;

            int total = frameCount > 0 ? Math.Min(frameCount, c * r) : c * r;
            for (int i = 0; i < total; i++)
            {
                int col = i % c;
                int row = i / c;
                int x = col * cw;
                int y = row * ch;
                if (x + cw > textureWidth || y + ch > textureHeight) break;
                result.Add(new AtlasFrame
                {
                    Name = i.ToString("D4", CultureInfo.InvariantCulture),
                    X = x,
                    Y = y,
                    Width = cw,
                    Height = ch,
                    SourceWidth = cw,
                    SourceHeight = ch,
                    PivotX = pivotX,
                    PivotY = pivotY,
                    HasPivot = true
                });
            }
            return result;
        }

        /// <summary>从解析后的 JSON 字典（TexturePacker Hash 或 Array 格式）提取 Atlas 帧列表。</summary>
        public static List<AtlasFrame> ParseFromJsonObject(IDictionary<string, object> root)
        {
            return ParseFromJsonObject(root, out _);
        }

        /// <summary>
        /// 从解析后的 JSON 字典提取 Atlas 帧列表，并解析多页图集的 <c>meta.pages</c> 图片文件名列表（单页返回空或 1 项）。
        /// </summary>
        public static List<AtlasFrame> ParseFromJsonObject(IDictionary<string, object> root, out List<string> pageImages)
        {
            var frames = new List<AtlasFrame>();
            pageImages = new List<string>();
            if (root == null) return frames;

            if (FindIgnoreCase(root, "meta") is IDictionary<string, object> meta)
            {
                if (FindIgnoreCase(meta, "pages") is IList pagesList)
                {
                    for (int i = 0; i < pagesList.Count; i++)
                    {
                        if (pagesList[i] is IDictionary<string, object> pageObj)
                        {
                            string img = AsString(FindIgnoreCase(pageObj, "image"));
                            if (!string.IsNullOrEmpty(img)) pageImages.Add(img);
                        }
                        else if (pagesList[i] is string imgStr && !string.IsNullOrEmpty(imgStr))
                        {
                            pageImages.Add(imgStr);
                        }
                    }
                }
                else
                {
                    string singleImg = AsString(FindIgnoreCase(meta, "image"));
                    if (!string.IsNullOrEmpty(singleImg)) pageImages.Add(singleImg);
                }
            }

            object rawFrames = FindIgnoreCase(root, "frames");
            if (rawFrames is IDictionary<string, object> dict)
            {
                foreach (var kv in dict)
                {
                    if (kv.Value is IDictionary<string, object> item)
                    {
                        var frame = ParseSingleFrame(kv.Key, item);
                        if (frame != null) frames.Add(frame);
                    }
                }
                frames.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            }
            else if (rawFrames is IList list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is IDictionary<string, object> item)
                    {
                        string name = AsString(FindIgnoreCase(item, "filename")) ?? AsString(FindIgnoreCase(item, "name")) ?? i.ToString("D4", CultureInfo.InvariantCulture);
                        var frame = ParseSingleFrame(name, item);
                        if (frame != null) frames.Add(frame);
                    }
                }
            }
            return frames;
        }

        private static AtlasFrame ParseSingleFrame(string name, IDictionary<string, object> item)
        {
            if (!(FindIgnoreCase(item, "frame") is IDictionary<string, object> rect))
                rect = item;

            int x = AsInt(FindIgnoreCase(rect, "x"));
            int y = AsInt(FindIgnoreCase(rect, "y"));
            int w = AsInt(FindIgnoreCase(rect, "w"));
            if (w <= 0) w = AsInt(FindIgnoreCase(rect, "width"));
            int h = AsInt(FindIgnoreCase(rect, "h"));
            if (h <= 0) h = AsInt(FindIgnoreCase(rect, "height"));
            if (w <= 0 || h <= 0) return null;

            var f = new AtlasFrame
            {
                Name = name ?? "",
                X = x,
                Y = y,
                Width = w,
                Height = h,
                SourceWidth = w,
                SourceHeight = h
            };

            if (FindIgnoreCase(item, "sourceSize") is IDictionary<string, object> srcSize)
            {
                int sw = AsInt(FindIgnoreCase(srcSize, "w"));
                int sh = AsInt(FindIgnoreCase(srcSize, "h"));
                if (sw > 0) f.SourceWidth = sw;
                if (sh > 0) f.SourceHeight = sh;
            }
            if (FindIgnoreCase(item, "spriteSourceSize") is IDictionary<string, object> sss)
            {
                f.TrimOffsetX = AsInt(FindIgnoreCase(sss, "x"));
                f.TrimOffsetY = AsInt(FindIgnoreCase(sss, "y"));
            }
            if (FindIgnoreCase(item, "pivot") is IDictionary<string, object> piv)
            {
                f.PivotX = AsFloat(FindIgnoreCase(piv, "x"), 0.5f);
                f.PivotY = AsFloat(FindIgnoreCase(piv, "y"), 0.1f);
                f.HasPivot = true;
            }
            f.Page = Math.Max(0, AsInt(FindIgnoreCase(item, "page"), 0));
            string frameImg = AsString(FindIgnoreCase(item, "image"));
            if (!string.IsNullOrEmpty(frameImg)) f.Image = frameImg;
            return f;
        }

        private static object FindIgnoreCase(IDictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            if (dict.TryGetValue(key, out object v)) return v;
            foreach (var kv in dict)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }

        private static string AsString(object v) => v as string ?? (v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null);

        private static int AsInt(object v, int fallback = 0)
        {
            if (v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static float AsFloat(object v, float fallback)
        {
            if (v == null) return fallback;
            try { return Convert.ToSingle(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }
    }
}
