# 编译期静态分析器与离线回放测试

## 1. Roslyn 静态分析器（CesiumLoader.Analyzers）

`CesiumLoader.Analyzers.dll` 随 SDK 工具包与 `apcsm` CLI 一同分发。通过 `apcsm new` 创建的新项目会在 `.csproj` 中自动挂载分析器；已有项目可手动添加：

```xml
<ItemGroup>
  <Analyzer Include="refs\CesiumLoader.Analyzers.dll" Condition="Exists('refs\CesiumLoader.Analyzers.dll')" />
</ItemGroup>
```

分析器会在 IDE 编码及 `dotnet build` 阶段拦截常见的 HybridCLR 运行时风险：

| 规则 ID | 默认级别 | 检查内容 | 推荐替代写法 |
| --- | --- | --- | --- |
| `CESIUM001` | Error | 被 HybridCLR AOT 裁剪的反射、路径与时间 API（如 `Assembly.ManifestModule`、`Assembly.Location`、`AppDomain.BaseDirectory`、`DateTimeOffset.ToUnixTime*`、两参 `GetType`） | 路径使用 `CesiumLoader.SDK.IO.Path`（`SdkPath`）；时间戳使用 `DateTime.UtcNow.Ticks` 换算；类型查找使用 `RuntimeAssemblyService.FindType` |
| `CESIUM002` | Error | HybridCLR 支持不完整的 IO 类型（`FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo`） | 使用单参数 `File.ReadAllText` / `File.WriteAllText` / `File.AppendAllText` / `File.ReadAllBytes` 或 `SdkPath` |
| `CESIUM003` | Warning | 直接向 `GameEvents` 已接管的 20 个 `*ServerCallBackAsync` 槽位赋值 | 订阅 `GameEvents` 提供的对应强类型事件，避免形成递归包装链 |
| `CESIUM004` | Warning | 在含 `try/catch` 的同一方法体内直接调用 Unity ECall（`Time.*`、`Camera.*`、`Transform.*`、`GameObject.*` 等） | 改用 SDK 安全封装，或拆入独立的 `[MethodImpl(MethodImplOptions.NoInlining)]` 方法 |
| `CESIUM005` | Warning | 快捷键类 `ModConfig` 配置项名称未以 `Key` 结尾 | 将键名改为 `*Key` 后缀，以便 AstralParty.Toys 渲染按键捕获控件 |
| `CESIUM006` | Warning | 直接向任意下行 `*S2CRPC.On*ServerCallBackAsync` 槽位赋值（即使未由 `GameEvents` 接管） | 改用 `RpcCallbackHub.Subscribe<TRpc, TModel>` 或 `RpcCallbackHub.Intercept<TRpc, TModel>`，由中枢统一协作并避免多模组循环抢占 |

> 名称以 `.Tests` 或 `SmokeTest` 结尾的测试程序集会自动跳过 `CESIUM001`～`CESIUM006` 规则。

## 2. 单源配置默认值与说明同步（`[ModConfigDefaults]`）

在模组中用 `[ModConfigDefaults]` 标记一个接收 `ModConfig` 参数的静态方法，统一维护默认值与四语言说明：

```csharp
using CesiumLoader.SDK.Configuration;

public static class MyModConfig
{
    [ModConfigDefaults]
    public static void PopulateDefaults(ModConfig cfg)
    {
        if (cfg == null) return;
        cfg.SetDefault("enabled", true, ConfigDoc.Of(
            "总开关：开启后生效。",
            "總開關：開啟後生效。",
            "Master switch: enables this mod when true.",
            "全体スイッチ：有効にすると Mod が動作します。"));
        cfg.SetDefault("focusKey", "X", ConfigDoc.All("快捷键"));
    }
}
```

运行 `apcsm build` 或 `apcsm sync` 时，CLI 会自动完成两件事：
- 从已编译 DLL 的 `[ModManifest]` 同步 `<ModId>.json` sidecar（支持 `apcsm sync --verify` 在 CI 中校验一致性）；
- 离线调用 `[ModConfigDefaults]`（或既有的 `*ConfigDocs.Apply(ModConfig)`）并将默认值与 `_comments` 合并输出到 `config.json`。

## 3. 离线回放与协议模拟测试（`CesiumLoader.SDK.Testing`）

`CesiumLoader.SDK.Testing` 提供 `ReplayFrameReader` 与 `GameEventSimulator`，可在不启动游戏客户端的单元测试中直接向 `GameEvents` 投递合成协议消息或真实 `.replay` 回放帧流：

```csharp
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Testing;
using party.protocol;

GameEventSimulator.Reset();

int dicePoint = 0;
GameEvents.DiceResult += (pid, point, max) => dicePoint = point;

// 方式一：投递强类型协议消息
GameEventSimulator.Feed(new ThrowDiceResultS2C { PlayerId = 42, Point = 6, MaxPoint = 6 });

// 方式二：投递回放字节流或 .replay 文件
byte[] replayBytes = ReplayFrameReader.EncodeFrames(new[]
{
    new ReplayFrame(GameCommands.ThrowDiceResult, new ThrowDiceResultS2C { PlayerId = 42, Point = 5, MaxPoint = 6 }.ToByteArray())
});
int dispatched = GameEventSimulator.FeedReplay(replayBytes);
```

- `GameEventSimulator.Reset()` 用于在测试用例之间清空商店/筹码去重集合与战斗子阶段缓存。
- 单元测试工程需要同时引用 `AstralParty.Runtime.dll` 与 `Google.Protobuf.Runtime.dll`（`<Private>true</Private>`），以便在桌面 `.NET` 进程中实例化与反序列化协议类型。
