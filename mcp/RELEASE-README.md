# AstralParty MCP 工具包 ({{VERSION}})

> **可选独立组件 · 默认只读**
> 本压缩包不包含加载器本体，使用前请先安装对应版本的 **CesiumLoader**（`version.dll`、`CesiumLoader.dll` 与 `AstralParty_ModLoader\`）。

## 包含内容

| 文件 / 目录 | 说明 |
| --- | --- |
| `mods/McpBridgeMod/` | 游戏内直出 Streamable HTTP MCP 模组（`.dll` / `.json` / `.pdb` / 默认 `config.json`），无需外部进程即可提供 `http://127.0.0.1:24810/mcp` |
| `AstralParty.Toys.MCP.exe` | 可选旧版 stdio MCP 兼容进程（Win-x64 自包含单文件，供仅支持 stdio 的旧客户端或需要进程外 `aptmcp_dev_shell` 时使用） |
| `docs/MCP-README.md` | 完整工具清单、配置项与安全机制说明 |

---

## 快速上手（推荐：本机 Streamable HTTP 直连，无需外部进程）

### 1. 安装游戏内模组

将本包内的 `mods\McpBridgeMod\` 整个目录复制到游戏目录的加载器模组文件夹中：

```text
<游戏 exe 所在目录>\AstralParty_ModLoader\mods\McpBridgeMod\
```

### 2. 启动游戏并确认端点就绪

启动游戏进入主界面后，在终端检查健康状态：

```powershell
Invoke-RestMethod http://127.0.0.1:24810/health
```

返回 `"ok": true` 即表示本机 MCP 服务已就绪（多开时若 `24810` 被占用会自动顺延端口，实际地址可在 `%LocalAppData%\AstralParty_ModLoader\agent\endpoints\<pid>.json` 查看）。

### 3. 配置 MCP 客户端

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

---

## 备选模式：旧版 stdio 进程

如果使用的客户端仅支持 stdio 传输，可将 `mods\McpBridgeMod\config.json` 中的 `enableLegacyFileBridge` 设为 `true`，并将客户端指向 `AstralParty.Toys.MCP.exe`：

```json
{
  "mcpServers": {
    "astralparty": {
      "command": "D:\\Tools\\AstralPartyMcp\\AstralParty.Toys.MCP.exe"
    }
  }
}
```

---

## 默认安全模式与工具概览

- **默认只读**：`mods\McpBridgeMod\config.json` 中 `enableActions` 默认为 **`false`**。在此模式下所有写操作均会被拒绝，只读工具可直接安全使用：
  - **对局只读观测（5 个）**：`aptmcp_status`、`aptmcp_state`、`aptmcp_pending`、`aptmcp_events`、`aptmcp_actions`
  - **模组开发只读诊断（4 个）**：`aptmcp_dev_mods`、`aptmcp_dev_diagnostics`、`aptmcp_dev_inspect_ui`、`aptmcp_dev_logs`
- **开启对局动作**：如需允许执行对局操作，可在 `config.json` 中将 `enableActions` 设为 `true`，或通过 `aptmcp_control` 即时切换；随时可调用 `aptmcp_emergency_stop` 立即急停（`aptmcp_resume` 解除）。
- **本机访问安全**：仅监听 `127.0.0.1`，内置 `Host` 与 `Origin` 校验，并支持在 `config.json` 中配置 `authToken` 开启 Bearer 鉴权。
- 联机对局为服务器权威，桥接仅通过与手动操作一致的客户端请求路径执行，请仅在个人测试或合规场景下使用。

## 卸载

退出游戏后直接删除 `<游戏目录>\AstralParty_ModLoader\mods\McpBridgeMod\` 目录即可，不影响加载器与其它模组。
