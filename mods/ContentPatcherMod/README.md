# Content Patcher 内容包指南

Content Patcher 是 CesiumLoader 内置的声明式资源补丁引擎（支持 **Windows** 与 **Android**），读取 `content-packs/` 下的内容包目录，统一覆盖 2D 贴图/拼贴、3D 角色出生格地块与粒子/战斗场景特效贴图、配表文本、音效与 BGM、人物动作图集以及 `.usm` 视频/动态卡面。

---

## 全局配置与内容包开关

`mods/ContentPatcherMod/config.json` 支持热重载，常用开关包括：

- `Enabled`（默认 `true`）：总开关。
- `FixCharacterFlicker`（默认 `true`）：角色动作防闪回保护，配合 `Application.onBeforeRender` 锁帧与进局首帧快速捕获。
- `EnableUsmCardVideos`（默认 `true`）：允许将静态卡牌替换为 `.usm` 动态卡面。
- `CardVideoSelfOnly`（默认 `false`）：全局强制动态卡面仅对**自己持有或打出的卡牌**生效（含手牌栏、战斗手牌、出牌确认/屏幕正中打牌展示与战斗结算我方出牌），他人打出的牌、商店与图鉴保持原版。
- `PrewarmCharacterAnims`（默认 `true`）：在选人/加载页与进图初期后台异步读盘并每帧最多上传 1 页图集。
- `CompressCharacterAtlases`（默认 `false`）：桌面端是否在主线程进行 CPU DXT5 压缩；**默认关闭**以大幅加速首帧加载并保持描边锐度，仅低显存设备建议开启。
- `DisabledPacks` / `PackOptions`：停用指定内容包或覆盖内容包自定义选项。

### 内容包内置独立开关（`ConfigSchema` + `When`）

单个内容包可在 `manifest.json` 中声明自己的配置项，并在 `content.json` 的规则里用 `When` 条件控制开关（玩家可在 `PackOptions` 或 Toys 界面直接切换）：

```json
// manifest.json
{
  "Id": "Author.MySkinPack",
  "Name": "My Skin Pack",
  "Version": "1.0.0",
  "ConfigSchema": {
    "EnableDynamicCards": {
      "AllowValues": "true, false",
      "Default": "true",
      "Description": "启用动态手牌"
    }
  }
}
```

```json
// content.json
{
  "Action": "Load",
  "Target": "CardVideo:10001",
  "FromFile": "cards/10001.usm",
  "SelfOnly": true,
  "When": { "Config:EnableDynamicCards": "true" }
}
```

---

## 音频与 BGM

Content Patcher 在 **Windows**（原生 MCI 后端）和 **Android**（原生 `MediaPlayer` 后端）上均支持按文件路径直接播放自定义音频，无需在启动时将整首曲目解码为 PCM：

- **Windows**：支持 `.wav`、`.mp3`。
- **Android**：支持 `.wav`、`.mp3`、`.ogg`、`.m4a`、`.aac`、`.flac`。
- 音频规则会在启动门前提前注册，因此登录界面（`Audio:BGM_Login`）与大厅（`Audio:BGM_Home`）均可在首次播放时无缝生效。

### 配置曲目与分阶段切歌

在 `content.json` 的 `Changes` 中添加音频替换规则。推荐使用条目内的 `States` 字段声明同一 BGM Bank 内不同 Wwise State 对应的音频文件（支持 `{{Token}}` 模板变量）：

```json
{
  "Action": "Load",
  "Target": "Audio:BGM_Map_School",
  "FromFile": "music/school.mp3",
  "Channel": "Bgm",
  "Volume": 1.0,
  "Loop": true,
  "States": {
    "BGM_Map_Phase.Phase1": "music/school.mp3",
    "BGM_Map_Phase.Phase2": "music/second.mp3",
    "BGM_Map_Phase.Phase3": "music/third.wav",
    "BGM_Map_Phase.Phase4": "music/final.mp3"
  }
}
```

#### 兼容旁车文件（`*.states.txt`）

也可在主曲目同目录下放置 UTF-8 文本文件 `<主曲目文件名>.states.txt`（例如 `music/school.mp3.states.txt`）：

```text
BGM_Map_Phase.Phase1=school.mp3
BGM_Map_Phase.Phase2=second.mp3
BGM_Map_Phase.Phase3=third.wav
BGM_Map_Phase.Phase4=final.mp3
```

- 每行左侧为游戏状态全名或以 `.` 分隔的两段 8 位十六进制 Wwise FNV-1a 短 ID；名称匹配忽略大小写并优先于短 ID。
- 旁车文件右侧仅接受同目录文件名，禁止路径穿越和特殊分隔符；单文件最大 65,536 字符。
- 同时配置 `content.json` 中的 `States` 与旁车文件时，`States` 优先级更高。
- 未命中映射或目标文件不存在时自动回退到主曲目（`FromFile`）。

#### 行为说明

- 同一文件在不同阶段之间切换时保持连续播放，不会重新起播。
- 目标文件变化时，由 SDK 统一驱动平滑淡出、静音点换曲与淡入，并实时联动游戏设置面板的主音量与音乐音量，不影响全局 `AudioChannel.Bgm` 通道音量。
- 战斗或子界面临时挂起当前 BGM 时保留原有的多槽位续播机制；不支持 Wwise 节拍对齐或多轨同步混音。
- Android 端切至后台或锁屏时会自动暂停自定义 BGM，切回前台后自动恢复；退出游戏时直接停止播放，避免音量突增。

---

## 视频变体、按骰点分流与技能/战斗全屏

### 推荐：画面与语音成对变体（`Variants`）

当同一技能或战斗攻击有两套及以上演出，且希望**画面与对应台词成对播放**（或按战斗骰点分流轻斩/重斩）时，使用 `Variants`：

```json
{
  "Action": "Load",
  "Target": "Video:VFight_114_02",
  "FromFile": "videos/normal.usm",
  "FullScreen": true,
  "Volume": 1.0,
  "Variants": [
    { "Video": "videos/light.usm", "Voice": "audio/light.wav", "MaxDice": 2, "Weight": 1 },
    { "Video": "videos/heavy_a.usm", "Voice": "audio/heavy_a.wav", "MinDice": 4, "Weight": 2 },
    { "Video": "videos/heavy_b.usm", "Voice": "audio/heavy_b.mp3", "MinDice": 4, "Volume": 0.85, "Weight": 1 }
  ]
}
```

- `Variants` 每项支持：
  - `Video`（`.usm`，省略时回退规则级 `FromFile`）、`Voice`（可选，`.wav` / `.mp3`）、`Weight`（可选，默认 `1`）、`Volume`（可选，大于 `0` 时覆盖规则级 `Volume`）；
  - `MinDice` / `MaxDice`（可选，闭区间，支持含 `0` 点在内的战斗骰点）：仅在处于战斗中且点数落在区间内时命中；
  - `DiceSource`（可选，`"Attacker"` [默认] 或 `"Defender"`）：指定按攻方骰点还是守方骰点分流。
- 抽取优先级：优先从**带骰点条件且命中**的变体按 `Weight` 抽取；若未命中（例如仅配置了 `1~2` 与 `4~6` 但骰出 `3`，或处于大厅预览/非战斗状态），依次回退到无骰点条件的变体 → 规则级 `FromFile`。
- 若全部 `Variants` 条目均无效，自动回退到 `RandomVideos` / `RandomVoices` / `FromFile`。

### 独立随机播放（`RandomVideos` / `RandomVoices`）

若希望动画和台词各自独立随机抽取，可继续使用 `RandomVideos` 与 `RandomVoices`：

```json
{
  "Action": "Load",
  "Target": "Video:VSkill_Hero101",
  "FromFile": "videos/a.usm",
  "RandomVideos": ["videos/a.usm", "videos/b.usm"],
  "RandomVoices": ["audio/one.wav", "audio/two.mp3"],
  "FullScreen": true
}
```

- `RandomVideos` 仅接受 `.usm`，列表为空或无可用文件时回退到 `FromFile`。建议保留 `FromFile` 以兼容旧版。
- 附加语音（`Variants[].Voice` / `RandomVoices`）通过独占 `Voice` 通道播放（Windows / Android 均会打断上一句自定义语音），联动游戏主音量与语音音量。游戏原有语音和视频内置音轨不会自动静音，如需屏蔽原语音，请为对应的 `Audio:` 事件单独配置空的 `FromFile`。
- `FullScreen` 默认关闭，支持 `VSkill_*`（技能窗口 `loader_Character`）与 `VFight_*`（战斗视频 `loader_FightShow`、3D 背景/特效视频 `BattleFullScreenQuad` 与 `BattleCustomVideoQuad`）。开启后按视口居中铺满（保持原版前景/背景层级），离场、切场或播完后自动恢复原布局。
- **自定义 `VSkill_*` 变速与丢帧保护**：通过 Content Patcher 替换的 `Video:VSkill_*` 默认 `RespectTimeScale: false`（亦可显式使用 `RespectBattleSpeed: false` / `UseUnscaledTime: true`），自动向 `SpeedHackMod` 豁免并由 `SkillVideoLayout` 双重守卫，避免在开启变速时被强行拉到 2x 与 `maxFrameDrop=Ten` 丢帧导致音画不同步；如需放开可显式设 `"RespectBattleSpeed": true`，如需指定 CRI 丢帧上限可配 `"MaxFrameDrop": 0`（`None`）/ `2`（`Two`）。
- **战斗顶层完整播完（`Foreground: true`）**：对 `Video:VFight_*` 规则设置 `"Foreground": true` 时，将脱离原版 3D 背景 `BattleFullScreenQuad`，改由独立 FairyGUI 顶层全屏播放器完整播完一整个 `.usm`（不会被 3D 小人与前景粒子遮挡，也不会因原版 `PlayBGVideoClip` 时长较短而被中途截断，原生支持双流透明 `.usm` 与 `Variants` 骰点分流/配套语音）：
  - `SortingOrder`（可选，默认 `1000`）：位于战斗界面与 3D 场景之上、系统弹窗之下；
  - `RespectBattleSpeed` / `RespectTimeScale`（可选，默认 `true`）：同步战斗倍速；设 `false`（或 `UseUnscaledTime: true`）按 1x 原速播放；
  - `WaitForPhaseAnim`（可选，默认 `true`）与 `MaxWaitSec`（可选，默认 `4.0`）：若攻方正播放未完成的 `CompleteBeforeYield` 阶段起手动作（如投骰拔刀），自动排队等到动作播完再弹出闪图与配套语音；
  - `OncePerAttack`（可选，设 `true` 时单次攻击内跨不同 `VFight_*` Key 最多播放一次）与 `DedupePerAttack`（默认 `true`）：防止同一轮攻击内后续重复触发（如 `VFight_307_00_01` → `02`）掐断当前闪图或重叠播放语音；
  - `FadeInSec` / `FadeOutSec`（或毫秒字段 `FadeInMs` / `FadeOutMs`，默认 `0.05s` / `0.10s`，设 `0` 关闭）与 `FadeInScale` / `FadeOutScale`（默认 `1.06` / `1.04`，设 `1.0` 关闭缩放）：按真实墙钟在首尾执行平滑缩放淡入淡出。
  - 对 `VSkill_*` 设置 `Foreground: true` 时自动按 `FullScreen: true` 处理，保持技能窗口正常结束。

---

## 动态卡面（`CardVideo:` / `CardVideoFull:`）

将任意静态卡牌替换为原生 `.usm` 动态卡面（可使用 AstralParty.Toys 内置工具一键转换 `.usm`）：

```json
{
  "Action": "Load",
  "Target": "CardVideo:10001",
  "FromFile": "cards/10001.usm",
  "SelfOnly": true
}
```

- `CardVideo:<CardId>` 使用普通视频槽位；`CardVideoFull:<CardId>`（或设置 `"FullCard": true`）使用全图视频槽位。
- `SelfOnly`（默认 `false`）：设为 `true` 时**仅替换本地玩家自己持有或打出的卡牌**（含棋盘/战斗手牌、出牌选目标确认卡面、屏幕正中自己打出的展示大卡面与反制卡、以及战斗结算面板中我方打出的战斗卡），其他玩家打出的牌、商店和图鉴保持原版。也可在 `config.json` 中通过 `CardVideoSelfOnly` 全局强制启用。

---

## 角色动作图集（`CharacterAnim:`）

使用 `CharacterAnim:<HeroId>/<ActionName>`（通配该角色全部皮肤）或 `CharacterAnim:<HeroId>:<SkinItemId>/<ActionName>`（精确匹配指定皮肤）替换棋盘、战斗与 UI 中的小人动作：

```json
{
  "Action": "Load",
  "Target": "CharacterAnim:114:21401/Idle",
  "AtlasFile": "anims/114_idle.png",
  "AtlasData": "anims/114_idle.json",
  "Fps": 30,
  "Loop": true,
  "PivotX": 0.5,
  "PivotY": 0.1,
  "PixelsPerUnit": 100,
  "Scale": 0.92
}
```

- **按动作独立缩放**：每条 `CharacterAnim:` 规则均可单独设置 `Scale`（默认 `1.0`）与 `PixelsPerUnit`（默认 `100`），切片时按 `PixelsPerUnit / Scale` 生成精灵（例如棋盘 `Idle`/`Walk` 微调比例对标原版身高，战斗动作保持 `1.0`）。
- **三种来源**：支持 `AtlasFile` + `AtlasData`（兼容单页与多页 JSON 图集）、`AtlasFile` + `Cols`/`Rows` 网格切片，以及 `Frames` 散帧列表。
- **战斗阶段动作覆写（`TriggerPhase`）**：可在 `CharacterAnim:` 规则上附加 `TriggerPhase`，在攻方投骰或守方接招/防御期间立刻播一遍自定义起手或格挡动作，播完或原版切离 `Fight-idle-*` 时自动交回原版动作状态机：

```json
{
  "Action": "Load",
  "Target": "CharacterAnim:114/Fight-draw",
  "AtlasFile": "anims/draw.png",
  "AtlasData": "anims/draw.atlas.json",
  "TriggerPhase": "AttackerRolled",
  "BattleRole": "Attacker",
  "Fps": 30,
  "Loop": false,
  "HoldAfter": false
}
```

  - `TriggerPhase` 可选值：
    - `AttackerRolled`：攻方投出战斗骰子时触发（默认 `BattleRole` 为 `Attacker`；显式设为 `"Defender"` 时，可在敌方出骰瞬间让守方立刻切持刀格挡/戒备）；
    - `DefenderDefend`（别名 `DefenderGuard` / `DefenderBlock`）：守方选择防御时触发（默认 `Defender`）；
    - `DefenderDodge`（别名 `DefenderEvade`）：守方选择闪避时触发（默认 `Defender`）；
    - `DefenderChosen`：守方选防御或闪避时通配触发（同阶段下精确规则优先于通配规则）；
    - `ForegroundVideoEnded`（别名 `VideoEnded` / `AfterForegroundVideo`）：战斗顶层闪图（`Foreground: true`）进入淡出尾声或播放结束瞬间触发（默认 `Attacker`，天然完整播完一遍不被 `Fight-attack-*` 或 `Fight-win` 打断，可配合 `"TriggerVideoKey": "VFight_307_00_01"` 精确绑定指定闪图以衔接收刀动作）。
  - `RespectTimeScale`（默认 `true`，支持等价写法 `RespectBattleSpeed: false` 或 `UseUnscaledTime: true`）：设为 `false` 时改用真实墙钟（`DateTime.UtcNow`）按 1.0x 固定帧率推进，不受 `SpeedHackMod`（`Time.timeScale`）与战斗动画速率叠加影响，适用于常驻动作与阶段覆写动作。
  - `HoldAfter`（默认 `false`）：`Loop: false` 播完一遍后是否停留在尾帧直到原版切离待机状态。
  - `CompleteBeforeYield`（默认 `false`）：设为 `true` 时，非循环阶段覆写动作未播满一遍前不会被 `Fight-move` / `Fight-movestart` / `Fight-attack-*` 掐断（仅在退出战斗或进入终态 `Fight-dead*` / `Fight-win*` 时强制让出），播完一遍后若 `HoldAfter: false` 当帧无缝交回原版；若同时开启 `HoldAfter: true` 或 `Loop: true`，则持续覆盖 `Fight-idle*` 与 `Fight-move*` 直到进入实际出招/受击/闪避阶段。
  - 可选 `MinDice` / `MaxDice`（闭区间，含 `0` 点）：按本次触发骰点进一步分流动作；命中带骰点条件规则时优先于同阶段无条件规则。
- **动作打击反馈时间轴（`HitCues` / `FrameEvents`）**：可在任意 `CharacterAnim:` 规则（尤其是 `TriggerPhase` 战斗连招动作）中声明按时间点或帧号触发的音效、对手受击动作、击退抖动、受击闪色与镜头微震：

```json
{
  "Action": "Load",
  "Target": "CharacterAnim:307/Fight-iaijutsu",
  "AtlasFile": "anims/iaijutsu.png",
  "AtlasData": "anims/iaijutsu.atlas.json",
  "TriggerPhase": "AttackerRolled",
  "CompleteBeforeYield": true,
  "RespectTimeScale": false,
  "Fps": 30,
  "Loop": false,
  "HitCues": [
    { "TimeSec": 0.08, "Sfx": "assets/sfx/draw.wav", "Volume": 0.95 },
    {
      "TimeSec": 0.50,
      "Sfx": "assets/sfx/slash_light.wav",
      "Volume": 0.95,
      "VictimPlayHit": true,
      "VictimKnockback": 0.55,
      "VictimFlash": true,
      "CameraShake": 0.12
    },
    { "TimeSec": 2.22, "Sfx": "assets/sfx/sheathe.wav", "Volume": 0.95 },
    {
      "TimeSec": 2.46,
      "Sfx": "assets/sfx/zan_cut.wav",
      "Volume": 1.0,
      "VictimPlayHit": true,
      "VictimKnockback": 1.25,
      "VictimFlash": true,
      "FlashColor": "#FFFFFF",
      "CameraShake": 0.28
    }
  ]
}
```

  - `TimeSec` / `Frame`：触发时机（相对当前动作起播时刻，遵循本条规则的 `RespectTimeScale`）；`TimeSec` 优先，未设时按 `Frame / Fps` 换算；`FrameEvents` 为 `HitCues` 别名（两者可共存并按时间排序）。
  - `Sfx` / `Volume` / `Channel`：播放内容包内音频（支持 `{{Token}}` 模板变量，Windows 支持 `.wav`/`.mp3`，Android 支持 `.wav`/`.mp3`/`.ogg`/`.m4a`/`.aac`/`.flac`），默认走 `Sfx` 通道支持多段音效叠加，设 `"Channel": "Voice"` 可走独占语音通道。
  - `VictimPlayHit`：在触发节点调用对手 `BattleActor.PlayHit()` 播放受击动作（对手已阵亡或进入胜利终态时自动跳过）。
  - `VictimKnockback` / `KnockbackDuration`（默认 `0.22s`）：对对手根节点执行增量式击退与微抖动（正值自动按攻守世界 X 方向向外击退，攻守换边自动翻转）。
  - `VictimFlash` / `FlashColor`（默认 `#FF6666`）/ `FlashDuration`（默认 `0.14s`）：使对手 `SpriteRenderer` 闪色高亮并平滑恢复原色（保留原透明通道）。
  - `CameraShake` / `ShakeDuration`（默认 `0.16s`）：对 PK 战斗镜头施加增量微震。所有位移与染色均在渲染前施加、下帧开始与退战/换人/卸载时完整归零，不产生位置漂移或原色残留；大厅/商店等 UI 预览小人不会触发 `HitCues`。
- **性能与防闪现**：默认关闭主线程 DXT5 压缩、启用选人/进图分帧预热，并在进入对局首帧通过 `onBeforeRender` 即时捕获新生成的棋盘小人，消除开局首帧闪现原皮。

---

## 3D 角色出生格地块贴图（`BornLand:`）

使用 `BornLand:` 通过 `MaterialPropertyBlock` 无损覆盖棋盘 3D 角色出生格（`PlatformFrame.Stamp` 的 `_BaseMap` 与 `_EmissionMap`），卸载或退回大厅时自动还原原版材质：

```json
{
  "Action": "Load",
  "Target": "BornLand:114:21401",
  "FromFile": "lands/114_born.png"
}
```

支持三种目标写法，匹配优先级从高到低为：
1. `BornLand:<HeroId>:<SkinItemId>` — 精确匹配指定角色皮肤；
2. `BornLand:<HeroId>` — 通配该角色所有皮肤；
3. `BornLand:<LandTexName>` — 按角色配置表 `LandTex` 名称匹配（如 `BornLand:UT_Land_114`）。

---

## 3D 粒子与战斗场景特效贴图（`VfxTexture:`）

使用 `VfxTexture:<原贴图名>` 按原贴图名称（忽略大小写，自动忽略 `.png` 与 `(Instance)` 后缀）替换 3D 粒子/Mesh/Trail（如 `T_MagicCircle_122`）及战斗 Custom Track 场景精灵（如 `307-Fight-bg` / `307-Fight-bg-f` / `307-Fight-bg-b`）：

```json
{
  "Action": "Load",
  "Target": "VfxTexture:T_MagicCircle_122",
  "FromFile": "vfx/custom_slash.png"
},
{
  "Action": "Load",
  "Target": "VfxTexture:307-Fight-bg",
  "Hide": true
}
```

- 3D 粒子、Mesh 与拖尾渲染器使用 `MaterialPropertyBlock` 按材质槽无损覆写（自动匹配材质上的 `_MainTex` / `_BaseMap` / `_EmissionMap` 等贴图属性，也可用可选 `"TextureProperty": "_MainTex"` 限定具体属性名）；战斗特效 `SpriteRenderer` 自动按原精灵世界高度与锚点缓存替换 `Sprite`。
- **单倍线性倍速同步（`SpeedMode` / `RespectBattleSpeed`）**：`CharacterAnim:` 默认采用 `SpeedMode: "LinearTimeScale"`（等价于 `RespectBattleSpeed: true`），严格按 `wallDt * Time.timeScale` 1.0x 线性推进（阶段覆写动作与原生 `Fight-hit` / `Fight-dodge` 等常规动作一致生效，不会与游戏 `PlayableGraph` / `RoleAnimatorSpeed` 叠乘）。也支持显式指定 `SpeedMode: "WallClock"`（真实墙钟 1x）、`SpeedMode: "ActorRate"`（旧版按导演图速率），以及 `MaxSpeedMultiplier`（如入场动作设 `1.5` 防止高倍速过快）。
- **无停顿活循环衔接（`NextLoopAction` / `HoldAction`）**：非循环阶段覆写动作播完一遍后，若配置 `"NextLoopAction": "Fight-def-hold"`（别名 `HoldAction`）且仍处于等待/保持窗口，将零毫秒衔接目标动作循环播放并继承亚帧溢出时间；一旦进入攻击/受击/闪避/终态，立即在第 0 帧让出。
- **战斗阶段触发（`TriggerPhase`）**：
  - `BattleEntered`（别名 `EnterBattle` / `BattleEnter` / `BattleStart`）：刚进入战斗台或攻守换边时触发一次（默认 `Attacker`），允许在 `Fight-fanfare*` 与 `Fight-idle*` 期间完整播放，骰点/守方选择/出招/受击时自动打断，可配合 `MaxSpeedMultiplier` 限制倍速；
  - `AttackerRolled`：攻方投出战斗骰子时触发（默认 `Attacker`）；
  - `DefenderDefend` / `DefenderDodge` / `DefenderChosen`：守方选择防御/闪避时触发；
  - `ForegroundVideoEnded`：战斗顶层闪图结束或开始淡出时触发；
  - `DefenderDead`（别名 `Ko` / `Kill` / `DefenderKo` / `PkDefenderDead`）：进入斩杀结算阶段时触发（默认 `Attacker`）。
- **双通道条件音频静音 / 替换**：`Audio:<EventId>` 支持显式 `"Mute": true`（同时拦截 Wwise `AudioManager.SendEvent` / `AkSoundEngine.PostEvent` 与 FairyGUI `Stage.playSoundCallback`）及运行期战斗 `When` 条件（`BattleActive` / `BattleHero` / `BattleAttackerHero` / `BattleDefenderHero` / `BattleHeroSkin` / `BattleAttackerSkin` / `BattleDefenderSkin`，支持 `!` 取反与逗号多值）。例如：

```json
{
  "Action": "Load",
  "Target": "Audio:203",
  "Mute": true,
  "When": { "BattleAttackerHero": "120" }
}
```

- **动态 UI 贴图（`AnimatedTexture:<Key>`）**：支持散帧 PNG 列表（`Frames`）或图集（`AtlasFile` + `AtlasData` / `Cols`/`Rows`），配合 `Fps`、`Loop` 与可选 `SpeedMode`；底层在 `NTexture._materialManagers.Count > 0` 时原地安全刷新 `NTexture._nativeTexture` 并保持 `Texture2D.name` 与 URL 一致。
- **动态战斗舞台背景（`BattleStage:<HeroId>[:<SkinId>|*]`）**：支持静态图、序列帧/图集动画及循环 `.usm` 背景视频，可配合 `BattleRole`、`When`、`SortingOrder`、`HidePlatform: true`（隐藏地板圆台）与 `HideBlurBg: true`（隐藏 `blur_bg`）。同样可在 `VfxTexture:` 条目上附带运行期 `When`、序列帧/图集/`.usm` 或 `HidePlatform`/`HideBlurBg`。
- **战斗特效多帧图集动画（`VfxAnim:<PrefabName>[/<ChildName>]`）**：按 Prefab 名（自动剥离 `(Clone)` 后缀，忽略大小写）在 URP 渲染前覆盖动态实例化的特效 `SpriteRenderer`（支持多页图集、每帧 `pivot`、`Fps`、`Loop`、`SpeedMode`、`SortingOrder` 与运行期 `When`）。
- **棋盘事件声明式角色动作（`BoardAnimTrigger:<HeroId>[:<SkinId>|*]/<EventName>`）**：支持 `HandGained` / `CardUsed` / `ShopBought` / `RewardSelected` / `BoardHeal` / `BoardHurt`，仅在角色处于 Idle 状态且非战斗演出时调用 `CharacterAnimator.TriggerAnime(AnimeName)`，默认 `CooldownSec: 1.5` 防刷屏，支持 `SelfOnly: true`。
- **斩杀 KO 自定义 2D 特效与延时音效（`KoVfx:<HeroId>[:<SkinId>|*]`）**：在斩杀结算时按只读敌方坐标快照生成独立 2D 特效（不修改敌方 `BattleActor` 自身 Transform/Scale），支持 `KoEffects`（别名 `Effects`，种类含 `BurstRing` / `CometTrail` / `SkyFlash` / `Sprite`，留空 `Image` 时使用内置轻量程序化纹理）与 `KoSfx` 延时音效节点。

- 支持使用透明 PNG 隐藏原特效，或直接设置 `"Hide": true`（可省略 `FromFile`，内部复用共享 1×1 透明贴图/精灵）。
- 自动跳过角色动作小人（`CharacterAnim:`）、战斗特效图集动画（`VfxAnim:`）、出生格地块（`BornLand:`）与 CRI 视频载体，切场退局或卸载时完整还原并释放自建资源。
