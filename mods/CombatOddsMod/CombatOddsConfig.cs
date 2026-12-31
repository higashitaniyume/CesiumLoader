namespace CombatOddsMod
{
    /// <summary>战斗胜率助手配置(configs/CombatOddsMod.json, 全部可选)。</summary>
    public class CombatOddsConfig
    {
        /// <summary>总开关。</summary>
        public bool Enabled = true;
        /// <summary>是否也为非自己的战斗显示(观战/队友打怪与防御)。默认开启, 满足"别人打怪防御也要有显示"。</summary>
        public bool ShowForOthers = true;
        /// <summary>遇到目标弹出「是否发起战斗」确认窗口时，是否提前显示模拟开战后的胜率预估（如遮挡左侧目标属性可关闭）。</summary>
        public bool ShowPreBattlePreview = true;
        /// <summary>是否弹出游戏内通知(有渲染后端时可见; 无后端时进日志)。</summary>
        public bool PopupNotification = true;
        /// <summary>通知存活秒数。</summary>
        public float NotificationTtl = 8f;
        /// <summary>闪避失败时是否仍保留基础防御(InitDef)减伤(默认否, 按承受全额攻击算, 更保守)。</summary>
        public bool DodgeKeepsBaseDefense = false;
        /// <summary>是否用颜色高亮结论与关键数字(FightWindow 覆盖层富文本; 控制台自动降级为纯文本)。</summary>
        public bool ColorHighlight = true;
        /// <summary>是否显示目标身上"受到伤害±"类 buff 明细(标记/狂暴/护盾/蓝海晴印记等), 并把它们计入伤害与击倒率。</summary>
        public bool ShowBuffBreakdown = true;
        /// <summary>玩摩西时, 把【精密技巧】层数对应的闪避最小骰点计入闪避概率, 并在战斗面板显示闪避骰范围。</summary>
        public bool ShowMosesDodge = true;
        /// <summary>是否把读数以 FairyGUI 覆盖层显示在 FightWindow 上(真机验证; 失败自动降级到控制台/通知)。</summary>
        public bool InGameOverlay = true;
        public int HandOddsFontSize = 24;
        public int HandOddsOffsetX = 0;
        public int HandOddsOffsetY = 0;
        /// <summary>防御选择阶段在「防御」「闪避」按钮正上方显示游戏原生风格的概率、预计受伤与不死骰点提示（默认关闭）。</summary>
        public bool ShowDefenseChoiceButtons = false;
        /// <summary>防御/闪避按钮上方提示卡片字号（12–40，默认 20）。</summary>
        public int DefenseChoiceFontSize = 20;
        /// <summary>防御/闪避按钮上方提示卡片垂直微调（像素，负值上移、正值下移）。</summary>
        public int DefenseChoiceOffsetY = 0;
        /// <summary>覆盖层字号缩放(1.0=默认已放大版; 想更大调 1.2~1.5, 想更小调 0.8)。</summary>
        public double OverlayFontScale = 1.0;
        /// <summary>覆盖层锚点: "left-center"(默认, 靠左竖直居中) / "top-left" / "top-center" / "top-right" / "right-center"。</summary>
        public string OverlayAnchor = "left-center";
        /// <summary>覆盖层水平微调(像素, 正=右移)。</summary>
        public double OverlayOffsetX = 0;
        /// <summary>覆盖层垂直微调(像素, 正=下移; 靠左居中时可用负值上移)。</summary>
        public double OverlayOffsetY = 0;
        /// <summary>是否在主 HUD(左下角)的攻击力后面追加显示星币锤/手电筒/美工刀带来的攻击力加成。</summary>
        public bool ShowRelicAtkBonus = true;
        /// <summary>是否在棋盘上为所有角色（含自己）显示头顶属性（默认复用原生 UICom_AttrInfo，可经 UseClassicBoardPlayerAttrs 切回经典简洁攻防标签）。</summary>
        public bool ShowBoardPlayerAttrs = true;
        /// <summary>恢复经典头顶简洁「攻 / 防」悬浮标签（默认关闭，开启后替代原生 UICom_AttrInfo 信息条，字号与偏移由 PlayerAttrFontSize/Offset 控制）。</summary>
        public bool UseClassicBoardPlayerAttrs = false;
        /// <summary>棋盘上的小标签（经典头顶攻防、怪物技能 CD）后面垫深色底，压在地图上也看得清。</summary>
        public bool LabelBackground = true;
        /// <summary>主 HUD 攻击力旁：每个加攻筹码显示一个图标、右下角写 +N（关掉则和原来一样只显示加成后的总攻击）。</summary>
        public bool AtkBonusIcons = true;
        /// <summary>经典头顶攻防标签相对角色头顶的水平微调（像素，正=右移；仅 UseClassicBoardPlayerAttrs 开启时生效）。</summary>
        public double PlayerAttrOffsetX = 0;
        /// <summary>经典头顶攻防标签相对角色头顶的垂直微调（像素，正=下移；仅 UseClassicBoardPlayerAttrs 开启时生效）。</summary>
        public double PlayerAttrOffsetY = 0;
        /// <summary>经典头顶攻防标签的字号（12–64，默认 28；仅 UseClassicBoardPlayerAttrs 开启时生效）。</summary>
        public double PlayerAttrFontSize = 28;
        /// <summary>把每次攻击的攻击力加成明细打进加载器日志(星币/治愈/星光/血量/持有筹码 + 各筹码加成), 便于与结算伤害对拍。</summary>
        public bool LogAtkBonusDetail = false;
        /// <summary>是否把每次战斗读数(多行框)写进加载器日志。默认关闭: 读数已经显示在战斗窗口面板与通知里,
        /// 排障时再打开。</summary>
        public bool LogBattleOdds = false;
        /// <summary>在左侧 HUD 所有玩家星币条正下方显示各自的主动技能剩余冷却/总冷却（切角充能微标）。</summary>
        public bool ShowSkillCooldown = true;
        /// <summary>把技能 CD 的数据与最终显示值打进日志, 便于排查显示问题。</summary>
        public bool LogCdDetail = false;
        /// <summary>在左侧 HUD 玩家星币条正下方左侧显示剩余手牌数（切角战术微标）。</summary>
        public bool ShowHandCount = true;
        /// <summary>左侧玩家剩余手牌与技能冷却面板显示位置（1=名字上方-上层，2=名字上方-贴昵称，3=名字下方-贴星币，4=名字下方-下层；默认 3）。</summary>
        public int PlayerChipsPosition = PlayerSideHudStyle.DefaultChipsPosition;
        /// <summary>把每名玩家的手牌数变化写进日志, 便于排查显示问题。</summary>
        public bool LogHandDetail = false;
        /// <summary>玩梅加斯时, 在右下角发动技能按钮上方显示轨道轰炸的理论伤害(开炮次数 × 单炮伤害); 回放中同样显示。</summary>
        public bool ShowMegasDamage = true;
        /// <summary>梅加斯理论伤害读数的水平微调(像素, 正=右移; 在技能按钮上方居中的基础上加偏移)。</summary>
        public double MegasDamageOffsetX = 0;
        /// <summary>梅加斯理论伤害读数的垂直微调(像素, 正=下移; 在技能按钮上方居中的基础上加偏移)。</summary>
        public double MegasDamageOffsetY = 0;
        /// <summary>梅加斯理论伤害读数的字号(12–48); 填 0 表示自动跟随 HUD「出牌」文字的字号。</summary>
        public double MegasDamageFontSize = 0;
        /// <summary>玩照或队友带【降神】时，计入 PVE 追击伤害并在战斗面板、手牌预览及照技能按钮上方显示追击读数。</summary>
        public bool ShowZhaoPursuit = true;
        /// <summary>照追击攻击读数相对技能按钮上方居中的水平微调(像素, 正=右移)。</summary>
        public double ZhaoPursuitOffsetX = 0;
        /// <summary>照追击攻击读数相对技能按钮上方居中的垂直微调(像素, 正=下移)。</summary>
        public double ZhaoPursuitOffsetY = 0;
        /// <summary>照追击攻击读数的字号(12–48); 填 0 表示自动跟随 HUD「出牌」文字的字号。</summary>
        public double ZhaoPursuitFontSize = 0;
        /// <summary>在棋盘怪物的名字/血量信息条旁显示其主动技能冷却(释放时取服务器值, 之后按轮推算)。</summary>
        public bool ShowMonsterSkillCooldown = true;
        /// <summary>连普通/精英怪物的战斗技能也显示(默认只显示 BOSS 与真正带主动技能的怪物, 避免把普通攻击当成技能 CD)。</summary>
        public bool ShowMonsterCdForAllMonsters = false;
        /// <summary>怪物冷却文本相对名字行右侧的水平微调(像素, 正=右移)。</summary>
        public double MonsterCdOffsetX = 0;
        /// <summary>怪物冷却文本相对名字行的垂直微调(像素, 正=下移)。</summary>
        public double MonsterCdOffsetY = 0;
        /// <summary>在棋盘怪物信息条旁与战斗面板显示击败该怪物可获得的星币数（含小偷/大盗 Buff 额外星币）。</summary>
        public bool ShowMonsterKillGold = true;
        /// <summary>玩家掉线时将左侧昵称显示为黑白并在头像下缘显示「离线」标记，重连后自动恢复（支持对局、回放与观战）。</summary>
        public bool ShowOfflineTeammate = true;
        /// <summary>是否常显以自己为中心到所有地块的步数距离（默认关闭，放大镜测距/选点提示时自动避让）。</summary>
        public bool AlwaysShowTileDistance = false;
        /// <summary>PC 端切换地块距离常显的快捷键（默认 F6，填 None 禁用）。</summary>
        public string ToggleTileDistanceKey = TileDistancePolicy.DefaultToggleKey;
    }
}
