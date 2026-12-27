# Content Patcher 内容包指南

Content Patcher 是 CesiumLoader 内置的声明式资源补丁引擎（支持 **Windows** 与 **Android**），读取 `content-packs/` 下的内容包目录，统一覆盖 2D 贴图/拼贴、3D 角色出生格地块、配表文本、音效与 BGM、人物动作图集以及 `.usm` 视频/动态卡面。

---

## 全局配置与内容包开关

`mods/ContentPatcherMod/config.json` 支持热重载，常用开关包括：

- `Enabled`（默认 `true`）：总开关。
- `FixCharacterFlicker`（默认 `true`）：角色动作防闪回保护，配合 `Application.onBeforeRender` 锁帧与进局首帧快速捕获。
- `EnableUsmCardVideos`（默认 `true`）：允许将静态卡牌替换为 `.usm` 动态卡面。
- `CardVideoSelfOnly`（默认 `false`）：全局强制动态卡面仅对**自己的手牌**生效，其他玩家打出的牌、商店与图鉴保持原版。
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

## 视频变体、随机播放与技能全屏

### 推荐：画面与语音成对变体（`Variants`）

当同一技能有两套或更多演出，且希望**画面与对应台词成对播放**（避免串台）时，使用 `Variants`：

```json
{
  "Action": "Load",
  "Target": "Video:VSkill_Hero101",
  "FromFile": "videos/a.usm",
  "FullScreen": true,
  "Volume": 1.0,
  "Variants": [
    { "Video": "videos/a.usm", "Voice": "audio/line_a.wav", "Weight": 2 },
    { "Video": "videos/b.usm", "Voice": "audio/line_b.mp3", "Volume": 0.85, "Weight": 1 }
  ]
}
```

- `Variants` 中每一项的 `Video` 接受 `.usm`（省略时回退到规则的 `FromFile`）；`Voice` 可选，接受 `.wav` / `.mp3`；`Weight` 可选（默认 `1`，按权重抽取）；`Volume` 可选（大于 `0` 时覆盖规则级 `Volume`）。
- 存在至少一条有效 `Variants` 时优先按 `Variants` 成对抽取；若全部条目无效，自动回退到 `RandomVideos` / `RandomVoices` / `FromFile`。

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
- `FullScreen` 默认关闭，仅对 `VSkill_` 技能窗口生效。开启后按 16∶9 居中铺满，其他屏幕比例会裁切边缘。窗口离场、切场或切换技能后按当前窗口尺寸恢复原布局。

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
- `SelfOnly`（默认 `false`）：设为 `true` 时**仅替换自己手牌槽位（棋盘手牌与战斗手牌）**，其他玩家打出的牌、商店和图鉴保持原版。也可在 `config.json` 中通过 `CardVideoSelfOnly` 全局强制启用。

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
