using System.Reflection;
using CesiumLoader.SDK.Manifests;

[assembly: AssemblyTitle("PinnedRelicsMod")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]
[assembly: ModManifest("关键筹码置顶", "1.4.0", "Aperfish",
    "持有指定筹码后，在左侧对应玩家昵称条正上方横排显示筹码图标；条件型筹码未生效时显示灰色。",
    Permissions = ModPermission.ReadGameState | ModPermission.UI, SdkVersion = "2.8.6", Platforms = ModPlatform.Windows | ModPlatform.Android)]
