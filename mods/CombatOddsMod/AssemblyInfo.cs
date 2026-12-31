using CesiumLoader.SDK.Manifests;

// mod 元数据: 程序集级声明(权威位置, 读取时不触发类型加载, 兼容 HybridCLR)。
// 本 mod 只读对局数据 + 登记 UI; 技能 CD 会发 GetHeroInfoC2S(与打开玩家信息面板同一条只读查询),
// 不发送任何对局操作, 故只声明 ReadGameState。
[assembly: ModManifest("战斗胜率助手", "3.4.0", "CesiumLoader",
    "战斗时给出防御/闪避的被击倒概率、预计伤害与击杀率，并可选开启防御选择界面「防御」「闪避」按钮正上方的游戏原生风格概率、预计受伤与不死骰点提示（默认关闭；含【闪避反击】闪避点数加成、攻方造成伤害 Buff【拿出勇气】/【仪礼剑】/【甜点旗帜】、筹码【安全气囊】免死/【电磁炮】战后补刀/【迷幻海鲜汤】与【交错双鲤】骰面分布、森秋幻境圣剑守护/多刺与照 PVE【降神】追击伤害）；默认关闭以自己为中心的常显地块步数距离（复用原生测距与组件，放大镜/选点时自动避让，PC 按 F6 切换并保存配置）；棋盘上全部角色（含自己）默认复用原生怪物风格头顶信息条 UICom_AttrInfo，常显攻防（含筹码加攻与悬停明细）、血量、额外移速与自身 Buff，点击可查看 Buff 详情（也可通过 UseClassicBoardPlayerAttrs 切回经典简洁「攻 / 防」悬浮标签）；左上角玩家信息栏以分体切角战术微标显示剩余手牌数（左刃随槽位色）与主动技能冷却（按就绪/即将就绪/冷却中分色并带充能进度条，支持通过 PlayerChipsPosition 在 1–4 四个行位间切换并与置顶筹码自动错开，新回合自动刷新，支持观战实时查询，回放不查询不显示）；怪物信息条与战斗面板显示技能冷却及击败可得星币（含小偷/大盗 Buff 额外星币），梅加斯与照(PVE)技能按钮上方显示轨道轰炸/追击读数（均可调位置与字号）。只读，不发送对局操作。",
    Permissions = ModPermission.ReadGameState, SdkVersion = "4.4.0", Platforms = ModPlatform.Windows | ModPlatform.Android)]
