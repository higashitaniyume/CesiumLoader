# 全量 API 可用性与裁剪参考文档

> 基线：Astral Party 3.3.0 / Unity 2022.3.62f3（IL2CPP v31 + HybridCLR，国服 `8vJXn6CN` 与国际服 `8vJXnINT`）。全部清单均为零截断全量导出，适用于编写 `netstandard2.0` 模组时精确查询某个类型、方法重载或第三方库成员在国服与国际服中的真实存活情况。

| 文档 | 覆盖范围 | 条目规模 |
|---|---|---|
| [../API-Compatibility-Overview.md](../API-Compatibility-Overview.md) | 裁剪机制、17 个补充元数据程序集、命名空间保留率、常见替代方案速查 | 总览入口 |
| [cn-vs-int-diff.md](cn-vs-int-diff.md) | **国际服（INT）与国服（CN）差异对照**（`BnNewtonsoft.Json` vs `FlowNewtonsoft.Json`、INT 多裁 20 类 + 16 成员、INT 多留 1 成员） | 双服差异全量 |
| [netstandard20-usable.md](netstandard20-usable.md) | `netstandard 2.0` 全部可用类型与成员（含所属程序集、补充元数据、icall/caveat 标注） | 1,417 类 / 12,893 成员 |
| [netstandard20-stripped.md](netstandard20-stripped.md) | `netstandard 2.0` 全部被裁剪类型与重载（调用必抛 `TypeLoadException` / `MissingMethodException`） | 996 整类 + 699 部分类（共 13,930 成员） |
| [third-party-libraries-usable.md](third-party-libraries-usable.md) | 游戏内置全部第三方库与 Unity 官方扩展包（`UniTask`、`Google.Protobuf`、`DOTween`、`Cinemachine`、`EasySave3`、`CriWare`、`Wwise`、`Steamworks`、`Spine`、`Addressables`、`URP`、`TextMeshPro` 等 42 个程序集） | 3,137 公开类 / 17,024 公开方法 |
| [unity-modules-usable-and-stripped.md](unity-modules-usable-and-stripped.md) | 整包被裁剪的 29 个 `UnityEngine` 模块与 25 个扩展包 + 全部存活 `UnityEngine.*` 模块公开 API | 40 存活模块 / 1,878 公开类 / 11,845 公开方法 |

> 游戏业务与协议类型（`AstralParty.Runtime.dll`，含 `FairyGUI`、`party.protocol`、`party.model`、`Core.Net` 等）运行在热更侧且**不经过 AOT 裁剪**，可直接通过 `refs/game/AstralParty.Runtime.dll` 查阅。
