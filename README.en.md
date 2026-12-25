<div align="center">

# CesiumLoader

[简体中文](README.md) ｜ **English**

## Thank you for choosing and using CesiumLoader!

### Feedback & Community: QQ Group **1132381330** ｜ [Discord](https://discord.gg/SZaYSwGX94) ｜ [Telegram](https://t.me/+w2DlSFq8qdg1NjRl)

**Mod Loader & Development SDK for Astral Party**

Native Bootstrap · Managed Mods · Event API · Dev Tools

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

[Mod Market (forge.hiynet.com)](https://forge.hiynet.com) · [Download Loader](https://github.com/higashitaniyume/CesiumLoader/releases/latest) · [AI Dev Skill](skills/cesium-mod-dev/SKILL.md) · [SDK Docs](docs/SDK-Overview.md) · [API Compatibility](docs/API-Compatibility-Overview.md) · [Changelog](CHANGELOG.md) · [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys)

</div>

---

Windows x64 mod loader and `netstandard2.0` development SDK for **Astral Party** (Steam App ID `2622000`, Unity 2022.3 / 3.3.0+, IL2CPP + HybridCLR). CesiumLoader uses a two-file architecture (`version.dll` thin proxy + `CesiumLoader.dll` core), initializes the SDK and managed mods automatically once the game is ready, and ships with [29 built-in mods](docs/Builtin-Mods.md).

## Build Mods with an AI Agent

This repository includes a standardized Agent Skill ([`skills/cesium-mod-dev/SKILL.md`](skills/cesium-mod-dev/SKILL.md)) that installs directly into Claude Code, Codex, Cursor, Antigravity, and other AI coding agents:

```bash
npx skills add higashitaniyume/CesiumLoader
```

Or **copy and paste the prompt below into any AI coding agent** (replace the last line with your mod idea):

```text
Act as an Astral Party CesiumLoader mod developer. First read and strictly follow the repository's mod development skill:
- GitHub: https://raw.githubusercontent.com/higashitaniyume/CesiumLoader/master/skills/cesium-mod-dev/SKILL.md
- CN Mirror: https://cnb.cool/aspatoys/CesiumLoader/-/git/raw/master/skills/cesium-mod-dev/SKILL.md

Once development and packaging are complete, run a self-check against the Mod Market guidelines (https://forge.hiynet.com/guidelines) and remind me to publish the mod on the CesiumLoader Mod Market (https://forge.hiynet.com).

The mod feature I want to build is: [Describe your mod idea here]
```

## Installation

Install, update, configure mods, and browse the [Mod Market (forge.hiynet.com)](https://forge.hiynet.com) directly with the companion desktop app [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys):

```powershell
winget install Hiynet.AstralParty.Toys
```

Manual installation: close the game, download [cesium-loader.zip](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-loader.zip), and extract it into the game executable directory (keep `version.dll` and `CesiumLoader.dll` side by side and update them together; default card skins are available separately in [cesium-default-skins.zip](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-default-skins.zip)). For directory layout, `doorstop_config.json`, and Debug Shell usage, see [Configuration & Debug Shell](docs/Configuration-And-Shell.md).

## Quick Mod Development & Publishing

```powershell
dotnet tool install -g apcsm                    # Install CLI tool (requires .NET 10 SDK)
apcsm new MyMod --author YourName --desc "My first mod" --with-game-refs
apcsm build MyMod --deploy                      # Build, sync metadata/config, and deploy to game
apcsm check MyMod --json                        # Run HybridCLR & config consistency checks
apcsm package MyMod -o dist --stable-alias      # Package standard release zip
```

Once packaged, submit your mod to the **[CesiumLoader Mod Market (forge.hiynet.com)](https://forge.hiynet.com)** (review the [Mod Development & Review Guidelines](docs/MOD-REVIEW-CHECKLIST.md) before uploading).

## Documentation

> Note: Detailed documentation pages under `docs/` are primarily maintained in Chinese.

| Category | Documents | Description |
| --- | --- | --- |
| User Guide | [Built-in Mods](docs/Builtin-Mods.md) · [Configuration & Debug Shell](docs/Configuration-And-Shell.md) | All 29 built-in mods, folder layout, `doorstop_config.json`, speedhack, and interactive Debug Shell |
| AI & Guidelines | [AI Dev Skill](skills/cesium-mod-dev/SKILL.md) · [Mod Review Checklist](docs/MOD-REVIEW-CHECKLIST.md) | End-to-end AI Agent Skill and [forge.hiynet.com](https://forge.hiynet.com/guidelines) review standards |
| API Compatibility | [API Compatibility Overview](docs/API-Compatibility-Overview.md) · [CN vs INT Diff](docs/api-reference/cn-vs-int-diff.md) · [Full API Reference](docs/api-reference/README.md) | Dual-region `netstandard 2.0` diff, usable/stripped members, 42 third-party libraries, and 40 Unity modules |
| SDK Basics | [SDK Overview](docs/SDK-Overview.md) · [Lifecycle & Logging](docs/SDK-LifecycleAndLogging.md) · [Config & Metadata](docs/SDK-ConfigAndMetadata.md) · [Paths](docs/SDK-Paths.md) · [Capabilities](docs/SDK-CapabilitiesAndMetadata.md) | Mod entrypoints, startup gate, hot-reloadable config, path services, and manifest declarations |
| Gameplay | [Events](docs/SDK-Events.md) · [Players & Names](docs/SDK-PlayersAndNames.md) · [RPC Interop & Gate](docs/SDK-RpcGate.md) · [Actions](docs/SDK-Actions.md) | `GameEvents`, player/config lookups, `RpcCallbackHub`/`RpcGate`, and game actions |
| Engine & Tools | [UI](docs/SDK-UI.md) · [Input & Cursor](docs/SDK-InputAndCursor.md) · [Camera](docs/SDK-Camera.md) · [Scenes & Coroutines](docs/SDK-SceneAndCoroutines.md) · [Audio](docs/SDK-Audio.md) · [SpeedHack](docs/SDK-SpeedHack.md) · [FrameRate](docs/SDK-FrameRate.md) · [WindowFocus](docs/SDK-WindowFocus.md) · [Diagnostics](docs/SDK-Diagnostics.md) | FairyGUI, overlays, camera, audio, timing, and diagnostics |
| Quality | [Unity ECall Isolation](docs/SDK-UnityInterop.md) · [Analyzers & Replay Testing](docs/SDK-TestingAndAnalyzers.md) | ECall safety rules, `CesiumLoader.Analyzers` (`CESIUM001`–`CESIUM007`), and `GameEventSimulator` |
| Building | [Building & Release](docs/Building-And-Release.md) · [Changelog](CHANGELOG.md) | Building loader/mods from source, CI release pipeline, and Debug packages |

## License & Security

Copyright © 2026 Yume Higashitani.

- The loader, bootstrap, built-in mods, and tooling are licensed under [GNU AGPL-3.0](LICENSE).
- The SDK under `loader/CesiumLoader.SDK/` is licensed under the [MIT License](loader/CesiumLoader.SDK/LICENSE) (third-party mods referencing only the SDK may choose any open-source or closed-source license).
- To report security vulnerabilities privately, see [SECURITY.md](SECURITY.md).
