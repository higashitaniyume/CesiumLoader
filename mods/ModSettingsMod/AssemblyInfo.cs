using CesiumLoader.SDK.Manifests;

[assembly: ModManifest(
    "ModSettingsMod",
    "1.0.0",
    "CesiumLoader",
    "游戏内实时模组配置中心（支持热生效、分组检索、透视停靠预览与双端适配）",
    Permissions = ModPermission.ReadGameState | ModPermission.FileWrite | ModPermission.Input | ModPermission.UI,
    SdkVersion = "5.3.0",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]
