using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FairyGUI;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// FairyGUI 原生界面安全辅助与检视器。
    ///
    /// 隔离约定: 所有直接触碰 <c>FairyGUI.GRoot.inst</c> / <c>Stage.inst</c> / <c>UIPackage</c> 的代码均放在
    /// <c>[MethodImpl(MethodImplOptions.NoInlining)]</c> 私有方法中，外层公开 API 统一 <c>try/catch</c> 兜底，
    /// 确保在无 Unity/FairyGUI 运行时的单元测试进程里调用也不会抛 <c>SecurityException</c> 或 <c>NullReferenceException</c>。
    /// </summary>
    public static class FairyGuiHelper
    {
        /// <summary>当前进程是否可访问活着的 FairyGUI GRoot 与 Stage。</summary>
        public static bool IsAvailable
        {
            get
            {
                try { return RawIsAvailable(); }
                catch { return false; }
            }
        }

        /// <summary>返回当前 GRoot 单例；不可用时返回 null。</summary>
        public static GRoot GetRoot()
        {
            try { return RawGetRoot(); }
            catch { return null; }
        }

        /// <summary>
        /// 当前焦点是否位于任意文本输入框（<c>GTextInput</c> 或 <c>InputTextField</c>）。
        /// 带快捷键的模组应在响应按键前调用本方法，避免玩家在聊天/改名/搜索时误触快捷键。
        /// </summary>
        public static bool IsAnyTextInputFocused()
        {
            try { return RawIsAnyTextInputFocused(); }
            catch { return false; }
        }

        /// <summary>从 GRoot 按斜杠路径查找子节点（例如 <c>"BattleMain/TopRight/BtnMark"</c>，支持 <c>[index]</c>）。</summary>
        public static GObject FindByPath(string slashPath)
        {
            if (string.IsNullOrWhiteSpace(slashPath)) return null;
            try { return RawFindByPath(RawGetRoot(), slashPath); }
            catch { return null; }
        }

        /// <summary>从指定容器按斜杠路径查找子节点。</summary>
        public static GObject FindByPath(GComponent root, string slashPath)
        {
            if (root == null || string.IsNullOrWhiteSpace(slashPath)) return null;
            try { return RawFindByPath(root, slashPath); }
            catch { return null; }
        }

        /// <summary>安全从已加载的 FairyGUI UIPackage 创建对象；包未加载或条目不存在时返回 null。</summary>
        public static GObject TryCreateObject(string packageName, string itemName)
        {
            if (string.IsNullOrWhiteSpace(packageName) || string.IsNullOrWhiteSpace(itemName)) return null;
            try { return RawTryCreateObject(packageName, itemName); }
            catch { return null; }
        }

        /// <summary>
        /// 按候选顺序尝试创建第一个可用的 FairyGUI 对象，每项格式为 <c>"PackageName|ItemName"</c>
        /// （沉淀自 InMatchChatMod 的多包回退模式）。
        /// </summary>
        public static GObject TryCreateFirstAvailable(params string[] packagePipeItemCandidates)
        {
            if (packagePipeItemCandidates == null || packagePipeItemCandidates.Length == 0) return null;
            for (int i = 0; i < packagePipeItemCandidates.Length; i++)
            {
                string spec = packagePipeItemCandidates[i];
                if (string.IsNullOrWhiteSpace(spec)) continue;
                int sep = spec.IndexOf('|');
                if (sep <= 0 || sep >= spec.Length - 1) continue;
                string pkg = spec.Substring(0, sep).Trim();
                string item = spec.Substring(sep + 1).Trim();
                GObject created = TryCreateObject(pkg, item);
                if (created != null) return created;
            }
            return null;
        }

        /// <summary>获取当前鼠标悬停的 FairyGUI 节点信息；不可用或未命中时返回 null。</summary>
        public static FairyGuiNodeInfo InspectHovered()
        {
            try { return RawInspectHovered(); }
            catch { return null; }
        }

        /// <summary>
        /// 枚举当前 GRoot 下的窗口/组件树，供开发诊断、调试探针与 Dev MCP (<c>astral_dev_inspect_ui</c>) 使用。
        /// </summary>
        public static FairyGuiInspectionSnapshot InspectTree(int maxDepth = 4, int maxNodes = 200, string nameFilter = null)
        {
            if (maxDepth < 1) maxDepth = 1;
            if (maxDepth > 12) maxDepth = 12;
            if (maxNodes < 1) maxNodes = 1;
            if (maxNodes > 1000) maxNodes = 1000;

            try
            {
                return RawInspectTree(maxDepth, maxNodes, nameFilter);
            }
            catch (Exception ex)
            {
                return new FairyGuiInspectionSnapshot
                {
                    Available = false,
                    Detail = ex.GetType().Name + ": " + ex.Message
                };
            }
        }

        // =====================================================================
        // Raw 隔离层 (NoInlining)
        // =====================================================================

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool RawIsAvailable()
        {
            return GRoot.inst != null && Stage.inst != null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GRoot RawGetRoot()
        {
            return GRoot.inst;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool RawIsAnyTextInputFocused()
        {
            var root = GRoot.inst;
            if (root != null)
            {
                GObject focused = root.focus;
                if (focused is GTextInput) return true;
                if (focused != null && focused.displayObject is InputTextField) return true;
            }
            var stage = Stage.inst;
            if (stage != null && stage.focus is InputTextField) return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GObject RawFindByPath(GComponent root, string slashPath)
        {
            if (root == null) return null;
            string[] parts = slashPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            GObject cur = root;
            for (int i = 0; i < parts.Length; i++)
            {
                var comp = cur as GComponent;
                if (comp == null) return null;
                string seg = parts[i].Trim();
                if (seg.Length >= 3 && seg[0] == '[' && seg[seg.Length - 1] == ']')
                {
                    int idx;
                    if (!int.TryParse(seg.Substring(1, seg.Length - 2), out idx) || idx < 0 || idx >= comp.numChildren)
                        return null;
                    cur = comp.GetChildAt(idx);
                }
                else
                {
                    cur = comp.GetChild(seg);
                }
                if (cur == null) return null;
            }
            return cur;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GObject RawTryCreateObject(string packageName, string itemName)
        {
            if (UIPackage.GetByName(packageName) == null) return null;
            return UIPackage.CreateObject(packageName, itemName);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static FairyGuiNodeInfo RawInspectHovered()
        {
            var root = GRoot.inst;
            if (root == null) return null;
            GObject target = root.touchTarget;
            if (target == null) return null;
            return BuildNodeInfo(target, BuildFullPath(target));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static FairyGuiInspectionSnapshot RawInspectTree(int maxDepth, int maxNodes, string nameFilter)
        {
            var root = GRoot.inst;
            if (root == null)
            {
                return new FairyGuiInspectionSnapshot
                {
                    Available = false,
                    Detail = "GRoot.inst 为 null"
                };
            }

            var snap = new FairyGuiInspectionSnapshot
            {
                Available = true,
                TextInputFocused = RawIsAnyTextInputFocused(),
                Hovered = RawInspectHovered()
            };

            int visited = 0;
            bool truncated = false;
            bool hasFilter = !string.IsNullOrWhiteSpace(nameFilter);

            int count = root.numChildren;
            for (int i = 0; i < count; i++)
            {
                if (visited >= maxNodes)
                {
                    truncated = true;
                    break;
                }
                GObject child = root.GetChildAt(i);
                if (child == null) continue;
                string childSeg = string.IsNullOrEmpty(child.name) ? ("[" + i + "]") : child.name;
                var node = Walk(child, childSeg, 1, maxDepth, maxNodes, hasFilter ? nameFilter.Trim() : null, ref visited, ref truncated);
                if (node != null) snap.Roots.Add(node);
            }

            snap.TotalVisited = visited;
            snap.Truncated = truncated;
            return snap;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static FairyGuiNodeInfo Walk(
            GObject obj,
            string path,
            int depth,
            int maxDepth,
            int maxNodes,
            string filter,
            ref int visited,
            ref bool truncated)
        {
            if (obj == null) return null;
            if (visited >= maxNodes)
            {
                truncated = true;
                return null;
            }

            bool selfMatches = string.IsNullOrEmpty(filter)
                || (!string.IsNullOrEmpty(obj.name) && obj.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                || obj.GetType().Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || (!string.IsNullOrEmpty(obj.resourceURL) && obj.resourceURL.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);

            var info = BuildNodeInfo(obj, path);
            var comp = obj as GComponent;
            if (comp != null && depth < maxDepth)
            {
                int childCount = comp.numChildren;
                for (int i = 0; i < childCount; i++)
                {
                    if (visited >= maxNodes)
                    {
                        truncated = true;
                        break;
                    }
                    GObject c = comp.GetChildAt(i);
                    if (c == null) continue;
                    string seg = string.IsNullOrEmpty(c.name) ? ("[" + i + "]") : c.name;
                    var childInfo = Walk(c, path + "/" + seg, depth + 1, maxDepth, maxNodes, filter, ref visited, ref truncated);
                    if (childInfo != null) info.Children.Add(childInfo);
                }
            }

            if (!selfMatches && info.Children.Count == 0)
                return null;

            visited++;
            return info;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static FairyGuiNodeInfo BuildNodeInfo(GObject obj, string path)
        {
            var info = new FairyGuiNodeInfo
            {
                Name = obj.name ?? string.Empty,
                Path = path ?? string.Empty,
                TypeName = obj.GetType().Name,
                ResourceUrl = obj.resourceURL ?? string.Empty,
                X = obj.x,
                Y = obj.y,
                Width = obj.width,
                Height = obj.height,
                Visible = obj.visible,
                Touchable = obj.touchable
            };

            if (obj.packageItem != null)
            {
                info.ItemName = obj.packageItem.name ?? string.Empty;
                if (obj.packageItem.owner != null)
                    info.PackageName = obj.packageItem.owner.name ?? string.Empty;
            }

            if (obj is GComponent comp)
            {
                info.ChildCount = comp.numChildren;
            }

            string text = null;
            if (obj is GTextField tf) text = tf.text;
            else if (obj is GLabel lbl) text = lbl.title;
            else if (obj is GButton btn) text = btn.title;
            if (!string.IsNullOrEmpty(text))
            {
                info.TextPreview = text.Length > 64 ? text.Substring(0, 64) + "..." : text;
            }

            return info;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string BuildFullPath(GObject obj)
        {
            var parts = new List<string>();
            GObject cur = obj;
            int guard = 0;
            while (cur != null && !(cur is GRoot) && guard++ < 32)
            {
                parts.Add(string.IsNullOrEmpty(cur.name) ? cur.GetType().Name : cur.name);
                cur = cur.parent;
            }
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
