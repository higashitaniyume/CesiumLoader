# SDK UI 子系统（通知 / 窗口 / 覆盖层 / OnGUI 回调）

> 相关源码：`loader/CesiumLoader.SDK/UserInterface/`（`UiService.cs`、`WidgetService.cs`、`FairyGuiHelper.cs` 等）。渲染本身交给可替换的 `IUiBackend`（IMGUI / 无渲染环境都能降级）。

## 1. 设计原则

**注册与渲染分离**：mod 只负责"登记"，SDK 负责"什么时候画、画成什么样"。
即使没有任何渲染后端（例如单元测试进程），登记信息仍然完整可见（`NotificationTotal`、
`WindowCount`、`OverlayCount` 都在涨），只是不画出来。

## 2. 通知

```csharp
UiService.Notify("加载完成", UiNotificationLevel.Success, 3f, ctx);
UiService.Notify("出了问题", UiNotificationLevel.Warning);
UiService.Notify("信息", UiNotificationLevel.Info, 2.5f);

int alive = UiService.NotificationCount;      // 当前还在显示的
long total = UiService.NotificationTotal;     // 历史累计
int cleared = UiService.ClearNotifications(ctx);   // 只清自己的; 不传 owner 清全部
```

空文本会被忽略，不会占一个通知位。

## 3. 窗口

```csharp
ModWindowInfo w = UiService.OpenWindow("my-window", "标题", ctx);
bool open  = UiService.IsWindowOpen("my-window", ctx);
bool close = UiService.CloseWindow("my-window", ctx);   // 只能关自己的(owner 不匹配则失败)
int n      = UiService.RemoveWindows(ctx);              // 批量移除自己的
```

## 4. 覆盖层

```csharp
UiService.RegisterOverlay("hud", visible: true, owner: ctx);
UiService.SetOverlayVisible("hud", false, ctx);
int removed = UiService.RemoveOverlays(ctx);
```

## 5. OnGUI 回调

```csharp
UiService.RegisterGuiCallback(() => { GUI.Label(new Rect(10, 10, 300, 20), "hello"); }, ctx, "hud");
UiService.UnregisterGuiCallback(handler);
UiService.InvokeGuiCallbacks();     // 由 SDK 的 GUI 管线调用
```

回调在 Unity 的 `OnGUI` 时机执行，**不要在回调里做重活**（每帧可能多次调用）。

## 6. 输入冲突与"是否挡住游戏"

```csharp
bool any = UiService.IsAnyWindowOrOverlayOpen();   // 有窗口/覆盖层可见
bool mod = UiService.IsAnyModUiOpen();
bool window = UiService.IsAnyWindowOpen();         // 只有打开的窗口
bool block = UiService.ShouldBlockGameInput();     // 是否应该吃掉游戏输入
```

> **输入拦截语义**：通知与 HUD/标签类覆盖层本身不接收交互，不会阻断游戏输入；仅当存在已打开的交互式 mod 窗口时 `ShouldBlockGameInput()` 才返回 `true`。

## 7. 生命周期：mod 卸载自动清理

`ModContext.Cleanup()` 会调用 `UiService.RemoveAllForMod(this)`，一次性移除该 mod 的
**窗口 + 覆盖层 + 通知 + OnGUI 回调**。这是兜底，mod 自己也在 `RegisterCleanup` 里主动关更好。

```csharp
ctx.RegisterCleanup(() => UiService.CloseWindow("my-window", ctx));
```

## 8. 诊断

```csharp
UiState s = UiService.Describe();
// s.WindowCount / s.OpenWindowCount / s.OverlayCount / s.VisibleOverlayCount
// s.NotificationCount / s.OpenWindows(列表)
UiService.ClearAll();   // 测试/重载用: 清空全部登记
```

## 9. uGUI 控件（WidgetService，可选）

`UiService` 只做状态与生命周期；需要真正往屏幕上放 Text / Slider 时用 `WidgetService`。
它用运行时反射创建 uGUI 组件（SDK 编译期只引用 `UnityEngine.CoreModule`），
解析不到 uGUI 时 `IsAvailable == false`，所有创建方法返回 `null`。

```csharp
var scope = WidgetService.CreateScope("hud");
ctx.RegisterCleanup(scope.Dispose);            // mod 卸载自动销毁

var canvas = scope.Track(WidgetService.Canvas("my-hud", sortingOrder: 1200));
var panel  = WidgetService.Panel(canvas.Rect, new Color(0f, 0f, 0f, 0.6f), rounded: true);
WidgetService.Place(panel.Rect, WidgetAnchor.TopLeft, new Vector2(16, -16), new Vector2(320, 120));

var title = WidgetService.Text(panel.Rect, "对局统计", 20, Color.white, WidgetAnchor.TopLeft);
WidgetService.Place(title.Rect, WidgetAnchor.TopLeft, new Vector2(12, -8), new Vector2(296, 28));

var bar = WidgetService.Slider(panel.Rect, 0f, 100f, 42f);
WidgetService.Place(bar.Rect, WidgetAnchor.Bottom, new Vector2(0, 12), new Vector2(296, 18));
WidgetService.EnsureEventSystem();             // Slider 拖动需要
```

| API | 说明 |
|---|---|
| `Canvas(name, sortingOrder = 1000, persist = true)` | 独立 Canvas（ScreenSpaceOverlay + CanvasScaler + GraphicRaycaster），默认跨场景保留 |
| `Panel(parent, color, rounded)` | 纯色 Image，`rounded` 使用运行时生成的九宫格贴图 |
| `Text(parent, text, size, color, anchor)` | 文本，默认 `raycastTarget = false`、自动换行 |
| `Slider(parent, min, max, value)` | 背景 + 填充，数值用 `SetValue` 修改 |
| `Badge(parent, tint, rounded)` | 带底色的 Image |
| `Button(parent, background, rounded)` | 可点击按钮（uGUI Button + Image）；文字自己 `Text` + `Stretch` 铺上去 |
| `SetOnClick(buttonRect, action)` | 绑定点击回调；缺 uGUI Button 时返回 `false`（用 `IsButtonAvailable` 先判断） |
| `Anchor` / `Stretch` / `Place` | 设置锚点 / 铺满父节点 / 贴角定位 |
| `Destroy(rt)` / `DestroyAll()` | 销毁根节点（子节点递归销毁）/ 销毁本 SDK 创建的全部 Canvas |
| `EnsureEventSystem()` | 复用已有 EventSystem，没有才创建 |

返回值是 `WidgetHandle`（`Rect` 是 CoreModule 的 `RectTransform`，`Component` 是底层 uGUI 组件）：

```csharp
title.SetText("第 3 回合");
bar.SetValue(75f);
panel.SetColor(Color.black);
panel.SetActive(false);
```

约定：

- 所有 API 自动切主线程，可以直接在 RPC 回调里调用。
- 默认不接收鼠标命中（HUD 不挡游戏点击）；需要交互时显式 `SetRaycastTarget(true)`。
- 只做最小封装：展开 / 折叠、拖拽、换行估算、配色映射等业务逻辑由 mod 自己实现。
- `WidgetScope` 记录根节点，`Dispose()` 逆序销毁；配合 `ctx.RegisterCleanup` 满足卸载清理。

## 10. FairyGUI 原生界面辅助与检视器（`FairyGuiHelper`）

游戏本体 UI 基于 FairyGUI。`CesiumLoader.SDK.UserInterface.FairyGuiHelper` 提供带离线降级隔离的 FairyGUI 访问与节点检视接口（无 Unity/FairyGUI 运行时调用不会抛异常）：

```csharp
using CesiumLoader.SDK.UserInterface;

// 1. 响应自定义快捷键前，避免玩家在聊天或搜索框打字时误触
if (FairyGuiHelper.IsAnyTextInputFocused()) return;

// 2. 按路径查找游戏原生组件（支持 [index] 下标）
var btn = FairyGuiHelper.FindByPath("BattleMain/TopRight/BtnMark");

// 3. 按候选包列表安全创建组件（包未加载时自动尝试下一项）
var inputHost = FairyGuiHelper.TryCreateFirstAvailable(
    "Setting|Setting_Com_InputField",
    "Task|Task_Com_Acquisition_AcceptInvite",
    "Chat|Chat_Com");

// 4. 检视当前打开的窗口树与鼠标悬停节点（支持 ToJson() / ToText()）
FairyGuiInspectionSnapshot tree = FairyGuiHelper.InspectTree(maxDepth: 4, maxNodes: 200, nameFilter: "Battle");
FairyGuiNodeInfo hovered = FairyGuiHelper.InspectHovered();
```

- `InspectTree` 与 `InspectHovered` 返回纯托管快照对象，可在日志转储、游戏内调试探针以及开发态 MCP UI 检视工具中直接使用。

## 11. 跨模组唤起模组设置面板（`ModSettingsBridge`，`5.3.0+`）

其他模组（如工坊模组或自定义面板）可通过 `CesiumLoader.SDK.UserInterface.ModSettingsBridge` 安全打开游戏内「模组设置」中心，无需引用 `ModSettingsMod` 程序集：

```csharp
if (ModSettingsBridge.IsAvailable)
{
    ModSettingsBridge.TryOpen("MyMod"); // 传 null 打开总览，传 ModId 直达对应模组
}
```
