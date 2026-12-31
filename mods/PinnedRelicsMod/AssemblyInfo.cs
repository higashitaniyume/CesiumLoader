using System.Reflection;
using CesiumLoader.SDK.Manifests;

[assembly: AssemblyTitle("PinnedRelicsMod")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]
[assembly: ModManifest("关键筹码置顶", "1.5.0", "Aperfish",
    "持有指定筹码后，在左侧对应玩家信息栏指定行位（1–4，默认 2 贴昵称条上缘）横排显示筹码图标，并与手牌/CD 同号时自动避让到外层 1/4；条件型筹码未生效时显示灰色。",
    Permissions = ModPermission.ReadGameState | ModPermission.UI, SdkVersion = "2.8.6", Platforms = ModPlatform.Windows | ModPlatform.Android)]
