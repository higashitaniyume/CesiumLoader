# 国际服（INT）与国服（CN）API 裁剪差异清单

> 基线：Astral Party 3.3.0 / Unity 2022.3.62f3（IL2CPP v31 + HybridCLR，国服 `8vJXn6CN` 与国际服 `8vJXnINT`）。本文件专门对照国际服（`8vJXnINT`）相比国服（`8vJXn6CN`）**多了哪些**、**少了哪些**程序集与 `netstandard 2.0` API。
> 结论：两区服约 **99.4% 一致**（全部 40 个存活 `UnityEngine.*` 模块、全部 17 个 HybridCLR 补充元数据程序集、386 个 `GameAssembly.dll` 原生导出及 UniTask/Protobuf/DOTween/CriWare/Wwise/Spine/URP 均零差异），但存在**渠道 SDK 与 JSON 库名差异**，跨区服模组须特别规避国际服缺失的项。

## 1. 总览对比

| 指标 | 国服 (`8vJXn6CN`) | 国际服 (`8vJXnINT`) | 双服交集 (`CN ∩ INT`) |
|---|---:|---:|---:|
| 存活 AOT 程序集 | 97 | 96 | 94 |
| 存活 AOT 类型 / 方法 | 13,295 / 96,979 | 13,075 / 95,652 | — |
| `netstandard 2.0` 可用类型（共 2,413） | 1,417 | 1,397 | **1,397** |
| `netstandard 2.0` 可用成员（共 26,823） | 12,893 | 12,742 | **12,741** |
| 存活 `UnityEngine.*` 模块（40 个） | 一致 | 一致 | 0 差异 |
| HybridCLR 补充元数据程序集（17 个） | 一致 | 一致 | 0 差异 |
| `GameAssembly.dll` 原生导出（386 个） | 386 | 386 | 0 差异 |

---

## 2. 程序集级差异：国际服比国服多了什么 / 少了什么

### 国际服比国服**少**的 AOT 程序集（仅国服存在，国际服不存在）

| 程序集 | 说明 | 跨区服风险 |
|---|---|---|
| `BnNewtonsoft.Json.dll` | 国服内置 Newtonsoft.Json 变体 | **高风险**：直接引用在国际服会抛出 `FileNotFoundException` / `TypeLoadException`；跨服 JSON 请改用 `CesiumLoader.SDK.Configuration.CesiumJson` |
| `BnSdk.dll` / `BnSdk.Runtime.dll` | 国服渠道 SDK | 仅国服登录/计费链路使用，模组不应直接引用 |

### 国际服比国服**多**的 AOT 程序集（仅国际服存在，国服不存在）

| 程序集 | 说明 | 跨区服风险 |
|---|---|---|
| `FlowNewtonsoft.Json.dll` | 国际服内置 Newtonsoft.Json 变体 | **高风险**：国服不存在该程序集；跨服 JSON 请统一使用 `CesiumLoader.SDK.Configuration.CesiumJson` |
| `FMax_InternationalSteam.Runtime.dll` | 国际服 Steam 渠道 SDK | 仅国际服使用，模组不应直接引用 |

### 共有存活程序集的类型 / 方法数变化

| 程序集 | 国服（类 / 方法） | 国际服（类 / 方法） | 国际服相对国服变化 |
|---|---:|---:|---:|
| `AppConfig.dll` | 89 / 541 | 89 / 532 | `+0` 类 / `-9` 方法 |
| `Facepunch.Steamworks.Win64.dll` | 416 / 1,751 | 416 / 1,748 | `+0` 类 / `-3` 方法 |
| `System.dll` | 871 / 5,712 | 830 / 5,547 | `-41` 类 / `-165` 方法 |
| `mscorlib.dll` | 1,912 / 15,273 | 1,905 / 15,260 | `-7` 类 / `-13` 方法 |

> 除上述 4 个程序集外，其余 90 个共有 AOT 程序集在国服与国际服中的存活类型数与方法数完全一致。

---

## 3. `netstandard 2.0`：国际服比国服**少**的 API（国服保留，国际服已裁剪）

以下条目均因国服 `BnSdk` 间接引用而在国服被保留，但在国际服被 UnityLinker 裁剪。**`CesiumLoader.Analyzers`（`CESIUM001`）已将以下全部条目纳入双服交集拦截**。

### 3.1 整类在国际服被裁剪（20 个类型）

```text
class     Microsoft.Win32.SafeHandles.SafeProcessHandle  // CN: System.dll, 2 usable members -> STRIPPED in INT
class     System.Collections.Specialized.StringDictionary  // CN: System.dll, 3 usable members -> STRIPPED in INT
class     System.ComponentModel.DescriptionAttribute  // CN: System.dll, 9 usable members -> STRIPPED in INT
class     System.ComponentModel.EditorAttribute  // CN: System.dll, 6 usable members -> STRIPPED in INT
interface System.ComponentModel.ISynchronizeInvoke  // CN: System.dll, 2 usable members -> STRIPPED in INT
class     System.ComponentModel.NotifyParentPropertyAttribute  // CN: System.dll, 8 usable members -> STRIPPED in INT
class     System.ComponentModel.SettingsBindableAttribute  // CN: System.dll, 6 usable members -> STRIPPED in INT
class     System.Diagnostics.MonitoringDescriptionAttribute  // CN: System.dll, 2 usable members -> STRIPPED in INT
class     System.Diagnostics.Process  // CN: System.dll, 22 usable members -> STRIPPED in INT
class     System.Diagnostics.ProcessModuleCollection  // CN: System.dll, 0 usable members -> STRIPPED in INT
class     System.Diagnostics.ProcessStartInfo  // CN: System.dll, 25 usable members -> STRIPPED in INT
class     System.Diagnostics.ProcessThreadCollection  // CN: System.dll, 0 usable members -> STRIPPED in INT
enum      System.Diagnostics.ProcessWindowStyle  // CN: System.dll, 4 usable members -> STRIPPED in INT
class     System.Net.NetworkInformation.IPInterfaceProperties  // CN: System.dll, 1 usable members -> STRIPPED in INT
class     System.Net.NetworkInformation.IPv4InterfaceStatistics  // CN: System.dll, 1 usable members -> STRIPPED in INT
class     System.Net.NetworkInformation.NetworkInformationException  // CN: System.dll, 4 usable members -> STRIPPED in INT
class     System.Net.NetworkInformation.NetworkInterface  // CN: System.dll, 4 usable members -> STRIPPED in INT
enum      System.Net.NetworkInformation.NetworkInterfaceType  // CN: System.dll, 28 usable members -> STRIPPED in INT
enum      System.Net.NetworkInformation.OperationalStatus  // CN: System.dll, 7 usable members -> STRIPPED in INT
struct    System.Runtime.InteropServices.HandleRef  // CN: mscorlib.dll, 2 usable members -> STRIPPED in INT
```

### 3.2 共有存活类型上，国际服额外被裁剪的成员（16 个成员）

```text
System.ComponentModel.Component :: [Ctor] .ctor()  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.Component :: [Method] System.Void Dispose()  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.Component :: [Method] System.Void Dispose(System.Boolean disposing)  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.Component :: [Method] System.Object GetService(System.Type service)  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.Component :: [PropertyAccessor] System.Boolean get_DesignMode()  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.Component :: [PropertyAccessor] System.ComponentModel.ISite get_Site()  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.Design.IDesignerHost :: [PropertyAccessor] System.ComponentModel.IComponent get_RootComponent()  // CN: System.dll -> STRIPPED in INT
System.ComponentModel.TypeConverterAttribute :: [Ctor] .ctor(System.String typeName)  // CN: System.dll -> STRIPPED in INT
System.IO.FileStream :: [Ctor] .ctor(System.IntPtr handle, System.IO.FileAccess access, System.Boolean ownsHandle, System.Int32 bufferSize)  // CN: mscorlib.dll -> STRIPPED in INT
System.IO.FileStream :: [Ctor] .ctor(System.String path, System.IO.FileMode mode)  // CN: mscorlib.dll -> STRIPPED in INT
System.IO.FileStream :: [Ctor] .ctor(System.String path, System.IO.FileMode mode, System.IO.FileAccess access)  // CN: mscorlib.dll -> STRIPPED in INT
System.OperatingSystem :: [PropertyAccessor] System.Version get_Version()  // CN: mscorlib.dll -> STRIPPED in INT
System.Threading.RegisteredWaitHandle :: [Method] System.Boolean Unregister(System.Threading.WaitHandle waitObject)  // CN: mscorlib.dll -> STRIPPED in INT
System.Threading.ThreadPool :: [Method] static System.Threading.RegisteredWaitHandle RegisterWaitForSingleObject(System.Threading.WaitHandle waitObject, System.Threading.WaitOrTimerCallback callBack, System.Object state, System.Int32 millisecondsTimeOutInterval, System.Boolean executeOnlyOnce)  // CN: mscorlib.dll -> STRIPPED in INT
System.Version :: [Method] static System.Boolean op_GreaterThanOrEqual(System.Version v1, System.Version v2)  // CN: mscorlib.dll -> STRIPPED in INT
System.Version :: [Method] static System.Boolean op_LessThanOrEqual(System.Version v1, System.Version v2)  // CN: mscorlib.dll -> STRIPPED in INT
```

**高频跨服踩坑提醒**：
- **`System.Version` 的 `>=` / `<=` 运算符**在国际服被裁剪，比较版本请用 `Version.CompareTo(...)` 或 `SdkVersion.Compare(...)`。
- **`Environment.OSVersion.Version`**（`OperatingSystem.get_Version()`）在国际服被裁剪。
- **`System.Diagnostics.Process` 与 `System.Net.NetworkInformation.NetworkInterface`** 在国际服整组被裁剪（打开外部链接请用 `UnityEngine.Application.OpenURL`）。
- **`FileStream(string, FileMode)` 与 `FileStream(string, FileMode, FileAccess)`** 在国际服被裁剪，再次印证文件读写应统一走单参数 `File.ReadAllText` / `WriteAllText` / `ReadAllBytes` / `WriteAllBytes`。

---

## 4. `netstandard 2.0`：国际服比国服**多**的 API（国际服保留，国服已裁剪）

国际服仅比国服多保留 **0 个类型**与 **1 个成员**（在国服调用会抛 `MissingMethodException`）：

```text
System.Diagnostics.Debugger :: [PropertyAccessor] static System.Boolean get_IsAttached()  // INT: mscorlib.dll -> STRIPPED in CN
```

---

相关文档：[API 兼容性总览](../API-Compatibility-Overview.md) · [`netstandard 2.0` 可用清单](netstandard20-usable.md) · [`netstandard 2.0` 裁剪清单](netstandard20-stripped.md) · [可用第三方库清单](third-party-libraries-usable.md)
