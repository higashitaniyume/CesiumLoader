using CesiumLoader.SDK.Manifests;

[assembly: ModManifest(
    "帧率解锁",
    "1.1.1",
    "CesiumLoader",
    "在游戏「设置→屏幕→帧率」列表里追加 144 / 165 / 240 / 360 / 不限帧 选项，选中后由游戏自己应用。",
    Permissions = ModPermission.None,
    SdkVersion = "4.6.3", Platforms = ModPlatform.Windows | ModPlatform.Android)]
