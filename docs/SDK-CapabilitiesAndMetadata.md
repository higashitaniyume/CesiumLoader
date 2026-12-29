# SDK-能力声明与元数据

> Mod 能力声明 (仅展示/警告) + 模组元数据标准 + 依赖解析 + API 版本协商。

## 能力声明 (已取消权限门控)

**已取消权限机制**: 任何 mod 都能调用 SDK 全部 API (读对局 / 模拟操作 / 变速 / 写文件),
不再有默认拒绝、声明请求或覆盖配置。

`Permissions` 只用于**声明 mod 会用到的能力**, 供工具和加载器展示警告:

| 能力位 | 位值 | 含义 | 用途 |
|---|---:|---|---|
| `ReadGameState` | `1` (`1 << 0`) | 读对局状态 / 订阅事件（只读） | 仅展示 |
| `GameActions` | `2` (`1 << 1`) | 向服务器发送操作（投骰/移动/用牌等）— 真实影响对局 | ⚠️ 敏感能力：加载器/工具显示警告 |
| `SpeedHack` | `4` (`1 << 2`) | 变速（改变游戏时间流速） | ⚠️ 敏感能力（`Permissions.IsSensitive`） |
| `FileWrite` | `8` (`1 << 3`) | 写文件（模组目录内配置/日志） | 仅展示 |
| `ModifyGameState` | `16` (`1 << 4`) | 修改对局/游戏内存状态（不经服务器 RPC） | ⚠️ 敏感能力 |
| `Camera` | `32` (`1 << 5`) | 相机控制（创建/接管相机视角） | 仅展示 |
| `Input` | `64` (`1 << 6`) | 读取与独占键盘/鼠标输入 | 仅展示 |
| `UI` | `128` (`1 << 7`) | 创建模组 UI（通知/窗口/覆盖层） | 仅展示 |
| `FileSystem` | `256` (`1 << 8`) | 模组目录之外的文件系统访问 | 仅展示 |
| `Network` | `512` (`1 << 9`) | 模组自行发起网络连接/请求 | ⚠️ 敏感能力 |
| `Debug` | `1024` (`1 << 10`) | 调试能力（诊断转储/调试覆盖层） | 仅展示 |
| `InterceptOutgoingRpc` | `2048` (`1 << 11`) | 拦截上行 C2S RPC（`RpcGate`） | ⚠️ 敏感能力 |

### 声明 (程序集级, AssemblyInfo.cs)

```csharp
[assembly: ModManifest("我的Mod", "1.0.0", "作者", "描述",
    Permissions = ModPermission.ReadGameState | ModPermission.UI,   // 如实声明会用到的能力
    SdkVersion = "4.12.0",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]
```

### 警告 (仅提示, 不阻止)

声明了 `GameActions` (操作游戏) 的 mod:
- 加载器启动时控制台输出: `⚠ 警告: mod 'X' 声明了可操作游戏(模拟操作)的能力, 请确认来源可信`
- AstralParty.Toys 模组列表显示 `⚠️ 可操作游戏` 徽标

### 运行时 API

`Permissions.Has(perm)` / `Permissions.Require(perm, api)` 恒返回 `true`
(为兼容旧 mod 保留签名, 不再执行任何检查)。

## 模组元数据标准 (sidecar)

每个 mod 一个 `mods\{ModId}\{ModId}.json` (sidecar), 由 SDK `SdkManifest.ExportSidecar()`
运行时生成, 或由 CLI `apcsm new` / `apcsm sync` 在开发期生成并随包分发 (加载前就存在)。

```json
{"id":"MyMod","name":"我的Mod","version":"1.0.0","author":"作者",
 "description":"描述","permissions":1,"sdkVersion":"4.12.0",
 "platforms":["windows","android"],
 "dependencies":[{"id":"LibMod","minVersion":"1.0.0"}]}
```

| 字段 | 含义 |
|---|---|
| `id` | 程序集名 (依赖解析的 key, 不带 .dll) |
| `name` | 显示名 |
| `permissions` | 权限位掩码（按位或组合，见上表 `ModPermission` 12 个能力位） |
| `sdkVersion` | 需要的 SDK 最低版本 (SemVer) |
| `platforms` | 支持的平台, 只认 `windows` / `android`; 不写 = 两个平台都支持 |
| `dependencies` | 依赖的其他 mod (id + 可选 minVersion) |

### 平台声明

平台与 `Permissions` 一样按位声明 (`[Flags] ModPlatform`), 落盘时转成上面的字符串数组:

```csharp
[assembly: ModManifest("MyMod", "1.0.0", "作者", "描述",
    Permissions = ModPermission.ReadGameState,
    Platforms = ModPlatform.Windows | ModPlatform.Android)]

// 只支持桌面版:
[assembly: ModManifest("MyMod", "1.0.0", "作者", "描述",
    Platforms = ModPlatform.Windows)]
```

- 缺省 (`ModPlatform.None`) = 没声明 = 两个平台都支持; 旧 mod / 第三方 mod 不写这个字段照常加载。
- **平台只是标注**: 加载器与安卓引导都不会按平台拒绝加载, 界面只对单平台 mod 显示「仅 Windows」/「仅 Android」标签。
- 转换工具: `ModPlatforms.ToNames(enum)` / `Parse(names)` / `Normalize(names)` / `Supports(enum, "android")`。


## 依赖解析 (加载器)

加载器 (modmeta.cpp, 纯标准库可单测) 在加载前:
1. 读全部 sidecar
2. **SDK 版本协商**: mod 要求 > 当前 → 拒绝
3. **依赖拓扑排序** (Kahn): 被依赖的 mod 先加载
4. **缺失依赖 / 版本过低 / 循环依赖** → 跳过该 mod 并写入日志
5. 无 sidecar 的旧 mod → 按文件名排序兼容加载

`apcsm verify <mods_dir>` 可离线预检同样逻辑（无需启动游戏）。

## API 版本协商

- SDK 当前版本：`SdkVersion.Current`（与 `CesiumLoader.SDK.csproj` 的 `<Version>` 同步，例如 `"4.12.0"`）
- 加载器声明的当前版本: `doorstop_config.json` 的 `sdkVersion` (发布时同步更新)
- mod 声明 `SdkVersion`: 高于当前 → 加载器拒绝加载该 mod
- 运行时防御: `SdkVersion.Accepts("1.5.0")` / `SdkVersion.Compare(a, b)`
