using System;

namespace CesiumLoader.ContentPatcher
{
    internal static class SkillVideoFit
    {
        internal static void Cover(float width, float height, out float w, out float h)
        {
            CoverAspect(width, height, 16f / 9f, out w, out h);
        }

        internal static void CoverAspect(float width, float height, float aspect, out float w, out float h)
        {
            if (width <= 0f || height <= 0f)
            {
                w = 0f;
                h = 0f;
                return;
            }
            float safeAspect = (!float.IsNaN(aspect) && !float.IsInfinity(aspect) && aspect > 0.01f)
                ? aspect
                : (16f / 9f);
            float scaleH = Math.Max(height, width / safeAspect);
            h = scaleH;
            w = scaleH * safeAspect;
        }

        internal static void ComputeRestoredRect(
            float origWidth, float origHeight, float origX, float origY,
            float origParentWidth, float origParentHeight,
            float curParentWidth, float curParentHeight,
            out float width, out float height, out float x, out float y)
        {
            if (origParentWidth <= 0f || origParentHeight <= 0f
                || curParentWidth <= 0f || curParentHeight <= 0f
                || (Math.Abs(curParentWidth - origParentWidth) < 0.5f
                    && Math.Abs(curParentHeight - origParentHeight) < 0.5f))
            {
                width = origWidth;
                height = origHeight;
                x = origX;
                y = origY;
                return;
            }

            // UISkillWindow.loader_Character 原版关系为 Height + Right_Right + Bottom_Bottom：
            // 当全屏播放期间窗口尺寸变化时，按原边距与当前父容器高度等比还原，避免写回旧分辨率坐标。
            float rightMargin = origParentWidth - (origX + origWidth);
            float bottomMargin = origParentHeight - (origY + origHeight);
            height = Math.Max(1f, origHeight + (curParentHeight - origParentHeight));
            width = origHeight > 0f ? origWidth * (height / origHeight) : origWidth;
            x = curParentWidth - rightMargin - width;
            y = curParentHeight - bottomMargin - height;
        }
    }
}
