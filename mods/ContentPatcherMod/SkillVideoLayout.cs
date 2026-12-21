using System;
using FairyGUI;
using UI;
using UnityEngine;
using CesiumLoader.ContentPatcher;

namespace ContentPatcherMod
{
    // SkillWindow normally sizes loader_Character for 75:54. Only change that graph.
    internal sealed class SkillVideoLayout
    {
        private const long PendingWindowTicks = TimeSpan.TicksPerMillisecond * 1000;

        private GGraph _graph;
        private float _width, _height, _x, _y;
        private float _parentWidth, _parentHeight;
        private long _pendingUntilUtcTicks;

        internal void Begin(bool fullscreen)
        {
            Reset();
            if (fullscreen) _pendingUntilUtcTicks = DateTime.UtcNow.Ticks + PendingWindowTicks;
        }

        internal void Reset()
        {
            _pendingUntilUtcTicks = 0;
            var graph = _graph;
            _graph = null;
            if (graph == null || graph.isDisposed) return;

            float w = _width, h = _height, x = _x, y = _y;
            var parent = graph.parent;
            if (parent != null && _parentWidth > 0f && _parentHeight > 0f)
            {
                SkillVideoFit.ComputeRestoredRect(
                    _width, _height, _x, _y,
                    _parentWidth, _parentHeight,
                    parent.width, parent.height,
                    out w, out h, out x, out y);
            }
            graph.SetSize(w, h, true);
            graph.SetXY(x, y);
        }

        private static GGraph Find(GObject obj, int depth)
        {
            if (obj == null || obj.isDisposed || !obj.visible || depth > 10) return null;
            if (obj is UISkillWindow window) return window.loader_Character;
            if (obj is GComponent group)
                for (int i = group.numChildren - 1; i >= 0; i--)
                {
                    var graph = Find(group.GetChildAt(i), depth + 1);
                    if (graph != null) return graph;
                }
            return null;
        }

        internal void Update()
        {
            if (_graph == null && _pendingUntilUtcTicks == 0) return;
            var root = GRoot.inst;
            if (root == null)
            {
                if (_graph != null) Reset();
                else if (DateTime.UtcNow.Ticks >= _pendingUntilUtcTicks) _pendingUntilUtcTicks = 0;
                return;
            }
            if (_graph == null)
            {
                if (DateTime.UtcNow.Ticks >= _pendingUntilUtcTicks)
                {
                    _pendingUntilUtcTicks = 0;
                    return;
                }
                var graph = Find(root, 0);
                if (graph == null || !graph.onStage || graph.parent == null) return;
                _width = graph.width;
                _height = graph.height;
                _x = graph.x;
                _y = graph.y;
                _parentWidth = graph.parent.width;
                _parentHeight = graph.parent.height;
                _graph = graph;
                _pendingUntilUtcTicks = 0;
            }
            if (_graph.isDisposed || !_graph.onStage || _graph.parent == null)
            {
                Reset();
                return;
            }
            var parent = _graph.parent;
            Vector2 start = root.TransformPoint(new Vector2(0, 0), parent);
            Vector2 end = root.TransformPoint(new Vector2(root.width, root.height), parent);
            float sx = _graph.scaleX, sy = _graph.scaleY;
            if (sx <= 0 || sy <= 0 || end.x <= start.x || end.y <= start.y) return;
            SkillVideoFit.Cover(end.x - start.x, end.y - start.y, out float w, out float h);
            _graph.SetSize(w / sx, h / sy, true);
            _graph.xMin = start.x + (end.x - start.x - w) / 2 + _graph.pivotX * (w - w / sx);
            _graph.yMin = start.y + (end.y - start.y - h) / 2 + _graph.pivotY * (h - h / sy);
        }
    }
}
