using System;
using System.Collections.Generic;
using System.Text;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;
using CesiumLoader.SDK.UserInterface;
using GameLogic;
using Tools;
using party.model;

namespace CombatOddsMod
{
    /// <summary>
    /// 战斗胜率助手 —— 在打怪投牌(FightWindow)界面实时计算并显示:
    ///   · 防御: 被击倒率
    ///   · 闪避: 被击倒率 (d6 判定, 精确)
    ///   · 我方攻击: 预计伤害(伤害分布的众数, 无唯一众数时取中位数并四舍五入) + 击杀概率
    /// 每次攻/防数值或骰点变化(BattleUpdate 去重)即重算一次, 满足"每投一张更新一次"。
    /// 攻方投出 0 点时数值不变, 由 GameEvents.BattlePhaseChanged 补一次重算。
    ///
    /// 数据来源(反编译验证): 服务器把 party.model.BattleRole 的
    ///   Atk/Def、MinAtk/MaxAtk、MinDef/MaxDef、InitAtk/InitDef、Point、Dodge、CanNotFightBack
    /// 全部下发到客户端(UI.FightWindow 就是拿这些画出"防3+1~6+1~10"的)。血量从
    /// BattlePlayerData.Property.HP.Value 读。战斗结果本身由服务器权威判定, 本 mod 只读+算, 不发指令。
    ///
    /// 显示(本阶段):
    ///   · 加载器控制台(SdkLog) —— 100% 可用, 模组作者本来就看控制台。
    ///   · UiService 覆盖层 + OnGUI 回调登记 —— 已就位; 游戏内可视化覆盖层需渲染后端,
    ///     属于下一阶段(FairyGUI 注入 / IMGUI 泵), 需进游戏迭代验证。
    ///
    /// 计算模型与限制:
    ///   · 攻击 = MinAtk..MaxAtk 的随机整数 + 一颗判定骰，防御同理使用 MinDef..MaxDef。
    ///     范围内整数暂按等概率且与判定骰独立；不能从上限推断为 N 颗 d6。
    ///   · 最终攻击锁定后直接使用 Atk；伤害基线 max(1, Atk-Def)，普通命中保底 1。
    ///     特殊 buff 在保底之后修正伤害；无特殊效果时，1 血目标选择防御必被击倒。
    ///   · 击杀率以目标选择防御为条件，不混合闪避，也不是整场获胜率。
    ///   · 闪避按单颗判定骰计算，保证闪避等特殊效果不在通用模型内。
    ///   · 已登记的受伤 buff 通过 Players.BuffsOf 读取并计入；未登记效果无法保证已覆盖。
    ///   · 旧回放拟合结果不证明本模型的范围等概率假设，当前需继续真机核对。
    /// </summary>
    public static partial class ModEntry
    {
        private static CombatOddsConfig _cfg = new CombatOddsConfig();
        private static ModContext _ctx;
        private static string _hud;              // 当前 HUD 文本(供 OnGUI/覆盖层渲染)
        private static string _lastLogged;       // 控制台去重
        private static FightOverlayController _overlay;  // FightWindow 内嵌覆盖层(真机验证)
        private static Battle _lastBattle;
        // 渊蚀印记“进入战斗即 +1”：本场首次见到的层数（进入前），随后按 +1 预期；
        // 服务器落层后层数上升时不再重复叠加。按 BattleId 隔离，战斗结束清零。
        private static long _abyssBattleId = -1;
        private static int _abyssBaselineLayers = -1;
        // 照 PVE【狐火】入战基线：同上，按 BattleId 隔离，战斗结束清零。
        private static long _foxBattleId = -1;
        private static int _foxBaselineLayers = -1;
        private static readonly Dictionary<int, CombatMath.BuffDamageEffect> _buffTable = CombatMath.DefaultBuffTable();
        private static readonly Dictionary<int, CombatMath.BuffDamageEffect> _attackerBuffTable = CombatMath.DefaultAttackerBuffTable();

        /// <summary>
        /// HUD 上"我们算的最终攻击"用蓝色 —— 与游戏自己那个白色数字区分开, 一眼能认出哪个是模组算的。
        /// (游戏原来的数字我们一个字节都不改, 所以最终就是"两个数字"并列。)
        /// </summary>
        private static readonly UnityEngine.Color FinalAtkColor = new UnityEngine.Color32(0x5A, 0xA9, 0xFF, 0xFF);

        // 主 HUD(左下角)攻击力后面的"筹码加成"追加显示。
        private static HudAtkBonusOverlay _hudBonus;
        private static SkillCooldownOverlay _skillCooldown;
        private static MonsterCooldownOverlay _monsterCooldown;
        private static MonsterKillGoldOverlay _monsterKillGold;
        private static HandCountOverlay _handCount;
        private static OfflineTeammateOverlay _offlineTeammate;
        private static MegasBombardmentOverlay _megasDamage;
        private static ZhaoPursuitOverlay _zhaoPursuit;
        private static PlayerAttrOverlay _playerAttrOverlay;
        private static TileDistanceOverlay _tileDistanceOverlay;
        private static DefenseChoiceOverlay _defenseChoice;
        private static object _atkPropBound;        // 已挂监听的 ATK 属性(用于换绑/解绑)
        private static Action<int> _atkListener;    // 保活引用, 便于 RemoveListener
        private static string _lastAtkBonusLog;     // 诊断日志去重(只在加成文本变化时打一行)
        private static readonly Dictionary<string, float> _recentDamageEvents = new Dictionary<string, float>();
        private static float _lastDamagePruneTime;
        private static readonly Dictionary<long, string> _lastAshDiagnostic = new Dictionary<long, string>();

        public static void Main()
        {
            try { MainSafe(); }
            catch (Exception ex)
            {
                SdkLog.ReportCrash("CombatOdds", "ModEntry.Main 顶层异常", ex);
                throw;
            }
        }

        private static void MainSafe()
        {
            SdkLog.Info("CombatOdds", "=== 战斗胜率助手启动 ===");
            SdkManifest.ExportSidecar();
            ModBase.Run(init: OnInit, tick: OnTick, tag: "CombatOdds");
        }

        /// <summary>
        /// 从 <c>mods\CombatOddsMod\config.json</c>(DLL 同目录)读配置, 并把默认值补齐后落盘。
        /// 这个位置正是 AstralParty.Toys「模组」页 ⚙ 配置表单读写的文件, 因此字号/位置/开关
        /// 都能在 Toys 里用勾选框/数字框/文本框直接改(改完重启游戏生效)。
        /// </summary>
        private static void LoadConfig(bool isInitial = false)
        {
            try
            {
                var c = _ctx != null ? _ctx.Config : null;
                var d = new CombatOddsConfig();   // 默认值来源
                if (c != null)
                {
                    bool configChanged = CombatOddsConfigDocs.Apply(c);
                    if (isInitial)
                    {
                        configChanged |= c.SetDefault("HandOddsFontSize", d.HandOddsFontSize);
                        configChanged |= c.SetDefault("HandOddsOffsetX", d.HandOddsOffsetX);
                        configChanged |= c.SetDefault("HandOddsOffsetY", d.HandOddsOffsetY);
                        configChanged |= c.SetDefault("ShowDefenseChoiceButtons", d.ShowDefenseChoiceButtons);
                        configChanged |= c.SetDefault("DefenseChoiceFontSize", d.DefenseChoiceFontSize);
                        configChanged |= c.SetDefault("DefenseChoiceOffsetY", d.DefenseChoiceOffsetY);
                        configChanged |= c.SetDefault("UseClassicBoardPlayerAttrs", d.UseClassicBoardPlayerAttrs);
                        configChanged |= c.SetDefault("PlayerAttrOffsetX", d.PlayerAttrOffsetX);
                        configChanged |= c.SetDefault("PlayerAttrOffsetY", d.PlayerAttrOffsetY);
                        configChanged |= c.SetDefault("PlayerAttrFontSize", d.PlayerAttrFontSize);
                        configChanged |= c.SetDefault("PlayerChipsPosition", d.PlayerChipsPosition);
                        configChanged |= c.SetDefault("AlwaysShowTileDistance", d.AlwaysShowTileDistance);
                        configChanged |= c.SetDefault("ToggleTileDistanceKey", d.ToggleTileDistanceKey);
                    }
                    _cfg.Enabled               = c.GetBool("Enabled", d.Enabled);
                    _cfg.ShowForOthers         = c.GetBool("ShowForOthers", d.ShowForOthers);
                    _cfg.ShowPreBattlePreview  = c.GetBool("ShowPreBattlePreview", d.ShowPreBattlePreview);
                    _cfg.PopupNotification     = c.GetBool("PopupNotification", d.PopupNotification);
                    _cfg.NotificationTtl       = c.GetFloat("NotificationTtl", d.NotificationTtl);
                    _cfg.DodgeKeepsBaseDefense = c.GetBool("DodgeKeepsBaseDefense", d.DodgeKeepsBaseDefense);
                    _cfg.ColorHighlight        = c.GetBool("ColorHighlight", d.ColorHighlight);
                    _cfg.ShowBuffBreakdown     = c.GetBool("ShowBuffBreakdown", d.ShowBuffBreakdown);
                    _cfg.ShowMosesDodge        = c.GetBool("ShowMosesDodge", d.ShowMosesDodge);
                    _cfg.InGameOverlay         = c.GetBool("InGameOverlay", d.InGameOverlay);
                    _cfg.HandOddsFontSize      = Math.Max(8, Math.Min(96, c.GetInt("HandOddsFontSize", d.HandOddsFontSize)));
                    _cfg.HandOddsOffsetX       = c.GetInt("HandOddsOffsetX", d.HandOddsOffsetX);
                    _cfg.HandOddsOffsetY       = c.GetInt("HandOddsOffsetY", d.HandOddsOffsetY);
                    _cfg.ShowDefenseChoiceButtons = c.GetBool("ShowDefenseChoiceButtons", d.ShowDefenseChoiceButtons);
                    _cfg.DefenseChoiceFontSize    = Math.Max(12, Math.Min(40, c.GetInt("DefenseChoiceFontSize", d.DefenseChoiceFontSize)));
                    _cfg.DefenseChoiceOffsetY     = c.GetInt("DefenseChoiceOffsetY", d.DefenseChoiceOffsetY);
                    _cfg.OverlayFontScale      = c.GetDouble("OverlayFontScale", d.OverlayFontScale);
                    _cfg.OverlayAnchor         = c.GetString("OverlayAnchor", d.OverlayAnchor);
                    _cfg.OverlayOffsetX        = c.GetDouble("OverlayOffsetX", d.OverlayOffsetX);
                    _cfg.OverlayOffsetY        = c.GetDouble("OverlayOffsetY", d.OverlayOffsetY);
                    _cfg.ShowRelicAtkBonus     = c.GetBool("ShowRelicAtkBonus", d.ShowRelicAtkBonus);
                    _cfg.ShowBoardPlayerAttrs       = c.GetBool("ShowBoardPlayerAttrs", d.ShowBoardPlayerAttrs);
                    _cfg.UseClassicBoardPlayerAttrs = c.GetBool("UseClassicBoardPlayerAttrs", d.UseClassicBoardPlayerAttrs);
                    _cfg.LabelBackground            = c.GetBool("LabelBackground", d.LabelBackground);
                    _cfg.AtkBonusIcons              = c.GetBool("AtkBonusIcons", d.AtkBonusIcons);
                    _cfg.PlayerAttrOffsetX          = c.GetDouble("PlayerAttrOffsetX", d.PlayerAttrOffsetX);
                    _cfg.PlayerAttrOffsetY          = c.GetDouble("PlayerAttrOffsetY", d.PlayerAttrOffsetY);
                    _cfg.PlayerAttrFontSize         = c.GetDouble("PlayerAttrFontSize", d.PlayerAttrFontSize);
                    _cfg.LogAtkBonusDetail     = c.GetBool("LogAtkBonusDetail", d.LogAtkBonusDetail);
                    _cfg.LogBattleOdds         = c.GetBool("LogBattleOdds", d.LogBattleOdds);
                    _cfg.ShowSkillCooldown     = c.GetBool("ShowSkillCooldown", d.ShowSkillCooldown);
                    _cfg.ShowHandCount         = c.GetBool("ShowHandCount", d.ShowHandCount);
                    _cfg.PlayerChipsPosition   = PlayerSideHudStyle.NormalizePosition(c.GetInt("PlayerChipsPosition", d.PlayerChipsPosition), d.PlayerChipsPosition);
                    _cfg.LogHandDetail         = c.GetBool("LogHandDetail", d.LogHandDetail);
                    _cfg.ShowMegasDamage       = c.GetBool("ShowMegasDamage", d.ShowMegasDamage);
                    _cfg.MegasDamageOffsetX    = c.GetDouble("MegasDamageOffsetX", d.MegasDamageOffsetX);
                    _cfg.MegasDamageOffsetY    = c.GetDouble("MegasDamageOffsetY", d.MegasDamageOffsetY);
                    _cfg.MegasDamageFontSize   = c.GetDouble("MegasDamageFontSize", d.MegasDamageFontSize);
                    _cfg.ShowZhaoPursuit       = c.GetBool("ShowZhaoPursuit", d.ShowZhaoPursuit);
                    _cfg.ZhaoPursuitOffsetX    = c.GetDouble("ZhaoPursuitOffsetX", d.ZhaoPursuitOffsetX);
                    _cfg.ZhaoPursuitOffsetY    = c.GetDouble("ZhaoPursuitOffsetY", d.ZhaoPursuitOffsetY);
                    _cfg.ZhaoPursuitFontSize   = c.GetDouble("ZhaoPursuitFontSize", d.ZhaoPursuitFontSize);
                    _cfg.ShowMonsterSkillCooldown = c.GetBool("ShowMonsterSkillCooldown", d.ShowMonsterSkillCooldown);
                    _cfg.ShowMonsterCdForAllMonsters = c.GetBool("ShowMonsterCdForAllMonsters", d.ShowMonsterCdForAllMonsters);
                    _cfg.MonsterCdOffsetX      = c.GetDouble("MonsterCdOffsetX", d.MonsterCdOffsetX);
                    _cfg.MonsterCdOffsetY      = c.GetDouble("MonsterCdOffsetY", d.MonsterCdOffsetY);
                    _cfg.ShowMonsterKillGold   = c.GetBool("ShowMonsterKillGold", d.ShowMonsterKillGold);
                    _cfg.ShowOfflineTeammate   = c.GetBool("ShowOfflineTeammate", d.ShowOfflineTeammate);
                    _cfg.AlwaysShowTileDistance = c.GetBool("AlwaysShowTileDistance", d.AlwaysShowTileDistance);
                    _cfg.ToggleTileDistanceKey = c.Has("ToggleTileDistanceKey")
                        ? TileDistancePolicy.NormalizeToggleKey(c.GetString("ToggleTileDistanceKey", d.ToggleTileDistanceKey))
                        : d.ToggleTileDistanceKey;
                    // Debug 构建(deploy-combatodds.ps1 部署的那份)默认打开 CD 明细日志, 免去改配置。
#if COMBATODDS_DEBUG_PROBES
                    _cfg.LogCdDetail       = c.GetBool("LogCdDetail", true);
#else
                    _cfg.LogCdDetail       = c.GetBool("LogCdDetail", d.LogCdDetail);
#endif

                    // 仅初始化时补齐缺失键, 避免热重载写坏外部文件。
                    // 已有配置也补: 新版本新增的显示项(如 ShowHandCount)要在 Toys 配置页里能看到。
                    if (isInitial && (!c.Has("Enabled") || !c.Has("ShowPreBattlePreview") || !c.Has("ShowHandCount") || !c.Has("LogHandDetail") ||
                        !c.Has("ShowMegasDamage") || !c.Has("MegasDamageOffsetX") ||
                        !c.Has("ShowMonsterSkillCooldown") || !c.Has("ShowMonsterCdForAllMonsters") ||
                        !c.Has("ShowMonsterKillGold") ||
                        !c.Has("ShowOfflineTeammate") ||
                        !c.Has("ShowZhaoPursuit") || !c.Has("ZhaoPursuitOffsetX")))
                    {
                        c.Set("Enabled", _cfg.Enabled);
                        c.Set("ShowForOthers", _cfg.ShowForOthers);
                        c.Set("ShowPreBattlePreview", _cfg.ShowPreBattlePreview);
                        c.Set("PopupNotification", _cfg.PopupNotification);
                        c.Set("NotificationTtl", _cfg.NotificationTtl);
                        c.Set("DodgeKeepsBaseDefense", _cfg.DodgeKeepsBaseDefense);
                        c.Set("ColorHighlight", _cfg.ColorHighlight);
                        c.Set("ShowBuffBreakdown", _cfg.ShowBuffBreakdown);
                        c.Set("ShowMosesDodge", _cfg.ShowMosesDodge);
                        c.Set("InGameOverlay", _cfg.InGameOverlay);
                        c.Set("OverlayFontScale", _cfg.OverlayFontScale);
                        c.Set("OverlayAnchor", string.IsNullOrEmpty(_cfg.OverlayAnchor) ? d.OverlayAnchor : _cfg.OverlayAnchor);
                        c.Set("OverlayOffsetX", _cfg.OverlayOffsetX);
                        c.Set("OverlayOffsetY", _cfg.OverlayOffsetY);
                        c.Set("ShowRelicAtkBonus", _cfg.ShowRelicAtkBonus);
                        c.Set("ShowBoardPlayerAttrs", _cfg.ShowBoardPlayerAttrs);
                        c.Set("UseClassicBoardPlayerAttrs", _cfg.UseClassicBoardPlayerAttrs);
                        c.Set("LabelBackground", _cfg.LabelBackground);
                        c.Set("AtkBonusIcons", _cfg.AtkBonusIcons);
                        c.Set("PlayerAttrOffsetX", _cfg.PlayerAttrOffsetX);
                        c.Set("PlayerAttrOffsetY", _cfg.PlayerAttrOffsetY);
                        c.Set("PlayerAttrFontSize", _cfg.PlayerAttrFontSize);
                        c.Set("LogAtkBonusDetail", _cfg.LogAtkBonusDetail);
                        c.Set("LogBattleOdds", _cfg.LogBattleOdds);
                        c.Set("ShowSkillCooldown", _cfg.ShowSkillCooldown);
                        c.Set("ShowHandCount", _cfg.ShowHandCount);
                        c.Set("PlayerChipsPosition", _cfg.PlayerChipsPosition);
                        c.Set("LogHandDetail", _cfg.LogHandDetail);
                        c.Set("ShowMegasDamage", _cfg.ShowMegasDamage);
                        c.Set("MegasDamageOffsetX", _cfg.MegasDamageOffsetX);
                        c.Set("MegasDamageOffsetY", _cfg.MegasDamageOffsetY);
                        c.Set("MegasDamageFontSize", _cfg.MegasDamageFontSize);
                        c.Set("ShowZhaoPursuit", _cfg.ShowZhaoPursuit);
                        c.Set("ZhaoPursuitOffsetX", _cfg.ZhaoPursuitOffsetX);
                        c.Set("ZhaoPursuitOffsetY", _cfg.ZhaoPursuitOffsetY);
                        c.Set("ZhaoPursuitFontSize", _cfg.ZhaoPursuitFontSize);
                        c.Set("ShowMonsterSkillCooldown", _cfg.ShowMonsterSkillCooldown);
                        c.Set("ShowMonsterCdForAllMonsters", _cfg.ShowMonsterCdForAllMonsters);
                        c.Set("MonsterCdOffsetX", _cfg.MonsterCdOffsetX);
                        c.Set("MonsterCdOffsetY", _cfg.MonsterCdOffsetY);
                        c.Set("ShowMonsterKillGold", _cfg.ShowMonsterKillGold);
                        c.Set("ShowOfflineTeammate", _cfg.ShowOfflineTeammate);
                        c.Set("LogCdDetail", _cfg.LogCdDetail);
                        if (!c.SaveIfDirty()) SdkLog.Warn("CombatOdds", "配置未能保存，请检查 mod 目录写入权限。");
                    }
                    else if (configChanged)
                    {
                        if (!c.SaveIfDirty()) SdkLog.Warn("CombatOdds", "配置未能保存，请检查 mod 目录写入权限。");
                    }
                }
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "读配置失败, 用默认值: " + e.Message); }

            // 覆盖层布局参数(字号/锚点/偏移) → 反射器静态字段。
            double sc = _cfg.OverlayFontScale > 0 ? _cfg.OverlayFontScale : 1.0;
            RuntimeFightOverlayReflector.BaseFontSize = System.Math.Max(12, (int)System.Math.Round(28 * sc));
            RuntimeFightOverlayReflector.Anchor = string.IsNullOrEmpty(_cfg.OverlayAnchor) ? "left-center" : _cfg.OverlayAnchor;
            RuntimeFightOverlayReflector.OffsetX = (float)_cfg.OverlayOffsetX;
            RuntimeFightOverlayReflector.OffsetY = (float)_cfg.OverlayOffsetY;
        }

        private static void OnConfigChanged()
        {
            LoadConfig(isInitial: false);
            if (!_cfg.Enabled) { StopFeatures(); return; }
            if (!_featuresStarted) StartFeatures();
            if (!_cfg.InGameOverlay) _overlay?.Hide();
            if (!_cfg.ShowPreBattlePreview && _challengePreviewActive) Clear();
            if (_skillCooldown != null)
            {
                _skillCooldown.SetEnabled(_cfg.ShowSkillCooldown);
                _skillCooldown.SetPosition(_cfg.PlayerChipsPosition);
                _skillCooldown.SetLogDetail(_cfg.LogCdDetail);
            }
            if (_monsterCooldown != null)
            {
                _monsterCooldown.SetEnabled(_cfg.ShowMonsterSkillCooldown);
                _monsterCooldown.SetShowAll(_cfg.ShowMonsterCdForAllMonsters);
                _monsterCooldown.SetOffset(_cfg.MonsterCdOffsetX, _cfg.MonsterCdOffsetY);
                _monsterCooldown.SetLogDetail(_cfg.LogCdDetail);
            }
            if (_monsterKillGold != null)
            {
                _monsterKillGold.SetEnabled(_cfg.ShowMonsterKillGold);
            }
            LabelBackdrop.Enabled = _cfg.LabelBackground;
            if (_playerAttrOverlay != null)
            {
                _playerAttrOverlay.SetMode(_cfg.ShowBoardPlayerAttrs, _cfg.UseClassicBoardPlayerAttrs,
                    _cfg.PlayerAttrFontSize, _cfg.PlayerAttrOffsetX, _cfg.PlayerAttrOffsetY,
                    refreshBackdrop: true);
            }
            if (_handCount != null)
            {
                _handCount.SetEnabled(_cfg.ShowHandCount);
                _handCount.SetPosition(_cfg.PlayerChipsPosition);
                _handCount.SetLogDetail(_cfg.LogHandDetail);
            }
            if (_offlineTeammate != null)
            {
                _offlineTeammate.SetEnabled(_cfg.ShowOfflineTeammate);
            }
            if (_tileDistanceOverlay != null)
            {
                _tileDistanceOverlay.SetEnabled(_cfg.AlwaysShowTileDistance);
                _tileDistanceOverlay.SetToggleKey(_cfg.ToggleTileDistanceKey);
            }
            if (_megasDamage != null)
            {
                _megasDamage.SetEnabled(_cfg.ShowMegasDamage);
                _megasDamage.SetLayout(_cfg.MegasDamageFontSize, _cfg.MegasDamageOffsetX, _cfg.MegasDamageOffsetY);
            }
            if (_zhaoPursuit != null)
            {
                _zhaoPursuit.SetEnabled(_cfg.ShowZhaoPursuit);
                _zhaoPursuit.SetLayout(_cfg.ZhaoPursuitFontSize, _cfg.ZhaoPursuitOffsetX, _cfg.ZhaoPursuitOffsetY);
            }
            if (_hudBonus != null)
            {
                RefreshHudAtkBonus();
            }
            if (_defenseChoice != null)
            {
                _defenseChoice.SetEnabled(_cfg.ShowDefenseChoiceButtons);
                _defenseChoice.SetStyle(_cfg.DefenseChoiceFontSize, _cfg.DefenseChoiceOffsetY, _cfg.ColorHighlight);
            }
            SdkLog.Info("CombatOdds", "配置已热重载");
        }

        private static void OnInit()
        {
            _ctx = ModRegistry.GetOrRegister(typeof(ModEntry).Assembly);
            _disposed = false;
            _configApplyPending = false;
            if (_ctx?.Config != null) _ctx.Config.Changed += OnConfigurationChanged;
            _ctx?.RegisterCleanup(Cleanup);
            LoadConfig(isInitial: true);
            if (!_cfg.Enabled)
            {
                SdkLog.Warn("CombatOdds", "配置 Enabled=false, mod 已停用");
                return;
            }
            StartFeatures();
        }

        private static void StartFeatures()
        {
            if (_featuresStarted || _disposed || _cfg == null || !_cfg.Enabled) return;
            _featuresStarted = true;
            GameEvents.BattleUpdate += OnBattleUpdate;
            GameEvents.BattlePhaseChanged += OnBattlePhaseChanged;
            GameEvents.CardUsed += OnCombatCardUsed;
            GameEvents.EffectCardUsed += OnCombatEffectCardUsed;
            GameEvents.QuickCardUsed += OnCombatQuickCardUsed;
            GameEvents.HeroAttrUpdated += OnHeroAttrUpdated;
            GameEvents.SkillUsed += OnSkillUsed;
            GameEvents.StartAutoHook();

            // FightWindow 内嵌覆盖层(FairyGUI 反射, 需进游戏目视确认位置; 失败自动降级到控制台)。
            try { _overlay = new FightOverlayController(new RuntimeFightOverlayReflector()); }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "覆盖层初始化失败(仅用控制台): " + e.Message); }

            // FightWindow 状态同步 + 确认战斗前（STEP_CHALLENGE）预估读数。
            try
            {
                _fightSync = new FightWindowSync();
                _fightSync.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "战斗窗口同步器初始化失败: " + e.Message); }

            try
            {
                _handOdds = new HandCardOddsOverlay();
                _handOdds.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "手牌概率初始化失败: " + e.Message); }

            // 防御选择阶段（step==5）在「防御」「闪避」双按钮正上方显示概率、受伤与不死骰点提示。
            try
            {
                _defenseChoice = new DefenseChoiceOverlay();
                _defenseChoice.SetEnabled(_cfg.ShowDefenseChoiceButtons);
                _defenseChoice.SetStyle(_cfg.DefenseChoiceFontSize, _cfg.DefenseChoiceOffsetY, _cfg.ColorHighlight);
                _defenseChoice.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "防御选择按钮提示初始化失败: " + e.Message); }

            // 左侧 HUD 每名玩家剩余手牌数与技能冷却微标（位置由 PlayerChipsPosition 1..4 控制，同号时优先占内层 2/3）。
            try
            {
                _handCount = new HandCountOverlay();
                _handCount.SetEnabled(_cfg.ShowHandCount);
                _handCount.SetPosition(_cfg.PlayerChipsPosition);
                _handCount.SetLogDetail(_cfg.LogHandDetail);
                _handCount.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "手牌计数覆盖层初始化失败: " + e.Message); }

            try
            {
                _skillCooldown = new SkillCooldownOverlay(_handCount);
                _skillCooldown.SetEnabled(_cfg.ShowSkillCooldown);
                _skillCooldown.SetPosition(_cfg.PlayerChipsPosition);
                _skillCooldown.SetLogDetail(_cfg.LogCdDetail);
                _skillCooldown.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "技能 CD 覆盖层初始化失败: " + e.Message); }

            // 怪物名字/信息条旁的主动技能 CD(释放时服务器校准, 之后按轮推算)。
            try
            {
                _monsterCooldown = new MonsterCooldownOverlay();
                _monsterCooldown.SetEnabled(_cfg.ShowMonsterSkillCooldown);
                _monsterCooldown.SetShowAll(_cfg.ShowMonsterCdForAllMonsters);
                _monsterCooldown.SetOffset(_cfg.MonsterCdOffsetX, _cfg.MonsterCdOffsetY);
                _monsterCooldown.SetLogDetail(_cfg.LogCdDetail);
                _monsterCooldown.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "怪物 CD 覆盖层初始化失败: " + e.Message); }

            // 棋盘怪物信息条旁的击杀星币奖励（实时含小偷/大盗 Buff 额外星币）。
            try
            {
                _monsterKillGold = new MonsterKillGoldOverlay();
                _monsterKillGold.SetEnabled(_cfg.ShowMonsterKillGold);
                _monsterKillGold.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "怪物星币覆盖层初始化失败: " + e.Message); }

            // 左侧 HUD 队友掉线提示(名字黑白 + 头像下缘「离线」小条, 保持头像彩色, 重连自动恢复)。
            try
            {
                _offlineTeammate = new OfflineTeammateOverlay();
                _offlineTeammate.SetEnabled(_cfg.ShowOfflineTeammate);
                _offlineTeammate.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "离线队友头像提示初始化失败: " + e.Message); }

            // 主 HUD 攻击力加成(星币锤/手电筒/美工刀): 在左下角攻击力右侧显示, 可悬浮看明细。
            try
            {
                _hudBonus = new HudAtkBonusOverlay();
                if (_cfg.ShowRelicAtkBonus) _hudBonus.StartHoverPolling();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "HUD 攻击力加成初始化失败(仅不显示加成): " + e.Message); }

            // 玩梅加斯时, 右下角发动技能按钮上方显示轨道轰炸理论伤害(回放同样显示)。
            try
            {
                _megasDamage = new MegasBombardmentOverlay();
                _megasDamage.SetEnabled(_cfg.ShowMegasDamage);
                _megasDamage.SetLayout(_cfg.MegasDamageFontSize, _cfg.MegasDamageOffsetX, _cfg.MegasDamageOffsetY);
                _megasDamage.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "梅加斯理论伤害覆盖层初始化失败: " + e.Message); }

            // 玩照(PVE)时, 右下角发动技能按钮上方显示降神追击攻击读数。
            try
            {
                _zhaoPursuit = new ZhaoPursuitOverlay();
                _zhaoPursuit.SetEnabled(_cfg.ShowZhaoPursuit);
                _zhaoPursuit.SetLayout(_cfg.ZhaoPursuitFontSize, _cfg.ZhaoPursuitOffsetX, _cfg.ZhaoPursuitOffsetY);
                _zhaoPursuit.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "照追击伤害覆盖层初始化失败: " + e.Message); }

            try
            {
                _playerAttrOverlay = new PlayerAttrOverlay();
                _playerAttrOverlay.SetMode(_cfg.ShowBoardPlayerAttrs, _cfg.UseClassicBoardPlayerAttrs,
                    _cfg.PlayerAttrFontSize, _cfg.PlayerAttrOffsetX, _cfg.PlayerAttrOffsetY);
                _playerAttrOverlay.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "棋盘玩家原生头顶信息条初始化失败: " + e.Message); }

            // 以自己为中心常显所有地块步数距离（默认关闭，复用原生测距算法与原生组件，PC 可按热键切换并写回配置）。
            try
            {
                _tileDistanceOverlay = new TileDistanceOverlay(OnTileDistanceToggleRequested);
                _tileDistanceOverlay.SetEnabled(_cfg.AlwaysShowTileDistance);
                _tileDistanceOverlay.SetToggleKey(_cfg.ToggleTileDistanceKey);
                _tileDistanceOverlay.Start();
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "地块距离常显覆盖层初始化失败: " + e.Message); }

            // 登记覆盖层 + OnGUI 回调(有渲染后端时会被画出; 无后端时仅登记, 不影响控制台输出)。
            if (!_uiRegistered) try
            {
                UiService.RegisterOverlay("combat-odds-hud", visible: true, owner: _ctx);
                UiService.RegisterGuiCallback(DrawHud, _ctx, "combat-odds");
                _uiRegistered = true;
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "UI 登记失败(不影响控制台输出): " + e.Message); }

            SdkLog.Info("CombatOdds", "已订阅战斗事件, 等待打怪/PK。判定骰面数=" + JudgeFaces());
        }

        private static void OnTileDistanceToggleRequested(bool enabled)
        {
            if (_disposed || _cfg == null) return;
            _cfg.AlwaysShowTileDistance = enabled;
            _tileDistanceOverlay?.SetEnabled(enabled);
            try
            {
                var c = _ctx?.Config;
                if (c != null)
                {
                    c.Set("AlwaysShowTileDistance", enabled);
                    if (!c.Save()) SdkLog.Warn("CombatOdds", "地块距离常显配置未能保存，请检查 mod 目录写入权限。");
                }
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "保存地块距离常显配置失败: " + e.Message); }
            string notice = TileDistancePolicy.ToggleNoticeText(enabled);
            SdkLog.Info("CombatOdds", notice);
            try { UiService.Notify(notice, UiNotificationLevel.Info, 1.5f, _ctx); } catch { }
        }

        private static float _lastOverlaySyncAt;
        private static void OnTick()
        {
            if (_disposed) return;
            if (_configApplyPending)
            {
                _configApplyPending = false;
                OnConfigChanged();
            }
            if (_cfg == null || !_cfg.Enabled) return;
            if (_lastBattle != null)
                RefreshSyncedCardOdds();
            RefreshHudAtkBonus();
            // 棋盘头顶攻防: 位置/数值的实时刷新已由 PlayerAttrOverlay 自己的每帧回调负责,
            // 这里每 2s 同步一次配置开关即可, 无需每秒重复赋值。
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (_playerAttrOverlay != null && now - _lastOverlaySyncAt >= 2f)
            {
                _lastOverlaySyncAt = now;
                _playerAttrOverlay.SetMode(_cfg.ShowBoardPlayerAttrs, _cfg.UseClassicBoardPlayerAttrs,
                    _cfg.PlayerAttrFontSize, _cfg.PlayerAttrOffsetX, _cfg.PlayerAttrOffsetY);
            }
        }

        // ============================== 核心: 战斗更新 ==============================

        private static string _lastSyncedCardOdds;
        private static void RefreshSyncedCardOdds()
        {
            var fight = SimpleSingletonProvider<GameLogicManager>.inst?.fight;
            var live = fight?.battleFightData;
            var last = _lastBattle;
            if (!_cfg.Enabled || fight == null || !fight.fightStatus || live == null || live.isEnd ||
                last == null || last.BattleId != live.battleId || live.attackerInfo == null || live.defenderInfo == null)
            {
                _lastSyncedCardOdds = null;
                return;
            }
            var a = live.attackerInfo;
            var d = live.defenderInfo;
            bool knownA = CardPointHelper.TryNarrowPlayedRange(a, true, out int aMin, out int aMax);
            bool knownD = CardPointHelper.TryNarrowPlayedRange(d, false, out int dMin, out int dMax);
            int dDodgeBonus = CardPointHelper.EffectiveDodgeBonus(d);
            if (!knownA && !knownD && dDodgeBonus <= 0 && _lastSyncedCardOdds == null) return;
            // 攻防/牌点不变时，防守方血量、易伤/标记（dmgAdjust）或技能 CD 相关
            // buff 单独变化时也应该重算，所以这些状态必须进重键。
            int defenderHp = HpOf(d.PlayerId);
            int attackerHp = HpOf(a.PlayerId);
            var buffKey = BuffAdjOf(d.PlayerId, CombatMath.DamageContext.NormalBattle, 0, IsMonster(d.PlayerId), HeroIdOf(a));
            string buffFp = BuffFingerprint(d.PlayerId);
            string atkBuffFp = BuffFingerprint(a.PlayerId);
            string zhaoKey = FindActiveZhao(out long zhaoId, out int zhaoAtk, out int rawFox)
                ? (zhaoId + ":" + zhaoAtk + ":" + rawFox + ":" + PanelDefOf(d.PlayerId, d.InitDef) + ":" + BuffFingerprint(zhaoId))
                : string.Empty;
            string key = live.battleId + "|" + knownA + "|" + aMin + "|" + aMax + "|" + knownD + "|" + dMin + "|" + dMax
                + "|" + a.Atk + "|" + a.Point + "|" + d.Def + "|" + a.MinAtk + "|" + a.MaxAtk
                + "|" + d.MinDef + "|" + d.MaxDef + "|" + dDodgeBonus + "|" + GameEvents.AttackerPoint
                + "|" + defenderHp + "|" + attackerHp + "|" + d.InitDef
                + "|" + buffKey.Delta + "|" + buffKey.Immune + "|" + buffKey.MaxDamagePerHit
                + "|" + EnergyOf(a.PlayerId) + "|" + EnergyOf(d.PlayerId)
                + "|" + buffFp + "|" + atkBuffFp + "|" + zhaoKey;
            if (key == _lastSyncedCardOdds) return;
            _lastSyncedCardOdds = key;
            OnBattleUpdate(new Battle { BattleId = live.battleId, Attacker = a, Defender = d, FightBack = live.fightBack });
        }

        private static int _lastOrbitalDiscardCount;
        private static int _lastOrbitalDiscardCost;

        private static void OnCombatCardUsed(long playerId, int cardId, int remain)
        {
            RefreshAfterCombatCard("BattleCard#" + cardId);
        }

        private static void OnCombatEffectCardUsed(long playerId, int cardId, int remain)
        {
            RefreshAfterCombatCard("EffectCard#" + cardId);
        }

        private static void OnCombatQuickCardUsed(long playerId, int cardId, int originalCardId)
        {
            RefreshAfterCombatCard("QuickCard#" + cardId);
        }

        private static void RefreshAfterCombatCard(string source)
        {
            try
            {
                // 有人出牌: 向服务器查询一次所有人的技能冷却(覆盖层下一次刷新时发出/更新)。
                _skillCooldown?.RequestQueryAll();
                if (_lastBattle == null) return;
                SdkLog.Info("CombatOdds", "出牌后重新计算战斗概率；来源=" + source);
                OnBattleUpdate(_lastBattle);
            }
            catch { }
        }

        private static void OnSkillUsed(long playerId, int skillId)
        {
            try
            {
                if (skillId == 12203)
                {
                    var hand = Players.HandSnapshot(playerId);
                    _lastOrbitalDiscardCount = hand.Item1;
                    _lastOrbitalDiscardCost = hand.Item2;
                    int count = CombatMath.MegasOrbitalBombardmentCount(hand.Item1);
                    int damage = CombatMath.MegasOrbitalBombardmentDamage(hand.Item1, hand.Item2);
                    int total = CombatMath.MegasOrbitalBombardmentTotalDamage(hand.Item1, hand.Item2);
                    SdkLog.Info("CombatOdds", "[技能估算] 梅加斯·轨道轰炸：弃牌 " + hand.Item1 + " 张，总费用 " + hand.Item2 +
                        "；轰炸次数 " + count + "；每次伤害 " + damage + "；理论总伤害 " + total +
                        "；随机目标为6格内怪物(由服务器决定)");
                }
                else if (skillId == 12402 || skillId == 12902 || skillId == 11403 || skillId == 12702 || skillId == 30802)
                {
                    string label = CombatMath.KnownSkillLabel(skillId);
                    SdkLog.Info("CombatOdds", "[技能识别] " + label + "；释放者=" + playerId);
                }
            }
            catch { }
        }

        private static void OnHeroAttrUpdated(party.protocol.UpdateHeroAttrS2C update)
        {
            try
            {
                if (update?.EffectDatas == null) return;
                bool touchesCd = false;
                foreach (var effect in update.EffectDatas)
                {
                    if (effect?.Cd != null) { touchesCd = true; break; }
                }
                if (touchesCd) _skillCooldown?.RequestQueryAll();
                if (update.Cause == null) return;
#if COMBATODDS_DEBUG_PROBES
                LogPhoenixProbe(update);
#endif

                // 战斗已生成提示后，攻/守双方 HP 或易伤/标记单独变化时立即重算。
                // 不用等下一次 BattleUpdate（攻防不变会被 SDK 去重），也不用等轮询。
                // 渊蚀印记等 buff 本体变更走 EffectDatas 的 Buff 槽位（无 HP），也要触发。
                bool touchesBattle = false;
                var battle = _lastBattle;
                if (battle != null && battle.Attacker != null && battle.Defender != null)
                {
                    long atkId = battle.Attacker.PlayerId;
                    long defId = battle.Defender.PlayerId;
                    long zhaoId = 0;
                    FindActiveZhao(out zhaoId, out _, out _);
                    touchesBattle = EffectsTouchBattle(update.EffectDatas, atkId, defId, zhaoId);
                }
                foreach (var effect in update.EffectDatas)
                {
                    var hp = effect?.Hp;
                    if (hp == null || hp.RealChangeHp >= 0) continue;
                    string source = update.Cause.S + "#" + update.Cause.Id;
                    string eventKey = hp.PlayerId + "|" + source + "|" + hp.RealChangeHp + "|" + hp.OriHp + "|" + hp.CurrHp;
                    float now = CesiumLoader.SDK.Engine.UnityTime.RealtimeSinceStartup;
                    if (_recentDamageEvents.TryGetValue(eventKey, out var seenAt) && now - seenAt < 0.5f) continue;
                    _recentDamageEvents[eventKey] = now;
                    if (now - _lastDamagePruneTime > 10f)
                    {
                        _lastDamagePruneTime = now;
                        var expired = new List<string>();
                        foreach (var item in _recentDamageEvents)
                            if (now - item.Value > 2f) expired.Add(item.Key);
                        foreach (var key in expired) _recentDamageEvents.Remove(key);
                    }
                    var context = CombatMath.ContextFromDamageType(hp.DamageType);
                    // Cause.Id 只在技能/召唤物语境里能对到配表 id(卡牌/事件/地图事件是另一套 id 空间)。
                    // 召唤物伤害(DamageType=召唤)也要带上, 否则魔渊触须那一下没有来源可判。
                    bool causeIsConfigId = update.Cause.S == party.protocol.CauseOrigin.Types.source.Skill
                        || context == CombatMath.DamageContext.Summon;
                    long contextCauseId = causeIsConfigId ? update.Cause.Id : 0;
                    string seaxCause = CombatMath.IsSeaxDamageCause(contextCauseId) ? "（赛克斯/魔渊触须）" : string.Empty;
                    bool targetIsMonster = IsMonster(hp.PlayerId);
                    var buffs = BuffAdjOf(hp.PlayerId, context, contextCauseId, targetIsMonster);
                    var killerBuffs = hp.Killer != 0
                        ? AttackerBuffAdjOf(hp.Killer, context)
                        : default(CombatMath.BuffAdjustment);
#if COMBATODDS_DEBUG_PROBES
                    LogAshDiagnostic(hp.PlayerId, buffs);
#endif
                    string skillLabel = update.Cause.S == party.protocol.CauseOrigin.Types.source.Skill
                        ? CombatMath.KnownSkillLabel(update.Cause.Id) : null;
                    string line = "[实际伤害] 目标 " + hp.PlayerId + " 受到 " + (-hp.RealChangeHp) +
                        " 点伤害；DamageType=" + context + "；Cause=" + source + seaxCause +
                        (skillLabel != null ? "（" + skillLabel + "）" : string.Empty) +
                        (buffs.Applied.Count > 0 ? "；已匹配修正=" + BuffTail(buffs.Applied) : string.Empty) +
                        (killerBuffs.Applied != null && killerBuffs.Applied.Count > 0 ? "；攻方增伤=" + BuffTail(killerBuffs.Applied) : string.Empty) +
                        (buffs.ContextOnly.Count > 0 ? "；其他语境提示=" + string.Join("、", buffs.ContextOnly) : string.Empty) +
                        (hp.Killer != 0 ? "；Killer=" + hp.Killer : string.Empty);
                    SdkLog.Info("CombatOdds", line);
                }
                if (touchesBattle && _lastBattle != null)
                    OnBattleUpdate(_lastBattle);
            }
            catch { }
        }

        private static bool EffectsTouchBattle(Google.Protobuf.Collections.RepeatedField<party.protocol.HeroAttrEffect> effects,
            long atkId, long defId, long zhaoId)
        {
            if (effects == null) return false;
            foreach (var effect in effects)
            {
                if (effect == null) continue;
                var hp0 = effect.Hp;
                if (hp0 != null && IsBattleUnit(hp0.PlayerId, atkId, defId, zhaoId)) return true;
                long effectPlayer = effect.PlayerId;
                if (effectPlayer != 0 && IsBattleUnit(effectPlayer, atkId, defId, zhaoId) &&
                    (effect.Buff != null || effect.Hp != null || effect.MarkNum != null || effect.EnergyNum != null))
                    return true;
                try
                {
                    var buffChange = effect.Buff;
                    if (buffChange != null && IsBattleUnit(buffChange.PlayerId, atkId, defId, zhaoId)) return true;
                    var markChange = effect.MarkNum;
                    if (markChange != null && (markChange.PlayerId == atkId || markChange.PlayerId == defId)) return true;
                    var energyChange = effect.EnergyNum;
                    if (energyChange != null && (energyChange.PlayerId == atkId || energyChange.PlayerId == defId)) return true;
                }
                catch { }
            }
            return false;
        }

        private static bool IsBattleUnit(long id, long atkId, long defId, long zhaoId)
        {
            return id == atkId || id == defId || (zhaoId != 0 && id == zhaoId);
        }


    }
}
