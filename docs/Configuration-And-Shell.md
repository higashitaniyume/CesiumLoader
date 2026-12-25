# 目录结构、配置与 Debug Shell

## 1. 安装目录结构

```text
游戏目录/
├── version.dll                  薄代理：Doorstop 式劫持 + 转发系统 version.dll + 加载核心
├── CesiumLoader.dll             加载器核心：配置 / 变速 / 文件重定向 / 日志 / 模组编排
└── AstralParty_ModLoader/
    ├── doorstop_config.json     加载器配置
    ├── sdk/                     SDK 程序集
    ├── bootstrap/               托管引导程序
    ├── mods/{ModId}/            已启用模组（DLL、sidecar、config.json 与资源）
    ├── disabled_mods/{ModId}/   已停用模组
    ├── logs/                    每次启动独立的引导、行为与错误日志
    └── speed/                   变速控制文件通道
```

- `version.dll` 与 `CesiumLoader.dll` 必须同目录、成对更新：代理按自身所在目录加载核心。缺核心、核心过旧或 ABI 不匹配时游戏照常启动，原因写入 `AstralParty_ModLoader/logs/proxy-*.log`。
- 新增模组解压至 `mods/`，保持 `{ModId}/{ModId}.dll` 布局（亦兼容旧版直接放在 `mods/` 根目录的 DLL）；新增模组或修改加载器配置后重启游戏生效。支持热重载的模组修改 `config.json` 保存后即时生效。
- 旧版 `winmm.dll` 加载器需先移除，避免重复引导。

---

## 2. 加载器配置（`doorstop_config.json`）

可通过 AstralParty.Toys 图形界面编辑，或直接修改 `AstralParty_ModLoader/doorstop_config.json`：

| 字段 | 用途 |
| --- | --- |
| `enabled` | 加载器总开关 |
| `consoleEnabled` / `consoleTopmost` | 控制台显示与置顶 |
| `debugShell` | CesiumLoader Debug Shell 的命令输入与本机 Named Pipe（默认开） |
| `forwardActivityLog` | 将模组行为日志转发到控制台（按 `DBG`/`INF`/`WRN`/`ERR` 级别着色） |
| `speedhackBaseSpeed` | 启动时的基础倍率，`1.0` 为正常速度 |
| `speedControlEnabled` | 允许通过文件通道调整倍率 |
| `windowControlEnabled` | 允许模组通过本地 UDP 把游戏窗口切到前台并播放提示音（WAV，每进程独立端口） |
| `profile` | 多 profile：把账号、存档、回放目录重定向到独立目录 |
| `profileWindowTitle` | 多 profile 时在游戏窗口标题后追加 profile 名（默认开），便于区分多开实例 |
| `logLevel` | SDK 与模组的日志级别：`inherit`（默认，沿用环境变量 `CESIUM_LOG_LEVEL`）、`Debug`、`Info`、`Warn`、`Error` 或 `Fatal` |
| `crashDumpEnabled` / `crashDumpFullMemory` | 访问冲突、栈溢出等致命原生异常时由预创建独立栈专用线程在 `crash/` 写 `<会话>.dmp`、`.txt`、结构化 `.crash.json` 与原生飞行记录 `flight-<会话>.bin`；后者连完整内存一起导出 |
| `nativeWatchdogEnabled` / `nativeWatchdogTimeoutSec` | 主线程停滞（游戏无响应）超过阈值时自动写 `crash/hang-<会话>.dmp`（采用线程周期增量判定避免帧率上限等待误报）；默认关 |
| `debugWaitForDebugger` / `debugWaitTimeoutSec` | 引导线程等待调试器附加后再继续（默认关），便于在游戏启动阶段下断点 |
| `updateCheckEnabled` | 每次启动游戏在后台检查加载器新版本（默认开）；结果写入 `update/state.json`，控制台以绿色打一行 `[update]`，游戏内由 `UpdateNoticeMod` 提示；设为 `false` 则完全不联网 |
| `updateCheckMirror` | 更新检查镜像策略：`auto`（默认，优先经 CNB 镜像 `cnb.cool/aspatoys/CesiumLoader`，失败回退 GitHub 直连与 `https://gh-proxy.com/`）、`cnb`（仅 CNB）、`off`（仅直连）或自定义镜像前缀 |
| `updateCheckTimeoutSec` | 单条请求超时（默认 8 秒，2–60） |

---

## 3. 启动门、变速与运行行为

- **启动门就绪判定**：进入主界面或可玩场景且稳定 1 秒后即完成模组初始化；若特殊场景未触发判定，到达 30 秒上限后兜底触发。如需恢复固定等待，设置环境变量 `CESIUM_MOD_BOOT_GATE=0`。
- **变速范围与热键**：**范围为 1–100 倍，建议不超过 3 倍。** 变速影响动画、演出、回合与网络超时，切换倍率时保持虚拟时间连续。默认 `Delete` 切换正常速度与上次倍率，`Alt` + `=` / `Alt` + `-` 调整倍率，热键可在 Toys 中修改。
- **Steam 绕过**：默认全部关闭（正常由 Steam 启动时不需要）；需要「不开 Steam 也能进游戏」或多开时推荐通过 Toys 选择对应启动方式。
- **控制台承载**：控制台窗口由加载器通过 `AllocConsole` 分配，始终由传统控制台承载（Windows 的默认终端应用设置不会接管后分配的控制台），`consoleTopmost` 作用于该窗口。
- **会话日志**：日志按启动会话分别保存在 `AstralParty_ModLoader/logs/`，文件名包含时间与进程 ID；排障时保留对应会话日志及同次构建的 DLL/PDB。

---

## 4. CesiumLoader Debug Shell 与本机 IPC

开启 `debugShell`（默认开；设为 `false` 则仅输出日志）后，可在控制台窗口直接输入命令查看环境、热改配置或抓取转储：

```text
cesium> ls TurnFocus
cesium> set TurnFocusMod.cooldownSeconds 2
cesium> set loader.speedhackBaseSpeed 3
cesium> dump 卡住了
cesium> update check
cesium> exit
```

- 配置键格式为 `loader.<字段>` 或 `<ModId>.<键>`；`ls` 列出可配置项，`get` / `set` 读写单个键，`help` 查看全部命令；修改即时落盘并保留原有文件格式。
- `update` 查看最近一次更新检查结论，`update check` 立刻重查，`update open` 用默认浏览器打开发布页。
- `dump` 立即把当前全部线程栈写入 `crash\`（写入期间游戏停顿不到 1 秒），用于未崩溃但疑似卡死时的现场取证。
- 行编辑支持方向键、`Home`/`End`、`Delete`、`Ctrl+W`/`Ctrl+K`/`Ctrl+U` 以及 `Tab` 补全。
- **非交互 Named Pipe**：只要开启 `debugShell`（即使 `consoleEnabled` 关闭），加载器同时暴露仅限本机访问的命名管道 `\\.\pipe\cesium-shell-<pid>`，可通过 `apcsm shell status`、`apcsm shell mods --all --json` 等命令非交互式查询状态与修改配置。
