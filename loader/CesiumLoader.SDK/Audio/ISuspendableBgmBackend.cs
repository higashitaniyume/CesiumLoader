namespace CesiumLoader.SDK.Audio
{
    /// <summary>
    /// 支持挂起当前背景音乐并在打断曲目结束后原位恢复续播的音频后端扩展能力。
    /// </summary>
    internal interface ISuspendableBgmBackend
    {
        void PushBgm(object clip, bool loop, float volume, float fadeTime);
        void ResumeOrPlayBgm(object clip, bool loop, float volume, float fadeTime);
        void DropSuspendedBgm(object clip);
        void ClearSuspendedBgm();
    }
}
