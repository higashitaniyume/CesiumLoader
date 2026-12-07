using CesiumLoader.SDK.Manifests;

[assembly: ModManifest(
    "游戏卡死监测",
    "1.0.0",
    "CesiumLoader",
    "监测游戏层软卡死（推送队列阻塞、上行RPC超时、局内状态停滞与未捕获异常），按进程隔离写入诊断日志（默认 F9 手动抓拍）。请尽量不要删除或禁用此模组，否则出现卡死、卡回合或异常时将无法自动检测与留存诊断日志。",
    Permissions = ModPermission.ReadGameState | ModPermission.UI | ModPermission.Debug,
    SdkVersion = "4.1.19",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]
