using CesiumLoader.SDK.Manifests;

// mod 元数据: 程序集级声明(权威位置, 读取时不触发类型加载, 兼容 HybridCLR)。
// 本 mod 只读对局数据 + 登记 UI; 技能 CD 会发 GetHeroInfoC2S(与打开玩家信息面板同一条只读查询),
// 不发送任何对局操作, 故只声明 ReadGameState。
[assembly: ModManifest("战斗胜率助手", "3.0.2", "CesiumLoader",
    "打怪投牌界面实时给出该防/该闪/该打的结论(颜色高亮)与关键数字, 支持【闪避反击】等闪避点数牌、森秋幻境新 Buff（圣剑守护/多刺等）与照 PVE【降神】追击伤害计算, 攻击方的预计伤害取伤害分布的众数(无唯一众数时取中位数并四舍五入), 棋盘上显示每个玩家实时攻防并支持悬停详情, 左上角玩家头像右侧以游戏原生胶囊显示主动技能冷却(分色区分就绪状态)与剩余手牌数, 怪物信息条与战斗面板显示主动技能冷却及击败可得星币(含小偷/大盗 Buff 额外星币), 防守方是摩西时显示【精密技巧】层数与闪避骰范围, 梅加斯与照(PVE)技能按钮上方显示理论伤害/追击读数",
    Permissions = ModPermission.ReadGameState, SdkVersion = "2.8.6", Platforms = ModPlatform.Windows | ModPlatform.Android)]
