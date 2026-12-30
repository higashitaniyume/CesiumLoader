using System;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using FairyGUI;
using UnityEngine;

namespace CesiumLoader.SDK.UserInterface
{
    // 主线程驱动。关闭时只检查快捷键，不扫描目录、读取配置或创建 UI。
    internal static class ModSwitchPanel
    {
        private const int PageSize = 6;
        private const int Width = 580, Height = 550;
        // 独立存放 FairyGUI 句柄。没有游戏程序集时也能调用 Tick / Close。
        private static class View { internal static GComponent Layer; }
        private static bool _open;
        private static int _page, _count;
        private static float _width, _height;
        private static bool _close, _redraw;
        private static string _message;
        private static ModContext _pending;
        private static bool _wanted;

        internal static void Tick()
        {
            try
            {
                if (ModHost.IsQuitting) return;
                if (_close) { Close(); return; }
                bool shortcut = (InputService.IsKeyHeld(KeyCode.LeftControl) || InputService.IsKeyHeld(KeyCode.RightControl)) &&
                    InputService.IsKeyPressed(KeyCode.F10);
                if (shortcut && !InputService.IsKeyboardCaptured && !FairyGuiHelper.IsAnyTextInputFocused() && Focused())
                {
                    if (_open) { Close(); return; }
                    _open = true;
                    _page = 0;
                    _message = null;
                    _redraw = true;
                }
                if (!_open) return;
                UpdatePanel();
            }
            catch (Exception ex)
            {
                Close();
                SdkLog.Warn("ModSwitch", "无法显示模组开关: " + ex.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Focused() { return Application.isFocused; }

        // 等点击事件派发结束后再执行开关和重绘，避免释放正在派发事件的节点。
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void UpdatePanel()
        {
            var root = FairyGuiHelper.GetRoot();
            var layer = View.Layer;
            if (root == null || root.width <= 0 || root.height <= 0 ||
                (layer != null && (layer.isDisposed || layer.parent != root)) ||
                (InputService.IsKeyPressed(KeyCode.Escape) && !FairyGuiHelper.IsAnyTextInputFocused()))
            {
                Close();
                return;
            }
            if (_pending != null)
            {
                var item = _pending;
                _pending = null;
                _message = ModHotToggle.TrySet(item, _wanted) ? null : "切换未生效，请确认配置可写或稍后重试";
                _redraw = true;
            }
            if (!_redraw && _count == ModRegistry.Count && root.width == _width && root.height == _height) return;
            _redraw = false;
            RemoveLayer();
            _width = root.width;
            _height = root.height;
            layer = View.Layer = new GComponent { name = "CesiumModSwitch", sortingOrder = 1000 };
            layer.SetSize(_width, _height);
            root.AddChild(layer);
            var mask = new GGraph();
            mask.DrawRect(_width, _height, 0, Color.clear, new Color(0, 0, 0, 0.48f));
            mask.onClick.Add(() => _close = true);
            layer.AddChild(mask);

            var panel = new GComponent { opaque = true };
            float scale = Math.Min(1f, Math.Min(_width / (Width + 24), _height / (Height + 24)));
            panel.SetSize(Width, Height);
            panel.SetScale(scale, scale);
            panel.SetXY((_width - Width * scale) / 2, (_height - Height * scale) / 2);
            layer.AddChild(panel);
            Fill(panel, Width, Height, 0x18233A);
            Label(panel, "模组开关", 26, 15, 350, 29);
            Button(panel, "关闭", 450, 16, 104, 0x344462, () => _close = true);
            Label(panel, _message ?? "仅切换已加载模组的功能，配置开关会自动保存。", 26, 63, 528, 18);

            var mods = ModRegistry.All;
            _count = mods.Count;
            int pages = Math.Max(1, (_count + PageSize - 1) / PageSize);
            _page = Math.Min(Math.Max(_page, 0), pages - 1);
            for (int row = 0; row < PageSize && _page * PageSize + row < _count; row++)
                Row(panel, mods[_page * PageSize + row], 117 + row * 58);
            if (_count == 0) Label(panel, "暂无已加载的模组", 26, 127, 500, 21);
            Button(panel, "上一页", 26, 482, 126, 0x344462, _page == 0 ? (EventCallback0)null : () => Page(-1));
            Label(panel, (_page + 1) + " / " + pages, 166, 482, 248, 21, true);
            Button(panel, "下一页", 428, 482, 126, 0x344462, _page + 1 == pages ? (EventCallback0)null : () => Page(1));
        }

        private static void Row(GComponent panel, ModContext ctx, int y)
        {
            string title = ctx.ModId;
            try { if (!string.IsNullOrEmpty(ctx.Mod?.Name)) title = ctx.Mod.Name; } catch { }
            Label(panel, title, 26, y, 370, 21);
            bool enabled;
            if (!ModHotToggle.TryGet(ctx, out enabled))
            {
                Button(panel, ctx.State == ModLifecycleState.Initialized ? "无热开关" : "未就绪",
                    416, y, 138, 0x344462, null);
                return;
            }
            Button(panel, enabled ? "已启用" : "已停用", 416, y, 138, enabled ? 0x11765D : 0x465677,
                () => { _pending = ctx; _wanted = !enabled; });
        }

        private static void Page(int delta) { _page += delta; _message = null; _redraw = true; }

        private static void Fill(GComponent parent, int width, int height, int rgb)
        {
            var shape = new GGraph { touchable = false };
            var color = new Color((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
            shape.DrawRoundRect(width, height, color, new float[] { 12, 12, 12, 12 });
            parent.AddChild(shape);
        }

        private static void Label(GComponent parent, string text, int x, int y, int width, int size, bool center = false)
        {
            var field = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            field.SetXY(x, y);
            field.SetSize(width, 46);
            field.align = center ? AlignType.Center : AlignType.Left;
            field.verticalAlign = VertAlignType.Middle;
            var format = field.textFormat;
            format.size = size;
            format.color = Color.white;
            field.textFormat = format;
            field.text = text;
            parent.AddChild(field);
        }

        private static void Button(GComponent parent, string text, int x, int y, int width, int rgb, EventCallback0 click)
        {
            var button = new GComponent { opaque = true, touchable = click != null, alpha = click == null ? 0.55f : 1f };
            button.SetXY(x, y);
            button.SetSize(width, 46);
            Fill(button, width, 46, rgb);
            Label(button, text, 0, 0, width, 20, true);
            if (click != null) button.onClick.Add(click);
            parent.AddChild(button);
        }

        internal static void RefreshIfOpen()
        {
            if (_open) _redraw = true;
        }

        internal static void Close()
        {
            _pending = null;
            _close = _redraw = false;
            if (!_open) return;
            _open = false;
            try { RemoveLayer(); } catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RemoveLayer()
        {
            var old = View.Layer;
            View.Layer = null;
            if (old == null || old.isDisposed) return;
            old.RemoveFromParent();
            old.Dispose();
        }
    }
}
