using System;
using System.Collections.Generic;
using System.Reflection;
using CesiumLoader.SDK.Runtime;
using FairyGUI;
using UnityEngine;

namespace CesiumOverlayMod
{
    public sealed partial class OverlayController
    {
        private sealed class CircleHit : IHitTest
        {
            private readonly ScreenKeyGesture gesture;
            internal CircleHit(ScreenKeyGesture gesture) { this.gesture = gesture; }

            public bool HitTest(Rect rect, Vector2 point)
            {
                float r = rect.width * .5f;
                if ((point - rect.center).sqrMagnitude <= r * r) return true;
                // The battle camera polls Stage.isTouchOnUI before onTouchMove
                // repositions the disk. CaptureTouch alone only routes events.
                return gesture.Owner.HasValue && TouchReader.HitsOwner(gesture, HitTestContext.screenPoint);
            }
        }

        private sealed class KeyView
        {
            internal ScreenKey Key;
            internal string Chord, Note, Blocked;
            internal GComponent Host;
            internal GLoader Disk;
            internal readonly ScreenKeyGesture Gesture = new ScreenKeyGesture();
            internal readonly OverlayMotion Feedback = new OverlayMotion();
            internal float X, Y, Press;
        }

        private readonly Dictionary<string, KeyView> keyViews = new Dictionary<string, KeyView>();
        private GComponent keyLayer, toast;
        private GTextField toastLabel;
        private float toastUntil;
        // Stage.HandleTouchEvents moves focus before dispatching onTouchBegin.
        private bool textFocusedLastFrame;
        private NTexture keyDisk;
        private KeyLayout keyLayout;
        private readonly int[] activeTouches = new int[32];

        private void BuildScreenKeys()
        {
            keyLayout = new KeyLayout(width, height, uiScale);
            keyLayer = new GComponent { opaque = false, name = "overlay.screenKeys" };
            keyLayer.SetSize(width, height);
            root.AddChild(keyLayer);
        }

        private void KeyToast(string message)
        {
            if (root == null || root.isDisposed) return;
            if (toast == null || toast.isDisposed)
            {
                float w = Mathf.Min(width, Px(288));
                toast = new GComponent { touchable = false };
                toast.SetSize(w, Px(38));
                toast.SetXY((width - w) / 2, height - Px(68));
                root.AddChild(toast);
                RoundRect(toast, w, toast.height, OverlayTheme.OnSurface, Px(16));
                toastLabel = Text(toast, "", Font(14), Px(10), 0, w - Px(20), toast.height, OverlayTheme.Surface, true);
            }
            toastLabel.text = message;
            toast.visible = true;
            toastUntil = Time.realtimeSinceStartup + 2f;
        }

        private void DisposeScreenKeys()
        {
            foreach (var view in keyViews.Values) RemoveKeyView(view);
            keyViews.Clear();
            keyDisk?.Dispose();
            keyDisk = null;
            keyLayer = toast = null;
        }

        private void RemoveKeyView(KeyView view)
        {
            Act(view, view.Gesture.Cancel());
            view.Feedback.Clear();
            if (view.Host.isDisposed) return;
            view.Disk.texture = null;
            view.Host.Dispose();
        }

        private void SyncScreenKeys(bool repaint = false)
        {
            var old = new HashSet<string>(keyViews.Keys);
            foreach (var key in screenKeys.Keys)
            {
                if (!screenKeys.Visible || !key.Enabled) continue;
                string chord = key.Chord;
                if (!key.Custom)
                {
                    var row = keyBindings.Find(b => b.Matches(key));
                    if (row == null || row.Reason != null) continue;
                    chord = row.Chord;
                }
                if (!VirtualKeyboard.TryParse(chord, out _)) continue;
                old.Remove(key.Source);
                keyViews.TryGetValue(key.Source, out var view);
                if (view != null && (repaint || view.Note != key.Note || view.Chord != chord))
                {
                    RemoveKeyView(view);
                    view = null;
                }
                if (view == null) keyViews[key.Source] = view = MakeKeyView(key, chord);
                view.Host.alpha = screenKeys.Opacity;
                if (!view.Gesture.Owner.HasValue) Position(view, key.X, key.Y);
            }
            foreach (string source in old)
            {
                RemoveKeyView(keyViews[source]);
                keyViews.Remove(source);
            }
        }

        private KeyBounds Position(KeyView view, float x, float y)
        {
            var box = keyLayout.Bounds(x, y, view.Note);
            view.Host.SetXY(box.Left, box.Top);
            return box;
        }

        private KeyView MakeKeyView(ScreenKey key, string chord)
        {
            var box = keyLayout.Bounds(key.X, key.Y, key.Note);
            var host = new GComponent { name = key.Source, opaque = false };
            host.SetSize(box.Width, box.Height);
            keyLayer.AddChild(host);
            if (key.Note.Length > 0)
            {
                RoundRect(host, box.Width, Px(21), OverlayTheme.SurfaceContainerHigh, Px(8));
                Text(host, key.Note, Font(13), Px(3), 0, box.Width - Px(6), Px(21),
                    OverlayTheme.OnSurface, true).singleLine = true;
            }
            float d = Px(56);
            var button = new GComponent { opaque = true };
            button.SetSize(d, d);
            button.SetXY((box.Width - d) / 2, box.Height - d);
            host.AddChild(button);
            if (keyDisk == null)
            {
                int n = Mathf.CeilToInt(d * 2);
                var pixels = new byte[n * n * 4];
                var r = new OverlayRaster.Corner(n / 2f, n / 2f);
                OverlayRaster.RoundedRect(pixels, n, n, r, r, r, r, Color.white);
                var texture = new Texture2D(n, n, TextureFormat.RGBA32, false);
                OverlayRaster.Upload(texture, pixels, n, n);
                keyDisk = new NTexture(texture);
            }
            var disk = new GLoader { touchable = false, fill = FillType.ScaleFree, texture = keyDisk,
                color = OverlayTheme.Primary };
            disk.SetSize(d, d);
            button.AddChild(disk);
            Text(button, ScreenKey.Short(chord), Font(19), Px(3), 0, d - Px(6), d,
                OverlayTheme.OnPrimary, true).singleLine = true;

            var view = new KeyView { Key = key, Host = host, Disk = disk, Chord = chord, Note = key.Note };
            ((Container)button.displayObject).hitArea = new CircleHit(view.Gesture);
            button.onTouchBegin.Add((EventContext e) =>
            {
                e.StopPropagation();
                var p = GRoot.inst.GlobalToLocal(e.inputEvent.position);
                if (!view.Gesture.Begin(e.inputEvent.touchId, p.x, p.y, Time.realtimeSinceStartup, Px(8))) return;
                e.CaptureTouch();
                // Start from the clamped position after rotation, not the old screen coordinates.
                view.X = (host.x + host.width / 2) / width;
                view.Y = (host.y + host.height - d / 2) / height;
                view.Blocked = VirtualKeyboard.BlockedReason();
                if (view.Blocked == null && textFocusedLastFrame) view.Blocked = "请先结束文字输入";
                Feedback(view, true);
            });
            button.onTouchMove.Add((EventContext e) => MoveKey(view, e, false));
            button.onTouchEnd.Add((EventContext e) => MoveKey(view, e, true));
            button.onClick.Add(BlockGestures);
            return view;
        }

        private void Feedback(KeyView view, bool down)
        {
            view.Feedback.Clear();
            view.Feedback.To(down ? .5f : view.Press, down ? 1f : 0f, .09f, OverlayEase.CubicOut, t =>
            {
                view.Press = t;
                view.Disk.color = Color.Lerp(OverlayTheme.Primary, OverlayTheme.OnPrimary, .38f * t);
            });
        }

        private void CancelKey(KeyView view)
        {
            Act(view, view.Gesture.Cancel());
            if (view.Host.isDisposed) return;
            Position(view, view.Key.X, view.Key.Y);
            Feedback(view, false);
        }

        // Use the same Unity sample as Stage.GetHitTarget, without linking InputLegacy.
        private static class TouchReader
        {
            private static readonly Type Input = RuntimeAssemblyService.FindType("UnityEngine.Input");
            private static readonly PropertyInfo Count = Input?.GetProperty("touchCount");
            private static readonly MethodInfo Touch = Input?.GetMethod("GetTouch", new[] { typeof(int) });
            private static readonly PropertyInfo Finger = Touch?.ReturnType.GetProperty("fingerId");
            private static readonly PropertyInfo Phase = Touch?.ReturnType.GetProperty("phase");
            private static readonly PropertyInfo Position = Touch?.ReturnType.GetProperty("position");

            private static object FindTouch(int id)
            {
                if (Count == null || Finger == null) return null;
                int count = (int)Count.GetValue(null, null);
                for (int i = 0; i < count; i++)
                {
                    object touch = Touch.Invoke(null, new object[] { i });
                    if ((int)Finger.GetValue(touch, null) == id) return touch;
                }
                return null;
            }

            internal static bool HitsOwner(ScreenKeyGesture gesture, Vector2 probe)
            {
                try
                {
                    int id = gesture.Owner.Value;
                    object touch = FindTouch(id);
                    if (touch == null || Position == null) return false;
                    var p = (Vector2)Position.GetValue(touch, null);
                    return gesture.HitCaptured(id, p.x, p.y, probe.x, probe.y);
                }
                catch { return false; } // Preserve normal hit testing without Unity touch data.
            }

            internal static bool Canceled(int id)
            {
                try
                {
                    object touch = FindTouch(id);
                    return touch != null && Phase?.GetValue(touch, null)?.ToString() == "Canceled";
                }
                catch { return false; } // Unknown phase must not swallow normal taps.
            }
        }

        private void MoveKey(KeyView view, EventContext e, bool end)
        {
            e.StopPropagation();
            int id = e.inputEvent.touchId;
            var gesture = view.Gesture;
            if (gesture.Owner != id) return;
            if (end && TouchReader.Canceled(id)) { CancelKey(view); return; }
            var p = GRoot.inst.GlobalToLocal(e.inputEvent.position);
            if (gesture.Move(id, p.x, p.y) == KeyAction.Drag)
            {
                var box = Position(view, view.X + gesture.DX / width, view.Y + gesture.DY / height);
                if (end) keyLayout.Store(view.Key, box);
            }
            if (!end) return;
            Feedback(view, false);
            Act(view, gesture.End(id));
        }

        private void Act(KeyView view, KeyAction action)
        {
            switch (action)
            {
                case KeyAction.Release: VirtualKeyboard.Instance?.Release(view.Key.Source); break;
                case KeyAction.Save: SaveScreenKeys(false); break;
                case KeyAction.Tap:
                case KeyAction.Hold:
                    string error = view.Blocked ?? VirtualKeyboard.PressScreen(view.Key.Source, view.Chord, action == KeyAction.Hold);
                    if (error != null) KeyToast(error);
                    break;
            }
        }

        /// <summary>Follows the finger while it is on the game and not on the overlay.</summary>
        private void TrackAim()
        {
            if (keyViews.Count == 0 || !FingerDown) return;
            // Both values are read for the current frame, so the target belongs to this position.
            for (DisplayObject at = Stage.inst.touchTarget; at != null; at = at.parent)
                if (at == root.displayObject) return;
            Vector2 touch = Stage.inst.touchPosition;
            VirtualKeyboard.Instance?.Aim(new Vector2(touch.x, Screen.height - touch.y));
        }

        private void TickScreenKeys(float now)
        {
            if (toast != null && !toast.isDisposed && now >= toastUntil) toast.visible = false;
            if (keyLayer == null) return;
            if (keyLayer.isDisposed || root.parent != GRoot.inst) { DisposeScreenKeys(); return; }
            TrackAim();
            int count = -1;
            foreach (var view in keyViews.Values)
            {
                if (!view.Feedback.Idle) view.Feedback.Update(now);
                if (!view.Gesture.Owner.HasValue) continue;
                if (Stage.inst == null || !view.Host.visible || !keyLayer.visible || !root.visible)
                {
                    CancelKey(view);
                    continue;
                }
                if (count < 0)
                {
                    count = Stage.inst.touchCount;
                    Stage.inst.GetAllTouch(activeTouches);
                }
                if (Array.IndexOf(activeTouches, view.Gesture.Owner.Value, 0, Math.Min(count, activeTouches.Length)) < 0)
                    CancelKey(view);
                else
                {
                    if (view.Blocked == null) view.Blocked = VirtualKeyboard.BlockedReason();
                    Act(view, view.Gesture.Tick(now));
                }
            }
        }
    }
}
