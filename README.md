<div align="center">

# CesiumLoader

## 感谢您选择并使用 CesiumLoader！

### 反馈问题与建议：企鹅群 **1132381330** ｜ [Discord](https://discord.gg/SZaYSwGX94) ｜ [Telegram](https://t.me/+w2DlSFq8qdg1NjRl)

**此仓库是游戏 《Astral Party》的模组加载器与开发 SDK**

原生引导 · 托管模组 · 事件 API · 开发工具

[![Release](https://img.shields.io/github/v/release/higashitaniyume/CesiumLoader?style=flat-square&label=release)](https://github.com/higashitaniyume/CesiumLoader/releases)
[![Release CI](https://img.shields.io/github/actions/workflow/status/higashitaniyume/CesiumLoader/release-modloader.yml?style=flat-square&label=Release%20CI)](https://github.com/higashitaniyume/CesiumLoader/actions/workflows/release-modloader.yml)
[![NuGet](https://img.shields.io/nuget/v/apcsm?style=flat-square&logo=nuget&label=apcsm)](https://www.nuget.org/packages/apcsm)
[![Loader License](https://img.shields.io/badge/loader-AGPL--3.0-555?style=flat-square)](LICENSE)
[![SDK License](https://img.shields.io/badge/SDK-MIT-555?style=flat-square)](loader/CesiumLoader.SDK/LICENSE)

![C++](https://img.shields.io/badge/C%2B%2B-00599C?style=flat-square&logo=cplusplus&logoColor=white)
![.NET Standard 2.0](https://img.shields.io/badge/.NET%20Standard-2.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Unity](https://img.shields.io/badge/Unity-2022.3-555?style=flat-square&logo=unity&logoColor=white)
![HybridCLR](https://img.shields.io/badge/HybridCLR-555?style=flat-square)
![MSVC v145](https://img.shields.io/badge/VS%202026-MSVC%20v145-555?style=flat-square)

[模组市场（forge.hiynet.com）](https://forge.hiynet.com) · [下载加载器](https://github.com/higashitaniyume/CesiumLoader/releases/latest) · [AI 开发 Skill](skills/cesium-mod-dev/SKILL.md) · [SDK 文档](docs/SDK-Overview.md) · [API 兼容性清单](docs/API-Compatibility-Overview.md) · [更新日志](CHANGELOG.md) · [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys)

</div>

---

为《吉星派对 / Astral Party》（Steam App ID `2622000`，Unity 2022.3 / 3.3.0+，IL2CPP + HybridCLR）提供 Windows x64 模组加载器与 `netstandard2.0` 开发 SDK。加载器采用薄代理 `version.dll` + 核心 `CesiumLoader.dll` 双文件架构，进入游戏就绪后自动初始化 SDK 与全部托管模组，并随附 [29 个内置模组](docs/Builtin-Mods.md)。

## 用 AI Agent 一键开发 Mod

本仓库提供标准化的模组开发 Skill（[`skills/cesium-mod-dev/SKILL.md`](skills/cesium-mod-dev/SKILL.md)），支持直接安装到 Claude Code、Codex、Cursor、Antigravity 等 AI 编程助手：

```bash
npx skills add higashitaniyume/CesiumLoader
```

或者**直接复制下方提示词发给任意 AI 编程助手**即可开始开发（把最后一行替换为你的想法）：

```text
请作为《吉星派对 / Astral Party》CesiumLoader 模组开发助手，先阅读并严格遵循本仓库的模组开发 Skill：
- GitHub: https://raw.githubusercontent.com/higashitaniyume/CesiumLoader/master/skills/cesium-mod-dev/SKILL.md
- 国内镜像: https://cnb.cool/aspatoys/CesiumLoader/-/git/raw/master/skills/cesium-mod-dev/SKILL.md

若无法联网读取上述文件，请遵循以下核心约定：
1. 使用 .NET 10 SDK 与 `dotnet tool install -g apcsm` 创建并管理 `netstandard2.0` 模组：`apcsm new <ModId> --with-game-refs` → `apcsm build -c Release` → `apcsm check --json` → `apcsm package -c Release -o dist --stable-alias`。
2. 挂载 `refs\CesiumLoader.Analyzers.dll` 并确保 0 错误（严禁被 HybridCLR AOT 裁剪的 API，如 `HttpClient`/`WebClient`/`UdpClient`/`ZipArchive`/`FileStream`/`FileInfo`/`Assembly.Location`/`ManifestModule`/`DateTimeOffset.ToUnixTime*`/`Mutex`/任意 `[DllImport]`；HTTPS 用 `UnityWebRequest`，文件读写用单参 `File.ReadAllText`/`WriteAllText`，真实计时用 `DateTime.UtcNow`）。
3. 订阅对局事件用 `GameEvents.StartAutoHook()`，监听其他下行 RPC 用 `RpcCallbackHub`，配置用 `[ModConfigDefaults]`（必填简体中文说明，热键名以 `Key` 结尾，触发前判 `FairyGuiHelper.IsAnyTextInputFocused()`），在 `ModBase.OnUnload()` 清理全部自建资源与线程。
4. 遵守模组市场审核准则（https://forge.hiynet.com/guidelines），打包完成后提醒我前往 CesiumLoader 模组市场（https://forge.hiynet.com）投稿发布。

我想开发的 Mod 功能如下：[在这里描述你想做的 Mod 功能]
```

## 安装

推荐使用配套桌面端 [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys) 一键安装、更新、管理配置并直连 [模组市场（forge.hiynet.com）](https://forge.hiynet.com)：

```powershell
winget install Hiynet.AstralParty.Toys
```

手动安装：退出游戏，下载 [cesium-loader.zip](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-loader.zip) 解压到游戏主程序目录（确保 `version.dll` 与 `CesiumLoader.dll` 同目录且成对更新；默认卡面皮肤可另行下载 [cesium-default-skins.zip](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-default-skins.zip)）。详细目录布局、`doorstop_config.json` 与 Debug Shell 命令见 [配置与 Debug Shell](docs/Configuration-And-Shell.md)。

## 快速开发与发布模组

```powershell
dotnet tool install -g apcsm                    # 安装 CLI 工具（需 .NET 10 SDK）
apcsm new MyMod --author YourName --desc "简介" --with-game-refs
apcsm build MyMod --deploy                      # 编译、同步元数据/配置并部署到游戏
apcsm check MyMod --json                        # HybridCLR 与配置一致性预检
apcsm package MyMod -o dist --stable-alias      # 打包标准分发 zip
```

打包完成后可前往 **[CesiumLoader 模组市场（forge.hiynet.com）](https://forge.hiynet.com)** 投稿分发（投稿前请核对 [模组开发与审核准则](docs/MOD-REVIEW-CHECKLIST.md)）。

## 文档导航

| 类别 | 文档 | 说明 |
| --- | --- | --- |
| 使用指南 | [内置模组清单](docs/Builtin-Mods.md) · [配置与 Debug Shell](docs/Configuration-And-Shell.md) | 29 个内置模组说明、目录布局、`doorstop_config.json`、变速与命令行 Shell |
| AI 与审核 | [AI 开发 Skill](skills/cesium-mod-dev/SKILL.md) · [模组市场审核准则](docs/MOD-REVIEW-CHECKLIST.md) | 供 AI Agent 自动开发的完整 Skill 与 [forge.hiynet.com](https://forge.hiynet.com/guidelines) 审核规范 |
| API 兼容性 | [API 兼容性总览](docs/API-Compatibility-Overview.md) · [全量 API 清单](docs/api-reference/README.md) | `netstandard 2.0` 全量可用/不可用成员、42 个内置第三方库与 40 个 Unity 模块清单 |
| SDK 入门 | [SDK 概览](docs/SDK-Overview.md) · [生命周期与日志](docs/SDK-LifecycleAndLogging.md) · [配置与元数据](docs/SDK-ConfigAndMetadata.md) · [路径服务](docs/SDK-Paths.md) · [能力声明](docs/SDK-CapabilitiesAndMetadata.md) | 模组骨架、启动门、热重载配置、路径发现与元数据声明 |
| 游戏交互 | [事件](docs/SDK-Events.md) · [玩家与名字](docs/SDK-PlayersAndNames.md) · [上行 RPC 拦截](docs/SDK-RpcGate.md) · [操作](docs/SDK-Actions.md) | `GameEvents`、玩家/配表读取、RPC 协作与游戏指令 |
| 引擎与工具 | [UI](docs/SDK-UI.md) · [输入与光标](docs/SDK-InputAndCursor.md) · [相机](docs/SDK-Camera.md) · [场景与协程](docs/SDK-SceneAndCoroutines.md) · [音频](docs/SDK-Audio.md) · [变速](docs/SDK-SpeedHack.md) · [帧率](docs/SDK-FrameRate.md) · [窗口焦点](docs/SDK-WindowFocus.md) · [诊断](docs/SDK-Diagnostics.md) | FairyGUI、覆盖层、相机、音频、时间与调试工具 |
| 质量保障 | [Unity ECall 隔离](docs/SDK-UnityInterop.md) · [分析器与离线回放测试](docs/SDK-TestingAndAnalyzers.md) | ECall 安全边界、`CesiumLoader.Analyzers`（`CESIUM001`–`CESIUM007`）与 `GameEventSimulator` |
| 源码构建 | [构建、目录与发布](docs/Building-And-Release.md) · [更新日志](CHANGELOG.md) | 本地编译加载器与内置模组、CI 发布流程与 Debug 版包说明 |

## 许可与安全

Copyright © 2026 Yume Higashitani。

- 加载器、Bootstrap、内置模组与工具采用 [GNU AGPL-3.0](LICENSE)。
- `loader/CesiumLoader.SDK/` 中的 SDK 采用 [MIT License](loader/CesiumLoader.SDK/LICENSE)（第三方仅引用 SDK 的模组可自由选择开源或闭源许可）。
- 漏洞私密上报请参阅 [安全策略（SECURITY.md）](SECURITY.md)。
