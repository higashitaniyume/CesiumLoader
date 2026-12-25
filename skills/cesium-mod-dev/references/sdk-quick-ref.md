# CesiumLoader SDK 快速参考

## 1. 标准模组入口与生命周期（`ModBase`）

```csharp
using System;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MyMod
{
    public static class ModEntry
    {
        public static void Main()
        {
            SdkManifest.ExportSidecar();
            ModBase.Run(new MyModController(), ModHost.DefaultDelayMs, "MyMod");
        }
    }

    public static class MyModConfigDocs
    {
        [ModConfigDefaults]
        public static void Apply(ModConfig cfg)
        {
            if (cfg == null) return;
            cfg.SetDefault("enabled", true, ConfigDoc.Of(
                "总开关：关闭后停用本模组效果。",
                "總開關：關閉後停用本模組效果。",
                "Master switch: disables mod effects when off.",
                "全体スイッチ：オフにすると機能を停止します。"));
            cfg.SetDefault("toggleKey", "F8", ConfigDoc.Of(
                "开关快捷键（填 None 禁用）。"));
        }
    }

    public sealed class MyModController : ModBase
    {
        private bool _enabled = true;
        private KeyCode _toggleKey = KeyCode.F8;

        public override string Name => "示例模组";
        public override string Version => "1.0.0";
        public override string Author => "YourName";
        public override string Description => "模组简介";

        public override void OnInitialize()
        {
            LoadConfig();
            GameEvents.CardUsed += OnCardUsed;
            GameEvents.StartAutoHook();
        }

        public override void OnConfigChanged()
        {
            LoadConfig();
            // 关闭时立即清理已创建的 UI / 效果
        }

        public override void OnUpdate()
        {
            if (!_enabled || _toggleKey == KeyCode.None) return;
            if (InputService.IsKeyPressed(_toggleKey) && !FairyGuiHelper.IsAnyTextInputFocused())
            {
                UiService.Notify("快捷键已触发", UiNotificationLevel.Info, 2f);
            }
        }

        public override void OnSceneUnloaded(Scene scene)
        {
            // 跨局/切场状态重置
        }

        public override void OnUnload()
        {
            GameEvents.CardUsed -= OnCardUsed;
            // 释放所有自建资源、UI、协程与线程
        }

        private void OnCardUsed(long playerId, int cardId, int remainCount)
        {
            if (!_enabled) return;
            Log.Info($"玩家 {playerId} 出牌 {Names.Card(cardId)}，剩余 {remainCount} 张");
        }

        private void LoadConfig()
        {
            ModConfig cfg = Config;
            if (cfg == null) return;
            MyModConfigDocs.Apply(cfg);
            cfg.SaveIfDirty();
            _enabled = cfg.GetBool("enabled", true);
            string key = cfg.GetString("toggleKey", "F8");
            _toggleKey = Enum.TryParse(key, true, out KeyCode parsed) ? parsed : KeyCode.None;
        }
    }
}
```

## 2. 常用 SDK 服务速查

| 命名空间 | 核心类型 | 典型用途 |
| --- | --- | --- |
| `CesiumLoader.SDK.Mods` | `ModBase`、`ModContext`、`StartupGate` | 生命周期、`Context.Directory`、`Context.RegisterCleanup(...)` |
| `CesiumLoader.SDK.Manifests` | `[ModManifest]`、`ModPermission`、`ModPlatform` | 程序集权威元数据与平台/权限声明 |
| `CesiumLoader.SDK.Configuration` | `ModConfig`、`ConfigDoc`、`[ModConfigDefaults]`、`CesiumJson` | 热重载配置（`mods/<Id>/config.json`）、轻量 JSON 读写 |
| `CesiumLoader.SDK.Logging` | `ModBase.Log`、`SdkLog` | `Log.Info/Warn/Error/Debug/ReportCrash` |
| `CesiumLoader.SDK.IO` / 根空间 | `SdkPath`、`CesiumLoader.SDK.IO.Path` | `SdkPath.LoaderDirectory`、模组/数据目录定位 |
| `CesiumLoader.SDK.Gameplay` | `GameEvents`、`Players`、`Names`、`ConfigReads`、`GameActions` | 32 个强类型对局事件 + `RawAction`（注意在网络线程触发，UI 操作需 `MainThread.Run`） |
| `CesiumLoader.SDK.Networking` | `RpcCallbackHub`、`RpcGate` | 协作式订阅/拦截非 `GameEvents` 下行 `*S2CRPC`；上行 C2S 拦截 |
| `CesiumLoader.SDK.UserInterface` | `UiService`、`WidgetService`、`WidgetScope`、`FairyGuiHelper` | 顶部通知、独立覆盖层窗口、FairyGUI 查找/输入框焦点判断 |
| `CesiumLoader.SDK.Inputs` | `InputService` | `IsKeyPressed`、`IsKeyHeld`、`IsKeyReleased` |
| `CesiumLoader.SDK.Runtime` | `MainThread`、`RuntimeAssemblyService` | 切回主线程、`FindType` 安全反射 |
| `CesiumLoader.SDK.Scenes` / `Scheduling` | `SceneService`、`CoroutineService` | 场景事件、协程调度 |
| `CesiumLoader.SDK.Cameras` / `Engine` / `Audio` | `CameraService`、`UnityFrameRate`、`AudioService` | 相机、帧率、音频安全封装 |
| `CesiumLoader.SDK.Testing` | `GameEventSimulator`、`ReplayFrameReader` | 离线回放与协议模拟单元测试 |

## 3. 安全协作监听其他下行 RPC（`RpcCallbackHub`）

```csharp
using CesiumLoader.SDK.Networking;
using Core.Net;
using party.protocol;

// 返回 IDisposable，在 OnUnload 中 Dispose 即可解绑
IDisposable sub = RpcCallbackHub.Subscribe<RoundStartS2CRPC, RoundStartS2C>(
    (model, errId, isDispatch) =>
    {
        if (errId != 0 || model == null) return;
        /* 只读处理下行消息 */
    },
    label: "MyMod");
```

## 4. 离线模拟测试示例（`net10.0` xUnit）

```csharp
GameEventSimulator.Reset();
int rolled = 0;
GameEvents.DiceResult += (pid, point, max) => rolled = point;
GameEventSimulator.Feed(new ThrowDiceResultS2C { PlayerId = 1, Point = 6, MaxPoint = 6 });
Assert.Equal(6, rolled);
```
