# HybridCLR / AOT API 兼容性与裁剪总览（3.3.0）

> 适用基线：Astral Party 3.3.0 / Unity 2022.3.62f3（IL2CPP v31 + HybridCLR，国服 `8vJXn6CN` 与国际服 `8vJXnINT`）。本页汇总游戏对 `.NET Standard 2.0`、Unity 模块与内置第三方库的裁剪全景及安全替代方案；完整逐成员清单见 [`docs/api-reference/`](api-reference/README.md)，国服与国际服逐项差异见 [`cn-vs-int-diff.md`](api-reference/cn-vs-int-diff.md)。

## 1. 运行时裁剪机制与三类程序集

1. **AOT 程序集（国服 97 个存活 / 国际服 96 个存活，54 个整包被裁剪）**：随 `GameAssembly.dll` 编译，受 UnityLinker 裁剪。模组调用被裁剪的类型或方法重载会在 **JIT / 解释器转换阶段**抛出 `TypeLoadException` 或 `MissingMethodException: MethodNotFind`（**同方法 `try/catch` 无法捕获**）。
2. **HybridCLR 补充元数据 AOT 程序集（17 个，国服与国际服一致）**：运行时通过 `LoadMetadataForAOTAssembly` 加载补充元数据，支持模组传入**任意自定义 `struct` 泛型实参**（例如 `List<MyStruct>`、`Dictionary<int, MyStruct>`、`UniTask<MyStruct>`）。其余未加载补充元数据的 AOT 程序集仅支持**引用类型共享泛型**及游戏已预编译的 AOT 泛型特化。
3. **热更主程序集（`AstralParty.Runtime.dll`）**：完全运行在 HybridCLR 解释器上，不经过 UnityLinker 裁剪（10,620 类 / 72,265 方法全量可用）。

### 17 个已加载 HybridCLR 补充元数据的 AOT 程序集

`Cinemachine.dll` · `DOTween.dll` · `EasySave3.Runtime.dll` · `Google.Protobuf.Runtime.dll` · `mscorlib.dll` · `spine-csharp.dll` · `spine-unity.dll` · `System.Core.dll` · `System.dll` · `UniTask.Addressables.dll` · `UniTask.dll` · `Unity.Addressables.dll` · `Unity.RenderPipelines.Core.Runtime.dll` · `Unity.ResourceManager.dll` · `UnityEngine.AssetBundleModule.dll` · `UnityEngine.CoreModule.dll` · `UnityEngine.JSONSerializeModule.dll`

## 2. `.NET Standard 2.0` 裁剪总览

| 指标 | 国服 (`8vJXn6CN`) | 国际服 (`8vJXnINT`) |
|---|---:|---:|
| 公开类型总数 | 2,413 | 2,413 |
| 可用类型 | 1,417 (58.72%) | 1,397 (57.89%) |
| 整类被裁剪 | 996 | 1,016 |
| 公开/受保护成员总数（精确到重载、构造、属性访问器、字段） | 26,823 | 26,823 |
| 可用成员 | 12,893 (48.07%) | 12,742 (47.50%) |
| 已裁剪成员（不可用） | 13,930 | 14,081 |

> `CesiumLoader.Analyzers`（`CESIUM001`）已内置 **国服 ∪ 国际服** 裁剪并集（1,016 个整类裁剪 + 5,190 个成员/重载裁剪），编译期自动保障双区服交集（`CN ∩ INT`）安全。

## 3. 常见被裁剪 / 受限 / 跨服差异 API 与安全替代速查

| 需求 | 不可用或受限 API | 原因 | 推荐替代方案 |
|---|---|---|---|
| HTTP / HTTPS 请求 | `HttpClient`、`WebClient`、`HttpWebRequest`、`ClientWebSocket`、`SslStream` | `System.Net.Http` / `UnityEngine.TLSModule` 已裁剪，无可用托管 TLS 栈 | `UnityEngine.Networking.UnityWebRequest` |
| JSON 序列化 | `System.Text.Json`、`DataContractJsonSerializer`、`BnNewtonsoft.Json` / `FlowNewtonsoft.Json`（跨服差异） | 国服内置 `BnNewtonsoft.Json.dll`，国际服内置 `FlowNewtonsoft.Json.dll`，互不兼容 | **跨服统一使用 `CesiumLoader.SDK.Configuration.CesiumJson`** |
| ZIP / 压缩 | `ZipArchive`、`ZipFile`、`ICSharpCode.SharpZipLib.Zip.*` | `System.IO.Compression.dll` 缺失；`SharpZipLib` 仅留 `Crc32` | `System.IO.Compression.GZipStream` / `DeflateStream`（`System.dll` 保留） |
| 文件读写 | `FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo` | 部分构造/重载已裁（国际服连 `FileStream(path, mode)` 也已裁剪），移动端更严格 | 单参数 `File.ReadAllText` / `WriteAllText` / `AppendAllText` / `ReadAllBytes` / `WriteAllBytes` |
| 路径定位 | `Assembly.Location`、`Assembly.CodeBase`、`AppDomain.BaseDirectory`、`AppContext.BaseDirectory` | 被裁剪或热更程序集返回空串 | `CesiumLoader.SDK.IO.Path`（`SdkPath`）、`ModContext.Directory` |
| 反射枚举类型 | `Assembly.ManifestModule`、`GetExportedTypes()`、`DefinedTypes`、`Assembly.GetType(2)`、`ReflectionTypeLoadException.Types` | 均被 AOT 裁剪 | `RuntimeAssemblyService.FindType` / 隔离 `[NoInlining]` 调用 `Assembly.GetTypes()` |
| 反射绑定事件 | `EventInfo.AddEventHandler` / `RemoveEventHandler` | 均被 AOT 裁剪 | `GetMethod("add_..." / "remove_...").Invoke(...)` |
| Unix 时间戳 | `DateTimeOffset.To/FromUnixTime*`、`DateTimeOffset.Add*`、`UtcTicks` | 均被 AOT 裁剪 | `DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond` 自行换算 |
| 同步与并发 | `System.Threading.Mutex`（全 7 成员被裁）、`ConcurrentBag<T>`、`ConcurrentQueue<T>.TryPeek`、`System.Timers.Timer` | 均被 AOT 裁剪 | `lock`、`ConcurrentDictionary<K,V>`（25/25 完整保留）、`Queue<T>` + `lock` |
| 版本号 / 进程 / 网卡 | `Version >= / <=`、`Environment.OSVersion.Version`、`Process`、`NetworkInterface` | 国际服已全部裁剪 | `Version.CompareTo` / `SdkVersion.Compare`、`Application.OpenURL` |
| 十进制解析与强转 | `Decimal.Parse(string)`、`Decimal.TryParse(string, out _)`、`Decimal.Round(decimal)`、`Decimal.op_Explicit`（`byte`/`short`/`uint` 等；安卓亦裁 `int`） | 部分成员被裁剪 | 优先使用 `double` / `long`，或用 `Convert` / 保留重载 |
| 动态代码生成 | `System.Reflection.Emit.*`、`Expression<T>.Compile()` | IL2CPP 无运行时 IL JIT | 静态委托或缓存反射 |
| 局域网 / 本机通信 | 任意 `[DllImport]` P/Invoke、`UdpClient`（已裁剪） | 热更无 Managed2Native thunk；`UdpClient` 被裁剪 | 原生 `System.Net.Sockets.Socket` 本机回环 UDP/TCP 或 SDK 通道 |

## 4. `netstandard 2.0` 按命名空间保留率（国服基线）

| 命名空间 | 总类 | 可用类 | 整类裁剪 | 总成员 | 可用成员 | 裁剪成员 | 保留率 |
|---|---:|---:|---:|---:|---:|---:|---:|
| `Microsoft.Win32.SafeHandles` | 11 | 5 | 6 | 19 | 10 | 9 | 52.6% |
| `System` | 256 | 229 | 27 | 3373 | 2737 | 636 | 81.1% |
| `System.CodeDom.Compiler` | 2 | 1 | 1 | 44 | 3 | 41 | 6.8% |
| `System.Collections` | 25 | 23 | 2 | 294 | 226 | 68 | 76.9% |
| `System.Collections.Concurrent` | 10 | 2 | 8 | 125 | 33 | 92 | 26.4% |
| `System.Collections.Generic` | 41 | 33 | 8 | 352 | 261 | 91 | 74.1% |
| `System.Collections.ObjectModel` | 8 | 6 | 2 | 80 | 52 | 28 | 65.0% |
| `System.Collections.Specialized` | 17 | 10 | 7 | 213 | 101 | 112 | 47.4% |
| `System.ComponentModel` | 179 | 93 | 86 | 1328 | 465 | 863 | 35.0% |
| `System.ComponentModel.Design` | 60 | 8 | 52 | 392 | 17 | 375 | 4.3% |
| `System.ComponentModel.Design.Serialization` | 19 | 2 | 17 | 106 | 8 | 98 | 7.5% |
| `System.Configuration.Assemblies` | 2 | 2 | 0 | 9 | 9 | 0 | 100.0% |
| `System.Data` | 97 | 57 | 40 | 1100 | 434 | 666 | 39.5% |
| `System.Data.Common` | 33 | 0 | 33 | 618 | 0 | 618 | 0.0% |
| `System.Data.SqlTypes` | 24 | 21 | 3 | 832 | 399 | 433 | 48.0% |
| `System.Diagnostics` | 55 | 25 | 30 | 641 | 118 | 523 | 18.4% |
| `System.Diagnostics.CodeAnalysis` | 2 | 1 | 1 | 12 | 1 | 11 | 8.3% |
| `System.Diagnostics.Contracts` | 14 | 2 | 12 | 59 | 7 | 52 | 11.9% |
| `System.Diagnostics.SymbolStore` | 15 | 0 | 15 | 106 | 0 | 106 | 0.0% |
| `System.Diagnostics.Tracing` | 25 | 6 | 19 | 198 | 41 | 157 | 20.7% |
| `System.Drawing` | 7 | 7 | 0 | 331 | 49 | 282 | 14.8% |
| `System.Dynamic` | 20 | 17 | 3 | 140 | 96 | 44 | 68.6% |
| `System.Globalization` | 41 | 25 | 16 | 786 | 407 | 379 | 51.8% |
| `System.IO` | 49 | 32 | 17 | 816 | 581 | 235 | 71.2% |
| `System.IO.Compression` | 9 | 3 | 6 | 84 | 37 | 47 | 44.0% |
| `System.IO.IsolatedStorage` | 6 | 0 | 6 | 102 | 0 | 102 | 0.0% |
| `System.IO.MemoryMappedFiles` | 6 | 0 | 6 | 54 | 0 | 54 | 0.0% |
| `System.IO.Pipes` | 9 | 0 | 9 | 95 | 0 | 95 | 0.0% |
| `System.Linq` | 21 | 5 | 16 | 534 | 182 | 352 | 34.1% |
| `System.Linq.Expressions` | 43 | 40 | 3 | 678 | 439 | 239 | 64.7% |
| `System.Net` | 85 | 44 | 41 | 1200 | 637 | 563 | 53.1% |
| `System.Net.Cache` | 5 | 2 | 3 | 38 | 10 | 28 | 26.3% |
| `System.Net.Http` | 19 | 0 | 19 | 204 | 0 | 204 | 0.0% |
| `System.Net.Http.Headers` | 25 | 0 | 25 | 348 | 0 | 348 | 0.0% |
| `System.Net.Mail` | 20 | 0 | 20 | 224 | 0 | 224 | 0.0% |
| `System.Net.Mime` | 8 | 0 | 8 | 53 | 0 | 53 | 0.0% |
| `System.Net.NetworkInformation` | 44 | 9 | 35 | 446 | 55 | 391 | 12.3% |
| `System.Net.Security` | 9 | 7 | 2 | 146 | 49 | 97 | 33.6% |
| `System.Net.Sockets` | 32 | 26 | 6 | 661 | 464 | 197 | 70.2% |
| `System.Net.WebSockets` | 11 | 9 | 2 | 126 | 66 | 60 | 52.4% |
| `System.Numerics` | 2 | 1 | 1 | 179 | 58 | 121 | 32.4% |
| `System.Reflection` | 85 | 69 | 16 | 851 | 557 | 294 | 65.5% |
| `System.Reflection.Emit` | 7 | 0 | 7 | 312 | 0 | 312 | 0.0% |
| `System.Resources` | 11 | 8 | 3 | 85 | 25 | 60 | 29.4% |
| `System.Runtime` | 6 | 0 | 6 | 18 | 0 | 18 | 0.0% |
| `System.Runtime.CompilerServices` | 91 | 52 | 39 | 221 | 146 | 75 | 66.1% |
| `System.Runtime.ConstrainedExecution` | 5 | 5 | 0 | 13 | 11 | 2 | 84.6% |
| `System.Runtime.ExceptionServices` | 3 | 3 | 0 | 6 | 4 | 2 | 66.7% |
| `System.Runtime.InteropServices` | 77 | 42 | 35 | 532 | 355 | 177 | 66.7% |
| `System.Runtime.InteropServices.ComTypes` | 59 | 2 | 57 | 409 | 0 | 409 | 0.0% |
| `System.Runtime.Serialization` | 50 | 29 | 21 | 359 | 107 | 252 | 29.8% |
| `System.Runtime.Serialization.Formatters` | 3 | 3 | 0 | 7 | 7 | 0 | 100.0% |
| `System.Runtime.Serialization.Formatters.Binary` | 1 | 1 | 0 | 16 | 6 | 10 | 37.5% |
| `System.Runtime.Serialization.Json` | 5 | 0 | 5 | 60 | 0 | 60 | 0.0% |
| `System.Runtime.Versioning` | 8 | 1 | 7 | 38 | 2 | 36 | 5.3% |
| `System.Security` | 18 | 7 | 11 | 101 | 30 | 71 | 29.7% |
| `System.Security.Authentication` | 6 | 2 | 4 | 32 | 11 | 21 | 34.4% |
| `System.Security.Authentication.ExtendedProtection` | 7 | 0 | 7 | 29 | 0 | 29 | 0.0% |
| `System.Security.Claims` | 5 | 3 | 2 | 176 | 27 | 149 | 15.3% |
| `System.Security.Cryptography` | 98 | 66 | 32 | 804 | 413 | 391 | 51.4% |
| `System.Security.Cryptography.X509Certificates` | 39 | 37 | 2 | 389 | 277 | 112 | 71.2% |
| `System.Security.Permissions` | 5 | 5 | 0 | 64 | 61 | 3 | 95.3% |
| `System.Security.Principal` | 6 | 6 | 0 | 24 | 18 | 6 | 75.0% |
| `System.Text` | 26 | 26 | 0 | 360 | 339 | 21 | 94.2% |
| `System.Text.RegularExpressions` | 12 | 12 | 0 | 164 | 159 | 5 | 97.0% |
| `System.Threading` | 67 | 51 | 16 | 611 | 373 | 238 | 61.0% |
| `System.Threading.Tasks` | 18 | 12 | 6 | 374 | 196 | 178 | 52.4% |
| `System.Timers` | 4 | 0 | 4 | 27 | 0 | 27 | 0.0% |
| `System.Transactions` | 34 | 0 | 34 | 157 | 0 | 157 | 0.0% |
| `System.Web` | 1 | 0 | 1 | 31 | 0 | 31 | 0.0% |
| `System.Windows.Input` | 1 | 0 | 1 | 4 | 0 | 4 | 0.0% |
| `System.Xml` | 80 | 60 | 20 | 1419 | 783 | 636 | 55.2% |
| `System.Xml.Linq` | 23 | 19 | 4 | 333 | 111 | 222 | 33.3% |
| `System.Xml.Resolvers` | 2 | 0 | 2 | 20 | 0 | 20 | 0.0% |
| `System.Xml.Schema` | 89 | 88 | 1 | 631 | 535 | 96 | 84.8% |
| `System.Xml.Serialization` | 69 | 48 | 21 | 695 | 224 | 471 | 32.2% |
| `System.Xml.XPath` | 15 | 7 | 8 | 196 | 64 | 132 | 32.7% |
| `System.Xml.Xsl` | 11 | 0 | 11 | 109 | 0 | 109 | 0.0% |

## 5. 全量独立文档索引

| 文档 | 说明 |
|---|---|
| [api-reference/cn-vs-int-diff.md](api-reference/cn-vs-int-diff.md) | **国服 vs 国际服差异清单**：国际服比国服多/少的所有程序集、类型与成员 |
| [api-reference/netstandard20-usable.md](api-reference/netstandard20-usable.md) | `netstandard 2.0` **全部可用**类型（1,417）与成员（12,893）全量清单 |
| [api-reference/netstandard20-stripped.md](api-reference/netstandard20-stripped.md) | `netstandard 2.0` **全部不可用（被裁剪）**类型（996）与成员（13,930）全量清单 |
| [api-reference/third-party-libraries-usable.md](api-reference/third-party-libraries-usable.md) | 游戏内置全部 **42 个第三方库与 Unity 扩展包**公开可用成员全量清单 |
| [api-reference/unity-modules-usable-and-stripped.md](api-reference/unity-modules-usable-and-stripped.md) | 29 个被裁剪 `UnityEngine` 模块、25 个被裁剪扩展包，以及全部 **40 个存活 `UnityEngine.*` 模块**公开可用成员全量清单 |
| [SDK-TestingAndAnalyzers.md](SDK-TestingAndAnalyzers.md) | `CesiumLoader.Analyzers`（`CESIUM001`–`CESIUM007`）与 `apcsm check` 说明 |
