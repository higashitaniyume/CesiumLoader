using CesiumLoader.SDK.Manifests;

[assembly: ModManifest("玩家行为统计", "1.0.0", "CesiumLoader",
    "在局内 Esc 界面提供玩家行为统计面板，当前内置出牌记录（支持效果牌、战斗攻防牌、快速跟牌及对手战斗牌自动解析，支持按玩家筛选与卡牌效果预览），支持正常对局、观战与回放。",
    Permissions = ModPermission.ReadGameState,
    SdkVersion = "4.4.0",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]
