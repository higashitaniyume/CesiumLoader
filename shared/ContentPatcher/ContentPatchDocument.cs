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

    public sealed class AnimHitCueEntry
    {
        /// <summary>触发时间点（秒，相对当前动作起播时刻，遵循规则的 RespectTimeScale；与 Frame 二选一，优先 TimeSec）。</summary>
        public double? TimeSec { get; set; }
        /// <summary>可选按 0-based 帧号触发（未设 TimeSec 时换算为 Frame / Fps）。</summary>
        public int? Frame { get; set; }
        /// <summary>可选内容包内相对音效路径（支持 .wav / .mp3 等 AudioService 支持格式与 {{Token}} 模板）。</summary>
        public string Sfx { get; set; } = "";
        /// <summary>可选音效音量（默认 1.0，范围 0~2）。</summary>
        public float? Volume { get; set; }
        /// <summary>可选音频通道：Sfx（默认，允许多段叠加）| Voice（独占语音通道）。</summary>
        public string Channel { get; set; } = "";
        /// <summary>是否在触发节点调用对手 BattleActor.PlayHit() 播放受击动作。</summary>
        public bool VictimPlayHit { get; set; }
        /// <summary>对手击退幅度（世界单位，正值按攻守 X 方向自动向外击退；0 关闭）。</summary>
        public float VictimKnockback { get; set; }
        /// <summary>击退弹出与回弹总时长（秒，默认 0.22）。</summary>
        public float? KnockbackDuration { get; set; }
        /// <summary>是否在触发节点使对手 SpriteRenderer 闪色高亮。</summary>
        public bool VictimFlash { get; set; }
        /// <summary>受击闪色十六进制（如 "#FF6666" / "#FFFFFF"，留空默认受击高亮红 #FF6666）。</summary>
        public string FlashColor { get; set; } = "";
        /// <summary>受击闪色持续时长（秒，默认 0.14）。</summary>
        public float? FlashDuration { get; set; }
        /// <summary>PK 战斗镜头微震强度（世界单位，如 0.12 轻震 / 0.28 重震；0 关闭）。</summary>
        public float CameraShake { get; set; }
        /// <summary>镜头微震持续时长（秒，默认 0.16）。</summary>
        public float? ShakeDuration { get; set; }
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

        /// <summary>
        /// 是否同步战斗倍速 / 变速（Video:VFight_* 默认 true；Video:VSkill_* 默认 false 以免受 SpeedHackMod 强行加速；
        /// CharacterAnim 亦支持将其设为 false 以改用真实墙钟 1x 播放）。
        /// </summary>
        public bool? RespectBattleSpeed { get; set; }

        /// <summary>
        /// 是否跟随游戏时间缩放与变速（CharacterAnim 默认 true，设为 false 改用真实墙钟 1x；
        /// Video:VSkill_* 默认 false，免受 SpeedHackMod 强行加速与 maxFrameDrop=Ten 丢帧；其它 Video 默认 true）。
        /// </summary>
        public bool? RespectTimeScale { get; set; }

        /// <summary>是否改用真实未缩放墙钟（true 等价于 RespectTimeScale: false / RespectBattleSpeed: false）。</summary>
        public bool? UseUnscaledTime { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时是否等待未播完的 CompleteBeforeYield 阶段动作结束再弹闪图（默认 true）。</summary>
        public bool WaitForPhaseAnim { get; set; } = true;

        /// <summary>Video:VFight_* 开启 WaitForPhaseAnim 时的最大等待兜底时长（秒，默认 4.0）。</summary>
        public float? MaxWaitSec { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时是否限制单次攻击内最多播放一次顶层闪图（跨不同 VFight_* Key 亦不重入）。</summary>
        public bool? OncePerAttack { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时是否防止单次攻击内重复触发掐断当前闪图（默认 true）。</summary>
        public bool DedupePerAttack { get; set; } = true;

        /// <summary>Video:VFight_* 开启 Foreground 时的首帧淡入时长（秒，如 0.05；与 FadeInMs 二选一，默认 0.05s / 50ms）。</summary>
        public float? FadeInSec { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时的尾帧淡出时长（秒，如 0.10；与 FadeOutMs 二选一，默认 0.10s / 100ms）。</summary>
        public float? FadeOutSec { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时的首帧淡入时长（毫秒，默认 50，设 0 关闭）。</summary>
        public int? FadeInMs { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时的尾帧淡出时长（毫秒，默认 100，设 0 关闭）。</summary>
        public int? FadeOutMs { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时淡入初始缩放倍率（默认 1.06，设 1.0 关闭缩放）。</summary>
        public float? FadeInScale { get; set; }

        /// <summary>Video:VFight_* 开启 Foreground 时淡出结束缩放倍率（默认 1.04，设 1.0 关闭缩放）。</summary>
        public float? FadeOutScale { get; set; }

        /// <summary>Video:VSkill_* 等受保护视频的可选 CRI maxFrameDrop 上限（如 0=None / 2=Two；留空保持原版 2 以免被升至 Ten）。</summary>
        public int? MaxFrameDrop { get; set; }

        /// <summary>VfxTexture: 设为 true 时使用共享 1x1 透明贴图/精灵直接隐藏目标特效（可省略 FromFile）。</summary>
        public bool Hide { get; set; }

        /// <summary>VfxTexture: 可选限定/附加 Shader 贴图属性名（如 _MainTex / _BaseMap / _MaskTex；留空自动匹配全部贴图槽位）。</summary>
        public string TextureProperty { get; set; } = "";

        /// <summary>BattleStage / VfxTexture: 是否自动隐藏原版战斗地板圆台渲染器（仅在规则匹配且战斗台激活期间生效，结束自动还原）。</summary>
        public bool HidePlatform { get; set; }

        /// <summary>BattleStage / VfxTexture: 是否自动隐藏原版战斗模糊底图（blur_bg，结束自动还原）。</summary>
        public bool HideBlurBg { get; set; }

        /// <summary>Audio: 显式静音原版事件（同时拦截 Wwise/SendEvent 与 FairyGUI Stage.playSoundCallback；亦可省略 FromFile）。</summary>
        public bool Mute { get; set; }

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
        /// <summary>可选战斗阶段触发：AttackerRolled | DefenderChosen | DefenderDefend | DefenderDodge | ForegroundVideoEnded | BattleEntered | DefenderDead。</summary>
        public string TriggerPhase { get; set; } = "";
        /// <summary>可选视频 Key 过滤（配合 TriggerPhase: ForegroundVideoEnded 使用，留空匹配任意顶层战斗闪图）。</summary>
        public string TriggerVideoKey { get; set; } = "";
        /// <summary>可选战斗阵营限定：Attacker | Defender（留空按 TriggerPhase 自动推导）。</summary>
        public string BattleRole { get; set; } = "";
        /// <summary>动作推进倍速模式：LinearTimeScale（默认，按 wallDt * Time.timeScale 单倍线性推进）| WallClock | ActorRate。</summary>
        public string SpeedMode { get; set; } = "";
        /// <summary>可选最大倍速上限（如 BattleEntered 设 1.5 防止 2.5x 倍速下入场动作过快）。</summary>
        public float? MaxSpeedMultiplier { get; set; }
        /// <summary>非循环阶段覆写动作播完后无缝接续的活循环动作名（如 Fight-def-hold / Fight-vanilla-hover）。</summary>
        public string NextLoopAction { get; set; } = "";
        /// <summary>NextLoopAction 的别名字段。</summary>
        public string HoldAction { get; set; } = "";
        /// <summary>非循环阶段覆写动作播完后是否停留尾帧，直到原版离开 Fight-idle-*（默认 false，播完即交回原版）。</summary>
        public bool HoldAfter { get; set; }
        /// <summary>阶段覆写是否允许在 Fight-move* 期间继续播放且播满一遍再交回原版（仅在终态 Fight-dead*/Fight-win* 或退战时中断）。</summary>
        public bool CompleteBeforeYield { get; set; }
        /// <summary>可选战斗骰点下限（闭区间，含 0 点），用于按骰点分流阶段动作。</summary>
        public int? MinDice { get; set; }
        /// <summary>可选战斗骰点上限（闭区间，含 0 点），用于按骰点分流阶段动作。</summary>
        public int? MaxDice { get; set; }
        /// <summary>可选动作打击反馈时间轴节点（按 TimeSec/Frame 触发音效、对手受击/击退/闪色与镜头微震）。</summary>
        public List<AnimHitCueEntry> HitCues { get; set; }
        /// <summary>HitCues 的别名字段（与 HitCues 合并后按触发时间排序）。</summary>
        public List<AnimHitCueEntry> FrameEvents { get; set; }

        // 棋盘事件动作触发（BoardAnimTrigger）
        /// <summary>棋盘事件类型：HandGained | CardUsed | ShopBought | RewardSelected | BoardHeal | BoardHurt。</summary>
        public string BoardEvent { get; set; } = "";
        /// <summary>触发的 CharacterAnimator 参数名（如 Cheer / Show / Cry / Hit / Talent）。</summary>
        public string AnimeName { get; set; } = "";
        /// <summary>BoardAnimTrigger 的防刷屏冷却时长（秒，默认 1.5）。</summary>
        public float? CooldownSec { get; set; }

        // 斩杀 KO 自定义 2D 特效与延时音效（KoVfx）
        /// <summary>KoVfx 2D 特效元素列表（BurstRing / CometTrail / SkyFlash / Sprite）。</summary>
        public List<KoVfxElementEntry> KoEffects { get; set; }
        /// <summary>KoEffects 的别名字段。</summary>
        public List<KoVfxElementEntry> Effects { get; set; }
        /// <summary>KoVfx 延时音效节点列表。</summary>
        public List<KoSfxCueEntry> KoSfx { get; set; }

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
