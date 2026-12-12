using CesiumLoader.SDK.Manifests;

[assembly: ModManifest("自动感谢", "1.4.0", "CesiumLoader",
    "队友帮助后延迟发送原版感谢短语，默认1秒、最多3秒；结算后逐个点赞其他真人玩家，默认间隔500ms。支持局内单人跳过自动点赞、屏蔽联动、跳过结束前仍掉线玩家、永久跳过名单及可选的 Esc 原生资料页入口，回放/观战不发送。",
    Permissions = ModPermission.ReadGameState | ModPermission.GameActions | ModPermission.FileWrite,
    SdkVersion = "2.8.6", Platforms = ModPlatform.Windows | ModPlatform.Android)]
