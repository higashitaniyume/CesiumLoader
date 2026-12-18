namespace CesiumLoader.SDK.Audio
{
    /// <summary>
    /// 支持直接按本地文件路径播放音频（无需先解码为 PCM 浮点数组）的后端能力。
    /// Windows 原生 MCI 后端与 Android 原生 MediaPlayer 后端均实现本接口。
    /// </summary>
    internal interface IDirectFileAudioBackend
    {
        /// <summary>
        /// 该后端是否可直接按物理路径播放指定音频文件。
        /// </summary>
        bool SupportsDirectAudioFile(string filePath, AudioChannel channel);
    }

    /// <summary>
    /// 支持在不修改全局 <see cref="AudioChannel.Bgm"/> 通道音量的前提下，
    /// 独立调整当前正在播放的 BGM 轨音量的后端能力（用于游戏设置联动与淡入淡出）。
    /// </summary>
    internal interface IBgmVolumeControlBackend
    {
        /// <summary>
        /// 更新当前播放中 BGM 的单轨音量缩放倍率 (0.0f ~ 1.0f)，
        /// 后端内部仍会将其与通道/主音量叠加。
        /// </summary>
        void SetActiveBgmVolume(float volume);
    }
}
