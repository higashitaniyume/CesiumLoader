# 构建、仓库结构与发布

## 1. 构建环境与命令

构建完整仓库需要 Visual Studio 2026（MSVC v145 工具链）、Windows 10/11 SDK 与 .NET SDK 10。加载器控制台标题包含版本与 Git 短哈希（例如 `CesiumLoader v4.6.5 (a1b2c3d4) Console`），存在未提交改动时附带 `-dirty`，无 Git 元数据的源码包构建显示 `unknown`。

在仓库根目录、VS 2026 开发者终端中执行：

```powershell
dotnet restore CesiumLoader.slnx
MSBuild CesiumLoader.slnx /p:Configuration=Release /p:Platform=x64
dotnet test tests/CesiumLoader.SDK.Tests/CesiumLoader.SDK.Tests.csproj -c Release
dotnet test tests/TurnFocusMod.Tests/TurnFocusMod.Tests.csproj -c Release
pwsh -NoProfile -File tools/package-modloader.ps1
```

---

## 2. 仓库目录职责

| 目录 | 职责 |
| --- | --- |
| `loader/` | C++ 原生代理与加载器核心（`CesiumLoader.Proxy` / `CesiumLoader`）、C# Bootstrap、SDK 与 `CesiumLoader.Analyzers` |
| `mods/` | 内置模组（清单见 `tools/builtin-mods.json`） |
| `skills/` | 面向 AI 编程助手的标准化模组开发 Skill（`skills/cesium-mod-dev/`） |
| `docs/` | SDK 文档、API 兼容性全量清单、审核准则与使用指南 |
| `tools/` | `apcsm` CLI、静态检查、打包与部署脚本 |
| `tests/` | 单元测试、分析器测试、CLI 端到端测试与原生控制通道测试 |
| `refs/game/` | 编译期引用的游戏程序集（随仓库提供，见 [`refs/game/README.md`](../refs/game/README.md)） |
| `dist/modloader/` | 打包时生成的分发布局（不入库） |
| `third_party/` | 随仓库提供的第三方依赖 |

仓库已自带编译期所需的游戏热更引用（`refs/game/`），`git clone` 后可直接构建，无需本地提取游戏 DLL。游戏热更后运行 `tools/fetch-game-refs.ps1` 整组刷新并更新 `refs/game/sources.json`。

---

## 3. 发布与产物说明

- **CI 触发**：推送 `modloader-<版本>` 标签自动触发 `.github/workflows/release-modloader.yml`，并行完成原生加载器/内置模组构建打包与 `apcsm` CLI 构建，最终发布 GitHub Release 并通过 OIDC Trusted Publishing 推送 NuGet。
- **本地复刻**：打标签前可先在本地运行 `pwsh -NoProfile -File tools/package-modloader.ps1` 组装 `dist/modloader/` 并验证产物。
- **发布产物**：
  - 正式加载器包：`cesium-loader.zip` / `cesium-loader-<版本>.zip`
  - SDK 工具包：`cesium-sdk-tools.zip` / `cesium-sdk-tools-<版本>.zip`（含 `CesiumLoader.SDK.dll`/`.xml`、`CesiumLoader.Analyzers.dll`、自包含 `cesium.exe` 与文档）
  - 默认卡面皮肤包：`cesium-default-skins.zip`
  - **Debug 版包**：`cesium-loader-debug.zip` / `cesium-loader-debug-<版本>.zip`（布局与正式包相同，原生 DLL/PDB 为 Debug 构建且 `cesium-loader.json` 标记 `channel: debug`，支持直接通过 AstralParty.Toys「导入发布包」安装；依赖 Visual C++ 调试运行时，仅用于本地调试，普通玩家请使用正式包）。
- **与 AstralParty.Toys 的发布顺序**：**先发布 CesiumLoader，再发布 AstralParty.Toys**，确保 Toys CI 自动拉取并内嵌最新加载器。
