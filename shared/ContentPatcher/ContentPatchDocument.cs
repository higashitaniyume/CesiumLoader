using System;
using System.Collections.Generic;

namespace CesiumLoader.ContentPatcher
{
    public sealed class ContentPatchDocument
    {
        public string Format { get; set; } = "1.0";
        public List<DynamicTokenEntry> DynamicTokens { get; set; } = new List<DynamicTokenEntry>();
        public List<ContentPatchEntry> Changes { get; set; } = new List<ContentPatchEntry>();
    }

    public sealed class DynamicTokenEntry
    {
        public string Name { get; set; } = "";
        public string Value { get; set; } = "";
        public Dictionary<string, string> When { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class ContentAreaRect
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public sealed class VideoVariantEntry
    {
        public string Video { get; set; } = "";
        public string Voice { get; set; } = "";
        public float Volume { get; set; }
        public float Weight { get; set; } = 1f;
        /// <summary>可选战斗骰点下限（闭区间，含 0 点）。</summary>
        public int? MinDice { get; set; }
        /// <summary>可选战斗骰点上限（闭区间，含 0 点）。</summary>
        public int? MaxDice { get; set; }
        /// <summary>可选骰点来源：Attacker（默认）| Defender。</summary>
        public string DiceSource { get; set; } = "";
    }

    public sealed class ContentPatchEntry
    {
        public string LogName { get; set; } = "";
        /// <summary>Load / EditImage / EditData / Include</summary>
        public string Action { get; set; } = "";
        /// <summary>
        /// Texture:&lt;Key&gt; | Card:&lt;Id&gt; | CardFull:&lt;Id&gt; | Video:&lt;Key&gt; | CardVideo:&lt;Id&gt; |
        /// CardVideoFull:&lt;Id&gt; | Audio:&lt;IdOrName&gt; | Data:&lt;Table[/Id]&gt; |
        /// CharacterAnim:&lt;Hero[:Skin]/Action&gt; | BornLand:&lt;Hero[:Skin]|LandTex&gt; | VfxTexture:&lt;TextureName&gt;
        /// </summary>
        public string Target { get; set; } = "";
        public string FromFile { get; set; } = "";

        // Center and cover the viewport with a 16:9 skill/fight cut-in.
        public bool FullScreen { get; set; }

        /// <summary>Video:VFight_* 是否脱离原版 3D 背景 Quad，在 FairyGUI 顶层独立全屏完整播完（不被 PlayBGVideoClip 截断）。</summary>
        public bool Foreground { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时的 FairyGUI SortingOrder（留空默认 1000）。</summary>
        public int? SortingOrder { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时是否同步战斗倍速 BattleConfig.RoleAnimatorSpeed（默认 true）。</summary>
        public bool RespectBattleSpeed { get; set; } = true;

        /// <summary>VfxTexture: 设为 true 时使用共享 1x1 透明贴图/精灵直接隐藏目标特效（可省略 FromFile）。</summary>
        public bool Hide { get; set; }

        /// <summary>VfxTexture: 可选限定/附加 Shader 贴图属性名（如 _MainTex / _BaseMap / _MaskTex；留空自动匹配全部贴图槽位）。</summary>
        public string TextureProperty { get; set; } = "";

        // Paired video + voice variants (takes precedence over RandomVideos/RandomVoices when valid).
        public List<VideoVariantEntry> Variants { get; set; }

        // Video and voice are selected independently, with FromFile as fallback.
        public List<string> RandomVideos { get; set; }
        public List<string> RandomVoices { get; set; }
        public ContentAreaRect FromArea { get; set; }
        public ContentAreaRect ToArea { get; set; }
        /// <summary>Overlay | Replace</summary>
        public string PatchMode { get; set; } = "Overlay";

        /// <summary>EditData 对单条记录的字段补丁。</summary>
        public Dictionary<string, object> Fields { get; set; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        /// <summary>EditData 对多条记录（Key=ID）的批量字段补丁。</summary>
        public Dictionary<string, Dictionary<string, object>> Entries { get; set; } = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> When { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Early | Default | Late，或数字字符串（越小越早）。</summary>
        public string Priority { get; set; } = "Default";
        public bool Enabled { get; set; } = true;

        // 音频参数
        /// <summary>Sfx | Voice | Bgm | Custom</summary>
        public string Channel { get; set; } = "Sfx";
        public float Volume { get; set; } = 1.0f;
        /// <summary>
        /// 可选的 BGM 动态状态映射（Key = Wwise 状态全名或两位 8 字符十六进制短 ID，Value = 内容包内相对音频路径）。
        /// 优先级高于同目录的 &lt;FromFile&gt;.states.txt 旁车文件。
        /// </summary>
        public Dictionary<string, string> States { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 人物动作 / 图集参数
        public float Fps { get; set; } = 30f;
        public bool Loop { get; set; } = true;
        public List<string> Frames { get; set; } = new List<string>();
        public string AtlasFile { get; set; } = "";
        public string AtlasData { get; set; } = "";
        public int Cols { get; set; }
        public int Rows { get; set; }
        public int FrameCount { get; set; }
        public int CellWidth { get; set; }
        public int CellHeight { get; set; }
        public float PivotX { get; set; } = 0.5f;
        public float PivotY { get; set; } = 0.1f;
        public float PixelsPerUnit { get; set; } = 100f;
        public float Scale { get; set; } = 1f;
        public bool UseOriginalSpriteLayout { get; set; } = true;
        /// <summary>可选战斗阶段触发：AttackerRolled | DefenderChosen | DefenderDefend | DefenderDodge。</summary>
        public string TriggerPhase { get; set; } = "";
        /// <summary>可选战斗阵营限定：Attacker | Defender（留空按 TriggerPhase 自动推导）。</summary>
        public string BattleRole { get; set; } = "";
        /// <summary>非循环阶段覆写动作播完后是否停留尾帧，直到原版离开 Fight-idle-*（默认 false，播完即交回原版）。</summary>
        public bool HoldAfter { get; set; }
        /// <summary>阶段覆写是否允许在 Fight-move* 期间继续播放且播满一遍再交回原版（仅在终态 Fight-dead*/Fight-win* 或退战时中断）。</summary>
        public bool CompleteBeforeYield { get; set; }
        /// <summary>可选战斗骰点下限（闭区间，含 0 点），用于按骰点分流阶段动作。</summary>
        public int? MinDice { get; set; }
        /// <summary>可选战斗骰点上限（闭区间，含 0 点），用于按骰点分流阶段动作。</summary>
        public int? MaxDice { get; set; }

        // 视频卡面参数
        public bool FullCard { get; set; }
        public bool SelfOnly { get; set; }
    }

    public sealed class ContentPatcherSettings
    {
        public bool Enabled { get; set; } = true;
        public List<string> DisabledPacks { get; set; } = new List<string>();
        public Dictionary<string, Dictionary<string, string>> PackOptions { get; set; } = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public bool FixCharacterFlicker { get; set; } = true;
        public bool EnableUsmCardVideos { get; set; } = true;
        public bool CardVideoSelfOnly { get; set; } = false;
        public bool PrewarmCharacterAnims { get; set; } = true;
        public bool CompressCharacterAtlases { get; set; } = false;
        public bool DebugLogging { get; set; } = false;
    }
}
