#pragma once

#include "runtime/il2cpp_safe.h"

namespace cesium::assets
{

// 安装 Windows 原生层 AOT 资源拦截钩子:
//   - AK.Wwise.Unity.API.dll :: AkSoundEngine.PostEvent (uint/string × 2 参/5 参 GameObject 重载)
//   - CriMw.CriWare.Assets.Runtime.dll :: CriManaPlayerExtentionForAsset.SetAsset
// 命中后通过 il2cpp_runtime_invoke 转发至 CesiumLoader.SDK.Assets.AssetGateway。
// 必须在 CesiumLoader.SDK.dll 加载完成之后、mod 入口执行之前调用。
// 任一目标未解析时只记日志并跳过对应钩子, 绝不阻断游戏启动。
bool install(const cesium_safe::il2cpp_tbl& tbl);

} // namespace cesium::assets
