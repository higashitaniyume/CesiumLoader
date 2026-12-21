# Content Patcher 音频与视频

Content Patcher 在 **Windows**（原生 MCI 后端）和 **Android**（原生 `MediaPlayer` 后端）上均支持按文件路径直接播放自定义音频，无需在启动时将整首曲目解码为 PCM：

- **Windows**：支持 `.wav`、`.mp3`。
- **Android**：支持 `.wav`、`.mp3`、`.ogg`、`.m4a`、`.aac`、`.flac`。
- 音频规则会在启动门前提前注册，因此登录界面（`Audio:BGM_Login`）与大厅（`Audio:BGM_Home`）均可在首次播放时无缝生效。

## 配置曲目与分阶段切歌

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

### 兼容旁车文件（`*.states.txt`）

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

## 行为说明

- 同一文件在不同阶段之间切换时保持连续播放，不会重新起播。
- 目标文件变化时，由 SDK 统一驱动平滑淡出、静音点换曲与淡入，并实时联动游戏设置面板的主音量与音乐音量，不影响全局 `AudioChannel.Bgm` 通道音量。
- 战斗或子界面临时挂起当前 BGM 时保留原有的多槽位续播机制；不支持 Wwise 节拍对齐或多轨同步混音。
- Android 端切至后台或锁屏时会自动暂停自定义 BGM，切回前台后自动恢复；退出游戏时直接停止播放，避免音量突增。

## 视频随机播放与技能全屏

在内容包的 `content.json` 中向 `Changes` 添加一条 `Video:` 规则。以下示例在每次加载技能视频时独立抽取一段动画和一条语音。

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

- 三个新增字段均可省略，但 `Video:` `Load` 规则仍须提供至少一个有效的 `.usm` 文件（来自 `RandomVideos` 或 `FromFile`）才会生效。列表使用包内相对路径，支持 `{{Token}}`。每个有效条目等概率抽取，允许连续重复。同一目标的多条规则仍按原有顺序覆盖。
- `RandomVideos` 仅接受 `.usm`。列表为空或没有可用文件时回退到 `FromFile`。建议保留该字段以兼容旧版。
- `RandomVoices` 支持 `.wav` 和 `.mp3`，通过独占 `Voice` 通道播放（Windows / Android 均会打断上一句自定义语音），联动游戏主音量与语音音量，并支持规则上的可选 `Volume` 字段（默认 `1.0`）。没有有效语音时跳过附加播放。游戏原有语音和视频内置音轨不会自动静音，如需屏蔽原语音，请为对应的 `Audio:` 事件单独配置空的 `FromFile`。由于附加语音在视频加载（`SetAsset`）时触发，推荐用于 `VSkill_*` 等一次性播放的视频。
- `FullScreen` 默认关闭，仅对 `VSkill_` 技能窗口生效。开启后按 16∶9 居中铺满，其他屏幕比例会裁切边缘。窗口离场、切场或切换技能后按当前窗口尺寸恢复原布局。
