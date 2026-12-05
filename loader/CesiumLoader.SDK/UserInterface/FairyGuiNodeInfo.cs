using System;
using System.Collections.Generic;
using System.Text;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// FairyGUI 节点的可序列化快照（纯托管 POCO，脱离 Unity/FairyGUI 运行时也可构造与序列化）。
    /// </summary>
    public sealed class FairyGuiNodeInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string TypeName { get; set; } = string.Empty;
        public string ResourceUrl { get; set; } = string.Empty;
        public string PackageName { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
        public bool Visible { get; set; }
        public bool Touchable { get; set; }
        public string TextPreview { get; set; } = string.Empty;
        public int ChildCount { get; set; }
        public List<FairyGuiNodeInfo> Children { get; set; } = new List<FairyGuiNodeInfo>();

        internal void AppendJson(StringBuilder sb)
        {
            sb.Append('{');
            sb.Append("\"name\":").Append(JsonStr(Name));
            sb.Append(",\"path\":").Append(JsonStr(Path));
            sb.Append(",\"type\":").Append(JsonStr(TypeName));
            if (!string.IsNullOrEmpty(ResourceUrl))
                sb.Append(",\"resourceUrl\":").Append(JsonStr(ResourceUrl));
            if (!string.IsNullOrEmpty(PackageName))
                sb.Append(",\"package\":").Append(JsonStr(PackageName));
            if (!string.IsNullOrEmpty(ItemName))
                sb.Append(",\"item\":").Append(JsonStr(ItemName));
            sb.Append(",\"x\":").Append(FormatFloat(X));
            sb.Append(",\"y\":").Append(FormatFloat(Y));
            sb.Append(",\"w\":").Append(FormatFloat(Width));
            sb.Append(",\"h\":").Append(FormatFloat(Height));
            sb.Append(",\"visible\":").Append(Visible ? "true" : "false");
            sb.Append(",\"touchable\":").Append(Touchable ? "true" : "false");
            if (!string.IsNullOrEmpty(TextPreview))
                sb.Append(",\"text\":").Append(JsonStr(TextPreview));
            sb.Append(",\"childCount\":").Append(ChildCount);
            if (Children != null && Children.Count > 0)
            {
                sb.Append(",\"children\":[");
                for (int i = 0; i < Children.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Children[i].AppendJson(sb);
                }
                sb.Append(']');
            }
            sb.Append('}');
        }

        internal void AppendText(StringBuilder sb, int indent)
        {
            for (int i = 0; i < indent; i++) sb.Append("  ");
            sb.Append(string.IsNullOrEmpty(Name) ? "(unnamed)" : Name);
            sb.Append(" [").Append(TypeName).Append(']');
            if (!string.IsNullOrEmpty(PackageName) || !string.IsNullOrEmpty(ItemName))
                sb.Append(" <").Append(PackageName).Append('|').Append(ItemName).Append('>');
            sb.Append(" (").Append(FormatFloat(X)).Append(',').Append(FormatFloat(Y))
              .Append(' ').Append(FormatFloat(Width)).Append('x').Append(FormatFloat(Height)).Append(')');
            if (!Visible) sb.Append(" [hidden]");
            if (!string.IsNullOrEmpty(TextPreview)) sb.Append(" \"").Append(TextPreview).Append('"');
            sb.AppendLine();

            if (Children != null)
            {
                for (int i = 0; i < Children.Count; i++)
                    Children[i].AppendText(sb, indent + 1);
            }
        }

        internal static string FormatFloat(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return "0";
            return Math.Round(v, 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static string JsonStr(string s)
        {
            if (s == null) return "\"\"";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append(' ');
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }
    }

    /// <summary>FairyGUI GRoot 检视快照。</summary>
    public sealed class FairyGuiInspectionSnapshot
    {
        public bool Available { get; set; }
        public string Detail { get; set; } = string.Empty;
        public bool TextInputFocused { get; set; }
        public int TotalVisited { get; set; }
        public bool Truncated { get; set; }
        public FairyGuiNodeInfo Hovered { get; set; }
        public List<FairyGuiNodeInfo> Roots { get; set; } = new List<FairyGuiNodeInfo>();

        public string ToJson()
        {
            var sb = new StringBuilder(512);
            sb.Append('{');
            sb.Append("\"available\":").Append(Available ? "true" : "false");
            sb.Append(",\"detail\":").Append(FairyGuiNodeInfo.JsonStr(Detail));
            sb.Append(",\"textInputFocused\":").Append(TextInputFocused ? "true" : "false");
            sb.Append(",\"totalVisited\":").Append(TotalVisited);
            sb.Append(",\"truncated\":").Append(Truncated ? "true" : "false");
            if (Hovered != null)
            {
                sb.Append(",\"hovered\":");
                Hovered.AppendJson(sb);
            }
            else
            {
                sb.Append(",\"hovered\":null");
            }
            sb.Append(",\"roots\":[");
            if (Roots != null)
            {
                for (int i = 0; i < Roots.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Roots[i].AppendJson(sb);
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"FairyGUI: available={Available}, textInputFocused={TextInputFocused}, visited={TotalVisited}, truncated={Truncated}");
            if (!string.IsNullOrEmpty(Detail)) sb.AppendLine("Detail: " + Detail);
            if (Hovered != null)
                sb.AppendLine($"Hovered: {Hovered.Path} [{Hovered.TypeName}] ({Hovered.PackageName}|{Hovered.ItemName})");
            if (Roots != null)
            {
                for (int i = 0; i < Roots.Count; i++)
                    Roots[i].AppendText(sb, 0);
            }
            return sb.ToString();
        }
    }
}
