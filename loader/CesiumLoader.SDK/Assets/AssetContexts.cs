using System;
using UnityEngine;

namespace CesiumLoader.SDK.Assets
{
    /// <summary>纹理加载前拦截上下文。</summary>
    public sealed class TextureAssetContext
    {
        public string Url { get; internal set; }
        public object ResultNTexture { get; set; }
        public bool Handled { get; set; }
    }

    /// <summary>原版纹理加载完成后的二次编辑上下文（用于 EditImage 局部拼贴）。</summary>
    public sealed class TextureLoadedContext
    {
        public string Url { get; internal set; }
        public object NTexture { get; set; }
        public bool Modified { get; set; }
    }

    /// <summary>Wwise 音频事件拦截上下文。</summary>
    public sealed class AudioEventContext
    {
        public int ConfigId { get; internal set; }
        public uint WwiseEventId { get; internal set; }
        public object Attached { get; internal set; }
        public uint MarkerType { get; internal set; }
        public Action<int, int> FinishedCallback { get; internal set; }
        public bool Handled { get; set; }
    }

    /// <summary>CRIWARE 视频播放拦截上下文。</summary>
    public sealed class VideoAssetContext
    {
        public string Key { get; internal set; }
        public object CriPlayer { get; internal set; }
        public object OriginalUsmAsset { get; internal set; }
        public int SetMode { get; internal set; }
        public string OverrideUsmPath { get; set; }
        public bool Handled { get; set; }
    }

    /// <summary>卡牌渲染上下文（用于把静态卡牌切换成自定义 .usm 视频等）。</summary>
    public sealed class CardRenderContext
    {
        public object UiComCard { get; internal set; }
        public object CardView { get; internal set; }
        public string CardKey { get; internal set; }
        public int CardId { get; internal set; }
        public int AltArtCardId { get; internal set; }
        public bool IsOriginalVideo { get; internal set; }
        public int CardType { get; internal set; }
    }

    /// <summary>图像像素叠加模式。</summary>
    public enum ImagePatchMode
    {
        /// <summary>按 Alpha 混合叠加在原图上方。</summary>
        Overlay = 0,
        /// <summary>直接替换目标矩形区域的像素。</summary>
        Replace = 1
    }

    /// <summary>用于 EditImage 的局部矩形参数。</summary>
    public readonly struct ImagePatchRect
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;

        public ImagePatchRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }
}
