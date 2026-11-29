using System;
using System.Collections.Generic;
using System.Reflection;
using CesiumLoader.SDK.Engine;
using CesiumLoader.SDK.Runtime;
using UnityEngine;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// <see cref="BootLoadingOverlay"/> 专用轻量 UI 反射与程序化细圆环辅助:
    ///   - 可选创建 RawImage / CanvasGroup / RectMask2D / Shadow(无硬引用);
    ///   - 仅生成一枚抗锯齿细圆环贴图供当前节点脉动使用;
    ///   - 统一销毁托管的 Texture2D。
    /// </summary>
    internal sealed class BootOverlayVisuals : IDisposable
    {
        private readonly List<UnityEngine.Object> _ownedObjects = new List<UnityEngine.Object>();

        private static bool _typesResolved;
        private static Type _rawImageType;
        private static Type _canvasGroupType;
        private static Type _rectMask2DType;
        private static Type _shadowType;

        private static PropertyInfo _rawTextureProp;
        private static PropertyInfo _rawColorProp;
        private static PropertyInfo _rawRaycastProp;
        private static PropertyInfo _canvasGroupAlphaProp;
        private static PropertyInfo _canvasGroupInteractableProp;
        private static PropertyInfo _canvasGroupBlocksRaycastsProp;

        public Texture2D RingTexture { get; private set; }

        public void BuildTextures()
        {
            if (RingTexture == null) RingTexture = Track(CreateRingTexture(64));
        }

        public static void EnsureTypes()
        {
            if (_typesResolved) return;
            _typesResolved = true;

            _rawImageType = RuntimeAssemblyService.FindType("UnityEngine.UI.RawImage");
            _canvasGroupType = RuntimeAssemblyService.FindType("UnityEngine.CanvasGroup");
            _rectMask2DType = RuntimeAssemblyService.FindType("UnityEngine.UI.RectMask2D");
            _shadowType = RuntimeAssemblyService.FindType("UnityEngine.UI.Shadow");

            if (_rawImageType != null)
            {
                _rawTextureProp = _rawImageType.GetProperty("texture", BindingFlags.Public | BindingFlags.Instance);
                _rawColorProp = _rawImageType.GetProperty("color", BindingFlags.Public | BindingFlags.Instance);
                _rawRaycastProp = _rawImageType.GetProperty("raycastTarget", BindingFlags.Public | BindingFlags.Instance);
            }
            if (_canvasGroupType != null)
            {
                _canvasGroupAlphaProp = _canvasGroupType.GetProperty("alpha", BindingFlags.Public | BindingFlags.Instance);
                _canvasGroupInteractableProp = _canvasGroupType.GetProperty("interactable", BindingFlags.Public | BindingFlags.Instance);
                _canvasGroupBlocksRaycastsProp = _canvasGroupType.GetProperty("blocksRaycasts", BindingFlags.Public | BindingFlags.Instance);
            }
        }

        public static RectTransform CreateRect(string name, RectTransform parent)
        {
            var go = GameObjectUtil.Create(name, typeof(RectTransform));
            if (go == null) return null;
            var rt = GameObjectUtil.GetComponent<RectTransform>(go);
            if (ReferenceEquals(rt, null))
            {
                UnityObject.SafeDestroy(go);
                return null;
            }
            if (!ReferenceEquals(parent, null))
            {
                rt.SetParent(parent, false);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            rt.localScale = Vector3.one;
            return rt;
        }

        public static RectTransform CreateRawImage(RectTransform parent, string name, Texture texture, Color color,
            bool raycast, out object rawComponent)
        {
            EnsureTypes();
            rawComponent = null;
            if (ReferenceEquals(parent, null) || _rawImageType == null) return null;

            var rt = CreateRect(name, parent);
            if (ReferenceEquals(rt, null)) return null;

            var comp = GameObjectUtil.AddComponent(rt.gameObject, _rawImageType);
            if (comp == null)
            {
                UnityObject.SafeDestroy(rt.gameObject);
                return null;
            }

            SetProp(_rawTextureProp, comp, texture);
            SetProp(_rawColorProp, comp, color);
            SetProp(_rawRaycastProp, comp, raycast);
            rawComponent = comp;
            return rt;
        }

        public static void SetRawColor(object rawComponent, Color color)
        {
            SetProp(_rawColorProp, rawComponent, color);
        }

        public static object AttachCanvasGroup(GameObject go, float alpha = 1f)
        {
            EnsureTypes();
            if (go == null || _canvasGroupType == null) return null;
            var group = GameObjectUtil.AddComponent(go, _canvasGroupType);
            if (group != null) SetProp(_canvasGroupAlphaProp, group, alpha);
            return group;
        }

        public static void SetCanvasGroupAlpha(object group, float alpha)
        {
            SetProp(_canvasGroupAlphaProp, group, Clamp01(alpha));
        }

        public static void SetCanvasGroupInteractable(object group, bool interactable, bool blocksRaycasts)
        {
            SetProp(_canvasGroupInteractableProp, group, interactable);
            SetProp(_canvasGroupBlocksRaycastsProp, group, blocksRaycasts);
        }

        public static void TryAttachRectMask2D(GameObject go)
        {
            EnsureTypes();
            if (go == null || _rectMask2DType == null) return;
            try { GameObjectUtil.AddComponent(go, _rectMask2DType); } catch { }
        }

        public static object TryAttachSoftShadow(GameObject go, Color color, Vector2 distance)
        {
            EnsureTypes();
            if (go == null || _shadowType == null) return null;
            try
            {
                var shadow = GameObjectUtil.AddComponent(go, _shadowType);
                if (shadow != null)
                {
                    WidgetService.SetMember(shadow, "effectColor", color);
                    WidgetService.SetMember(shadow, "effectDistance", distance);
                }
                return shadow;
            }
            catch { return null; }
        }

        public static void SetShadowColor(object shadow, Color color)
        {
            if (shadow == null) return;
            try { WidgetService.SetMember(shadow, "effectColor", color); } catch { }
        }

        public static float EaseOutCubic(float t)
        {
            float inv = 1f - Clamp01(t);
            return 1f - inv * inv * inv;
        }

        public static float EaseOutBack(float t)
        {
            t = Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static float DampFactor(float speed, float dt)
        {
            if (dt <= 0f) return 0f;
            return 1f - (float)Math.Exp(-speed * dt);
        }

        public static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        public void Dispose()
        {
            for (int i = _ownedObjects.Count - 1; i >= 0; i--)
            {
                try { UnityObject.SafeDestroy(_ownedObjects[i]); } catch { }
            }
            _ownedObjects.Clear();
            RingTexture = null;
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) _ownedObjects.Add(obj);
            return obj;
        }

        private static void SetProp(PropertyInfo prop, object target, object value)
        {
            if (prop == null || target == null) return;
            try { prop.SetValue(target, value, null); } catch { }
        }

        /// <summary>生成干净的抗锯齿细圆环贴图(用于时间轴当前节点扩散圈)。</summary>
        private static Texture2D CreateRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            const float targetRadius = 0.72f;
            const float ringThickness = 0.11f;

            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float d = Math.Abs(dist - targetRadius);
                    float alpha = Clamp01(1f - d / ringThickness);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Math.Round(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
