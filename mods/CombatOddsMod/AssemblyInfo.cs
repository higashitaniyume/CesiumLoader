using CesiumLoader.SDK.Manifests;

// mod 元数据: 程序集级声明(权威位置, 读取时不触发类型加载, 兼容 HybridCLR)。
// 本 mod 只读对局数据 + 登记 UI; 技能 CD 会发 GetHeroInfoC2S(与打开玩家信息面板同一条只读查询),
// 不发送任何对局操作, 故只声明 ReadGameState。
[assembly: ModManifest("战斗胜率助手", "3.1.0", "CesiumLoader",
    "战斗时给出防御/闪避的被击倒概率、预计伤害与击杀率，并可选开启防御选择界面「防御」「闪避」按钮正上方的游戏原生风格概率、预计受伤与不死骰点提示（默认关闭；含【闪避反击】闪避点数加成、攻方造成伤害 Buff【拿出勇气】/【仪礼剑】/【甜点旗帜】、筹码【安全气囊】免死/【电磁炮】战后补刀/【迷幻海鲜汤】与【交错双鲤】骰面分布、森秋幻境圣剑守护/多刺与照 PVE【降神】追击伤害）；头顶显示实时攻防与悬停详情，左上角玩家头像右侧以游戏原生样式胶囊显示技能 CD（按就绪/即将就绪/冷却中分色，新回合自动刷新，支持观战实时查询，回放不查询不显示）与剩余手牌数，怪物信息条与战斗面板显示技能冷却及击败可得星币（含小偷/大盗 Buff 额外星币），梅加斯与照(PVE)技能按钮上方显示轨道轰炸/追击读数（均可调位置与字号）。只读，不发送对局操作。",
    Permissions = ModPermission.ReadGameState, SdkVersion = "4.4.0", Platforms = ModPlatform.Windows | ModPlatform.Android)]
