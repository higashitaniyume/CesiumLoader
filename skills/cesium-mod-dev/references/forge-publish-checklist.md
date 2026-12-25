# CesiumLoader 模组市场（forge.hiynet.com）发布前自检清单

- **投稿与分发地址**：[https://forge.hiynet.com](https://forge.hiynet.com)
- **完整审核准则**：[https://forge.hiynet.com/guidelines](https://forge.hiynet.com/guidelines)

## P0 阻断项（必须 100% 满足）

- [ ] **构建与静态预检 0 错误**：目标框架 `netstandard2.0`，挂载 `CesiumLoader.Analyzers.dll`，`apcsm build -c Release` 与 `apcsm check --json` 均无 `CESIUM001` / `CESIUM002` / `CESIUM003` 错误。
- [ ] **零恶意行为与原生边界**：无任意 `[DllImport]` / P/Invoke，不释放未声明可执行文件，不混淆/加壳规避审查，不越权扫描或篡改模组目录外文件。
- [ ] **联网与隐私合规**：纯本地模组严禁静默联网；确需联网必须在简介明示目标域名、用途和传输数据类型，并提供关闭开关；严禁采集或外传登录凭据、Token、`account.auth`/`account.key`、`watchCode` 等敏感数据；HTTPS 使用 `UnityWebRequest`。
- [ ] **游戏公平性**：无篡改协议/伪造非法请求、无破解付费内容、无减速器或损害其他玩家正常对局体验的功能。
- [ ] **对象池与资源清理**：不破坏游戏原版 UI 父容器或对象池借还契约；所有自建原生资源（`Material`/`Texture2D`/`Mesh`/`DontDestroyOnLoad`/独立 UI/协程/事件/线程）均在切场和 `ModBase.OnUnload()` 显式销毁释放；后台线程可响应退出中断，不卡死 `il2cpp_shutdown()`。
- [ ] **敏感权限如实声明**：`[ModManifest]` 与 `<ModId>.json` 中的权限位与代码行为一致，不漏报 `GameActions`、`SpeedHack`、`ModifyGameState`、`Network`、`InterceptOutgoingRpc`。

## P1 重要质量项（强烈建议全部满足）

- [ ] **启动门与单例**：`ModBase.Run` 保留默认启动上限，访问游戏单例前检查 `.hasInstance`。
- [ ] **RPC 协作**：非 `GameEvents` 下行 RPC 使用 `RpcCallbackHub.Subscribe` / `Intercept`（无 `CESIUM006` 警告）。
- [ ] **真实时间与防误触**：现实冷却/超时统一使用 `DateTime.UtcNow`；自定义热键触发前检查 `FairyGuiHelper.IsAnyTextInputFocused()`。
- [ ] **配置热重载与中文注释**：使用 `ModConfig` + `[ModConfigDefaults]`，所有配置项提供简体中文 `zh-Hans` 说明，快捷键名以 `Key` 结尾（无 `CESIUM005` 警告），`OnConfigChanged()` 即时生效。
- [ ] **平台标注准确**：纯桌面热键/窗口功能标注 `ModPlatform.Windows`；声明支持 `android` 需具备移动端可用交互。
- [ ] **无明显主线程性能与跨局污染**：避免高频全树遍历与未缓存反射，由 `OnSceneLoaded`/`OnSceneUnloaded`/`GameEvents` 驱动跨局重置。

## 打包与提交核对

- [ ] 使用 `apcsm package -c Release -o dist --stable-alias` 生成标准分发 zip。
- [ ] 压缩包顶层目录名、`.dll` 名、`<ModId>.json` 中的 `id`、`[ModManifest]` 元数据与 `ModBase` 元属性完全一致。
- [ ] 已清理调试残余文件与无关依赖，前往 [https://forge.hiynet.com](https://forge.hiynet.com) 上传并填写清晰简介与风险/联网声明。
