using CesiumLoader.SDK.Manifests;

[assembly: ModManifest("回合置前", "1.7.0", "CesiumLoader",
    "轮到自己回合、选择筹码、参与地图投票或筹码争夺、战斗出牌、攻击或防御、匹配成功、收到房间邀请，或开房后有人发准备消息时把游戏窗口切换到前台；配置了提示音时同时播放，窗口已在前台时不打扰。",
    Permissions = ModPermission.ReadGameState | ModPermission.FileSystem,
    SdkVersion = "4.4.0", Platforms = ModPlatform.Windows)]
