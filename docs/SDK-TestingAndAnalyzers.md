# 编译期静态分析器与离线回放测试

## 1. Roslyn 静态分析器（CesiumLoader.Analyzers）

`CesiumLoader.Analyzers.dll` 随 SDK 工具包与 `apcsm` CLI 一同分发。通过 `apcsm new` 创建的新项目会在 `.csproj` 中自动挂载分析器；已有项目可手动添加：

```xml
<ItemGroup>
  <Analyzer Include="refs\CesiumLoader.Analyzers.dll" Condition="Exists('refs\CesiumLoader.Analyzers.dll')" />
</ItemGroup>
```

分析器会在 IDE 编码及 `dotnet build` 阶段拦截 HybridCLR / AOT 运行时风险：

| 规则 ID | 默认级别 | 检查内容 | 推荐替代写法 |
| --- | --- | --- | --- |
| `CESIUM001` | Error | **全量 `netstandard 2.0` 被 AOT 裁剪的 BCL 类型与成员重载**（内置 3.3.0 / Unity 2022.3.62f3 **国服 ∪ 国际服裁剪并集**：1,016 个整类裁剪 + 5,190 个成员/重载裁剪，保障双区服 `CN ∩ INT` 交集安全；涵盖 `HttpClient`、`WebClient`、`UdpClient`、`ZipArchive`、`System.Reflection.Emit`、`System.Threading.Mutex`、`System.Timers.Timer`、`ConcurrentBag<T>`、`Decimal.Parse(string)`、`DateTimeOffset.ToUnixTime*`/`Add*`、`Assembly.ManifestModule`/`GetExportedTypes`/`GetType(string, bool)`、`ReflectionTypeLoadException.Types`、`EventInfo.Add/RemoveEventHandler`，以及国际服裁剪的 `Process`/`ProcessStartInfo`、`NetworkInterface`、`Version >= / <=`、`OperatingSystem.Version` 等）以及任意 `[DllImport]` P/Invoke | 路径使用 `CesiumLoader.SDK.IO.Path`（`SdkPath`）；HTTPS 使用 `UnityEngine.Networking.UnityWebRequest`；压缩流使用 `GZipStream`/`DeflateStream`；时间戳使用 `DateTime.UtcNow.Ticks`；版本比较用 `Version.CompareTo` / `SdkVersion.Compare`；打开链接用 `Application.OpenURL`；类型查找使用 `RuntimeAssemblyService.FindType`；全量清单见 [API-Compatibility-Overview.md](API-Compatibility-Overview.md) 与 [cn-vs-int-diff.md](api-reference/cn-vs-int-diff.md) |
| `CESIUM002` | Error | HybridCLR 跨平台支持不完整的 IO 类型（`FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo` 及 `File.Open*`/`Create*`/`AppendText`；部分重载已裁剪，移动端裁剪更严格） | 使用单参数 `File.ReadAllText` / `File.WriteAllText` / `File.AppendAllText` / `File.ReadAllBytes` / `File.WriteAllBytes` 或 `SdkPath` |
| `CESIUM003` | Warning | 直接向 `GameEvents` 已接管的 20 个 `*ServerCallBackAsync` 槽位赋值 | 订阅 `GameEvents` 提供的对应强类型事件，避免形成递归包装链 |
| `CESIUM004` | Warning | 在含 `try/catch` 的同一方法体内直接调用 Unity ECall（`Time.*`、`Camera.*`、`Transform.*`、`GameObject.*` 等） | 改用 SDK 安全封装，或拆入独立的 `[MethodImpl(MethodImplOptions.NoInlining)]` 方法 |
| `CESIUM005` | Warning | 快捷键类 `ModConfig` 配置项名称未以 `Key` 结尾 | 将键名改为 `*Key` 后缀，以便 AstralParty.Toys 渲染按键捕获控件 |
| `CESIUM006` | Warning | 直接向任意下行 `*S2CRPC.On*ServerCallBackAsync` 槽位赋值（即使未由 `GameEvents` 接管） | 改用 `RpcCallbackHub.Subscribe<TRpc, TModel>` 或 `RpcCallbackHub.Intercept<TRpc, TModel>`，由中枢统一协作并避免多模组循环抢占 |
| `CESIUM007` | Warning | 运行期受限或存在跨区服/跨平台差异的高危 API（`BnNewtonsoft.Json` 仅国服存在、`FlowNewtonsoft.Json` 仅国际服存在；`ClientWebSocket` / `SslStream` / `WebRequest.Create` 缺少 `UnityEngine.TLSModule`；`Expression.Compile()` 缺乏 IL JIT；`Assembly.LoadFrom`/`LoadFile`；Android 裁剪的 `(int)decimal` 显式强转） | 跨服 JSON 统一使用 `CesiumLoader.SDK.Configuration.CesiumJson`；联机通信改用 `UnityWebRequest`；避免 `Expression.Compile()`；动态加载改用 `Assembly.Load(byte[])` |

> 名称以 `.Tests` 或 `SmokeTest` 结尾的测试程序集会自动跳过 `CESIUM001`～`CESIUM007` 规则。
> 完整可用与不可用成员清单见 [API 兼容性总览](API-Compatibility-Overview.md) 与 [`docs/api-reference/`](api-reference/README.md)。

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
