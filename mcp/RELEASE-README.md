# AstralParty MCP 工具包 ({{VERSION}})

> **可选独立组件 · 默认只读**
> 本压缩包不包含加载器本体，使用前请先安装对应版本的 **CesiumLoader**（`version.dll`、`CesiumLoader.dll` 与 `AstralParty_ModLoader\`）。

## 包含内容

| 文件 / 目录 | 说明 |
| --- | --- |
| `AstralParty.Toys.MCP.exe` | 基于官方 ModelContextProtocol C# SDK 的 stdio MCP Server（Win-x64 自包含单文件，无需额外安装 .NET 运行时） |
| `mods/AstralParty.Toys.MCP.Mod/` | 游戏内桥接模组（`.dll` / `.json` / `.pdb` / 默认 `config.json`） |
| `docs/MCP-README.md` | 完整工具清单、文件通道契约与安全机制说明 |

---

## 快速上手（3 步）

### 1. 安装游戏内桥接模组

将本包内的 `mods\AstralParty.Toys.MCP.Mod\` 整个目录复制到游戏目录的加载器模组文件夹中：

```text
<游戏 exe 所在目录>\AstralParty_ModLoader\mods\AstralParty.Toys.MCP.Mod\
```

`AstralParty.Toys.MCP.exe` 可放置在任意英文路径下（例如 `D:\Tools\AstralPartyMcp\AstralParty.Toys.MCP.exe`）。

### 2. 启动游戏并运行自检

先启动游戏，等待进入主界面后在终端执行：

```powershell
.\AstralParty.Toys.MCP.exe --print-config
```

输出中显示 **`心跳: 活着`** 与 48 个可用工具即表示游戏内桥接已就绪。

### 3. 配置 MCP 客户端

#### Claude Desktop / Cursor / Antigravity

在客户端 MCP 配置中加入：

```json
{
  "mcpServers": {
    "astralparty": {
      "command": "D:\\Tools\\AstralPartyMcp\\AstralParty.Toys.MCP.exe"
    }
  }
}
```

#### VS Code (`.vscode/mcp.json`)

```json
{
  "servers": {
    "astralparty": {
      "type": "stdio",
      "command": "D:\\Tools\\AstralPartyMcp\\AstralParty.Toys.MCP.exe"
    }
  }
}
```

#### 可选命令行参数与环境变量

- `--agent-dir <路径>`（或环境变量 `CESIUM_AGENT_DIR`）：指定桥接目录，默认为 `%LocalAppData%\AstralParty_ModLoader\agent`。
- `--timeout <毫秒>`：动作命令等待游戏回执的默认超时，默认 `5000`。
- 环境变量 `CESIUM_GAME_DIR`：指定游戏目录，供 `aptmcp_dev_logs` 读取加载器日志（未设置时自动探测常见 Steam 目录）。

---

## 默认安全模式与工具概览

- **默认只读**：`mods\AstralParty.Toys.MCP.Mod\config.json` 中 `enableActions` 默认为 **`false`**。在此模式下所有写操作均会被拒绝，只读工具可直接安全使用：
  - **对局只读观测（5 个）**：`aptmcp_status`、`aptmcp_state`、`aptmcp_pending`、`aptmcp_events`、`aptmcp_actions`
  - **模组开发只读诊断（5 个）**：`aptmcp_dev_mods`、`aptmcp_dev_diagnostics`、`aptmcp_dev_inspect_ui`、`aptmcp_dev_logs`、`aptmcp_dev_shell`
- **开启对局动作**：如需允许执行对局操作，可在 `config.json` 中将 `enableActions` 设为 `true`，或通过 `aptmcp_control` 切换；随时可调用 `aptmcp_emergency_stop` 立即急停（`aptmcp_resume` 解除）。
- 联机对局为服务器权威，桥接仅通过与手动操作一致的客户端请求路径执行，请仅在个人测试或合规场景下使用。

## 卸载

退出游戏后直接删除 `<游戏目录>\AstralParty_ModLoader\mods\AstralParty.Toys.MCP.Mod\` 目录与 `AstralParty.Toys.MCP.exe` 即可，不影响加载器与其它模组。
