# apcsm (CesiumLoader CLI)

《吉星派对》（Astral Party）CesiumLoader 模组开发、预检、部署、调试与打包工具。

[![NuGet](https://img.shields.io/nuget/v/apcsm.svg)](https://www.nuget.org/packages/apcsm)

## 安装

作为 .NET 全局工具安装（需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)）：

```powershell
dotnet tool install -g apcsm
dotnet tool update -g apcsm
```

## 常用命令

### 1. 创建新模组项目

```powershell
apcsm new MyMod --author "YourName" --desc "模组描述"
```

自动生成 `.csproj`、`AssemblyInfo.cs`、`ModEntry.cs`（带 `[ModConfigDefaults]` 示例）、`<ModId>.json`、`config.json`、`AGENTS.md` 与 `.github/workflows/release.yml`，并附带 `refs\CesiumLoader.SDK.dll`、`CesiumLoader.SDK.xml` 与 Roslyn 静态分析器 `CesiumLoader.Analyzers.dll`。

### 2. 同步 SDK 与游戏热更引用

```powershell
# 从最新 CesiumLoader Release 拉取并校验 SHA-256（支持 --tag / --mirror）
apcsm refs MyMod

# 或直接从本地 CesiumLoader 仓库复制
apcsm refs MyMod --source C:\path\to\CesiumLoader
```

### 3. 构建、元数据同步与一键部署

```powershell
apcsm build MyMod                 # 构建并自动从程序集同步 sidecar 与 config.json 说明
apcsm build MyMod --deploy        # 构建后一键部署到本机游戏目录（保留已有 config.json）
apcsm sync MyMod --verify         # 仅校验 sidecar/config 是否与构建产物一致（供 CI 使用）
apcsm deploy MyMod --region cn    # 单独部署（可用 --game-dir 或 CESIUM_GAME_DIR 指定目录）
```

### 4. 静态预检与打包分发

```powershell
apcsm check MyMod --json          # 检查 HybridCLR 禁用 API、sidecar 一致性、config _comments 与 *Key 命名
apcsm package MyMod --stable-alias -o dist
```

`package` 自动读取 sidecar 中的真实版本号输出 `<ModId>-<version>.zip`（可选同时输出 `<ModId>.zip`），包含 `.dll`、`.pdb`、`<ModId>.json`、`config.json` 以及 `data/`、`sounds/` 附属资源，并执行与 AstralParty.Toys 一致的包结构与大小预检。

### 5. 运行时日志与非交互 Debug Shell

```powershell
apcsm logs --errors --mod MyMod --json   # 读取最新启动会话的日志尾部
apcsm shell --list                       # 列出当前在线的 CesiumLoader 实例
apcsm shell status                       # 通过 Named Pipe 查询加载器状态
apcsm shell set MyMod.enabled true       # 热改模组或加载器配置
```

### 6. 目录清单与依赖校验

```powershell
apcsm list <mods_dir>
apcsm verify <mods_dir>
```

### 7. Forge 创意工坊登录、一键投稿与作品管理

```powershell
# 登录（仿 gh auth login：浏览器打开设备码确认页并签发 PAT，支持 --scope read|publish|full）
apcsm auth login
apcsm auth status
apcsm auth logout

# 脚本 / CI 通过标准输入或环境变量认证
echo $env:FORGE_TOKEN | apcsm auth login --with-token

# 一键构建 → 预检 → 打包 → 上传并送审（也支持 .zip / .dll / --url / --resource 资源包增量上传）
apcsm publish MyMod --changelog "## 更新内容`n- 修复已知问题" --cover cover.png --yes
apcsm publish MyPack-1.0.0.zip --resource --type content_pack --preview shot1.png --yes

# 查看投稿进度 / 审核意见 / 撤回
apcsm submissions list
apcsm submissions view <submission-id>
apcsm submissions withdraw <submission-id>

# 管理已上架作品（文案、版本说明、下架、封面、文档同步）
apcsm works list
apcsm works info MyMod
apcsm works edit MyMod --version 1.2.0 --changelog-file CHANGELOG.md
apcsm works yank MyMod 1.1.0
apcsm works cover MyMod cover.png
apcsm works sync-docs MyMod --overwrite
```

## 开源协议

本项目基于 [AGPL-3.0](https://github.com/higashitaniyume/CesiumLoader/blob/master/LICENSE) 开源。
更多开发文档请参阅 [GitHub 仓库](https://github.com/higashitaniyume/CesiumLoader)。
