using System;
using FairyGUI;
using UnityEngine;

namespace CesiumOverlayMod
{
    /// <summary>
    /// Draws one rounded rectangle as a single seamless baked fill.
    /// Reuses an existing GPU Texture2D when dimensions match and scales both axes
    /// uniformly when capped at <see cref="MaxSide"/> so corners stay circular.
    /// </summary>
    internal sealed class OverlaySkin
    {
        private const float GrowTolerance = 1.15f;
        private const float RadiusTolerance = 2f;
        private const int MaxSide = 1600;

        private readonly GLoader piece;
        private Texture2D backing;
        private NTexture texture;
        private byte[] buffer;

        private bool hasColour;
        private uint packedColour;
        private int bakedWidth;
        private int bakedHeight;
        private float bakedTopLeft, bakedTopRight, bakedBottomLeft, bakedBottomRight;

        internal OverlaySkin(GComponent host, string name)
        {
            piece = new GLoader { name = name, touchable = false, fill = FillType.ScaleFree };
            host.AddChild(piece);
        }

        internal void Dispose()
        {
            if (piece != null && !piece.isDisposed) piece.texture = null;
            texture?.Dispose();
            texture = null;
            backing = null;
            buffer = null;
            hasColour = false;
            packedColour = 0;
            bakedWidth = 0;
            bakedHeight = 0;
        }

        internal void Paint(float width, float height, float topLeft, float topRight,
            float bottomLeft, float bottomRight, Color fill, bool settled)
        {
            if (width < 1f || height < 1f) return;

            float limit = Mathf.Min(width * .5f, height * .5f);
            float tl = Mathf.Clamp(topLeft, 0f, limit);
            float tr = Mathf.Clamp(topRight, 0f, limit);
            float bl = Mathf.Clamp(bottomLeft, 0f, limit);
            float br = Mathf.Clamp(bottomRight, 0f, limit);

            // Uniform scale so both axes shrink identically whenever either side exceeds MaxSide.
            float longest = Mathf.Max(width, height);
            float scale = longest > MaxSide ? MaxSide / longest : 1f;
            int pw = Mathf.Max(1, Mathf.RoundToInt(width * scale));
            int ph = Mathf.Max(1, Mathf.RoundToInt(height * scale));
            float btl = tl * scale, btr = tr * scale, bbl = bl * scale, bbr = br * scale;

            Color32 c32 = fill;
            uint rgb = (uint)(c32.r | (c32.g << 8) | (c32.b << 16) | (c32.a << 24));

            bool grew = texture == null
                || pw > bakedWidth * GrowTolerance || ph > bakedHeight * GrowTolerance;
            bool recoloured = !hasColour || rgb != packedColour;
            bool reshaped = Moved(btl, bakedTopLeft) || Moved(btr, bakedTopRight)
                || Moved(bbl, bakedBottomLeft) || Moved(bbr, bakedBottomRight);
            bool exact = settled && (pw != bakedWidth || ph != bakedHeight || recoloured
                || !Same(btl, bakedTopLeft) || !Same(btr, bakedTopRight)
                || !Same(bbl, bakedBottomLeft) || !Same(bbr, bakedBottomRight));

            if (grew || recoloured || reshaped || exact)
                Bake(pw, ph, btl, btr, bbl, bbr, c32, rgb);

            piece.SetSize(width, height);
            piece.SetXY(0f, 0f);
        }

        private void Bake(int width, int height, float tl, float tr, float bl, float br,
            Color32 fill, uint rgb)
        {
            int size = width * height * 4;
            if (buffer == null || buffer.Length != size) buffer = new byte[size];
            try
            {
                OverlayRaster.RoundedRect(buffer, width, height,
                    new OverlayRaster.Corner(tl, tl), new OverlayRaster.Corner(tr, tr),
                    new OverlayRaster.Corner(bl, bl), new OverlayRaster.Corner(br, br), fill);

                if (backing != null && texture != null && width == bakedWidth && height == bakedHeight)
                {
                    OverlayRaster.Upload(backing, buffer, width, height);
                }
                else
                {
                    var nextBacking = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    OverlayRaster.Upload(nextBacking, buffer, width, height);
                    var nextTexture = new NTexture(nextBacking);
                    piece.texture = nextTexture;
                    texture?.Dispose();
                    texture = nextTexture;
                    backing = nextBacking;
                }
                bakedWidth = width;
                bakedHeight = height;
                bakedTopLeft = tl;
                bakedTopRight = tr;
                bakedBottomLeft = bl;
                bakedBottomRight = br;
                packedColour = rgb;
                hasColour = true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("overlay skin bake failed: " + error.Message);
            }
        }

        private static bool Moved(float a, float b) => Mathf.Abs(a - b) > RadiusTolerance;

        private static bool Same(float a, float b) => Mathf.Abs(a - b) < .01f;
    }
}
