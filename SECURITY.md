# 安全策略 / Security Policy

> **English Note:** If you discover a security vulnerability in **CesiumLoader** (loader, SDK, built-in mods, or `apcsm` CLI), please report it privately via [GitHub Private Vulnerability Reporting](https://github.com/higashitaniyume/CesiumLoader/security/advisories/new) rather than opening a public issue.

感谢您关注 **CesiumLoader** 的安全性。我们非常重视加载器、内置模组与开发工具的运行安全，欢迎通过负责任的方式向我们报告安全漏洞。

---

## 受支持的版本

本项目采用滚动发布模式，仅对**当前最新正式版本**提供安全修复。建议所有玩家与模组开发者及时更新至最新版本。

| 版本 | 是否提供安全更新 |
| --- | --- |
| 最新正式版（当前 `modloader-4.x` 最新 Release） | ✅ 支持 |
| 历史旧版本 | ❌ 不支持（请升级至最新版） |
| Debug 测试包 / 未合并分支 / 第三方修改构建 | ❌ 不支持 |

---

## 如何报告安全漏洞

**请勿通过公开渠道披露漏洞细节**，包括但不限于 GitHub Issues、Pull Requests、QQ 群、QQ 频道、Discord、Telegram 或任何公开社区。

### 上报渠道

请通过 GitHub 官方私密漏洞上报通道提交报告：

- **GitHub Private Vulnerability Reporting**：<https://github.com/higashitaniyume/CesiumLoader/security/advisories/new>（或在仓库顶部进入 **Security → Advisories → Report a vulnerability**）

### 报告建议包含的信息

为帮助我们尽快定位与复现问题，请在报告中尽量提供：

- 受影响的 **CesiumLoader** 版本（或 `apcsm` CLI 版本）、游戏版本及系统环境；
- 受影响组件（`version.dll` 代理、`CesiumLoader.dll` 核心、Bootstrap、SDK、特定内置模组或 `apcsm`）；
- 清晰的最小复现步骤、触发输入或概念验证（PoC）；
- 潜在安全影响评估，以及可选的修复建议。

### 响应与披露流程

- **初步确认**：我们通常会在收到报告后 **3–7 天内**进行初步回复并确认受理；
- **评估与修复**：确认问题后，我们会评估严重程度、制定修复方案，并在新版本中发布补丁（并同步推送至配套工具）；
- **协调披露**：在修复版本发布或与报告者协商一致前，请对漏洞细节保持保密。发布安全公告时，经报告者同意可标注致谢；
- **说明**：本项目为社区维护的开源项目，目前不设漏洞赏金计划（Bug Bounty）。

---

## 安全范围（In-Scope）

以下问题属于本仓库的安全漏洞范围，欢迎优先报告：

- **本机控制通道越权**：Debug Shell 命名管道（`\\.\pipe\cesium-shell-<pid>`）、窗口焦点本地 UDP 通道、变速控制文件通道存在被非本机来源远程访问、跨用户提权或命令/路径注入的缺陷；
- **核心加载与库转发安全**：`version.dll` 代理加载同目录 `CesiumLoader.dll` 及转发系统 `version.dll` 过程中的搜索路径劫持或校验缺陷；
- **原生层内存安全与重定向越权**：配置文件读取、文件系统重定向（`fsredir`）、更新检查或可由不可信输入（例如联机对局网络包、回放数据）触发的原生内存破坏与目录穿越；
- **内置模组隐私与凭据泄露**：内置模组（如大厅桥接、标识、行为日志等）在日志、网络请求或临时文件中意外泄露房间密钥、账号凭据或非必要敏感信息；
- **开发工具 `apcsm` CLI 安全**：脚手架、依赖拉取（`refs`）、校验、打包或解包过程中存在的目录穿越（Zip Slip）或命令注入。

---

## 不在安全范围内（Out-of-Scope）

以下情况属于预期机制或项目边界之外，不构成加载器自身的安全漏洞：

- **代理 DLL 加载机制本身**：通过同目录 `version.dll` 引导加载 `CesiumLoader.dll` 并向游戏进程加载托管程序集是本项目的核心工作原理，不视为 DLL 劫持漏洞；
- **第三方模组无沙箱隔离**：托管模组与游戏运行在同一进程及用户权限下，模组元数据中的能力声明仅用于向用户展示提示，**不构成安全沙箱**。用户主动安装的恶意第三方模组不视为加载器 RCE 漏洞；
- **安全软件误报**：杀毒软件或 Windows Defender 对未签名原生 DLL 的启发式拦截与误报；
- **显式开启的调试与全内存转储**：手动开启 `crashDumpFullMemory` 生成的 `.dmp` 文件按设计包含完整进程内存（可能含有会话信息）；手动开启 `debugWaitForDebugger` 属于本地调试开关；
- **《Astral Party》游戏本体问题**：游戏自身逻辑、客户端或服务端的安全问题。

---

## 用户安全使用建议

- **认准官方构建**：仅通过 [GitHub Releases](https://github.com/higashitaniyume/CesiumLoader/releases)、配套工具 [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys)、NuGet（`apcsm`）或官方 CNB 镜像获取发布包；
- **分享崩溃转储与日志前注意脱敏**：默认最小转储已规避大部分无关内存，但若曾手动开启 `crashDumpFullMemory`，请勿将生成的 `.dmp` 文件上传至公开群组或公开 Issue；
- **审慎加载第三方模组**：不要将来源不明的 `.dll` 放入 `AstralParty_ModLoader/mods/` 目录；
- **保持版本更新**：及时更新至最新正式版以获得修复与游戏版本兼容支持。

---

## 关联仓库安全策略

如果您发现的问题位于桌面端或 Android 客户端管理工具，请前往对应仓库报告：

- **AstralParty.Toys（Windows 桌面端）**：[higashitaniyume/AstralParty.Toys — SECURITY.md](https://github.com/higashitaniyume/AstralParty.Toys/blob/master/SECURITY.md)
- **AstralParty.Toys.Android（Android 客户端）**：[aspatoys/AstralParty.Toys.Android — SECURITY.md](https://github.com/aspatoys/AstralParty.Toys.Android/blob/main/SECURITY.md)
