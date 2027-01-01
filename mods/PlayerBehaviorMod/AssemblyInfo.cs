using CesiumLoader.SDK.Manifests;

[assembly: ModManifest("玩家行为统计", "1.3.0", "CesiumLoader",
    "在局内 Esc 菜单旁停靠玩家行为统计看板（支持 rewriteEscMenu / 面板按钮一键切换原生漫画风统一对局菜单，默认关闭），融合「本局数据」（有效/原始伤害占比条与 MVP、星币、转账、击怪、倒地、出牌数、步数）与「出牌记录」主从原生卡牌预览，并支持长按 Tab 悬浮窗，兼容正常对局、观战与回放。",
    Permissions = ModPermission.ReadGameState | ModPermission.FileWrite,
    SdkVersion = "4.4.0",
    Platforms = ModPlatform.Windows | ModPlatform.Android)]
