# AstralParty MCP —— 游戏内直出本地 Streamable HTTP MCP 服务

> ## 独立工坊模组 · 默认只读
>
> - **独立工坊模组**：`McpBridgeMod` 不属于 CesiumLoader 内置模组，独立安装到 `<游戏目录>\AstralParty_ModLoader\mods\McpBridgeMod\`，删除该目录即可卸载。
> - **默认只读**：`config.json` 中 `enableActions` 默认为 **`false`** —— 此时所有对局写操作与弹窗点击均会被拒绝，只读观测工具（`aptmcp_status` / `aptmcp_state` / `aptmcp_pending` / `aptmcp_events` / `aptmcp_actions`）与开发态只读诊断工具（`aptmcp_dev_*`）可直接使用。
>   如需开启对局动作，需在 `config.json` 中将 `enableActions` 改为 `true` 或通过 `aptmcp_control` 切换（服务器权威，请仅在个人测试或合规场景下使用）。

本模组将《吉星派对 / Astral Party》对局状态、合法操作与开发诊断直接暴露为标准 **MCP Streamable HTTP** 服务，AI 客户端（Claude Code、Cursor、VS Code、Antigravity 等）直接连接本机回环地址即可，无需额外启动外部 MCP 进程。

```
workshop\McpBridgeMod\                         ← 游戏内模组（netstandard2.0，内置 Streamable HTTP MCP 服务端）
├── McpBridgeMod.csproj
├── AssemblyInfo.cs
├── AgentBridgeModule.cs                       ← ModBase 入口：每帧非阻塞驱动本地 HTTP 服务与事件订阅
├── Shared\AgentBridgeLayout.cs                ← 端点发现路径、工具名与兼容文件通道契约
├── Mcp\LocalHttpServer.cs                     ← 纯 Socket TCP 本机回环 HTTP/1.1 服务端（零后台线程）
├── Mcp\McpToolCatalog.cs                      ← 49 个内置 MCP 工具的元数据与 JSON Schema
├── Mcp\McpProtocolHandler.cs                  ← Streamable HTTP JSON-RPC 2.0 分派与事件驱动长轮询
├── Bridge\AgentStateModels.cs                 ← 状态 DTO（含回合归属、主动技能与模态弹窗）
├── Bridge\StateProbe.cs                       ← 主线程按需采集场景/单位/手牌/buff/技能/弹窗/待响应窗口
├── Bridge\GameProbe.cs                        ← 回合状态、_finishSn、主动技能与 MessageBoxWindow 探针
├── Bridge\PendingTracker*.cs                  ← 当前待响应窗口状态机
├── Bridge\RawActionObserver.cs                ← 从 1002 原始动作流解码各类窗口
├── Bridge\CommandRunner.cs                    ← 工具 → 游戏 C2S RPC 与弹窗关闭执行器
├── Bridge\BridgeSettings.cs                   ← mods\McpBridgeMod\config.json 配置与运行时开关
├── Bridge\BridgeJournal.cs                    ← 事件与原始动作内存环形缓冲（支持可选文件落盘）
├── McpBridgeMod.json                          ← 模组 sidecar 元数据
└── config.json                                ← 默认配置与多语言说明

tests\McpBridgeMod.Tests\                      ← 离线单元测试（协议、状态机、HTTP 端到端与 BCL 兼容检查）
```

## 架构特点

- **零外部进程直连**：`McpBridgeMod` 启动后直接在 `127.0.0.1:24810` 暴露标准 MCP Streamable HTTP 端点 `/mcp` 与健康检查端点 `/health`。
- **零后台线程、零高频写盘**：基于游戏 AOT 完整保留的 `System.Net.Sockets.Socket` 非阻塞 TCP 监听，由 `OnUpdate` 每帧驱动，规避 IL2CPP 退出时等待托管后台线程卡死的风险；状态快照按需采集，事件流与动作流读取内存环形缓冲，运行期无周期性磁盘刷写。
- **事件驱动长轮询**：`aptmcp_pending` 传入 `waitMs` 时直接挂起当前 HTTP 请求，一旦待响应窗口出现或变化，当帧立即返回响应。
- **多开自动顺延与端点发现**：若首选端口 `24810` 已被另一游戏实例占用，自动顺延探测后续端口（最多顺延 15 个端口，随后退回系统临时端口），并在 `%LocalAppData%\AstralParty_ModLoader\agent\endpoints\<pid>.json` 写入一次轻量端点描述文件（卸载时自动清理）。
- **本机安全保护**：
  - 仅绑定 `127.0.0.1` 回环地址；
  - 严格校验 `Host` 头（仅允许 `127.0.0.1` / `localhost` / `[::1]`，防止 DNS Rebinding）；
  - 严格校验 `Origin` 头（拒绝非本机网页跨站请求）；
  - 可在 `config.json` 配置 `authToken` 开启 `Authorization: Bearer <token>` 鉴权。

## 快速上手

### 1. 构建并部署模组

```powershell
# 在仓库根目录构建并一键部署到本机游戏目录（保留已有 config.json）
apcsm build workshop\McpBridgeMod -c Release --deploy
```

或将构建产物复制到：

```text
<游戏 exe 所在目录>\AstralParty_ModLoader\mods\McpBridgeMod\
```

### 2. 启动游戏并确认服务就绪

启动游戏进入主界面后，在终端检查健康状态：

```powershell
Invoke-RestMethod http://127.0.0.1:24810/health
```

返回 `"ok": true` 与 `"transport": "streamable-http"` 即表示就绪。

### 3. 配置 MCP 客户端（Streamable HTTP）

#### Claude Code / Cursor / Antigravity

```json
{
  "mcpServers": {
    "astralparty": {
      "url": "http://127.0.0.1:24810/mcp"
    }
  }
}
```

#### VS Code (`.vscode/mcp.json`)

```json
{
  "servers": {
    "astralparty": {
      "type": "http",
      "url": "http://127.0.0.1:24810/mcp"
    }
  }
}
```

若在 `config.json` 中设置了 `authToken`，在客户端配置中追加请求头：

```json
{
  "mcpServers": {
    "astralparty": {
      "url": "http://127.0.0.1:24810/mcp",
      "headers": {
        "Authorization": "Bearer <你的 authToken>"
      }
    }
  }
}
```

## 配置项（`mods\McpBridgeMod\config.json`）

| 键名 | 默认值 | 说明 |
| --- | --- | --- |
| `httpEnabled` | `true` | 是否启用游戏内直出 Streamable HTTP MCP 服务 |
| `httpPort` | `24810` | 首选本机回环监听端口（`0` = 系统自动分配；多开占用时自动顺延） |
| `authToken` | `""` | 可选 Bearer 鉴权令牌；留空表示仅限本机免令牌直连 |
| `enableActions` | `false` | 动作总开关；`false` 为只读模式，拒绝一切对局写操作 |
| `pauseActions` | `false` | 急停开关；`true` 时暂停执行动作（可通过 `aptmcp_emergency_stop` / `aptmcp_resume` 控制） |
| `dryRun` | `false` | 演练模式；校验命令参数但不向服务器发包 |
| `logEvents` | `true` | 是否记录 SDK 强类型事件到内存环形缓冲 |
| `logActions` | `true` | 是否记录服务器 1002 原始动作流到内存环形缓冲 |
| `enableLegacyFileBridge` | `false` | 是否兼容开启旧版文件通道（`state.json` / `commands/` / `results/`，供外部 stdio 进程使用） |
| `agentDir` | `""` | 自定义桥接与端点发现目录（留空使用 `CESIUM_AGENT_DIR` 或 `%LocalAppData%\AstralParty_ModLoader\agent`） |

## 内置工具一览（49 个）

### 只读观测与开发诊断（9 个，只读模式直接可用）

| 工具 | 说明 |
| --- | --- |
| `aptmcp_status` | 服务运行状态、端点地址、场景/房间/回合归属、阻塞弹窗、开关与待响应窗口摘要 |
| `aptmcp_state` | 主线程按需采集完整局面快照 JSON（含 `IsMyTurn`、`PlayerAction`、`SelfSkill` 与 `Dialog`） |
| `aptmcp_pending` | 当前待响应窗口详情（含阻塞弹窗 `messageBox`、5055 技能与移动选项），支持 `waitMs` 事件驱动长轮询（上限 60000ms） |
| `aptmcp_events` | 内存环形缓冲中最近 N 条 SDK 强类型事件 |
| `aptmcp_actions` | 内存环形缓冲中最近 N 条服务器 1002 原始动作 |
| `aptmcp_dev_mods` | 查询游戏内 `ModRegistry` 模组状态、配置键数与最近错误 |
| `aptmcp_dev_diagnostics` | 主线程采集 `SdkDiagnostics.DumpJson()` 完整诊断快照 |
| `aptmcp_dev_inspect_ui` | 主线程实时检视当前 FairyGUI `GRoot` 窗口与组件树 |
| `aptmcp_dev_logs` | 读取加载器最新会话引导、行为与错误日志尾部 |

### 对局操作、弹窗处理与控制开关（40 个）

| 工具 | 关键参数 | 对应协议 / 用途 |
| --- | --- | --- |
| `aptmcp_throw_dice` | `battle` / `sn` | 掷骰（5021）或在 5055 主行动阶段一步结束出牌并进入投骰（`CardId=0`） |
| `aptmcp_move` | `landId` | `MoveC2S` (5027) |
| `aptmcp_use_card` | `cardId` / `cardUid` / `cardGuid` / `pass` | `BattleUseCardC2S` (5035) |
| `aptmcp_ask_battle` | `accept` | `AskBattleC2S` (5047) |
| `aptmcp_battle_choice` | `dodge` | `BattleChoiceC2S` (5039) |
| `aptmcp_use_effect_card` | `cardId` / `pass`, `targetIds`, `landIds`, `buildingIds`, `effectIndex` | 棋盘效果牌 / 结束出牌阶段（5055） |
| `aptmcp_release_skill` | `skillId`（可选）, `targetIds`, `landIds`, `bestowCardIds`, `targetSummons`, `dicePoint` | 释放角色主动技能（5055 `UseSkill=true`） |
| `aptmcp_use_quick_card` | `cardId` / `pass`, `targetId` | 快速卡 / 跟牌或不跟牌（5073） |
| `aptmcp_abandon_card` | `cardIds` / `cardId` | 强制弃牌（5075） |
| `aptmcp_dismiss_dialog` | `action` (`ok` / `cancel`) | 关闭/确认阻塞性通用弹窗（`UI.MessageBoxWindow`，如 `11018` 错误窗） |
| `aptmcp_select_relic` | `index` / `relicId` / `reroll` | `SelectRelicC2S` (5211) |
| `aptmcp_select_reward_card` | `index` / `cardIds` | `SelectRewardCardC2S` (5377) |
| `aptmcp_select_event` | `index` / `eventId` | `SelectEventC2S` (5317) |
| `aptmcp_shop_buy` | `indexes` / `index` | `ShopBuyC2S` (5029) / `PVEShopBuyC2S` (5215) |
| `aptmcp_atm_transfer` | `targetId` | PVE 商店 ATM 转账 |
| `aptmcp_buy_relic` | `confirm` | `BuyRelicC2S` (5249) |
| `aptmcp_stop_or_continue` | `stop` | `StopOrContinueC2S` (5077) |
| `aptmcp_pursue_monster` | `monsterId` / `pass` | `MonsterPursuitC2S` (5213) |
| `aptmcp_vendor_buy_card` | `buy` | `VendorBuyCardC2S` (5323) |
| `aptmcp_select_point` | `point` | `ThrowDiceResultC2S` (5067) |
| `aptmcp_revive_teammate` | `revive` | `AskReviveTeammateC2S` (5233) |
| `aptmcp_select_mechanism` | `select` | `SelectMechanismC2S` (5259) |
| `aptmcp_hospital_check` | `sn`（可选） | `TriggerHospitalC2S` (5093) |
| `aptmcp_battery_pick` | `targetIds` / `leave` | `LandChoiceTargetC2S` (5063) |
| `aptmcp_divination_pick` | `index` / `divinationId` | `TriggerDivinationC2S` (5069) |
| `aptmcp_gamble_guess` | `guessCode` / `guess` | `StartGambleC2S` (5081) |
| `aptmcp_gamble_dice` | `sn`（可选） | `GambleThrowDicC2S` (5083) |
| `aptmcp_lottery_pick` | `numbers` | `LotteryChoiceC2S` (5041) |
| `aptmcp_pursue_player` | `playerId` / `stay` | `PursuitC2S` (5033) |
| `aptmcp_assist_vote_select` | `side` / `monsterId` | `VoteSelectC2S` (5309 第一步) |
| `aptmcp_assist_vote_sure` | `sn`（可选） | `VoteC2S` (5309 第二步) |
| `aptmcp_buy_plant` | `buy` | `BuyPlantC2S` (5399) |
| `aptmcp_select_plant_card` | `index` / `cardId` | `SelectPlantCardC2S` (5401) |
| `aptmcp_select_card` | `index` / `cardId` | `SelectCardC2S` (5403) |
| `aptmcp_relic_contend_select` | `relicId` / `index` | `RelicContendSelectC2S` (5413 第一步) |
| `aptmcp_relic_contend_confirm` | `sn`（可选） | `RelicContendC2S` (5413 第二步) |
| `aptmcp_speed` | `speed` | 变速（1.0–100.0） |
| `aptmcp_control` | `enableActions` / `dryRun` / `pause` / `reason` | 即时修改运行时开关 |
| `aptmcp_emergency_stop` | `reason` | 立即急停 |
| `aptmcp_resume` | — | 解除急停 |

## 兼容旧版 stdio 客户端

如客户端仅支持 stdio（不支持 Streamable HTTP URL），可开启 `config.json` 中的 `enableLegacyFileBridge: true`，配合随包提供的 `AstralParty.Toys.MCP.exe` 使用（包含额外的进程外 `aptmcp_dev_shell` Named Pipe 工具）。

## 构建

```powershell
# 在仓库根目录构建游戏内直出 Streamable HTTP MCP 模组
dotnet build workshop\McpBridgeMod\McpBridgeMod.csproj -c Release

# 运行离线单元测试
dotnet test tests\McpBridgeMod.Tests\McpBridgeMod.Tests.csproj -c Release
```
