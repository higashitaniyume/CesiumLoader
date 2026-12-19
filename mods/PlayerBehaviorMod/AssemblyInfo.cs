using CesiumLoader.SDK.Manifests;

[assembly: ModManifest("玩家行为统计", "1.1.1", "CesiumLoader",
    "在局内 Esc 界面与长按 Tab 悬浮窗提供玩家行为统计：支持出牌记录（含效果牌、战斗攻防牌、快速跟牌、对手战斗牌自动解析与效果预览）及本局玩家实时数据（有效/原始伤害、累计获得星币、转出/收到星币、击倒怪物与被击倒次数），支持正常对局、观战与回放。",
    Permissions = ModPermission.ReadGameState | ModPermission.FileWrite,
    SdkVersion = "4.4.0",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]
