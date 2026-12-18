# Content Patcher 动态背景音乐

在 Windows 原生音频后端，解压后的内容包可以用 MP3 或 WAV 替换背景音乐。MP3 和标记为 `Bgm` 的 WAV 直接交给原生播放器，注册规则时不会将整首曲目解码为 PCM。请在打包前检查文件能否播放。损坏的文件可能导致该事件无声。其他后端继续使用原有的 WAV 加载方式。

## 配置曲目

在 `content.json` 的 `Changes` 中添加一条规则。登录和大厅分别使用 `Audio:BGM_Login` 和 `Audio:BGM_Home`。

```json
{
  "Action": "Load",
  "Target": "Audio:BGM_Map_School",
  "FromFile": "music/school.mp3",
  "Channel": "Bgm",
  "Volume": 1.0,
  "Loop": true
}
```

需要按阶段切歌时，在主曲目旁添加 UTF-8 文件 `music/school.mp3.states.txt`。保留主曲目的扩展名。

```text
BGM_Map_Phase.Phase1=school.mp3
BGM_Map_Phase.Phase2=second.mp3
BGM_Map_Phase.Phase3=third.wav
BGM_Map_Phase.Phase4=final.mp3
```

每行左侧是游戏状态名或一对以点分隔的八位十六进制 Wwise 短 ID。名称匹配忽略大小写，优先于 ID。右侧只接受同目录的文件名。映射表最多 65,536 个字符。新状态没有映射或对应文件不存在时播放主曲目。无法读取实时状态时保留当前曲目。

使用单个播放槽淡出、换曲、淡入。同一文件不会因阶段变化重新起播。不支持 Wwise 的节拍对齐、多轨混音或随机播放列表。

## 验证

1. 启用含登录和大厅 BGM 的包，进入大厅后确认曲目连续播放。
2. 在同一地图内改变阶段，确认只在文件变化时换曲。调节主音量和音乐音量，检查静音与恢复。
3. 热重载或停用内容包，确认原版音乐恢复。降低音乐音量后退出游戏，检查退出瞬间没有音量突增。
