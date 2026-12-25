# HybridCLR / AOT API 裁剪与替代速查表

> 基线：Astral Party 国服 3.3.0 / Unity 2022.3.62f3（IL2CPP v31 + HybridCLR）。
> `netstandard 2.0` 公开成员保留率 48.07%（可用 12,893 / 裁剪 13,930），全部裁剪条目已内置于 `CesiumLoader.Analyzers`（`CESIUM001`）。

## 1. 高频踩坑 API 与安全替代

| 类别 | 不可用 / 受限写法 | 原因 / 规则 | 安全替代 |
| --- | --- | --- | --- |
| HTTP / HTTPS | `HttpClient`、`WebClient`、`HttpWebRequest`、`ClientWebSocket`、`SslStream` | `System.Net.Http` 与 `UnityEngine.TLSModule` 已裁剪（`CESIUM001`/`CESIUM007`） | `UnityEngine.Networking.UnityWebRequest` |
| 本机 Socket | `UdpClient`、`TcpClient` | 已被裁剪（`CESIUM001`） | 原生 `System.Net.Sockets.Socket`（仅本机回环 UDP/TCP） |
| 压缩与 ZIP | `ZipArchive`、`ZipFile`、`ICSharpCode.SharpZipLib.Zip.*` | `System.IO.Compression.dll` 整包缺失；`SharpZipLib` 仅留 `Crc32` | `System.IO.Compression.GZipStream` / `DeflateStream`（`System.dll` 保留） |
| JSON | `System.Text.Json`、`DataContractJsonSerializer` | 不在 `netstandard2.0` 或已裁剪 | `CesiumLoader.SDK.Configuration.CesiumJson` 或内置 `BnNewtonsoft.Json` |
| 文件读写 | `FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo`、`File.Open*`/`Create*` | 部分重载已裁且移动端裁剪更严（`CESIUM002`） | 单参数 `File.ReadAllText`/`WriteAllText`/`AppendAllText`/`ReadAllBytes`/`WriteAllBytes`、`Directory.GetFiles`/`GetDirectories` |
| 路径 | `Assembly.Location`、`Assembly.CodeBase`、`AppDomain.BaseDirectory`、`AppContext.BaseDirectory` | 被裁剪或返回空串（`CESIUM001`） | `CesiumLoader.SDK.IO.Path`（`SdkPath`）、`ModContext.Directory` |
| 反射 | `Assembly.ManifestModule`/`EscapedCodeBase`/`GlobalAssemblyCache`/`DefinedTypes`/`GetExportedTypes()`、`Assembly.GetType(2)`、`ReflectionTypeLoadException.Types`、`EventInfo.Add/RemoveEventHandler` | 均被 AOT 裁剪（`CESIUM001`） | `RuntimeAssemblyService.FindType`、独立 `[NoInlining]` 调用 `Assembly.GetTypes()`、`GetMethod("add_.../remove_...").Invoke` |
| 时间 | `DateTimeOffset.To/FromUnixTime*`、`DateTimeOffset.Add*`、`UtcTicks`、`Stopwatch`/`Time.time`（变速污染） | 被裁剪或被变速缩放 | `DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond` |
| 同步与并发 | `Mutex`（全 7 成员已裁）、`ConcurrentBag<T>`、`ConcurrentQueue<T>.TryPeek`、`System.Timers.Timer`、`Monitor.TryEnter`、`ManualResetEventSlim.Wait`、`Volatile.Read/Write` | 被裁剪或跨平台风险 | `lock`、`volatile`、`Interlocked`、`ConcurrentDictionary<K,V>`（完整保留）、`Queue<T>` + `lock` |
| 数值与异常 | `Decimal.Parse(string)`、`Decimal.TryParse(string, out _)`、`Decimal.Round(decimal)`、`(byte/short/uint)decimal`、`(int)decimal`（Android 裁）、`InvalidDataException` | 被裁剪或移动端风险（`CESIUM001`/`CESIUM007`） | 优先 `double`/`long`；异常用 `FormatException`/`IOException` |
| 动态生成 | `System.Reflection.Emit.*`、`Expression<T>.Compile()`、`[DllImport]` | IL2CPP 无 IL JIT 与热更 P/Invoke thunk | 静态委托、缓存反射、SDK 通道 |

## 2. 17 个已加载 HybridCLR 补充元数据的 AOT 程序集

以下程序集支持任意热更自定义 **`struct` 值类型泛型**（如 `List<MyStruct>`、`Dictionary<int, MyStruct>`、`UniTask<MyStruct>`）：

`mscorlib.dll` · `System.dll` · `System.Core.dll` · `UnityEngine.CoreModule.dll` · `UnityEngine.AssetBundleModule.dll` · `UnityEngine.JSONSerializeModule.dll` · `Unity.Addressables.dll` · `Unity.ResourceManager.dll` · `Unity.RenderPipelines.Core.Runtime.dll` · `UniTask.dll` · `UniTask.Addressables.dll` · `Google.Protobuf.Runtime.dll` · `DOTween.dll` · `Cinemachine.dll` · `EasySave3.Runtime.dll` · `spine-csharp.dll` · `spine-unity.dll`

其余 80 个存活 AOT 程序集（含 `BnNewtonsoft.Json.dll`、`UnityEngine.UI.dll`、`System.Xml.dll`、`CriMw.CriWare.Runtime.dll`、`AK.Wwise.Unity.API.dll`、`Facepunch.Steamworks.Win64.dll` 等）**仅支持引用类型（`class`）共享泛型与已有 AOT 预编译特化**，切勿对其泛型类型/方法传入自定义热更 `struct`。

## 3. 完整全量 API 清单（在线查阅）

当需要核对某一个冷门方法重载或第三方库成员是否存活时，查阅仓库全量清单：

- 兼容性总览：
  - GitHub：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/API-Compatibility-Overview.md`
  - CNB：`https://cnb.cool/aspatoys/CesiumLoader/-/blob/master/docs/API-Compatibility-Overview.md`
- `netstandard 2.0` 全量可用成员：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/netstandard20-usable.md`
- `netstandard 2.0` 全量不可用（被裁剪）成员：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/netstandard20-stripped.md`
- 42 个可用第三方库与 Unity 扩展包全量 API：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/third-party-libraries-usable.md`
- 40 个存活与 29 个被裁剪 `UnityEngine` 模块全量 API：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/unity-modules-usable-and-stripped.md`
