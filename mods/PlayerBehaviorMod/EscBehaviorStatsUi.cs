using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using CesiumLoader.SDK.Manifests;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 主线程 FairyGUI 适配器：将局内 Esc 界面（<c>SettingInBattleWindow</c>）原地重写为统一漫画街机风菜单，
    /// 左侧保留 100% 原版交互按钮与静音表情条，右侧提供高对比「本局数据」仪表盘与「出牌记录」主从卡牌预览。
    /// 当 <c>rewriteEscMenu</c> 为 false 时自动无损还原原版 Esc 布局并回退到侧边停靠模式。
    /// </summary>
    internal sealed class EscBehaviorStatsUi
    {
        private const string EscPanelName = "__CesiumPlayerBehavior_EscPanel";
        private const string AutoThanksEscPanelName = "__CesiumAutoThanks_EscPanel";

        private static readonly FieldInfo CachedSettingInBattleField =
            typeof(UIManager).GetField("_cachedSettingInBattle", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly string[] SlotShortLabels = { "1st", "2nd", "3rd", "4th" };

        // 午夜钴蓝 + 街机高对比色板（全数通过纯白九宫格/双层矢量呈现 100% 原色）
        private static readonly Color ShowcaseFillColor = new Color(0.105f, 0.141f, 0.220f, 0.98f); // #1B2438
        private static readonly Color ShowcaseBorderColor = new Color(0.04f, 0.055f, 0.09f, 0.98f);
        private static readonly Color ClassicShellFill = new Color(0.105f, 0.141f, 0.220f, 0.97f);
        private static readonly Color ClassicShellBorder = new Color(0.24f, 0.52f, 0.96f, 0.88f);
        private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.13f);

        private static readonly Color TitleColor = new Color(0.96f, 0.98f, 1.00f, 1.00f);
        private static readonly Color SubTextColor = new Color(0.72f, 0.80f, 0.91f, 0.96f);
        private static readonly Color MutedLabelColor = new Color(0.65f, 0.74f, 0.86f, 0.96f);
        private static readonly Color EmptyTextColor = new Color(0.72f, 0.78f, 0.88f, 0.92f);

        private static readonly Color TabActiveBg = new Color(0.64f, 0.98f, 0.23f, 1.00f);      // #A4FB3B 霓虹绿
        private static readonly Color TabActiveBorder = new Color(0.04f, 0.06f, 0.09f, 1.00f);
        private static readonly Color TabActiveText = new Color(0.06f, 0.08f, 0.13f, 1.00f);
        private static readonly Color TabInactiveBg = new Color(0.165f, 0.220f, 0.335f, 0.98f); // #2A3855
        private static readonly Color TabInactiveBorder = new Color(0.05f, 0.07f, 0.11f, 0.98f);

        private static readonly Color FilterActiveBg = new Color(0.11f, 0.65f, 0.45f, 1.00f);
        private static readonly Color FilterActiveBorder = new Color(0.04f, 0.06f, 0.09f, 1.00f);
        private static readonly Color FilterIdleBg = new Color(0.155f, 0.205f, 0.315f, 0.98f);
        private static readonly Color FilterIdleBorder = new Color(0.05f, 0.07f, 0.11f, 0.98f);

        private static readonly Color SortBlueBg = new Color(0.20f, 0.42f, 1.00f, 1.00f);
        private static readonly Color SortGoldBg = new Color(1.00f, 0.78f, 0.16f, 1.00f);
        private static readonly Color SortDarkText = new Color(0.07f, 0.09f, 0.14f, 1.00f);

        private static readonly Color KpiCardFill = new Color(0.137f, 0.184f, 0.286f, 0.98f);    // #232F49
        private static readonly Color KpiCardBorder = new Color(0.04f, 0.055f, 0.09f, 0.98f);

        private static readonly Color CardBgOther = new Color(0.137f, 0.184f, 0.290f, 0.98f);    // #232F4A
        private static readonly Color CardBgSelf = new Color(0.141f, 0.247f, 0.431f, 0.98f);     // #243F6E
        private static readonly Color CardBorderOther = new Color(0.04f, 0.055f, 0.09f, 0.98f);
        private static readonly Color CardBorderSelf = new Color(0.30f, 0.64f, 1.00f, 0.98f);
        private static readonly Color MetricTileBg = new Color(0.086f, 0.118f, 0.192f, 0.98f);   // #161E31
        private static readonly Color MetricTileBorder = new Color(0.26f, 0.35f, 0.52f, 0.55f);
        private static readonly Color BarTrackColor = new Color(0.07f, 0.10f, 0.165f, 0.98f);
        private static readonly Color BarTrackBorder = new Color(0.20f, 0.28f, 0.42f, 0.70f);
        private static readonly Color LivePillBg = new Color(0.086f, 0.118f, 0.192f, 0.98f);
        private static readonly Color LivePillDeadBg = new Color(0.42f, 0.11f, 0.17f, 0.98f);

        private static readonly Color StickerBgAlive = new Color(0.98f, 0.965f, 0.933f, 1.00f);  // #FAF6EE 暖白贴纸底
        private static readonly Color StickerBgDead = new Color(0.76f, 0.80f, 0.86f, 1.00f);     // 浅灰底保留轮廓可辨
        private static readonly Color CardThumbBgColor = new Color(0.08f, 0.10f, 0.16f, 0.98f);

        private static readonly Color RowBgColor = new Color(0.133f, 0.180f, 0.278f, 0.96f);     // #222E47
        private static readonly Color RowSelectedBgColor = new Color(0.145f, 0.247f, 0.427f, 0.98f);
        private static readonly Color RowSelectedBorderColor = new Color(0.36f, 0.72f, 1.00f, 0.98f);
        private static readonly Color RowBorderColor = new Color(0.045f, 0.065f, 0.10f, 0.95f);
        private static readonly Color RoundBadgeBg = new Color(0.10f, 0.14f, 0.23f, 0.98f);

        private static readonly Color SelfBadgeBg = new Color(0.64f, 0.98f, 0.23f, 1.00f);
        private static readonly Color MvpBadgeBg = new Color(1.00f, 0.76f, 0.16f, 1.00f);
        private static readonly Color DeadBadgeBg = new Color(0.88f, 0.24f, 0.32f, 1.00f);

        private static readonly Color ProfileBtnBg = new Color(0.153f, 0.345f, 0.659f, 1.00f);
        private static readonly Color LikeOnBg = new Color(0.110f, 0.620f, 0.400f, 1.00f);
        private static readonly Color LikeSkipBg = new Color(0.760f, 0.200f, 0.260f, 1.00f);
        private static readonly Color LikeMutedBg = new Color(0.680f, 0.450f, 0.120f, 1.00f);
        private static readonly Color LikeBlacklistBg = new Color(0.360f, 0.310f, 0.480f, 1.00f);
        private static readonly Color LikeOfflineBg = new Color(0.460f, 0.250f, 0.300f, 1.00f);
        private static readonly Color RestoreHubBtnBg = new Color(0.130f, 0.560f, 0.400f, 1.00f);

        private static readonly Color DetailBoxBg = new Color(0.098f, 0.137f, 0.220f, 0.98f);    // #192338
        private static readonly Color DetailBoxBorder = new Color(0.04f, 0.055f, 0.09f, 0.98f);
        private static readonly Color DetailSpotlightBg = new Color(0.065f, 0.092f, 0.155f, 0.98f);
        private static readonly Color ScrollTrackColor = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color ScrollThumbColor = new Color(0.48f, 0.68f, 0.95f, 0.85f);

        // 出牌类别胶囊色
        private static readonly Color KindEffectBg = new Color(0.12f, 0.56f, 0.37f, 0.98f);
        private static readonly Color KindAttackBg = new Color(0.78f, 0.22f, 0.27f, 0.98f);
        private static readonly Color KindDefendBg = new Color(0.19f, 0.45f, 0.82f, 0.98f);
        private static readonly Color KindBattleBg = new Color(0.50f, 0.30f, 0.72f, 0.98f);
        private static readonly Color KindQuickBg = new Color(0.78f, 0.46f, 0.14f, 0.98f);
        private static readonly Color KindSkillBg = new Color(0.72f, 0.54f, 0.14f, 0.98f);

        // 卡牌类型文字色
        private static readonly Color CardAttackTextColor = new Color(1.00f, 0.56f, 0.56f, 1f);
        private static readonly Color CardDefendTextColor = new Color(0.52f, 0.82f, 1.00f, 1f);
        private static readonly Color CardEffectTextColor = new Color(0.52f, 0.96f, 0.70f, 1f);
        private static readonly Color CardCounterTextColor = new Color(1.00f, 0.78f, 0.46f, 1f);
        private static readonly Color CardSpecialTextColor = new Color(0.88f, 0.72f, 1.00f, 1f);
        private static readonly Color CardSkillTextColor = new Color(1.00f, 0.86f, 0.46f, 1f);
        private static readonly Color CardUnknownTextColor = new Color(0.78f, 0.82f, 0.90f, 0.94f);

        // 本局数据指标高亮色
        private static readonly Color StatDamageColor = new Color(1.00f, 0.56f, 0.40f, 1f);
        private static readonly Color StatGoldColor = new Color(1.00f, 0.84f, 0.28f, 1f);
        private static readonly Color StatTransferColor = new Color(0.38f, 0.92f, 0.98f, 1f);
        private static readonly Color StatKillColor = new Color(0.35f, 0.94f, 0.60f, 1f);
        private static readonly Color StatDeathActiveColor = new Color(1.00f, 0.46f, 0.52f, 1f);
        private static readonly Color StatDeathZeroColor = new Color(0.68f, 0.75f, 0.86f, 0.92f);
        private static readonly Color StatCardsColor = new Color(0.78f, 0.62f, 1.00f, 1f);
        private static readonly Color StatStepsColor = new Color(0.42f, 0.78f, 1.00f, 1f);

        private static readonly float[] PanelRadius = { 10f, 10f, 10f, 10f };
        private static readonly float[] BoxRadius = { 8f, 8f, 8f, 8f };
        private static readonly float[] PillRadius = { 6f, 6f, 6f, 6f };
        private static readonly float[] BadgeRadius = { 4f, 4f, 4f, 4f };
        private static readonly float[] GlossRadius = { 3f, 3f, 1f, 1f };

        private const float PanelPadX = 14f;
        private const float ClassicHeaderHeight = 42f;
        private const float TabBarHeight = 40f;
        private const float KpiStripHeight = 56f;
        private const float FilterChipHeight = 30f;
        private const float FilterChipGapX = 6f;
        private const float FilterChipGapY = 6f;
        private const float RowHeight = 64f;
        private const float RowGap = 6f;
        private const float CompactDetailBoxHeight = 90f;
        private const float FooterHeight = 24f;
        private const float ScrollBarWidth = 6f;
        private const int RowPoolSize = 12;
        private const float DragThresholdPixels = 8f;

        private sealed class PlayerEntry
        {
            internal long PlayerId;
            internal int Slot;
            internal bool IsSelf;
            internal bool IsSelfAccount;
            internal bool IsBot;
            internal bool IsMuted;
            internal bool IsOffline;
            internal int LikeSkipReasonCode;
            internal BattlePlayerData RawData;
            internal string Nick;
            internal string AvatarUrl;
            internal int LiveHp;
            internal int LiveMaxHp;
            internal int LiveLevel;
            internal bool HasLiveHp;
        }

        private sealed class KpiItemVisual
        {
            internal NativeUiKit.ComicBox Card;
            internal GGraph TopAccent;
            internal GImage Icon;
            internal GTextField Label;
            internal GTextField Value;
        }

        private sealed class MetricTileVisual
        {
            internal GComponent Root;
            internal GGraph Border;
            internal GGraph Bg;
            internal GImage Icon;
            internal GTextField Label;
            internal GTextField Value;
            internal float LastW;
            internal float LastH;
            internal bool LastLeader;
        }

        private sealed class StatsCardVisual
        {
            internal GComponent Root;
            internal NativeUiKit.ComicBox Frame;
            internal GGraph SlotAccentBar;
            internal GGraph AvatarOuter;
            internal GGraph AvatarStickerBg;
            internal TextureLoader Avatar;
            internal GGraph AvatarKoBg;
            internal GTextField AvatarKoText;

            internal GGraph SlotPillBg;
            internal GTextField SlotLabel;
            internal GTextField NameText;
            internal GGraph SelfBadgeBg;
            internal GTextField SelfBadgeText;
            internal GGraph StatusBadgeBg;
            internal GTextField StatusBadgeText;

            internal GGraph HpPillBg;
            internal GTextField HpPillText;
            internal GGraph LvPillBg;
            internal GTextField LvPillText;

            internal GImage DamageIcon;
            internal GTextField DamageLabel;
            internal GTextField DamageEffValue;
            internal GTextField DamageRawText;
            internal GGraph MvpBadgeBg;
            internal GTextField MvpBadgeText;
            internal GTextField SharePercentText;
            internal GGraph BarTrackBorder;
            internal GGraph BarTrack;
            internal GGraph BarFill;
            internal GGraph BarGloss;

            internal NativeUiKit.NativePillButton LikeBtn;
            internal NativeUiKit.NativePillButton ProfileBtn;
            internal long BoundLikePlayerId;
            internal string BoundNick;
            internal BattlePlayerData BoundProfileData;

            internal MetricTileVisual[] Tiles;

            internal string LastAvatarUrl;
            internal float LastWidth;
            internal float LastHeight;
            internal bool LastIsSelf;
            internal bool LastDead;
            internal int LastSlot = -1;
            internal int LastTileCols = -1;
        }

        private sealed class RecordRowVisual
        {
            internal GComponent Root;
            internal GGraph Border;
            internal GGraph Bg;
            internal GGraph SlotStrip;
            internal GGraph RoundBg;
            internal GTextField RoundText;
            internal GGraph AvatarStickerBg;
            internal TextureLoader Avatar;
            internal GGraph CardBg;
            internal TextureLoader CardThumb;
            internal GLoader CardTypeBadge;
            internal GTextField CardFallbackGlyph;
            internal GTextField PlayerNameText;
            internal GGraph KindBg;
            internal GTextField KindText;
            internal GTextField CardNameText;
            internal GTextField DetailText;

            internal long BoundSequence;
            internal string LastAvatarUrl;
            internal string LastCardUrl;
            internal string LastTypeBadgeUrl;
            internal float LastWidth;
            internal bool LastSelected;
            internal int LastKindStyle = int.MinValue;
            internal int LastSlot = -1;
        }

        private readonly EscNativeLayoutController _nativeEsc = new EscNativeLayoutController();
        private readonly InBattleFriendOverlay _friendOverlay = new InBattleFriendOverlay();
        private readonly AutoThanksBridge _autoThanks = new AutoThanksBridge();

        private readonly List<PlayerEntry> _players = new List<PlayerEntry>(8);
        private readonly Dictionary<long, PlayerEntry> _playerLookup = new Dictionary<long, PlayerEntry>(8);
        private readonly Dictionary<long, PlayerCardSummary> _summaries = new Dictionary<long, PlayerCardSummary>(8);
        private readonly List<CardPlayRecord> _filtered = new List<CardPlayRecord>(64);
        private readonly List<NativeUiKit.NativePillButton> _tabButtons = new List<NativeUiKit.NativePillButton>(2);
        private readonly List<NativeUiKit.NativePillButton> _filterChips = new List<NativeUiKit.NativePillButton>(8);
        private readonly List<RecordRowVisual> _rowPool = new List<RecordRowVisual>(RowPoolSize);
        private readonly List<StatsCardVisual> _statsCards = new List<StatsCardVisual>(8);
        private readonly List<PlayerEntry> _orderedStatsPlayers = new List<PlayerEntry>(8);

        private UISettingInBattleWindow _escParent;
        private UIManager _lastUiManager;
        private SettingInBattleWindow _lastSettingWin;
        private Action<string> _lastOnInfo;
        private Action<bool> _lastOnToggleRewrite;
        private bool _profileRequestPending;
        private DateTime _profileRequestExpireUtc = DateTime.MinValue;
        private GameLogicManager _lastGm;
        private CardPlayHistoryStore _lastStore;
        private MatchPlayerStatsStore _lastStatsStore;
        private PlayerBehaviorConfig _lastConfig;

        private GComponent _escPanel;
        private NativeUiKit.ComicBox _shellBox;
        private GGraph _classicHeaderDrag;
        private GTextField _classicTitleText;
        private NativeUiKit.NativePillButton _classicRestoreHubBtn;
        private GGraph _headerDivider;
        private GComponent _tabBar;
        private NativeUiKit.NativePillButton _sortButton;

        // 本局数据页签容器
        private GComponent _statsContainer;
        private GComponent _kpiStripHost;
        private KpiItemVisual[] _kpiItems;
        private GComponent _statsCardsHost;
        private GTextField _statsEmptyText;

        // 出牌记录页签容器
        private GComponent _filterBar;
        private GComponent _listViewport;
        private GGraph _listHitArea;
        private GTextField _emptyText;
        private GGraph _scrollTrack;
        private GGraph _scrollThumb;

        // 详情预览（宽屏为右侧 UICom_Card 主从预览；窄屏为底部说明框）
        private GComponent _detailBox;
        private NativeUiKit.ComicBox _detailFrame;
        private GGraph _detailSpotlight;
        private GGraph _detailDivider;
        private GComponent _previewCardHost;
        private UICom_Card _previewCard;
        private bool _previewCardTried;
        private GTextField _detailTitle;
        private GTextField _detailMeta;
        private GTextField _detailBody;
        private GTextField _detailPlaceholder;

        private GTextField _footerStatus;
        private NativeUiKit.NativePillButton _pageUpBtn;
        private NativeUiKit.NativePillButton _pageDownBtn;

        private float _panelWidth;
        private float _panelHeight;
        private bool _isUnifiedMode;
        private bool _isWideShowcase;
        private int _statsTileCols = 6;
        private bool _kpiCompact;
        private float _filterBarHeight = FilterChipHeight;
        private float _viewportWidth;
        private float _viewportHeight;
        private float _viewportY;
        private string _fontName;
        private bool _mountLogged;

        private BehaviorTabId _activeTab = BehaviorTabId.MatchStats;
        private CardHistoryFilter _filter = CardHistoryFilter.OthersOnly;
        private bool _filterUserOverridden;
        private bool _newestFirst = true;
        private bool _sortUserOverridden;
        private long _selectedSequence;
        private long _lastPreviewCardSeq = -1;
        private float _scrollY;
        private float _maxScrollY;

        private long _lastRenderedVersion = -1;
        private long _lastStatsVersion = -1;
        private bool _lastIncludeSkills;
        private long _lastSelfId = long.MinValue;
        private LanguageType _lastLanguage = (LanguageType)(-1);
        private string _lastPlayersSignature;
        private bool _uiDirty = true;

        // 触摸/鼠标拖拽滚动状态（列表区域）
        private bool _pointerDown;
        private bool _dragging;
        private float _dragStartStageY;
        private float _dragStartScrollY;
        private bool _stageMoveHooked;
        private EventCallback1 _stageMoveCb;
        private EventCallback1 _stageEndCb;

        // 经典模式标题栏拖动窗口位置状态
        private bool _hasUserPosition;
        private float _userPosX;
        private float _userPosY;
        private bool _panelDragging;
        private bool _panelMoved;
        private float _panelDragStartLocalX;
        private float _panelDragStartLocalY;
        private float _panelDragStartPanelX;
        private float _panelDragStartPanelY;
        private long _lastTitleTapUtcTicks;
        private bool _panelDragHooked;
        private EventCallback1 _panelDragMoveCb;
        private EventCallback1 _panelDragEndCb;

        internal bool IsShowing
        {
            get { return _escPanel != null && !_escPanel.isDisposed && _escPanel.visible; }
        }

        internal bool IsFriendOverlayOpen
        {
            get { return _friendOverlay.IsOpen; }
        }

        internal bool IsEscWindowShowing(UIManager uiManager)
        {
            SettingInBattleWindow win = GetCachedWindow(uiManager);
            if (win == null || !win.isShowing) return false;
            UISettingInBattleWindow ui = win.contentPane as UISettingInBattleWindow;
            return ui != null && ui.onStage;
        }

        internal void ResetSessionState(PlayerBehaviorConfig config)
        {
            _filterUserOverridden = false;
            _sortUserOverridden = false;
            _activeTab = BehaviorTabId.MatchStats;
            ApplyConfigDefaults(config);
            _selectedSequence = 0;
            _lastPreviewCardSeq = -1;
            _scrollY = 0f;
            _maxScrollY = 0f;
            _lastRenderedVersion = -1;
            _lastStatsVersion = -1;
            _lastLanguage = (LanguageType)(-1);
            _lastPlayersSignature = null;
            _uiDirty = true;
        }

        internal void ApplyConfigDefaults(PlayerBehaviorConfig config)
        {
            if (config == null) return;
            if (!_filterUserOverridden)
            {
                _filter = config.DefaultIncludeSelf ? CardHistoryFilter.All : CardHistoryFilter.OthersOnly;
            }
            if (!_sortUserOverridden)
            {
                _newestFirst = config.NewestFirst;
            }
            _uiDirty = true;
        }

        internal void Tick(
            GameLogicManager gm,
            UIManager uiManager,
            long selfPlayerId,
            int currentRound,
            CardPlayHistoryStore store,
            MatchPlayerStatsStore statsStore,
            PlayerBehaviorConfig config,
            Action<string> onInfo,
            Action<bool> onToggleRewriteEsc)
        {
            if (gm == null || uiManager == null || store == null || statsStore == null || config == null || !config.Enabled)
            {
                _friendOverlay.Close();
                _nativeEsc.Restore();
                HideEscPanel();
                return;
            }

            RoomInfo roomInfo = gm.room?.curRoomInfo;
            if (roomInfo != null && roomInfo.IsNovice())
            {
                _friendOverlay.Close();
                _nativeEsc.Restore();
                HideEscPanel();
                return;
            }

            SettingInBattleWindow settingWin = GetCachedWindow(uiManager);
            UISettingInBattleWindow ui = settingWin != null && settingWin.isShowing
                ? settingWin.contentPane as UISettingInBattleWindow
                : null;

            if (ui == null || !ui.onStage)
            {
                _friendOverlay.Close();
                HideEscPanel();
                return;
            }

            bool isWatcher = ui.playerType != null && ui.playerType.selectedIndex != 0;
            bool isReplay = IsReplaySession(gm);
            long effectiveSelfId = isWatcher ? 0 : selfPlayerId;
            if (isWatcher && !_filterUserOverridden && _filter.Mode == CardHistoryFilterMode.OthersOnly)
            {
                _filter = CardHistoryFilter.All;
            }

            EnsureEscPanel(ui);
            if (_escPanel == null) return;

            if (_profileRequestPending && DateTime.UtcNow >= _profileRequestExpireUtc)
            {
                _profileRequestPending = false;
            }

            _lastGm = gm;
            _lastUiManager = uiManager;
            _lastSettingWin = settingWin;
            _lastOnInfo = onInfo;
            _lastOnToggleRewrite = onToggleRewriteEsc;
            _lastStore = store;
            _lastStatsStore = statsStore;
            _lastConfig = config;
            _fontName = ResolveFont(ui.txt_Tip);
            bool queryAutoLike = config.RewriteEscMenu && !isWatcher && !isReplay && _autoThanks.IsEscAutoLikeActive();
            CollectPlayers(gm, effectiveSelfId, selfPlayerId, queryAutoLike);

            bool unifiedMode = config.RewriteEscMenu;
            PanelRect panelRect;
            bool wideShowcase;
            int statsTileCols;

            if (unifiedMode)
            {
                GObject autoThanks = ui.GetChild(AutoThanksEscPanelName);
                bool atVisible = autoThanks != null && autoThanks.visible && autoThanks.width > 1f;
                float atWidth = atVisible ? autoThanks.width : 0f;

                EscHubLayout hub = EscPanelLayout.ComputeUnifiedEscHubLayout(ui.width, ui.height, atVisible, atWidth);
                ResolveModeBadge(gm, isWatcher, isReplay, out string modeLabel, out string modeKind);
                ComputeQuickTotals(statsStore, out int teamDmg, out int totalCards);

                string keyLabel = config != null && !string.IsNullOrEmpty(config.StatsHoldKeyName)
                    ? config.StatsHoldKeyName
                    : PlayerBehaviorConfig.DefaultStatsHoldKeyName;
                string summaryBody = string.Format(Text(UiTextKey.RailSummaryBodyFmt), Math.Max(0, currentRound), teamDmg, totalCards);
                string hotkeyHint = (config != null && config.EnableStatsOverlay && !string.Equals(keyLabel, "None", StringComparison.OrdinalIgnoreCase))
                    ? string.Format(Text(UiTextKey.RailHotkeyHintFmt), keyLabel)
                    : Text(UiTextKey.RailHotkeyEscOnly);

                _nativeEsc.Apply(
                    ui,
                    hub,
                    isWatcher,
                    isReplay,
                    currentRound,
                    modeLabel,
                    modeKind,
                    Text(UiTextKey.HubHeaderTitle),
                    Text(UiTextKey.RailActionsCaption),
                    Text(UiTextKey.BtnFriends),
                    () => _friendOverlay.Open(uiManager, settingWin, onInfo),
                    Text(UiTextKey.BtnUseClassicEsc),
                    onToggleRewriteEsc != null ? (Action)(() => onToggleRewriteEsc(false)) : null,
                    Text(UiTextKey.RailSummaryTitle),
                    summaryBody,
                    hotkeyHint,
                    _fontName);

                panelRect = hub.Showcase;
                wideShowcase = hub.IsWideShowcase;
                statsTileCols = hub.StatsTileColumns;
            }
            else
            {
                _friendOverlay.Close();
                _nativeEsc.Restore();
                panelRect = ComputeClassicPanelRect(ui, isWatcher);
                wideShowcase = false;
                statsTileCols = 3;
            }

            _friendOverlay.Tick(uiManager, settingWin);

            bool modeChanged = _isUnifiedMode != unifiedMode || _isWideShowcase != wideShowcase || _statsTileCols != statsTileCols;
            bool sizeChanged = Math.Abs(_panelWidth - panelRect.Width) > 0.5f || Math.Abs(_panelHeight - panelRect.Height) > 0.5f;
            if (modeChanged || sizeChanged)
            {
                _isUnifiedMode = unifiedMode;
                _isWideShowcase = wideShowcase;
                _statsTileCols = statsTileCols;
                ResizePanelFrame(panelRect.Width, panelRect.Height);
                _uiDirty = true;
            }

            if (unifiedMode)
            {
                _escPanel.SetXY(panelRect.X, panelRect.Y);
            }
            else if (_hasUserPosition)
            {
                PanelRect clamped = EscPanelLayout.ClampPanelPosition(_userPosX, _userPosY, _panelWidth, _panelHeight, ui.width, ui.height);
                _userPosX = clamped.X;
                _userPosY = clamped.Y;
                _escPanel.SetXY(_userPosX, _userPosY);
            }
            else
            {
                _escPanel.SetXY(panelRect.X, panelRect.Y);
            }

            long storeVersion = store.Version;
            long statsVersion = statsStore.Version;
            LanguageType currentLanguage = ResolveLanguage();
            if (_uiDirty ||
                storeVersion != _lastRenderedVersion ||
                statsVersion != _lastStatsVersion ||
                _lastIncludeSkills != config.IncludeSkills ||
                _lastSelfId != effectiveSelfId ||
                _lastLanguage != currentLanguage)
            {
                _lastRenderedVersion = storeVersion;
                _lastStatsVersion = statsVersion;
                _lastIncludeSkills = config.IncludeSkills;
                _lastSelfId = effectiveSelfId;
                _lastLanguage = currentLanguage;
                _uiDirty = false;
                RefreshContent(store, statsStore, effectiveSelfId, config.IncludeSkills);
            }

            _escPanel.visible = true;
            _escPanel.touchable = ui.touchableChildes;
            if (_escPanel.parent == ui && ui.GetChildIndex(_escPanel) != ui.numChildren - 1)
            {
                ui.SetChildIndex(_escPanel, ui.numChildren - 1);
            }

            if (!_mountLogged)
            {
                _mountLogged = true;
                onInfo?.Invoke("已挂载 Esc 玩家行为统计面板：重写模式=" + unifiedMode +
                    "，位置=(" + (int)_escPanel.x + "," + (int)_escPanel.y +
                    ")，尺寸=(" + (int)_panelWidth + "x" + (int)_panelHeight +
                    ")，宽屏预览=" + wideShowcase + "，观战=" + isWatcher + "，回放=" + isReplay);
            }
        }

        internal void Reset()
        {
            _friendOverlay.Reset();
            _nativeEsc.Restore();
            DisposeEscPanel();
            _lastUiManager = null;
            _lastSettingWin = null;
            _lastOnInfo = null;
            _lastOnToggleRewrite = null;
            _profileRequestPending = false;
            _profileRequestExpireUtc = DateTime.MinValue;
            _players.Clear();
            _playerLookup.Clear();
            _summaries.Clear();
            _filtered.Clear();
            _selectedSequence = 0;
            _lastPreviewCardSeq = -1;
            _scrollY = 0f;
            _maxScrollY = 0f;
            _lastRenderedVersion = -1;
            _lastStatsVersion = -1;
            _lastLanguage = (LanguageType)(-1);
            _lastPlayersSignature = null;
            _uiDirty = true;
        }

        // =====================================================================
        // 面板构建与几何布局
        // =====================================================================

        private void EnsureEscPanel(UISettingInBattleWindow ui)
        {
            if (ReferenceEquals(_escParent, ui) && _escPanel != null && !_escPanel.isDisposed)
                return;

            DisposeEscPanel();
            GObject stale = ui.GetChild(EscPanelName);
            if (stale != null)
            {
                ui.RemoveChild(stale, true);
            }

            _escParent = ui;
            _escPanel = new GComponent { name = EscPanelName, visible = false, touchable = true };

            _shellBox = new NativeUiKit.ComicBox(touchable: true);
            _shellBox.SetRadius(PanelRadius);
            _escPanel.AddChild(_shellBox.Root);

            _classicHeaderDrag = new GGraph { touchable = true };
            _classicHeaderDrag.onTouchBegin.Add(OnTitleTouchBegin);
            _escPanel.AddChild(_classicHeaderDrag);

            _classicTitleText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _escPanel.AddChild(_classicTitleText);

            _classicRestoreHubBtn = new NativeUiKit.NativePillButton();
            _classicRestoreHubBtn.Root.visible = false;
            _classicRestoreHubBtn.Root.onTouchBegin.Set((EventContext ctx) => ctx.StopPropagation());
            _classicRestoreHubBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                NativeUiKit.PlayButtonClickSound();
                _lastOnToggleRewrite?.Invoke(true);
            });
            _escPanel.AddChild(_classicRestoreHubBtn.Root);

            _headerDivider = new GGraph { touchable = false };
            _escPanel.AddChild(_headerDivider);

            _tabBar = new GComponent { touchable = true };
            _escPanel.AddChild(_tabBar);

            _sortButton = new NativeUiKit.NativePillButton();
            _sortButton.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                NativeUiKit.PlayButtonClickSound();
                _sortUserOverridden = true;
                _newestFirst = !_newestFirst;
                _scrollY = 0f;
                _uiDirty = true;
            });
            _tabBar.AddChild(_sortButton.Root);

            // --- 本局数据容器 ---
            _statsContainer = new GComponent { touchable = true, visible = true };
            _kpiStripHost = new GComponent { touchable = false };
            _statsContainer.AddChild(_kpiStripHost);
            BuildKpiStripItems();

            _statsCardsHost = new GComponent { touchable = true };
            _statsContainer.AddChild(_statsCardsHost);

            _statsEmptyText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };
            _statsContainer.AddChild(_statsEmptyText);
            _escPanel.AddChild(_statsContainer);

            // --- 出牌记录容器 ---
            _filterBar = new GComponent { touchable = true, visible = false };
            _escPanel.AddChild(_filterBar);

            _listViewport = new GComponent { touchable = true, visible = false };
            _listHitArea = new GGraph { touchable = true };
            _listHitArea.DrawRect(10f, 10f, 0, Color.clear, new Color(0f, 0f, 0f, 0.001f));
            _listViewport.AddChild(_listHitArea);

            _emptyText = new GTextField { autoSize = AutoSizeType.None, touchable = false, visible = false };
            _listViewport.AddChild(_emptyText);

            _rowPool.Clear();
            for (int i = 0; i < RowPoolSize; i++)
            {
                RecordRowVisual row = CreateRecordRow();
                row.Root.visible = false;
                _listViewport.AddChild(row.Root);
                _rowPool.Add(row);
            }

            _listViewport.rootContainer.onMouseWheel.Add(OnListMouseWheel);
            _listViewport.onTouchBegin.Add(OnListTouchBegin);
            _escPanel.AddChild(_listViewport);

            _scrollTrack = new GGraph { touchable = false, visible = false };
            _scrollThumb = new GGraph { touchable = false, visible = false };
            _escPanel.AddChild(_scrollTrack);
            _escPanel.AddChild(_scrollThumb);

            // --- 详情预览框（漫画外框 + 聚光展台 + 原生 UICom_Card） ---
            _detailBox = new GComponent { touchable = false, visible = false };
            _detailFrame = new NativeUiKit.ComicBox(touchable: false);
            _detailFrame.SetRadius(BoxRadius);
            _detailBox.AddChild(_detailFrame.Root);

            _detailSpotlight = new GGraph { touchable = false, visible = false };
            _detailBox.AddChild(_detailSpotlight);

            _detailDivider = new GGraph { touchable = false, visible = false };
            _detailBox.AddChild(_detailDivider);

            _previewCardHost = new GComponent { touchable = false, visible = false };
            _detailBox.AddChild(_previewCardHost);

            _detailPlaceholder = new GTextField { autoSize = AutoSizeType.None, touchable = false, visible = false };
            _detailBox.AddChild(_detailPlaceholder);

            _detailTitle = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _detailMeta = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _detailBody = new GTextField { autoSize = AutoSizeType.None, touchable = false };
            _detailBox.AddChild(_detailTitle);
            _detailBox.AddChild(_detailMeta);
            _detailBox.AddChild(_detailBody);
            _escPanel.AddChild(_detailBox);

            // --- 页脚 ---
            _footerStatus = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _pageUpBtn = new NativeUiKit.NativePillButton();
            _pageUpBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                NativeUiKit.PlayButtonClickSound();
                ScrollBy(-Math.Max(RowHeight + RowGap, _viewportHeight * 0.75f));
            });
            _pageDownBtn = new NativeUiKit.NativePillButton();
            _pageDownBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                NativeUiKit.PlayButtonClickSound();
                ScrollBy(Math.Max(RowHeight + RowGap, _viewportHeight * 0.75f));
            });
            _escPanel.AddChild(_footerStatus);
            _escPanel.AddChild(_pageUpBtn.Root);
            _escPanel.AddChild(_pageDownBtn.Root);

            ui.AddChild(_escPanel);

            _panelWidth = 0f;
            _panelHeight = 0f;
            _mountLogged = false;
            _uiDirty = true;
        }

        private void BuildKpiStripItems()
        {
            string[] iconUrls =
            {
                NativeUiKit.UrlIconDamage,
                NativeUiKit.UrlIconGold,
                NativeUiKit.UrlIconMonsterKo,
                NativeUiKit.UrlIconCards,
                NativeUiKit.UrlIconSteps
            };

            _kpiItems = new KpiItemVisual[iconUrls.Length];
            for (int i = 0; i < iconUrls.Length; i++)
            {
                var item = new KpiItemVisual();
                item.Card = new NativeUiKit.ComicBox(touchable: false);
                item.Card.SetRadius(BoxRadius);

                item.TopAccent = new GGraph { touchable = false };
                item.Card.Root.AddChild(item.TopAccent);

                item.Icon = NativeUiKit.TryCreateIcon(iconUrls[i], 26f);
                if (item.Icon != null)
                {
                    item.Card.Root.AddChild(item.Icon);
                }

                item.Label = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
                item.Value = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
                item.Card.Root.AddChild(item.Label);
                item.Card.Root.AddChild(item.Value);

                _kpiStripHost.AddChild(item.Card.Root);
                _kpiItems[i] = item;
            }
        }

        private PanelRect ComputeClassicPanelRect(UISettingInBattleWindow ui, bool isWatcher)
        {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float anchorY = -1f;
            float effectiveW = ui.width;

            if (isWatcher)
            {
                ConsiderAnchor(ui.btn_AudienceMonsterLibrary, ref minX, ref maxX, ref anchorY, preferTop: true);
                ConsiderAnchor(ui.btn_AudienceOpenSetting, ref minX, ref maxX, ref anchorY, preferTop: true);
                ConsiderAnchor(ui.btn_AudienceLeaveRoom, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_AudienceQuitGame, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_Continue, ref minX, ref maxX, ref anchorY, preferTop: false);
            }
            else
            {
                ConsiderAnchor(ui.btn_MonsterLibrary, ref minX, ref maxX, ref anchorY, preferTop: true);
                ConsiderAnchor(ui.btn_OpenSetting, ref minX, ref maxX, ref anchorY, preferTop: true);
                ConsiderAnchor(ui.btn_LeaveRoom, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_QuitGame, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_Continue, ref minX, ref maxX, ref anchorY, preferTop: false);

                if (ui.list_lockExpression != null && ui.list_lockExpression.visible && ui.list_lockExpression.width > 1f)
                {
                    // 原版在最右侧竖排静音表情列表时，将其视为右侧边界而非中心锚点，
                    // 避免面板跨过最右缘或被迫挤压到按钮左下方。
                    if (ui.list_lockExpression.x > ui.width * 0.65f)
                    {
                        effectiveW = Math.Min(ui.width, ui.list_lockExpression.x + EscPanelLayout.Margin - 14f);
                    }
                    else
                    {
                        ConsiderAnchor(ui.list_lockExpression, ref minX, ref maxX, ref anchorY, preferTop: true);
                        ConsiderAnchor(ui.txt_Tip, ref minX, ref maxX, ref anchorY, preferTop: false);
                    }
                }
            }

            GObject leftModPanel = ui.GetChild(AutoThanksEscPanelName);
            bool leftOccupied = leftModPanel != null && leftModPanel.visible;

            return EscPanelLayout.ComputeEscPanelRect(
                effectiveW,
                ui.height,
                minX < maxX,
                minX,
                maxX,
                anchorY,
                leftOccupied);
        }

        private void ResizePanelFrame(float panelW, float panelH)
        {
            _panelWidth = panelW;
            _panelHeight = panelH;
            _escPanel.SetSize(panelW, panelH);

            _shellBox.SetRect(0f, 0f, panelW, panelH);
            if (_isUnifiedMode)
            {
                _shellBox.SetColors(ShowcaseFillColor, ShowcaseBorderColor);
                _classicHeaderDrag.visible = false;
                _classicTitleText.visible = false;
                if (_classicRestoreHubBtn != null && !_classicRestoreHubBtn.Root.isDisposed)
                    _classicRestoreHubBtn.Root.visible = false;
                _headerDivider.visible = false;
            }
            else
            {
                _shellBox.SetColors(ClassicShellFill, ClassicShellBorder);
                _classicHeaderDrag.visible = true;
                _classicHeaderDrag.SetXY(0f, 0f);
                _classicHeaderDrag.SetSize(panelW, ClassicHeaderHeight);
                _classicHeaderDrag.DrawRect(panelW, ClassicHeaderHeight, 0, Color.clear, new Color(1f, 1f, 1f, 0.001f));

                float restoreBtnReserve = 0f;
                if (_classicRestoreHubBtn != null && !_classicRestoreHubBtn.Root.isDisposed && _lastOnToggleRewrite != null)
                {
                    string restoreLabel = Text(UiTextKey.BtnUseUnifiedEsc);
                    float btnW = Math.Max(84f, EscPanelLayout.EstimateTextWidth(restoreLabel, 12, bold: true, extraPadding: 20f));
                    const float btnH = 26f;
                    _classicRestoreHubBtn.Root.visible = true;
                    _classicRestoreHubBtn.Root.SetXY(panelW - PanelPadX - btnW, 8f);
                    _classicRestoreHubBtn.Update(
                        _fontName,
                        btnW,
                        btnH,
                        502,
                        NativeUiKit.NativeButtonSkin.ComicTint,
                        RestoreHubBtnBg,
                        TabActiveBorder,
                        Color.white,
                        restoreLabel,
                        12);
                    restoreBtnReserve = btnW + 8f;
                }
                else if (_classicRestoreHubBtn != null && !_classicRestoreHubBtn.Root.isDisposed)
                {
                    _classicRestoreHubBtn.Root.visible = false;
                }

                _classicTitleText.visible = true;
                _classicTitleText.SetXY(PanelPadX, 8f);
                _classicTitleText.SetSize(Math.Max(80f, panelW - PanelPadX * 2f - restoreBtnReserve), 28f);

                _headerDivider.visible = true;
                _headerDivider.SetXY(PanelPadX, ClassicHeaderHeight);
                _headerDivider.SetSize(panelW - PanelPadX * 2f, 1f);
                _headerDivider.DrawRect(panelW - PanelPadX * 2f, 1f, 0, Color.clear, DividerColor);
            }

            float tabY = _isUnifiedMode ? 12f : (ClassicHeaderHeight + 8f);
            float contentW = Math.Max(200f, panelW - PanelPadX * 2f);
            _tabBar.SetXY(PanelPadX, tabY);
            _tabBar.SetSize(contentW, TabBarHeight);

            _filterBar.SetXY(PanelPadX, tabY + TabBarHeight + 8f);
            _filterBar.SetSize(contentW, _filterBarHeight);

            LayoutVerticalRegions();
        }

        private void LayoutVerticalRegions()
        {
            float contentW = Math.Max(200f, _panelWidth - PanelPadX * 2f);
            float footerY = _panelHeight - FooterHeight - 8f;

            // 1. 本局数据区
            float statsY = _tabBar.y + TabBarHeight + 10f;
            float statsH = Math.Max(160f, footerY - statsY - 8f);
            _statsContainer.SetXY(PanelPadX, statsY);
            _statsContainer.SetSize(contentW, statsH);

            _kpiStripHost.SetXY(0f, 0f);
            _kpiStripHost.SetSize(contentW, KpiStripHeight);
            LayoutKpiStrip(contentW);

            float cardsY = KpiStripHeight + 10f;
            _statsCardsHost.SetXY(0f, cardsY);
            _statsCardsHost.SetSize(contentW, Math.Max(110f, statsH - cardsY));

            _statsEmptyText.SetXY(8f, Math.Max(20f, (statsH - 36f) * 0.42f));
            _statsEmptyText.SetSize(contentW - 16f, 36f);

            // 2. 出牌记录区（宽屏采用左侧列表 + 右侧原生 UICom_Card 主从预览）
            _filterBar.SetSize(contentW, _filterBarHeight);
            _viewportY = _filterBar.y + _filterBarHeight + 8f;

            if (_isWideShowcase)
            {
                float bodyH = Math.Max(180f, footerY - _viewportY - 8f);
                float detailW = Math.Max(256f, Math.Min(338f, contentW * 0.32f));
                float listAreaW = Math.Max(240f, contentW - detailW - 12f);

                _viewportWidth = Math.Max(180f, listAreaW - ScrollBarWidth - 6f);
                _viewportHeight = bodyH;

                _listViewport.SetXY(PanelPadX, _viewportY);
                _listViewport.SetSize(_viewportWidth, _viewportHeight);
                _listViewport.rootContainer.clipRect = new Rect(0f, 0f, _viewportWidth, _viewportHeight);

                _scrollTrack.SetXY(PanelPadX + _viewportWidth + 6f, _viewportY);
                _scrollTrack.SetSize(ScrollBarWidth, _viewportHeight);
                _scrollTrack.DrawRoundRect(ScrollBarWidth, _viewportHeight, ScrollTrackColor, BadgeRadius);

                float detailX = PanelPadX + listAreaW + 12f;
                LayoutDetailBoxWide(detailX, _viewportY, detailW, bodyH);
            }
            else
            {
                float detailY = footerY - CompactDetailBoxHeight - 8f;
                _viewportHeight = Math.Max(110f, detailY - _viewportY - 8f);
                _viewportWidth = Math.Max(120f, contentW - ScrollBarWidth - 6f);

                _listViewport.SetXY(PanelPadX, _viewportY);
                _listViewport.SetSize(_viewportWidth, _viewportHeight);
                _listViewport.rootContainer.clipRect = new Rect(0f, 0f, _viewportWidth, _viewportHeight);

                _scrollTrack.SetXY(PanelPadX + _viewportWidth + 6f, _viewportY);
                _scrollTrack.SetSize(ScrollBarWidth, _viewportHeight);
                _scrollTrack.DrawRoundRect(ScrollBarWidth, _viewportHeight, ScrollTrackColor, BadgeRadius);

                LayoutDetailBoxCompact(PanelPadX, detailY, contentW, CompactDetailBoxHeight);
            }

            _listHitArea.SetSize(_viewportWidth, _viewportHeight);
            _listHitArea.DrawRect(_viewportWidth, _viewportHeight, 0, Color.clear, new Color(0f, 0f, 0f, 0.001f));

            _emptyText.SetXY(8f, Math.Max(16f, (_viewportHeight - 40f) * 0.35f));
            _emptyText.SetSize(_viewportWidth - 16f, 48f);

            // 3. 页脚
            float pageBtnW = 46f;
            float pageBtnH = 24f;
            _footerStatus.SetXY(PanelPadX, footerY);
            _footerStatus.SetSize(_activeTab == BehaviorTabId.MatchStats ? contentW : Math.Max(80f, contentW - pageBtnW * 2f - 14f), pageBtnH);
            _pageUpBtn.Root.SetXY(_panelWidth - PanelPadX - pageBtnW * 2f - 6f, footerY);
            _pageDownBtn.Root.SetXY(_panelWidth - PanelPadX - pageBtnW, footerY);
        }

        private void LayoutKpiStrip(float width)
        {
            if (_kpiItems == null || _kpiItems.Length == 0) return;
            float gap = width < 580f ? 6f : 8f;
            float colW = Math.Max(70f, (width - (_kpiItems.Length - 1) * gap) / _kpiItems.Length);
            _kpiCompact = colW < 120f;
            Color[] accentColors =
            {
                StatDamageColor,
                StatGoldColor,
                StatKillColor,
                StatCardsColor,
                StatStepsColor
            };

            for (int i = 0; i < _kpiItems.Length; i++)
            {
                KpiItemVisual item = _kpiItems[i];
                float cx = i * (colW + gap);
                item.Card.SetRect(cx, 0f, colW, KpiStripHeight);
                item.Card.SetColors(KpiCardFill, KpiCardBorder);

                float barW = Math.Max(16f, colW - 16f);
                item.TopAccent.SetXY(8f, 3f);
                item.TopAccent.SetSize(barW, 3f);
                item.TopAccent.DrawRoundRect(barW, 3f, accentColors[i], GlossRadius);

                float textLeft = _kpiCompact ? 8f : 10f;
                if (item.Icon != null)
                {
                    if (_kpiCompact)
                    {
                        item.Icon.SetSize(20f, 20f);
                        item.Icon.SetXY(7f, 18f);
                        textLeft = 31f;
                    }
                    else
                    {
                        item.Icon.SetSize(26f, 26f);
                        item.Icon.SetXY(10f, 15f);
                        textLeft = 42f;
                    }
                }
                float availW = Math.Max(24f, colW - textLeft - (_kpiCompact ? 5f : 8f));
                item.Label.SetXY(textLeft, 9f);
                item.Label.SetSize(availW, 16f);
                item.Value.SetXY(textLeft, 25f);
                item.Value.SetSize(availW, 24f);
            }
        }

        private void LayoutDetailBoxWide(float x, float y, float w, float h)
        {
            _detailBox.SetXY(x, y);
            _detailBox.SetSize(w, h);
            _detailFrame.SetRect(0f, 0f, w, h);
            _detailFrame.SetColors(DetailBoxBg, DetailBoxBorder);

            float maxCardW = Math.Max(140f, w - 36f);
            float maxCardH = Math.Max(180f, Math.Min(356f, h - 172f));
            float cardScale = Math.Min(maxCardW / 440f, maxCardH / 644f);
            cardScale = Math.Max(0.28f, Math.Min(0.58f, cardScale));
            float cardVisualW = 440f * cardScale;
            float cardVisualH = 644f * cardScale;
            float cardX = (w - cardVisualW) * 0.5f;
            float cardY = 14f;

            _detailSpotlight.visible = true;
            _detailSpotlight.SetXY(12f, 10f);
            _detailSpotlight.SetSize(w - 24f, cardVisualH + 10f);
            _detailSpotlight.DrawRoundRect(w - 24f, cardVisualH + 10f, DetailSpotlightBg, BoxRadius);

            _previewCardHost.SetXY(cardX, cardY);
            _previewCardHost.SetSize(cardVisualW, cardVisualH);
            if (_previewCard != null && !_previewCard.isDisposed)
            {
                _previewCard.SetScale(cardScale, cardScale);
                _previewCard.SetXY(0f, 0f);
            }

            _detailPlaceholder.SetXY(16f, cardY + 24f);
            _detailPlaceholder.SetSize(Math.Max(80f, w - 32f), Math.Max(60f, cardVisualH - 48f));

            float divY = cardY + cardVisualH + 14f;
            _detailDivider.visible = true;
            _detailDivider.SetXY(14f, divY);
            _detailDivider.SetSize(w - 28f, 1f);
            _detailDivider.DrawRect(w - 28f, 1f, 0, Color.clear, DividerColor);

            float infoY = divY + 8f;
            _detailTitle.SetXY(14f, infoY);
            _detailTitle.SetSize(w - 28f, 24f);
            _detailMeta.SetXY(14f, infoY + 24f);
            _detailMeta.SetSize(w - 28f, 20f);
            _detailBody.SetXY(14f, infoY + 48f);
            _detailBody.SetSize(w - 28f, Math.Max(48f, h - infoY - 58f));
        }

        private void LayoutDetailBoxCompact(float x, float y, float w, float h)
        {
            _detailBox.SetXY(x, y);
            _detailBox.SetSize(w, h);
            _detailFrame.SetRect(0f, 0f, w, h);
            _detailFrame.SetColors(DetailBoxBg, DetailBoxBorder);

            _detailSpotlight.visible = false;
            _detailDivider.visible = false;
            _previewCardHost.visible = false;
            _detailPlaceholder.visible = false;

            _detailTitle.SetXY(12f, 6f);
            _detailTitle.SetSize(w - 24f, 22f);
            _detailMeta.SetXY(12f, 28f);
            _detailMeta.SetSize(w - 24f, 18f);
            _detailBody.SetXY(12f, 48f);
            _detailBody.SetSize(w - 24f, Math.Max(26f, h - 54f));
        }

        // =====================================================================
        // 数据刷新与渲染
        // =====================================================================

        private void RefreshContent(CardPlayHistoryStore store, MatchPlayerStatsStore statsStore, long selfPlayerId, bool includeSkills)
        {
            if (!_isUnifiedMode)
            {
                ApplyFont(_classicTitleText, _fontName, 19, TitleColor, AlignType.Left, bold: true);
                _classicTitleText.text = "\u22EE\u22EE " + Text(UiTextKey.PanelTitle);

                if (_classicRestoreHubBtn != null && !_classicRestoreHubBtn.Root.isDisposed && _lastOnToggleRewrite != null)
                {
                    string restoreLabel = Text(UiTextKey.BtnUseUnifiedEsc);
                    float btnW = Math.Max(84f, EscPanelLayout.EstimateTextWidth(restoreLabel, 12, bold: true, extraPadding: 20f));
                    _classicRestoreHubBtn.Root.visible = true;
                    _classicRestoreHubBtn.Root.SetXY(_panelWidth - PanelPadX - btnW, 8f);
                    _classicRestoreHubBtn.Update(
                        _fontName,
                        btnW,
                        26f,
                        502,
                        NativeUiKit.NativeButtonSkin.ComicTint,
                        RestoreHubBtnBg,
                        TabActiveBorder,
                        Color.white,
                        restoreLabel,
                        12);
                    _classicTitleText.SetSize(Math.Max(80f, _panelWidth - PanelPadX * 2f - btnW - 8f), 28f);
                }
            }

            store.BuildCounts(selfPlayerId, includeSkills, out int totalCount, out int othersCount, _summaries);
            RenderTabBar(totalCount);

            bool isStatsTab = _activeTab == BehaviorTabId.MatchStats;
            _sortButton.Root.visible = !isStatsTab;
            _statsContainer.visible = isStatsTab;
            _filterBar.visible = !isStatsTab;
            _listViewport.visible = !isStatsTab;
            _detailBox.visible = !isStatsTab;
            _pageUpBtn.Root.visible = !isStatsTab;
            _pageDownBtn.Root.visible = !isStatsTab;

            float contentW = Math.Max(200f, _panelWidth - PanelPadX * 2f);
            float pageBtnW = 46f;
            _footerStatus.SetSize(isStatsTab ? contentW : Math.Max(80f, contentW - pageBtnW * 2f - 14f), 24f);

            if (isStatsTab)
            {
                _scrollTrack.visible = false;
                _scrollThumb.visible = false;
                RenderMatchStatsTab(statsStore);
                return;
            }

            bool filterHeightChanged = RenderFilterBar(selfPlayerId, totalCount, othersCount);
            if (filterHeightChanged)
            {
                LayoutVerticalRegions();
            }

            store.Query(selfPlayerId, _filter, includeSkills, _newestFirst, _filtered);

            if (_isWideShowcase && _selectedSequence == 0 && _filtered.Count > 0)
            {
                _selectedSequence = _filtered[0].Sequence;
            }

            RenderRecordRows();
            RenderDetailBox();
            RenderFooter();
        }

        private void RenderTabBar(int cardTotalCount)
        {
            EnsureTabButtonCount(2);
            float contentW = Math.Max(200f, _panelWidth - PanelPadX * 2f);
            bool isStatsTab = _activeTab == BehaviorTabId.MatchStats;

            // 页签 0：本局数据（默认首页）
            NativeUiKit.NativePillButton statsTab = _tabButtons[0];
            string statsLabel = Text(UiTextKey.TabMatchStats);
            float statsW = Math.Max(120f, Math.Min(contentW * 0.40f, EscPanelLayout.EstimateTextWidth(statsLabel, 16, bold: true, extraPadding: 34f)));
            statsTab.BoundTab = BehaviorTabId.MatchStats;
            statsTab.Root.SetXY(0f, 0f);
            statsTab.Root.visible = true;
            statsTab.Update(
                _fontName,
                statsW,
                TabBarHeight,
                isStatsTab ? 101 : 102,
                isStatsTab ? NativeUiKit.NativeButtonSkin.Green : NativeUiKit.NativeButtonSkin.ComicTint,
                isStatsTab ? TabActiveBg : TabInactiveBg,
                isStatsTab ? TabActiveBorder : TabInactiveBorder,
                isStatsTab ? TabActiveText : TitleColor,
                statsLabel,
                isStatsTab ? 16 : 15);

            // 页签 1：出牌记录 (N)
            NativeUiKit.NativePillButton cardTab = _tabButtons[1];
            bool cardActive = !isStatsTab;
            string cardLabel = Text(UiTextKey.TabCardHistory) + " (" + cardTotalCount + ")";
            float cardW = Math.Max(136f, Math.Min(contentW * 0.42f, EscPanelLayout.EstimateTextWidth(cardLabel, 16, bold: true, extraPadding: 34f)));
            cardTab.BoundTab = BehaviorTabId.CardHistory;
            cardTab.Root.SetXY(statsW + 10f, 0f);
            cardTab.Root.visible = true;
            cardTab.Update(
                _fontName,
                cardW,
                TabBarHeight,
                cardActive ? 103 : 104,
                cardActive ? NativeUiKit.NativeButtonSkin.Green : NativeUiKit.NativeButtonSkin.ComicTint,
                cardActive ? TabActiveBg : TabInactiveBg,
                cardActive ? TabActiveBorder : TabInactiveBorder,
                cardActive ? TabActiveText : TitleColor,
                cardLabel,
                cardActive ? 16 : 15);

            // 右侧排序按钮
            float sortW = 114f;
            _sortButton.Root.SetXY(contentW - sortW, 3f);
            _sortButton.Update(
                _fontName,
                sortW,
                TabBarHeight - 6f,
                _newestFirst ? 110 : 111,
                _newestFirst ? NativeUiKit.NativeButtonSkin.Blue : NativeUiKit.NativeButtonSkin.Yellow,
                _newestFirst ? SortBlueBg : SortGoldBg,
                TabActiveBorder,
                _newestFirst ? Color.white : SortDarkText,
                _newestFirst ? Text(UiTextKey.SortNewest) : Text(UiTextKey.SortOldest),
                13);
        }

        private void RenderMatchStatsTab(MatchPlayerStatsStore statsStore)
        {
            float contentW = Math.Max(200f, _statsContainer.width);
            float cardsAreaH = Math.Max(110f, _statsCardsHost.height);

            _orderedStatsPlayers.Clear();
            _orderedStatsPlayers.AddRange(_players);
            _orderedStatsPlayers.Sort((a, b) =>
            {
                int slotCmp = a.Slot.CompareTo(b.Slot);
                return slotCmp != 0 ? slotCmp : a.PlayerId.CompareTo(b.PlayerId);
            });

            int teamEffectiveDmg = 0;
            int teamGold = 0;
            int teamKills = 0;
            int teamCards = 0;
            int teamSteps = 0;
            int topEffectiveDmg = 0;
            long mvpPlayerId = 0;

            int maxGold = 0;
            int maxKills = 0;
            int maxCards = 0;
            int maxSteps = 0;

            for (int i = 0; i < _orderedStatsPlayers.Count; i++)
            {
                PlayerEntry p = _orderedStatsPlayers[i];
                PlayerMatchStats st = statsStore.GetPlayerStats(p.PlayerId);
                teamEffectiveDmg += st.EffectiveDamage;
                teamGold += st.TotalGoldEarned;
                teamKills += st.MonstersKilled;
                teamCards += st.CardsPlayed;
                teamSteps += st.StepsWalked;

                if (st.EffectiveDamage > topEffectiveDmg)
                {
                    topEffectiveDmg = st.EffectiveDamage;
                    mvpPlayerId = p.PlayerId;
                }
                if (st.TotalGoldEarned > maxGold) maxGold = st.TotalGoldEarned;
                if (st.MonstersKilled > maxKills) maxKills = st.MonstersKilled;
                if (st.CardsPlayed > maxCards) maxCards = st.CardsPlayed;
                if (st.StepsWalked > maxSteps) maxSteps = st.StepsWalked;
            }

            UpdateKpiStrip(teamEffectiveDmg, teamGold, teamKills, teamCards, teamSteps);

            if (_orderedStatsPlayers.Count == 0)
            {
                for (int i = 0; i < _statsCards.Count; i++)
                {
                    _statsCards[i].Root.visible = false;
                }
                ApplyFont(_statsEmptyText, _fontName, 16, EmptyTextColor, AlignType.Center, bold: false);
                _statsEmptyText.text = Text(UiTextKey.StatsEmpty);
                _statsEmptyText.visible = true;
            }
            else
            {
                _statsEmptyText.visible = false;
                while (_statsCards.Count < _orderedStatsPlayers.Count)
                {
                    StatsCardVisual created = CreateStatsCard();
                    _statsCardsHost.AddChild(created.Root);
                    _statsCards.Add(created);
                }

                float cardGap = _orderedStatsPlayers.Count > 4 ? 6f : 8f;
                float rawCardH = (cardsAreaH - Math.Max(0, _orderedStatsPlayers.Count - 1) * cardGap) / _orderedStatsPlayers.Count;
                float minCardH = _statsTileCols == 6 ? 122f : 136f;
                float maxCardH = _statsTileCols == 6 ? 168f : 178f;
                float cardH = Math.Max(minCardH, Math.Min(maxCardH, rawCardH));
                if (cardH * _orderedStatsPlayers.Count + (_orderedStatsPlayers.Count - 1) * cardGap > cardsAreaH)
                {
                    cardH = Math.Max(94f, (cardsAreaH - Math.Max(0, _orderedStatsPlayers.Count - 1) * cardGap) / _orderedStatsPlayers.Count);
                }

                for (int i = 0; i < _statsCards.Count; i++)
                {
                    StatsCardVisual card = _statsCards[i];
                    if (i >= _orderedStatsPlayers.Count)
                    {
                        card.Root.visible = false;
                        continue;
                    }

                    PlayerEntry p = _orderedStatsPlayers[i];
                    PlayerMatchStats st = statsStore.GetPlayerStats(p.PlayerId);
                    bool isMvp = topEffectiveDmg > 0 && p.PlayerId == mvpPlayerId;
                    BindStatsCard(
                        card,
                        p,
                        st,
                        teamEffectiveDmg,
                        isMvp,
                        maxGold,
                        maxKills,
                        maxCards,
                        maxSteps,
                        contentW,
                        cardH,
                        i * (cardH + cardGap));
                }
            }

            ApplyFont(_footerStatus, _fontName, 13, SubTextColor, AlignType.Left, bold: false);
            string keyLabel = _lastConfig != null && !string.IsNullOrEmpty(_lastConfig.StatsHoldKeyName)
                ? _lastConfig.StatsHoldKeyName
                : PlayerBehaviorConfig.DefaultStatsHoldKeyName;
            _footerStatus.text = (_lastConfig != null && _lastConfig.EnableStatsOverlay && !string.Equals(keyLabel, "None", StringComparison.OrdinalIgnoreCase))
                ? string.Format(Text(UiTextKey.StatsFooterHintFmt), keyLabel)
                : Text(UiTextKey.StatsFooterNoteOnly);
        }

        private void UpdateKpiStrip(int totalDmg, int totalGold, int totalKills, int totalCards, int totalSteps)
        {
            if (_kpiItems == null || _kpiItems.Length < 5) return;
            SetKpiItem(_kpiItems[0], _kpiCompact ? Text(UiTextKey.MetricDamage) : Text(UiTextKey.KpiDamage), totalDmg.ToString(), StatDamageColor);
            SetKpiItem(_kpiItems[1], Text(UiTextKey.KpiGold), totalGold.ToString(), StatGoldColor);
            SetKpiItem(_kpiItems[2], Text(UiTextKey.KpiKills), totalKills.ToString(), StatKillColor);
            SetKpiItem(_kpiItems[3], Text(UiTextKey.KpiCards), totalCards.ToString(), StatCardsColor);
            SetKpiItem(_kpiItems[4], Text(UiTextKey.KpiSteps), totalSteps.ToString(), StatStepsColor);
        }

        private void SetKpiItem(KpiItemVisual item, string label, string value, Color valueColor)
        {
            ApplyFont(item.Label, _fontName, _kpiCompact ? 11 : 12, MutedLabelColor, AlignType.Left, bold: false);
            item.Label.text = label;
            ApplyFont(item.Value, _fontName, _kpiCompact ? 18 : 20, valueColor, AlignType.Left, bold: true);
            item.Value.text = value;
        }

        private void BindStatsCard(
            StatsCardVisual card,
            PlayerEntry p,
            PlayerMatchStats st,
            int teamEffectiveDmg,
            bool isMvp,
            int maxGold,
            int maxKills,
            int maxCards,
            int maxSteps,
            float width,
            float height,
            float y)
        {
            Color slotColor = NativeUiKit.ResolveSlotColor(p.Slot);
            bool isDead = p.HasLiveHp && p.LiveHp <= 0;

            card.Root.visible = true;
            card.Root.SetXY(0f, y);

            bool compactCard = height < 142f;
            float outerY = compactCard ? 7f : 9f;
            float portraitSize = compactCard
                ? Math.Max(40f, Math.Min(48f, height - 84f))
                : Math.Max(46f, Math.Min(58f, height - 84f));
            float outerSize = portraitSize + 6f;

            if (Math.Abs(card.LastWidth - width) > 0.5f ||
                Math.Abs(card.LastHeight - height) > 0.5f ||
                card.LastIsSelf != p.IsSelf ||
                card.LastDead != isDead ||
                card.LastSlot != p.Slot ||
                card.LastTileCols != _statsTileCols)
            {
                card.LastWidth = width;
                card.LastHeight = height;
                card.LastIsSelf = p.IsSelf;
                card.LastDead = isDead;
                card.LastSlot = p.Slot;
                card.LastTileCols = _statsTileCols;

                card.Root.SetSize(width, height);
                card.Frame.SetRect(0f, 0f, width, height);
                card.Frame.SetColors(p.IsSelf ? CardBgSelf : CardBgOther, p.IsSelf ? CardBorderSelf : CardBorderOther);

                card.SlotAccentBar.SetXY(2f, 8f);
                card.SlotAccentBar.SetSize(6f, Math.Max(20f, height - 16f));
                card.SlotAccentBar.DrawRoundRect(6f, Math.Max(20f, height - 16f), slotColor, new[] { 3f, 3f, 3f, 3f });

                card.AvatarOuter.SetXY(15f, outerY);
                card.AvatarOuter.SetSize(outerSize, outerSize);
                card.AvatarOuter.DrawRoundRect(outerSize, outerSize, slotColor, PillRadius);

                card.AvatarStickerBg.SetXY(17f, outerY + 2f);
                card.AvatarStickerBg.SetSize(outerSize - 4f, outerSize - 4f);
                card.AvatarStickerBg.DrawRoundRect(outerSize - 4f, outerSize - 4f, isDead ? StickerBgDead : StickerBgAlive, BadgeRadius);

                card.Avatar.SetXY(18f, outerY + 3f);
                card.Avatar.SetSize(portraitSize, portraitSize);

                if (isDead)
                {
                    const float koW = 24f;
                    const float koH = 14f;
                    float koX = card.AvatarOuter.x + outerSize - koW - 1f;
                    float koY = card.AvatarOuter.y + outerSize - koH - 1f;
                    card.AvatarKoBg.visible = true;
                    card.AvatarKoText.visible = true;
                    card.AvatarKoBg.SetXY(koX, koY);
                    card.AvatarKoBg.SetSize(koW, koH);
                    card.AvatarKoBg.DrawRoundRect(koW, koH, DeadBadgeBg, new[] { 3f, 3f, 3f, 3f });
                    card.AvatarKoText.SetXY(koX, koY);
                    card.AvatarKoText.SetSize(koW, koH);
                    ApplyFont(card.AvatarKoText, _fontName, 10, Color.white, AlignType.Center, bold: true);
                    card.AvatarKoText.text = "KO";
                }
                else
                {
                    card.AvatarKoBg.visible = false;
                    card.AvatarKoText.visible = false;
                }
            }

            if (card.LastAvatarUrl != p.AvatarUrl)
            {
                card.LastAvatarUrl = p.AvatarUrl;
                card.Avatar.url = p.AvatarUrl ?? string.Empty;
            }
            // 始终保持原色立绘不黑糊，阵亡仅适度降透明+KO角标
            card.Avatar.grayed = false;
            card.Avatar.alpha = isDead ? 0.56f : 1.0f;

            float infoLeft = card.AvatarOuter.x + outerSize + 12f;
            float rightPad = 14f;
            float infoRight = width - rightPad;

            // 1. 身份顶行：彩色座位胶囊 + 昵称 + [我] + [已倒地] + 右侧 HP/★Lv 状态胶囊
            string slotText = (p.Slot >= 0 && p.Slot < SlotShortLabels.Length) ? SlotShortLabels[p.Slot] : ("P" + (p.Slot + 1));
            const float slotPillW = 40f;
            const float slotPillH = 22f;
            card.SlotPillBg.SetXY(infoLeft, 10f);
            card.SlotPillBg.SetSize(slotPillW, slotPillH);
            card.SlotPillBg.DrawRoundRect(slotPillW, slotPillH, slotColor, BadgeRadius);
            card.SlotLabel.SetXY(infoLeft, 10f);
            card.SlotLabel.SetSize(slotPillW, slotPillH);
            ApplyFont(card.SlotLabel, _fontName, 13, NativeUiKit.ResolveContrastTextColor(slotColor), AlignType.Center, bold: true);
            card.SlotLabel.text = slotText;

            float pillsRight = infoRight;
            const float actionBtnH = 24f;
            const float actionBtnY = 9f;

            bool showProfileBtn = !p.IsBot && p.PlayerId > 0 && p.RawData != null;
            if (card.ProfileBtn != null)
            {
                card.ProfileBtn.Root.visible = showProfileBtn;
                if (showProfileBtn)
                {
                    string profileLabel = Text(UiTextKey.BtnProfile);
                    float profileW = Math.Max(46f, EscPanelLayout.EstimateTextWidth(profileLabel, 12, bold: true, extraPadding: 18f));
                    card.ProfileBtn.Root.SetXY(pillsRight - profileW, actionBtnY);
                    card.ProfileBtn.Update(
                        _fontName,
                        profileW,
                        actionBtnH,
                        400,
                        NativeUiKit.NativeButtonSkin.ComicTint,
                        ProfileBtnBg,
                        CardBorderOther,
                        Color.white,
                        profileLabel,
                        12);
                    card.BoundProfileData = p.RawData;
                    pillsRight -= profileW + 6f;
                }
                else
                {
                    card.BoundProfileData = null;
                }
            }

            bool showLikeBtn = _isUnifiedMode && p.LikeSkipReasonCode >= 0 && !p.IsBot && !p.IsSelfAccount;
            if (card.LikeBtn != null)
            {
                card.LikeBtn.Root.visible = showLikeBtn;
                if (showLikeBtn)
                {
                    ResolveLikeButtonVisual(p.LikeSkipReasonCode, out string likeLabel, out Color likeBg);
                    float likeW = Math.Max(60f, EscPanelLayout.EstimateTextWidth(likeLabel, 12, bold: true, extraPadding: 18f));
                    card.LikeBtn.Root.SetXY(pillsRight - likeW, actionBtnY);
                    card.LikeBtn.Update(
                        _fontName,
                        likeW,
                        actionBtnH,
                        410 + p.LikeSkipReasonCode,
                        NativeUiKit.NativeButtonSkin.ComicTint,
                        likeBg,
                        CardBorderOther,
                        Color.white,
                        likeLabel,
                        12);
                    card.BoundLikePlayerId = p.PlayerId;
                    card.BoundNick = p.Nick ?? string.Empty;
                    pillsRight -= likeW + 6f;
                }
                else
                {
                    card.BoundLikePlayerId = 0;
                    card.BoundNick = null;
                }
            }

            if (p.HasLiveHp)
            {
                if (p.LiveLevel > 0)
                {
                    string lvStr = "\u2605 " + p.LiveLevel;
                    float lvW = Math.Max(42f, EscPanelLayout.EstimateTextWidth(lvStr, 13, bold: true, extraPadding: 14f));
                    card.LvPillBg.visible = true;
                    card.LvPillText.visible = true;
                    card.LvPillBg.SetXY(pillsRight - lvW, 10f);
                    card.LvPillBg.SetSize(lvW, 22f);
                    card.LvPillBg.DrawRoundRect(lvW, 22f, LivePillBg, BadgeRadius);
                    card.LvPillText.SetXY(pillsRight - lvW, 10f);
                    card.LvPillText.SetSize(lvW, 22f);
                    ApplyFont(card.LvPillText, _fontName, 13, StatGoldColor, AlignType.Center, bold: true);
                    card.LvPillText.text = lvStr;
                    pillsRight -= lvW + 6f;
                }
                else
                {
                    card.LvPillBg.visible = false;
                    card.LvPillText.visible = false;
                }

                string hpStr = "HP " + p.LiveHp + "/" + p.LiveMaxHp;
                float hpW = Math.Max(78f, EscPanelLayout.EstimateTextWidth(hpStr, 13, bold: true, extraPadding: 16f));
                card.HpPillBg.visible = true;
                card.HpPillText.visible = true;
                card.HpPillBg.SetXY(pillsRight - hpW, 10f);
                card.HpPillBg.SetSize(hpW, 22f);
                card.HpPillBg.DrawRoundRect(hpW, 22f, isDead ? LivePillDeadBg : LivePillBg, BadgeRadius);
                card.HpPillText.SetXY(pillsRight - hpW, 10f);
                card.HpPillText.SetSize(hpW, 22f);
                ApplyFont(card.HpPillText, _fontName, 13, isDead ? StatDeathActiveColor : TitleColor, AlignType.Center, bold: true);
                card.HpPillText.text = hpStr;
                pillsRight -= hpW + 8f;
            }
            else
            {
                card.LvPillBg.visible = false;
                card.LvPillText.visible = false;
                card.HpPillBg.visible = false;
                card.HpPillText.visible = false;
            }

            float nameX = infoLeft + slotPillW + 8f;
            float nickDesired = EscPanelLayout.EstimateTextWidth(p.Nick, 18, bold: true, extraPadding: 8f);
            float maxNameW = Math.Max(60f, pillsRight - nameX - (p.IsSelf ? 40f : 0f) - (isDead ? 56f : 0f));
            float nameW = Math.Min(maxNameW, nickDesired);

            card.NameText.SetXY(nameX, 8f);
            card.NameText.SetSize(nameW, 26f);
            ApplyFont(card.NameText, _fontName, 18, TitleColor, AlignType.Left, bold: true);
            card.NameText.text = p.Nick ?? string.Empty;

            float tagCursor = nameX + nameW + 6f;
            card.SelfBadgeBg.visible = p.IsSelf;
            card.SelfBadgeText.visible = p.IsSelf;
            if (p.IsSelf)
            {
                string selfTag = Text(UiTextKey.SelfBadge);
                float selfW = Math.Max(28f, EscPanelLayout.EstimateTextWidth(selfTag, 11, bold: true, extraPadding: 12f));
                card.SelfBadgeBg.SetXY(tagCursor, 12f);
                card.SelfBadgeBg.SetSize(selfW, 18f);
                card.SelfBadgeBg.DrawRoundRect(selfW, 18f, SelfBadgeBg, BadgeRadius);
                card.SelfBadgeText.SetXY(tagCursor, 12f);
                card.SelfBadgeText.SetSize(selfW, 18f);
                ApplyFont(card.SelfBadgeText, _fontName, 11, TabActiveText, AlignType.Center, bold: true);
                card.SelfBadgeText.text = selfTag;
                tagCursor += selfW + 6f;
            }

            card.StatusBadgeBg.visible = isDead;
            card.StatusBadgeText.visible = isDead;
            if (isDead)
            {
                string deadTag = Text(UiTextKey.DeadBadge);
                float deadW = Math.Max(42f, EscPanelLayout.EstimateTextWidth(deadTag, 11, bold: true, extraPadding: 14f));
                card.StatusBadgeBg.SetXY(tagCursor, 12f);
                card.StatusBadgeBg.SetSize(deadW, 18f);
                card.StatusBadgeBg.DrawRoundRect(deadW, 18f, DeadBadgeBg, BadgeRadius);
                card.StatusBadgeText.SetXY(tagCursor, 12f);
                card.StatusBadgeText.SetSize(deadW, 18f);
                ApplyFont(card.StatusBadgeText, _fontName, 11, Color.white, AlignType.Center, bold: true);
                card.StatusBadgeText.text = deadTag;
            }

            // 2. 街机风伤害贡献条行（14px 粗条 + 高光 + ★ MVP + 百分比）
            float dmgRowY = compactCard ? 34f : 38f;
            float cursor = infoLeft;
            if (card.DamageIcon != null)
            {
                card.DamageIcon.SetXY(cursor, dmgRowY + 2f);
                cursor += 25f;
            }

            string dmgLbl = Text(UiTextKey.MetricDamage);
            float dmgLblW = EscPanelLayout.EstimateTextWidth(dmgLbl, 12, bold: false, extraPadding: 4f);
            card.DamageLabel.SetXY(cursor, dmgRowY + 3f);
            card.DamageLabel.SetSize(dmgLblW, 20f);
            ApplyFont(card.DamageLabel, _fontName, 12, MutedLabelColor, AlignType.Left, bold: false);
            card.DamageLabel.text = dmgLbl;
            cursor += dmgLblW + 5f;

            string effStr = st.EffectiveDamage.ToString();
            float effW = Math.Max(24f, EscPanelLayout.EstimateTextWidth(effStr, 20, bold: true, extraPadding: 6f));
            card.DamageEffValue.SetXY(cursor, dmgRowY - 1f);
            card.DamageEffValue.SetSize(effW, 26f);
            ApplyFont(card.DamageEffValue, _fontName, 20, StatDamageColor, AlignType.Left, bold: true);
            card.DamageEffValue.text = effStr;
            cursor += effW + 5f;

            string rawStr = string.Format(Text(UiTextKey.RawDamageFmt), st.RawDamage);
            float rawW = EscPanelLayout.EstimateTextWidth(rawStr, 12, bold: false, extraPadding: 6f);
            card.DamageRawText.SetXY(cursor, dmgRowY + 3f);
            card.DamageRawText.SetSize(rawW, 20f);
            ApplyFont(card.DamageRawText, _fontName, 12, MutedLabelColor, AlignType.Left, bold: false);
            card.DamageRawText.text = rawStr;
            cursor += rawW + 10f;

            EscPanelLayout.ComputeDamageShare(st.EffectiveDamage, teamEffectiveDmg, out float shareRatio, out int sharePct);
            string pctStr = sharePct + "%";
            const float pctW = 46f;
            card.SharePercentText.SetXY(infoRight - pctW, dmgRowY + 2f);
            card.SharePercentText.SetSize(pctW, 22f);
            ApplyFont(card.SharePercentText, _fontName, 15, isMvp ? StatGoldColor : TitleColor, AlignType.Right, bold: true);
            card.SharePercentText.text = pctStr;

            float barRight = infoRight - pctW - 8f;
            card.MvpBadgeBg.visible = isMvp;
            card.MvpBadgeText.visible = isMvp;
            if (isMvp)
            {
                const string mvpText = "\u2605 MVP";
                const float mvpW = 58f;
                float mvpX = barRight - mvpW;
                card.MvpBadgeBg.SetXY(mvpX, dmgRowY + 3f);
                card.MvpBadgeBg.SetSize(mvpW, 20f);
                card.MvpBadgeBg.DrawRoundRect(mvpW, 20f, MvpBadgeBg, BadgeRadius);
                card.MvpBadgeText.SetXY(mvpX, dmgRowY + 3f);
                card.MvpBadgeText.SetSize(mvpW, 20f);
                ApplyFont(card.MvpBadgeText, _fontName, 11, SortDarkText, AlignType.Center, bold: true);
                card.MvpBadgeText.text = mvpText;
                barRight = mvpX - 10f;
            }

            float barW = barRight - cursor;
            if (barW >= 44f)
            {
                const float barH = 14f;
                float barY = dmgRowY + 6f;
                card.BarTrackBorder.visible = true;
                card.BarTrack.visible = true;
                card.BarTrackBorder.SetXY(cursor - 1f, barY - 1f);
                card.BarTrackBorder.SetSize(barW + 2f, barH + 2f);
                card.BarTrackBorder.DrawRoundRect(barW + 2f, barH + 2f, BarTrackBorder, PillRadius);

                card.BarTrack.SetXY(cursor, barY);
                card.BarTrack.SetSize(barW, barH);
                card.BarTrack.DrawRoundRect(barW, barH, BarTrackColor, BadgeRadius);

                float fillW = shareRatio > 0f ? Math.Max(8f, barW * shareRatio) : 0f;
                card.BarFill.visible = fillW > 0f;
                card.BarGloss.visible = fillW >= 12f;
                if (fillW > 0f)
                {
                    card.BarFill.SetXY(cursor, barY);
                    card.BarFill.SetSize(fillW, barH);
                    card.BarFill.DrawRoundRect(fillW, barH, slotColor, BadgeRadius);
                    if (fillW >= 12f)
                    {
                        float glossW = fillW - 4f;
                        card.BarGloss.SetXY(cursor + 2f, barY + 2f);
                        card.BarGloss.SetSize(glossW, 3f);
                        card.BarGloss.DrawRoundRect(glossW, 3f, new Color(1f, 1f, 1f, 0.28f), GlossRadius);
                    }
                }
            }
            else
            {
                card.BarTrackBorder.visible = false;
                card.BarTrack.visible = false;
                card.BarFill.visible = false;
                card.BarGloss.visible = false;
            }

            // 3. 底部 6 项原生图标指标瓦片（宽屏 1x6，窄屏 2x3；带分类榜首柔和边框高亮，严格约束在卡片高度内绝不裁切）
            float bottomPad = compactCard ? 6f : 8f;
            float gapX = 7f;
            float gapY = compactCard ? 4f : 5f;
            float tilesTop = Math.Max(compactCard ? 58f : 66f, outerY + outerSize + (compactCard ? 5f : 7f));
            float tilesLeft = 15f;
            float tilesTotalW = Math.Max(180f, width - tilesLeft - rightPad);
            float tilesAvailH = Math.Max(20f, height - tilesTop - bottomPad);
            int cols = _statsTileCols;
            int rows = cols == 6 ? 1 : 2;
            float tileW = (tilesTotalW - (cols - 1) * gapX) / cols;
            float rawTileH = (tilesAvailH - (rows - 1) * gapY) / rows;
            float tileH = Math.Max(16f, Math.Min(54f, rawTileH));

            string[] labels =
            {
                Text(UiTextKey.MetricGold),
                Text(UiTextKey.MetricTransfer),
                Text(UiTextKey.MetricKills),
                Text(UiTextKey.MetricDeaths),
                Text(UiTextKey.MetricCards),
                Text(UiTextKey.MetricSteps)
            };
            string[] values =
            {
                st.TotalGoldEarned.ToString(),
                st.TransferGoldSent + "/" + st.TransferGoldReceived,
                st.MonstersKilled.ToString(),
                st.TimesKnockedDown.ToString(),
                st.CardsPlayed.ToString(),
                st.StepsWalked.ToString()
            };
            Color[] colors =
            {
                StatGoldColor,
                StatTransferColor,
                StatKillColor,
                st.TimesKnockedDown > 0 ? StatDeathActiveColor : StatDeathZeroColor,
                StatCardsColor,
                StatStepsColor
            };
            bool[] isLeader =
            {
                maxGold > 0 && st.TotalGoldEarned == maxGold,
                false,
                maxKills > 0 && st.MonstersKilled == maxKills,
                false,
                maxCards > 0 && st.CardsPlayed == maxCards,
                maxSteps > 0 && st.StepsWalked == maxSteps
            };

            for (int t = 0; t < card.Tiles.Length; t++)
            {
                MetricTileVisual tile = card.Tiles[t];
                int r = t / cols;
                int c = t % cols;
                tile.Root.SetXY(tilesLeft + c * (tileW + gapX), tilesTop + r * (tileH + gapY));

                if (Math.Abs(tile.LastW - tileW) > 0.5f ||
                    Math.Abs(tile.LastH - tileH) > 0.5f ||
                    tile.LastLeader != isLeader[t])
                {
                    tile.LastW = tileW;
                    tile.LastH = tileH;
                    tile.LastLeader = isLeader[t];
                    tile.Root.SetSize(tileW, tileH);
                    Color bCol = isLeader[t]
                        ? new Color(colors[t].r, colors[t].g, colors[t].b, 0.72f)
                        : MetricTileBorder;
                    tile.Border.SetSize(tileW, tileH);
                    tile.Border.DrawRoundRect(tileW, tileH, bCol, PillRadius);
                    tile.Bg.SetXY(1f, 1f);
                    tile.Bg.SetSize(Math.Max(1f, tileW - 2f), Math.Max(1f, tileH - 2f));
                    tile.Bg.DrawRoundRect(Math.Max(1f, tileW - 2f), Math.Max(1f, tileH - 2f), MetricTileBg, PillRadius);
                }

                float iconSize = tileH >= 40f ? 24f : (tileH >= 26f ? 18f : 15f);
                float textX = 8f;
                if (tile.Icon != null)
                {
                    tile.Icon.SetSize(iconSize, iconSize);
                    tile.Icon.SetXY(8f, (tileH - iconSize) * 0.5f);
                    textX = 8f + iconSize + 6f;
                }
                float textW = Math.Max(20f, tileW - textX - 6f);

                if (tileH >= 38f)
                {
                    tile.Label.visible = true;
                    tile.Label.SetXY(textX, 4f);
                    tile.Label.SetSize(textW, 15f);
                    ApplyFont(tile.Label, _fontName, 11, MutedLabelColor, AlignType.Left, bold: false);
                    tile.Label.text = labels[t];

                    tile.Value.SetXY(textX, 19f);
                    tile.Value.SetSize(textW, Math.Max(18f, tileH - 22f));
                    ApplyFont(tile.Value, _fontName, 18, colors[t], AlignType.Left, bold: true);
                    tile.Value.text = values[t];
                }
                else if (tileW >= 120f)
                {
                    // 窄屏 2x3 卡片：使用单行横排（左指标名 + 右数值），彻底保留完整标签且不裁切底部
                    int valFont = tileH >= 28f ? 16 : 14;
                    int lblFont = tileH >= 28f ? 12 : 11;
                    float valW = Math.Max(34f, EscPanelLayout.EstimateTextWidth(values[t], valFont, bold: true, extraPadding: 8f));
                    float lblW = Math.Max(20f, tileW - valW - 10f - textX);

                    tile.Label.visible = true;
                    tile.Label.SetXY(textX, 0f);
                    tile.Label.SetSize(lblW, tileH);
                    ApplyFont(tile.Label, _fontName, lblFont, MutedLabelColor, AlignType.Left, bold: false);
                    tile.Label.text = labels[t];

                    tile.Value.SetXY(tileW - valW - 8f, 0f);
                    tile.Value.SetSize(valW, tileH);
                    ApplyFont(tile.Value, _fontName, valFont, colors[t], AlignType.Right, bold: true);
                    tile.Value.text = values[t];
                }
                else
                {
                    tile.Label.visible = false;
                    tile.Value.SetXY(textX, 0f);
                    tile.Value.SetSize(textW, tileH);
                    ApplyFont(tile.Value, _fontName, 14, colors[t], AlignType.Left, bold: true);
                    tile.Value.text = values[t];
                }
            }
        }

        private StatsCardVisual CreateStatsCard()
        {
            var card = new StatsCardVisual();
            card.Root = new GComponent { touchable = true };
            card.Frame = new NativeUiKit.ComicBox(touchable: false);
            card.Frame.SetRadius(BoxRadius);
            card.SlotAccentBar = new GGraph { touchable = false };
            card.AvatarOuter = new GGraph { touchable = false };
            card.AvatarStickerBg = new GGraph { touchable = false };
            card.Avatar = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            card.AvatarKoBg = new GGraph { touchable = false, visible = false };
            card.AvatarKoText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };

            card.SlotPillBg = new GGraph { touchable = false };
            card.SlotLabel = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.NameText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.SelfBadgeBg = new GGraph { touchable = false, visible = false };
            card.SelfBadgeText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };
            card.StatusBadgeBg = new GGraph { touchable = false, visible = false };
            card.StatusBadgeText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };
            card.HpPillBg = new GGraph { touchable = false, visible = false };
            card.HpPillText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };
            card.LvPillBg = new GGraph { touchable = false, visible = false };
            card.LvPillText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };

            card.DamageIcon = NativeUiKit.TryCreateIcon(NativeUiKit.UrlIconDamage, 22f);
            card.DamageLabel = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.DamageEffValue = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.DamageRawText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.MvpBadgeBg = new GGraph { touchable = false, visible = false };
            card.MvpBadgeText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };
            card.SharePercentText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.BarTrackBorder = new GGraph { touchable = false };
            card.BarTrack = new GGraph { touchable = false };
            card.BarFill = new GGraph { touchable = false };
            card.BarGloss = new GGraph { touchable = false };

            card.Root.AddChild(card.Frame.Root);
            card.Root.AddChild(card.SlotAccentBar);
            card.Root.AddChild(card.AvatarOuter);
            card.Root.AddChild(card.AvatarStickerBg);
            card.Root.AddChild(card.Avatar);
            card.Root.AddChild(card.AvatarKoBg);
            card.Root.AddChild(card.AvatarKoText);
            card.Root.AddChild(card.SlotPillBg);
            card.Root.AddChild(card.SlotLabel);
            card.Root.AddChild(card.NameText);
            card.Root.AddChild(card.SelfBadgeBg);
            card.Root.AddChild(card.SelfBadgeText);
            card.Root.AddChild(card.StatusBadgeBg);
            card.Root.AddChild(card.StatusBadgeText);
            card.Root.AddChild(card.HpPillBg);
            card.Root.AddChild(card.HpPillText);
            card.Root.AddChild(card.LvPillBg);
            card.Root.AddChild(card.LvPillText);
            if (card.DamageIcon != null) card.Root.AddChild(card.DamageIcon);
            card.Root.AddChild(card.DamageLabel);
            card.Root.AddChild(card.DamageEffValue);
            card.Root.AddChild(card.DamageRawText);
            card.Root.AddChild(card.MvpBadgeBg);
            card.Root.AddChild(card.MvpBadgeText);
            card.Root.AddChild(card.SharePercentText);
            card.Root.AddChild(card.BarTrackBorder);
            card.Root.AddChild(card.BarTrack);
            card.Root.AddChild(card.BarFill);
            card.Root.AddChild(card.BarGloss);

            GImage[] metricIcons =
            {
                NativeUiKit.TryCreateIcon(NativeUiKit.UrlIconGold, 24f),
                NativeUiKit.TryCreateTransferIcon(24f),
                NativeUiKit.TryCreateIcon(NativeUiKit.UrlIconMonsterKo, 24f),
                NativeUiKit.TryCreateIcon(NativeUiKit.UrlIconKnockdown, 24f),
                NativeUiKit.TryCreateIcon(NativeUiKit.UrlIconCards, 24f),
                NativeUiKit.TryCreateIcon(NativeUiKit.UrlIconSteps, 24f)
            };

            card.Tiles = new MetricTileVisual[metricIcons.Length];
            for (int i = 0; i < metricIcons.Length; i++)
            {
                var tile = new MetricTileVisual();
                tile.Root = new GComponent { touchable = false };
                tile.Border = new GGraph { touchable = false };
                tile.Bg = new GGraph { touchable = false };
                tile.Icon = metricIcons[i];
                tile.Label = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
                tile.Value = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };

                tile.Root.AddChild(tile.Border);
                tile.Root.AddChild(tile.Bg);
                if (tile.Icon != null) tile.Root.AddChild(tile.Icon);
                tile.Root.AddChild(tile.Label);
                tile.Root.AddChild(tile.Value);

                card.Root.AddChild(tile.Root);
                card.Tiles[i] = tile;
            }

            card.LikeBtn = new NativeUiKit.NativePillButton();
            card.LikeBtn.Root.visible = false;
            StatsCardVisual capturedLikeCard = card;
            card.LikeBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                NativeUiKit.PlayButtonClickSound();
                if (capturedLikeCard.BoundLikePlayerId > 0)
                {
                    _autoThanks.TogglePlayerMatchSkip(capturedLikeCard.BoundLikePlayerId, capturedLikeCard.BoundNick);
                    _uiDirty = true;
                }
            });
            card.Root.AddChild(card.LikeBtn.Root);

            card.ProfileBtn = new NativeUiKit.NativePillButton();
            card.ProfileBtn.Root.visible = false;
            StatsCardVisual capturedProfileCard = card;
            card.ProfileBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                NativeUiKit.PlayButtonClickSound();
                TryOpenNativeProfile(capturedProfileCard.BoundProfileData);
            });
            card.Root.AddChild(card.ProfileBtn.Root);

            return card;
        }

        private bool RenderFilterBar(long selfPlayerId, int totalCount, int othersCount)
        {
            float contentW = Math.Max(200f, _panelWidth - PanelPadX * 2f);
            int chipIndex = 0;
            float cursorX = 0f;
            float cursorY = 0f;

            if (selfPlayerId != 0)
            {
                string othersLabel = Text(UiTextKey.FilterOthers) + " (" + othersCount + ")";
                PlaceFilterChip(ref chipIndex, ref cursorX, ref cursorY, contentW,
                    othersLabel, CardHistoryFilter.OthersOnly, isActive: _filter.Equals(CardHistoryFilter.OthersOnly), hasDot: false, Color.clear);
            }

            string allLabel = Text(UiTextKey.FilterAll) + " (" + totalCount + ")";
            PlaceFilterChip(ref chipIndex, ref cursorX, ref cursorY, contentW,
                allLabel, CardHistoryFilter.All, isActive: _filter.Equals(CardHistoryFilter.All), hasDot: false, Color.clear);

            for (int i = 0; i < _players.Count; i++)
            {
                PlayerEntry p = _players[i];
                _summaries.TryGetValue(p.PlayerId, out PlayerCardSummary summary);
                string displayNick = p.Nick ?? string.Empty;
                if (p.IsSelf) displayNick += Text(UiTextKey.SelfSuffix);
                string label = displayNick + " (" + summary.TotalCount + ")";
                CardHistoryFilter pf = CardHistoryFilter.ForPlayer(p.PlayerId);
                PlaceFilterChip(ref chipIndex, ref cursorX, ref cursorY, contentW,
                    label, pf, isActive: _filter.Equals(pf), hasDot: true, NativeUiKit.ResolveSlotColor(p.Slot));
            }

            for (int i = chipIndex; i < _filterChips.Count; i++)
            {
                _filterChips[i].Root.visible = false;
            }

            float newHeight = cursorY + FilterChipHeight;
            bool changed = Math.Abs(newHeight - _filterBarHeight) > 0.5f;
            _filterBarHeight = newHeight;
            return changed;
        }

        private void PlaceFilterChip(
            ref int chipIndex,
            ref float cursorX,
            ref float cursorY,
            float maxWidth,
            string label,
            CardHistoryFilter filter,
            bool isActive,
            bool hasDot,
            Color dotColor)
        {
            while (_filterChips.Count <= chipIndex)
            {
                var created = new NativeUiKit.NativePillButton(withSlotDot: true);
                NativeUiKit.NativePillButton captured = created;
                created.Root.onClick.Set((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    NativeUiKit.PlayButtonClickSound();
                    _filterUserOverridden = true;
                    _filter = captured.BoundFilter;
                    _scrollY = 0f;
                    _uiDirty = true;
                });
                _filterBar.AddChild(created.Root);
                _filterChips.Add(created);
            }

            NativeUiKit.NativePillButton chip = _filterChips[chipIndex++];
            float extraPad = hasDot ? 38f : 26f;
            float desiredChipW = EscPanelLayout.EstimateTextWidth(label, 13, bold: true, extraPadding: extraPad);
            float chipW = Math.Max(72f, Math.Min(maxWidth, desiredChipW));
            if (cursorX > 0f && cursorX + chipW > maxWidth)
            {
                cursorX = 0f;
                cursorY += FilterChipHeight + FilterChipGapY;
            }

            chip.BoundFilter = filter;
            chip.Root.SetXY(cursorX, cursorY);
            chip.Root.visible = true;
            chip.SetSlotDot(hasDot, dotColor);
            chip.Update(
                _fontName,
                chipW,
                FilterChipHeight,
                isActive ? 201 : 202,
                NativeUiKit.NativeButtonSkin.ComicTint,
                isActive ? FilterActiveBg : FilterIdleBg,
                isActive ? FilterActiveBorder : FilterIdleBorder,
                Color.white,
                label,
                13);

            cursorX += chipW + FilterChipGapX;
        }

        private void RenderRecordRows()
        {
            ScrollWindow win = EscPanelLayout.ComputeScrollWindow(
                _filtered.Count,
                RowHeight,
                RowGap,
                _viewportHeight,
                _scrollY,
                _rowPool.Count);

            _scrollY = win.ClampedScrollY;
            _maxScrollY = win.MaxScrollY;

            if (_filtered.Count == 0)
            {
                for (int i = 0; i < _rowPool.Count; i++)
                {
                    _rowPool[i].Root.visible = false;
                    _rowPool[i].BoundSequence = 0;
                }

                ApplyFont(_emptyText, _fontName, 16, EmptyTextColor, AlignType.Center, bold: false);
                _emptyText.text = _filter.Mode == CardHistoryFilterMode.OthersOnly
                    ? Text(UiTextKey.EmptyOthers)
                    : Text(UiTextKey.EmptyAll);
                _emptyText.visible = true;
                _scrollTrack.visible = false;
                _scrollThumb.visible = false;
                return;
            }

            _emptyText.visible = false;
            float pitch = RowHeight + RowGap;

            for (int poolIdx = 0; poolIdx < _rowPool.Count; poolIdx++)
            {
                RecordRowVisual row = _rowPool[poolIdx];
                if (poolIdx >= win.VisibleCount)
                {
                    row.Root.visible = false;
                    row.BoundSequence = 0;
                    continue;
                }

                int dataIndex = win.FirstIndex + poolIdx;
                CardPlayRecord record = _filtered[dataIndex];
                float rowY = dataIndex * pitch - _scrollY;
                BindRecordRow(row, record, rowY);
            }

            UpdateScrollBarVisual();
        }

        private void BindRecordRow(RecordRowVisual row, CardPlayRecord record, float rowY)
        {
            bool selected = _selectedSequence == record.Sequence;
            float w = _viewportWidth;
            string nick = ResolvePlayerNick(record.PlayerId, out string avatarUrl, out int slot);
            Color slotColor = NativeUiKit.ResolveSlotColor(slot);

            row.BoundSequence = record.Sequence;
            row.Root.visible = true;
            row.Root.SetXY(0f, rowY);

            if (Math.Abs(row.LastWidth - w) > 0.5f || row.LastSelected != selected || row.LastSlot != slot)
            {
                row.LastWidth = w;
                row.LastSelected = selected;
                row.LastSlot = slot;
                row.Root.SetSize(w, RowHeight);
                row.Border.SetSize(w, RowHeight);
                row.Border.DrawRoundRect(w, RowHeight, selected ? RowSelectedBorderColor : RowBorderColor, BoxRadius);
                row.Bg.SetXY(2f, 2f);
                row.Bg.SetSize(Math.Max(2f, w - 4f), RowHeight - 4f);
                row.Bg.DrawRoundRect(Math.Max(2f, w - 4f), RowHeight - 4f, selected ? RowSelectedBgColor : RowBgColor, PillRadius);
                row.SlotStrip.SetXY(3f, 8f);
                row.SlotStrip.SetSize(5f, RowHeight - 16f);
                row.SlotStrip.DrawRoundRect(5f, RowHeight - 16f, slotColor, BadgeRadius);
            }

            string roundStr = record.Round > 0 ? ("R" + record.Round) : ("#" + record.Sequence);
            ApplyFont(row.RoundText, _fontName, 12, SubTextColor, AlignType.Center, bold: true);
            row.RoundText.text = roundStr;

            if (row.LastAvatarUrl != avatarUrl)
            {
                row.LastAvatarUrl = avatarUrl;
                row.Avatar.url = avatarUrl ?? string.Empty;
            }

            string cardImageUrl = ResolveCardImageUrl(record);
            if (!string.IsNullOrEmpty(cardImageUrl))
            {
                row.CardThumb.visible = true;
                row.CardFallbackGlyph.visible = false;
                if (row.LastCardUrl != cardImageUrl)
                {
                    row.LastCardUrl = cardImageUrl;
                    row.CardThumb.url = cardImageUrl;
                }
            }
            else
            {
                row.CardThumb.visible = false;
                row.CardFallbackGlyph.visible = true;
                ApplyFont(row.CardFallbackGlyph, _fontName, 15, record.IsSkill ? CardSkillTextColor : SubTextColor, AlignType.Center, bold: true);
                row.CardFallbackGlyph.text = record.IsSkill ? "S" : "?";
            }

            string badgeUrl = (!record.IsSkill && record.IsResolved) ? ResolveCardTypeBadgeUrl(record.CardId) : null;
            if (!string.IsNullOrEmpty(badgeUrl))
            {
                row.CardTypeBadge.visible = true;
                if (row.LastTypeBadgeUrl != badgeUrl)
                {
                    row.LastTypeBadgeUrl = badgeUrl;
                    row.CardTypeBadge.url = badgeUrl;
                }
            }
            else
            {
                row.CardTypeBadge.visible = false;
            }

            float textLeft = 148f;
            float textWidth = Math.Max(110f, w - textLeft - 10f);

            string kindLabel = KindShortLabel(record.Kind);
            string cardName = ResolveRecordTitle(record, out Color nameColor);
            float nickDesired = EscPanelLayout.EstimateTextWidth(nick, 14, bold: false, extraPadding: 8f);
            float kindDesired = Math.Max(42f, EscPanelLayout.EstimateTextWidth(kindLabel, 11, bold: true, extraPadding: 14f));
            float cardDesired = EscPanelLayout.EstimateTextWidth(cardName, 16, bold: true, extraPadding: 8f);
            EscPanelLayout.ComputeRowHeaderWidths(
                textWidth,
                nickDesired,
                kindDesired,
                cardDesired,
                6f,
                out float nickW,
                out float kindW,
                out float cardNameW);

            row.PlayerNameText.SetXY(textLeft, 7f);
            row.PlayerNameText.SetSize(nickW, 24f);
            ApplyFont(row.PlayerNameText, _fontName, 14, TitleColor, AlignType.Left, bold: false);
            row.PlayerNameText.text = nick;

            float kindX = textLeft + nickW + 6f;
            row.KindBg.SetXY(kindX, 9f);
            row.KindBg.SetSize(kindW, 20f);
            int kindStyle = ((int)record.Kind * 1000) + (int)kindW;
            if (row.LastKindStyle != kindStyle)
            {
                row.LastKindStyle = kindStyle;
                row.KindBg.DrawRoundRect(kindW, 20f, KindBadgeColor(record.Kind), BadgeRadius);
            }
            row.KindText.SetXY(kindX, 9f);
            row.KindText.SetSize(kindW, 20f);
            ApplyFont(row.KindText, _fontName, 11, Color.white, AlignType.Center, bold: true);
            row.KindText.text = kindLabel;

            float cardNameX = kindX + kindW + 6f;
            row.CardNameText.SetXY(cardNameX, 7f);
            row.CardNameText.SetSize(cardNameW, 24f);
            ApplyFont(row.CardNameText, _fontName, 16, nameColor, AlignType.Left, bold: true);
            row.CardNameText.text = cardName;

            row.DetailText.SetXY(textLeft, 34f);
            row.DetailText.SetSize(textWidth, 22f);
            ApplyFont(row.DetailText, _fontName, 12, SubTextColor, AlignType.Left, bold: false);
            row.DetailText.text = BuildRowSubText(record);
        }

        private void RenderDetailBox()
        {
            CardPlayRecord selected = null;
            if (_selectedSequence > 0)
            {
                for (int i = 0; i < _filtered.Count; i++)
                {
                    if (_filtered[i].Sequence == _selectedSequence)
                    {
                        selected = _filtered[i];
                        break;
                    }
                }
            }

            if (selected == null)
            {
                HidePreviewCard();
                _detailPlaceholder.visible = _isWideShowcase;
                if (_isWideShowcase)
                {
                    ApplyFont(_detailPlaceholder, _fontName, 15, EmptyTextColor, AlignType.Center, bold: false);
                    _detailPlaceholder.verticalAlign = VertAlignType.Middle;
                    _detailPlaceholder.text = Text(UiTextKey.DetailEmptyPreview);
                }

                ApplyFont(_detailTitle, _fontName, 15, TitleColor, AlignType.Left, bold: true);
                _detailTitle.text = Text(UiTextKey.DetailHintTitle);
                ApplyFont(_detailMeta, _fontName, 12, MutedLabelColor, AlignType.Left, bold: false);
                _detailMeta.text = string.Empty;
                ApplyFont(_detailBody, _fontName, 13, SubTextColor, AlignType.Left, bold: false);
                _detailBody.verticalAlign = VertAlignType.Top;
                _detailBody.text = Text(UiTextKey.DetailHintBody);
                return;
            }

            string title = ResolveRecordTitle(selected, out Color titleColor);
            string nick = ResolvePlayerNick(selected.PlayerId, out _, out int slot);
            Color slotColor = NativeUiKit.ResolveSlotColor(slot);
            string roundTag = selected.Round > 0 ? ("R" + selected.Round + " \u00B7 ") : string.Empty;
            string meta = BuildCardMetaTag(selected);
            string desc = ResolveRecordDescription(selected);

            if (_isWideShowcase)
            {
                bool renderedNativeCard = TryUpdatePreviewCard(selected, title, desc);
                _detailPlaceholder.visible = !renderedNativeCard;
                if (!renderedNativeCard)
                {
                    ApplyFont(_detailPlaceholder, _fontName, 15, selected.IsSkill ? CardSkillTextColor : EmptyTextColor, AlignType.Center, bold: true);
                    _detailPlaceholder.verticalAlign = VertAlignType.Middle;
                    _detailPlaceholder.text = selected.IsSkill
                        ? ("[" + Text(UiTextKey.KindSkill) + "]\n" + title)
                        : (!selected.IsResolved ? Text(UiTextKey.UnknownBattleCard) : title);
                }
            }
            else
            {
                HidePreviewCard();
            }

            ApplyFont(_detailTitle, _fontName, 15, titleColor, AlignType.Left, bold: true);
            _detailTitle.text = title + (string.IsNullOrEmpty(meta) ? string.Empty : ("  " + meta));

            ApplyFont(_detailMeta, _fontName, 12, slotColor, AlignType.Left, bold: true);
            _detailMeta.text = roundTag + nick + "  \u00B7  " + KindShortLabel(selected.Kind);

            ApplyFont(_detailBody, _fontName, 13, TitleColor, AlignType.Left, bold: false);
            _detailBody.verticalAlign = VertAlignType.Top;
            _detailBody.text = desc;
        }

        private bool TryUpdatePreviewCard(CardPlayRecord record, string cardName, string cleanedDesc)
        {
            if (record == null || !record.IsResolved || record.IsSkill)
            {
                HidePreviewCard();
                return false;
            }

            CardInfoConfigure cfg = null;
            string imgUrl = null;
            try
            {
                cfg = record.CardId.GetCardConfigure();
                if (cfg != null) imgUrl = cfg.GetImage();
            }
            catch
            {
                cfg = null;
            }

            if (cfg == null || string.IsNullOrEmpty(imgUrl))
            {
                HidePreviewCard();
                return false;
            }

            EnsurePreviewCard();
            if (_previewCard == null || _previewCard.isDisposed)
            {
                HidePreviewCard();
                return false;
            }

            if (_lastPreviewCardSeq != record.Sequence)
            {
                _lastPreviewCardSeq = record.Sequence;
                try
                {
                    string rawDesc = cleanedDesc;
                    try
                    {
                        var cardActions = _lastGm?.card?.cardActions;
                        if (cardActions != null && cardActions.TryGetValue(record.CardId, out Card ca) && ca != null)
                        {
                            string dynamicDesc = ca.CardDescription(record.PlayerId, replaceDamage: true);
                            if (!string.IsNullOrEmpty(dynamicDesc)) rawDesc = dynamicDesc;
                        }
                    }
                    catch { }

                    CommonUIManager.RendererCard(
                        _previewCard,
                        imgUrl,
                        cardName,
                        rawDesc,
                        record.CardId.ToString(),
                        string.Empty,
                        Math.Max(0, cfg.Cost),
                        cfg.CardType,
                        cfg.CardTargetType,
                        _showFront: true);
                }
                catch
                {
                    HidePreviewCard();
                    return false;
                }
            }

            float maxCardW = Math.Max(140f, _detailBox.width - 36f);
            float maxCardH = Math.Max(180f, Math.Min(356f, _detailBox.height - 172f));
            float scale = Math.Max(0.28f, Math.Min(0.58f, Math.Min(maxCardW / 440f, maxCardH / 644f)));
            _previewCard.SetScale(scale, scale);
            _previewCard.SetXY(0f, 0f);
            _previewCard.visible = true;
            _previewCardHost.visible = true;
            return true;
        }

        private void EnsurePreviewCard()
        {
            if (_previewCardTried) return;
            _previewCardTried = true;
            try
            {
                _previewCard = UICom_Card.CreateInstance();
                if (_previewCard != null)
                {
                    _previewCard.touchable = false;
                    _previewCard.visible = false;
                    _previewCardHost.AddChild(_previewCard);
                }
            }
            catch
            {
                _previewCard = null;
            }
        }

        private void HidePreviewCard()
        {
            if (_previewCardHost != null && !_previewCardHost.isDisposed)
                _previewCardHost.visible = false;
            if (_previewCard != null && !_previewCard.isDisposed)
                _previewCard.visible = false;
        }

        private void RenderFooter()
        {
            ApplyFont(_footerStatus, _fontName, 13, SubTextColor, AlignType.Left, bold: false);
            if (_filtered.Count == 0)
            {
                _footerStatus.text = Text(UiTextKey.FooterEmpty);
            }
            else
            {
                int pagePercent = _maxScrollY <= 1f ? 100 : (int)Math.Round((_scrollY / _maxScrollY) * 100f);
                _footerStatus.text = string.Format(Text(UiTextKey.FooterFormat), _filtered.Count, pagePercent);
            }

            bool canUp = _scrollY > 1f;
            bool canDown = _scrollY < _maxScrollY - 1f;
            _pageUpBtn.Update(
                _fontName, 46f, 24f, canUp ? 301 : 302,
                canUp ? NativeUiKit.NativeButtonSkin.Blue : NativeUiKit.NativeButtonSkin.ComicTint,
                canUp ? SortBlueBg : TabInactiveBg,
                TabInactiveBorder,
                Color.white,
                "\u25B2",
                12);
            _pageDownBtn.Update(
                _fontName, 46f, 24f, canDown ? 303 : 304,
                canDown ? NativeUiKit.NativeButtonSkin.Blue : NativeUiKit.NativeButtonSkin.ComicTint,
                canDown ? SortBlueBg : TabInactiveBg,
                TabInactiveBorder,
                Color.white,
                "\u25BC",
                12);
        }

        private void UpdateScrollBarVisual()
        {
            if (_maxScrollY <= 1f)
            {
                _scrollTrack.visible = false;
                _scrollThumb.visible = false;
                return;
            }

            _scrollTrack.visible = true;
            _scrollThumb.visible = true;
            float contentH = _viewportHeight + _maxScrollY;
            float thumbH = Math.Max(28f, _viewportHeight * (_viewportHeight / contentH));
            float travel = Math.Max(1f, _viewportHeight - thumbH);
            float ratio = _scrollY / _maxScrollY;
            float thumbY = _viewportY + travel * ratio;

            _scrollThumb.SetXY(_scrollTrack.x, thumbY);
            _scrollThumb.SetSize(ScrollBarWidth, thumbH);
            _scrollThumb.DrawRoundRect(ScrollBarWidth, thumbH, ScrollThumbColor, BadgeRadius);
        }

        // =====================================================================
        // 滚轮、拖拽滚动与经典模式拖动窗口
        // =====================================================================

        private void OnListMouseWheel(EventContext ctx)
        {
            if (ctx == null || _maxScrollY <= 0f) return;
            float delta = 0f;
            try
            {
                float dpr = Stage.devicePixelRatio > 0.01f ? Stage.devicePixelRatio : 1f;
                delta = ctx.inputEvent.mouseWheelDelta / dpr;
            }
            catch { }

            if (Math.Abs(delta) < 0.001f) return;
            ctx.StopPropagation();
            ScrollBy(delta * (RowHeight + RowGap));
        }

        private void OnListTouchBegin(EventContext ctx)
        {
            if (ctx == null || _maxScrollY <= 0f) return;
            _pointerDown = true;
            _dragging = false;
            try { _dragStartStageY = ctx.inputEvent.y; }
            catch { _pointerDown = false; return; }
            _dragStartScrollY = _scrollY;
            HookStageDrag();
        }

        private void HookStageDrag()
        {
            if (_stageMoveHooked) return;
            try
            {
                if (_stageMoveCb == null) _stageMoveCb = new EventCallback1(OnStageTouchMove);
                if (_stageEndCb == null) _stageEndCb = new EventCallback1(OnStageTouchEnd);
                Stage.inst.onTouchMove.Add(_stageMoveCb);
                Stage.inst.onTouchEnd.Add(_stageEndCb);
                _stageMoveHooked = true;
            }
            catch { }
        }

        private void UnhookStageDrag()
        {
            if (!_stageMoveHooked) return;
            try
            {
                if (_stageMoveCb != null) Stage.inst.onTouchMove.Remove(_stageMoveCb);
                if (_stageEndCb != null) Stage.inst.onTouchEnd.Remove(_stageEndCb);
            }
            catch { }
            _stageMoveHooked = false;
            _pointerDown = false;
            _dragging = false;
        }

        private void OnStageTouchMove(EventContext ctx)
        {
            if (!_pointerDown || ctx == null) return;
            float curY;
            try { curY = ctx.inputEvent.y; }
            catch { return; }

            float dy = curY - _dragStartStageY;
            if (!_dragging && Math.Abs(dy) >= DragThresholdPixels)
            {
                _dragging = true;
            }
            if (_dragging)
            {
                SetScrollY(_dragStartScrollY - dy);
            }
        }

        private void OnStageTouchEnd(EventContext ctx)
        {
            UnhookStageDrag();
        }

        private void OnTitleTouchBegin(EventContext ctx)
        {
            if (_isUnifiedMode || ctx == null || _escParent == null || _escPanel == null) return;
            ctx.StopPropagation();

            Vector2 localPos;
            try
            {
                localPos = _escParent.GlobalToLocal(new Vector2(ctx.inputEvent.x, ctx.inputEvent.y));
            }
            catch
            {
                return;
            }

            _panelDragging = true;
            _panelMoved = false;
            _panelDragStartLocalX = localPos.x;
            _panelDragStartLocalY = localPos.y;
            _panelDragStartPanelX = _escPanel.x;
            _panelDragStartPanelY = _escPanel.y;
            HookPanelDrag();
        }

        private void HookPanelDrag()
        {
            if (_panelDragHooked) return;
            try
            {
                if (_panelDragMoveCb == null) _panelDragMoveCb = new EventCallback1(OnPanelDragMove);
                if (_panelDragEndCb == null) _panelDragEndCb = new EventCallback1(OnPanelDragEnd);
                Stage.inst.onTouchMove.Add(_panelDragMoveCb);
                Stage.inst.onTouchEnd.Add(_panelDragEndCb);
                _panelDragHooked = true;
            }
            catch { }
        }

        private void UnhookPanelDrag()
        {
            if (!_panelDragHooked) return;
            try
            {
                if (_panelDragMoveCb != null) Stage.inst.onTouchMove.Remove(_panelDragMoveCb);
                if (_panelDragEndCb != null) Stage.inst.onTouchEnd.Remove(_panelDragEndCb);
            }
            catch { }
            _panelDragHooked = false;
            _panelDragging = false;
            _panelMoved = false;
        }

        private void OnPanelDragMove(EventContext ctx)
        {
            if (!_panelDragging || ctx == null || _escParent == null || _escPanel == null) return;
            Vector2 localPos;
            try
            {
                localPos = _escParent.GlobalToLocal(new Vector2(ctx.inputEvent.x, ctx.inputEvent.y));
            }
            catch
            {
                return;
            }

            float dx = localPos.x - _panelDragStartLocalX;
            float dy = localPos.y - _panelDragStartLocalY;
            if (!_panelMoved && (Math.Abs(dx) >= 3f || Math.Abs(dy) >= 3f))
            {
                _panelMoved = true;
            }

            if (_panelMoved)
            {
                PanelRect clamped = EscPanelLayout.ClampPanelPosition(
                    _panelDragStartPanelX + dx,
                    _panelDragStartPanelY + dy,
                    _panelWidth,
                    _panelHeight,
                    _escParent.width,
                    _escParent.height);
                _hasUserPosition = true;
                _userPosX = clamped.X;
                _userPosY = clamped.Y;
                _escPanel.SetXY(_userPosX, _userPosY);
            }
        }

        private void OnPanelDragEnd(EventContext ctx)
        {
            bool moved = _panelMoved;
            UnhookPanelDrag();

            if (!moved)
            {
                long now = DateTime.UtcNow.Ticks;
                if (_lastTitleTapUtcTicks > 0 && now - _lastTitleTapUtcTicks <= TimeSpan.FromMilliseconds(350).Ticks)
                {
                    _hasUserPosition = false;
                    _lastTitleTapUtcTicks = 0;
                    _uiDirty = true;
                }
                else
                {
                    _lastTitleTapUtcTicks = now;
                }
            }
        }

        private void ScrollBy(float delta)
        {
            SetScrollY(_scrollY + delta);
        }

        private void SetScrollY(float target)
        {
            float clamped = Math.Max(0f, Math.Min(target, _maxScrollY));
            if (Math.Abs(clamped - _scrollY) < 0.25f) return;
            _scrollY = clamped;
            RenderRecordRows();
            RenderFooter();
        }

        // =====================================================================
        // 控件工厂
        // =====================================================================

        private void EnsureTabButtonCount(int count)
        {
            while (_tabButtons.Count < count)
            {
                var btn = new NativeUiKit.NativePillButton();
                NativeUiKit.NativePillButton captured = btn;
                btn.Root.onClick.Set((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    NativeUiKit.PlayButtonClickSound();
                    _activeTab = captured.BoundTab;
                    _uiDirty = true;
                });
                _tabBar.AddChild(btn.Root);
                _tabButtons.Add(btn);
            }
        }

        private RecordRowVisual CreateRecordRow()
        {
            var row = new RecordRowVisual();
            row.Root = new GComponent { touchable = true };
            row.Border = new GGraph { touchable = false };
            row.Bg = new GGraph { touchable = true };
            row.SlotStrip = new GGraph { touchable = false };

            row.RoundBg = new GGraph { touchable = false };
            row.RoundBg.SetXY(12f, (RowHeight - 24f) * 0.5f);
            row.RoundBg.SetSize(38f, 24f);
            row.RoundBg.DrawRoundRect(38f, 24f, RoundBadgeBg, BadgeRadius);

            row.RoundText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.RoundText.SetXY(12f, (RowHeight - 24f) * 0.5f);
            row.RoundText.SetSize(38f, 24f);

            row.AvatarStickerBg = new GGraph { touchable = false };
            row.AvatarStickerBg.SetXY(56f, (RowHeight - 40f) * 0.5f);
            row.AvatarStickerBg.SetSize(40f, 40f);
            row.AvatarStickerBg.DrawRoundRect(40f, 40f, StickerBgAlive, PillRadius);

            row.Avatar = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            row.Avatar.SetXY(58f, (RowHeight - 36f) * 0.5f);
            row.Avatar.SetSize(36f, 36f);

            row.CardBg = new GGraph { touchable = false };
            row.CardBg.SetXY(103f, (RowHeight - 48f) * 0.5f);
            row.CardBg.SetSize(34f, 48f);
            row.CardBg.DrawRoundRect(34f, 48f, CardThumbBgColor, BadgeRadius);

            row.CardThumb = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            row.CardThumb.SetXY(104f, (RowHeight - 46f) * 0.5f);
            row.CardThumb.SetSize(32f, 46f);

            row.CardTypeBadge = new GLoader
            {
                touchable = false,
                fill = FillType.ScaleFree,
                visible = false
            };
            row.CardTypeBadge.SetXY(122f, (RowHeight - 48f) * 0.5f - 2f);
            row.CardTypeBadge.SetSize(18f, 18f);

            row.CardFallbackGlyph = new GTextField { autoSize = AutoSizeType.None, singleLine = true, touchable = false, visible = false };
            row.CardFallbackGlyph.SetXY(103f, (RowHeight - 48f) * 0.5f);
            row.CardFallbackGlyph.SetSize(34f, 48f);

            row.PlayerNameText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.KindBg = new GGraph { touchable = false };
            row.KindText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.CardNameText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.DetailText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };

            row.Root.AddChild(row.Border);
            row.Root.AddChild(row.Bg);
            row.Root.AddChild(row.SlotStrip);
            row.Root.AddChild(row.RoundBg);
            row.Root.AddChild(row.RoundText);
            row.Root.AddChild(row.AvatarStickerBg);
            row.Root.AddChild(row.Avatar);
            row.Root.AddChild(row.CardBg);
            row.Root.AddChild(row.CardThumb);
            row.Root.AddChild(row.CardTypeBadge);
            row.Root.AddChild(row.CardFallbackGlyph);
            row.Root.AddChild(row.PlayerNameText);
            row.Root.AddChild(row.KindBg);
            row.Root.AddChild(row.KindText);
            row.Root.AddChild(row.CardNameText);
            row.Root.AddChild(row.DetailText);

            RecordRowVisual captured = row;
            row.Root.onClick.Set((EventContext ctx) =>
            {
                if (_dragging) return;
                ctx.StopPropagation();
                if (captured.BoundSequence <= 0) return;
                NativeUiKit.PlayButtonClickSound();
                _selectedSequence = _isWideShowcase
                    ? captured.BoundSequence
                    : (_selectedSequence == captured.BoundSequence ? 0 : captured.BoundSequence);
                RenderRecordRows();
                RenderDetailBox();
            });

            return row;
        }

        // =====================================================================
        // 游戏数据解析辅助
        // =====================================================================

        private void ComputeQuickTotals(MatchPlayerStatsStore statsStore, out int teamDmg, out int totalCards)
        {
            teamDmg = 0;
            totalCards = 0;
            if (statsStore == null) return;
            for (int i = 0; i < _players.Count; i++)
            {
                PlayerMatchStats st = statsStore.GetPlayerStats(_players[i].PlayerId);
                teamDmg += st.EffectiveDamage;
                totalCards += st.CardsPlayed;
            }
        }

        private static bool IsReplaySession(GameLogicManager gm)
        {
            try
            {
                var replay = gm?.replay?.Session;
                return replay != null && replay.IsReplay;
            }
            catch
            {
                return false;
            }
        }

        private void CollectPlayers(GameLogicManager gm, long effectiveSelfId, long realAccountId, bool queryAutoLike)
        {
            _players.Clear();
            _playerLookup.Clear();
            BattleLogic battle = gm?.battle;
            List<BattlePlayerData> list = battle?.PlayerDatas;
            if (list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                BattlePlayerData pd = list[i];
                RoomPlayer player = pd?.player;
                if (player == null || player.Id == 0 || pd.characterType != CharacterType.Hero) continue;

                string heroPhoto = player.standingPainting != null ? player.standingPainting.ProfilePhoto : null;
                string headUrl = SafeGetHeadUrl(player);
                string avatar = !string.IsNullOrEmpty(heroPhoto) ? heroPhoto : headUrl;

                bool hasHp = false;
                int hp = 0;
                int maxHp = 0;
                int level = 0;
                bool isOffline = false;
                try
                {
                    if (pd.Property != null)
                    {
                        if (pd.Property.HP != null)
                        {
                            hasHp = true;
                            hp = pd.Property.HP.Value;
                            maxHp = pd.Property.maxHP;
                        }
                        if (pd.Property.level != null)
                        {
                            level = pd.Property.level.Value;
                        }
                        if (pd.Property.Online != null)
                        {
                            isOffline = !pd.Property.Online.Value;
                        }
                    }
                }
                catch { }

                bool isBot = player.IsBot;
                bool isSelfAccount = realAccountId != 0 && player.Id == realAccountId;
                bool isMuted = gm.lockExpressionPlayerID != null && gm.lockExpressionPlayerID.Contains(player.Id);
                int likeSkipReasonCode = (queryAutoLike && !isBot && !isSelfAccount)
                    ? _autoThanks.GetPlayerLikeSkipReasonCode(player.Id, isMuted, isOffline)
                    : AutoThanksBridge.SkipReasonUnavailable;

                var entry = new PlayerEntry
                {
                    PlayerId = player.Id,
                    Slot = player.Slot,
                    IsSelf = effectiveSelfId != 0 && player.Id == effectiveSelfId,
                    IsSelfAccount = isSelfAccount,
                    IsBot = isBot,
                    IsMuted = isMuted,
                    IsOffline = isOffline,
                    LikeSkipReasonCode = likeSkipReasonCode,
                    RawData = pd,
                    Nick = SafeGetNick(player),
                    AvatarUrl = avatar,
                    HasLiveHp = hasHp,
                    LiveHp = hp,
                    LiveMaxHp = maxHp,
                    LiveLevel = level
                };
                _players.Add(entry);
                _playerLookup[entry.PlayerId] = entry;
            }

            _players.Sort((a, b) =>
            {
                if (a.IsSelf != b.IsSelf) return a.IsSelf ? 1 : -1;
                int slotCmp = a.Slot.CompareTo(b.Slot);
                return slotCmp != 0 ? slotCmp : a.PlayerId.CompareTo(b.PlayerId);
            });

            var sig = new StringBuilder(_players.Count * 40);
            for (int i = 0; i < _players.Count; i++)
            {
                PlayerEntry p = _players[i];
                if (i > 0) sig.Append('|');
                sig.Append(p.PlayerId).Append(':')
                   .Append(p.Slot).Append(':')
                   .Append(p.IsSelf ? '1' : '0')
                   .Append(p.IsSelfAccount ? '1' : '0')
                   .Append(p.IsBot ? '1' : '0').Append(':')
                   .Append(p.LikeSkipReasonCode).Append(':')
                   .Append(p.LiveHp).Append('/').Append(p.LiveMaxHp).Append('L').Append(p.LiveLevel).Append(':')
                   .Append(p.Nick);
            }
            string signature = sig.ToString();
            if (!string.Equals(_lastPlayersSignature, signature, StringComparison.Ordinal))
            {
                _lastPlayersSignature = signature;
                _uiDirty = true;
            }
        }

        private void TryOpenNativeProfile(BattlePlayerData data)
        {
            RoomPlayer player = data?.player;
            if (_lastGm == null || _lastGm.account == null || _lastUiManager == null || _lastSettingWin == null) return;
            if (player == null || player.Id == 0 || player.IsBot) return;
            if (_profileRequestPending && DateTime.UtcNow < _profileRequestExpireUtc) return;
            if (!Permissions.Require(ModPermission.ReadGameState, "PlayerBehaviorMod.OpenPlayerProfile")) return;

            try
            {
                _profileRequestPending = true;
                _profileRequestExpireUtc = DateTime.UtcNow.AddSeconds(2.5);

                long myAccountId = _lastGm.account.GetPlayerID();
                long reqId = (myAccountId != 0 && player.Id == myAccountId) ? 0L : player.Id;
                string rawNick = SafeGetRawNick(player);
                int level = player.Level;
                string headUrl = player.HeadURL() ?? string.Empty;
                (string, bool) labelData = player.AccountBackgroundURL();

                _lastOnInfo?.Invoke("正在从局内菜单打开原生玩家资料页：" + rawNick + " (" + player.Id + ")");
                _lastGm.account.RequestGetShowPlayerC2S(reqId, rawNick, level, headUrl, labelData, () =>
                {
                    _profileRequestPending = false;
                });

                _friendOverlay.Tick(_lastUiManager, _lastSettingWin);
            }
            catch (Exception ex)
            {
                _profileRequestPending = false;
                _lastOnInfo?.Invoke("打开玩家原生资料页失败：" + ex.Message);
            }
        }

        private static string SafeGetRawNick(RoomPlayer player)
        {
            try
            {
                string nick = player.GetNick(false);
                if (!string.IsNullOrEmpty(nick)) return nick;
            }
            catch { }
            return player.Id.ToString();
        }

        private static void ResolveLikeButtonVisual(int reasonCode, out string label, out Color bg)
        {
            switch (reasonCode)
            {
                case AutoThanksBridge.SkipReasonMatchSkipped:
                    label = Text(UiTextKey.BtnLikeSkipShort);
                    bg = LikeSkipBg;
                    break;
                case AutoThanksBridge.SkipReasonMuted:
                    label = Text(UiTextKey.BtnLikeMutedShort);
                    bg = LikeMutedBg;
                    break;
                case AutoThanksBridge.SkipReasonConfigExcluded:
                    label = Text(UiTextKey.BtnLikeBlacklistShort);
                    bg = LikeBlacklistBg;
                    break;
                case AutoThanksBridge.SkipReasonOffline:
                    label = Text(UiTextKey.BtnLikeOfflineShort);
                    bg = LikeOfflineBg;
                    break;
                default:
                    label = Text(UiTextKey.BtnLikeOnShort);
                    bg = LikeOnBg;
                    break;
            }
        }

        private string ResolvePlayerNick(long playerId, out string avatarUrl, out int slot)
        {
            if (_playerLookup.TryGetValue(playerId, out PlayerEntry entry))
            {
                avatarUrl = entry.AvatarUrl;
                slot = entry.Slot;
                return entry.Nick;
            }

            avatarUrl = null;
            slot = 4;
            if (_lastStore != null && _lastStore.TryGetEntityName(playerId, out string cachedName) && !string.IsNullOrEmpty(cachedName))
            {
                string cleaned = EscPanelLayout.NormalizeDisplayNick(cachedName);
                if (!string.IsNullOrEmpty(cleaned)) return cleaned;
            }

            try
            {
                BattlePlayerData pd = _lastGm?.battle?.GetPlayerDataById(playerId);
                if (pd != null)
                {
                    if (pd.characterType == CharacterType.Hero && pd.player != null) slot = pd.player.Slot;
                    string resolved = PlayerBehaviorModMain.ResolveBattleEntityName(pd);
                    if (!string.IsNullOrEmpty(resolved))
                    {
                        _lastStore?.RegisterEntityName(playerId, resolved);
                        return resolved;
                    }
                }
            }
            catch { }

            try
            {
                var roomPlayers = _lastGm?.room?.curRoomInfo?.Players;
                if (roomPlayers != null)
                {
                    for (int i = 0; i < roomPlayers.Count; i++)
                    {
                        RoomPlayer rp = roomPlayers[i];
                        if (rp == null || rp.Id != playerId) continue;
                        slot = rp.Slot;
                        string resolved = PlayerBehaviorModMain.ResolveRoomPlayerName(rp);
                        if (!string.IsNullOrEmpty(resolved))
                        {
                            _lastStore?.RegisterEntityName(playerId, resolved);
                            return resolved;
                        }
                    }
                }
            }
            catch { }

            try
            {
                string nick = EscPanelLayout.NormalizeDisplayNick(CesiumLoader.SDK.Gameplay.Players.Nick(playerId));
                if (!string.IsNullOrEmpty(nick) && !nick.StartsWith("P", StringComparison.Ordinal))
                {
                    return nick;
                }
            }
            catch { }

            return Text(UiTextKey.UnknownTarget);
        }

        private static string ResolveCardImageUrl(CardPlayRecord record)
        {
            if (record == null || !record.IsResolved || record.IsSkill) return null;
            try
            {
                CardInfoConfigure cfg = record.CardId.GetCardConfigure();
                if (cfg == null) return null;
                string img = cfg.GetImage();
                return !string.IsNullOrEmpty(img) ? img : null;
            }
            catch
            {
                return null;
            }
        }

        private static string ResolveCardTypeBadgeUrl(int cardId)
        {
            if (cardId <= 0) return null;
            try
            {
                CardInfoConfigure cfg = cardId.GetCardConfigure();
                return cfg != null ? NativeUiKit.GetCardTypeBadgeUrl(cfg.CardType) : null;
            }
            catch
            {
                return null;
            }
        }

        private static string ResolveRecordTitle(CardPlayRecord record, out Color color)
        {
            if (record == null)
            {
                color = CardUnknownTextColor;
                return string.Empty;
            }

            if (record.IsSkill)
            {
                color = CardSkillTextColor;
                return ResolveSkillName(record.CardId);
            }

            if (!record.IsResolved)
            {
                color = CardUnknownTextColor;
                return Text(UiTextKey.UnknownBattleCard);
            }

            try
            {
                CardInfoConfigure cfg = record.CardId.GetCardConfigure();
                if (cfg != null)
                {
                    color = CardTypeColor(cfg.CardType);
                    string localized = cfg.NameID.GetLocal(UIStringType.Card);
                    if (!string.IsNullOrEmpty(localized)) return localized;
                }
            }
            catch { }

            color = TitleColor;
            return "#" + record.CardId;
        }

        private string BuildRowSubText(CardPlayRecord record)
        {
            if (record == null) return string.Empty;

            var sb = new StringBuilder();
            if (record.Kind == CardPlayKind.QuickCard && record.OriginalCardId > 0)
            {
                sb.Append(Text(UiTextKey.RespondsPrefix)).Append(ResolveCardNameOnly(record.OriginalCardId));
            }

            if (record.TargetPlayerIds != null && record.TargetPlayerIds.Length > 0)
            {
                if (sb.Length > 0) sb.Append("  \u00B7  ");
                sb.Append(Text(UiTextKey.TargetPrefix));
                for (int i = 0; i < record.TargetPlayerIds.Length; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(ResolvePlayerNick(record.TargetPlayerIds[i], out _, out _));
                }
            }

            if (sb.Length > 0) return sb.ToString();

            if (!record.IsResolved)
            {
                return Text(UiTextKey.PendingRevealHint);
            }

            string desc = ResolveRecordDescription(record);
            return Truncate(desc, 34);
        }

        private static string BuildCardMetaTag(CardPlayRecord record)
        {
            if (record == null || !record.IsResolved) return string.Empty;
            if (record.IsSkill) return "[" + Text(UiTextKey.KindSkill) + "]";

            try
            {
                CardInfoConfigure cfg = record.CardId.GetCardConfigure();
                if (cfg == null) return string.Empty;
                string typeText = CardTypeLabel(cfg.CardType);
                if (cfg.Cost > 0)
                {
                    return "[" + typeText + " \u00B7 " + Text(UiTextKey.CostPrefix) + cfg.Cost + "]";
                }
                return "[" + typeText + "]";
            }
            catch
            {
                return string.Empty;
            }
        }

        private string ResolveRecordDescription(CardPlayRecord record)
        {
            if (record == null) return string.Empty;
            if (!record.IsResolved) return Text(UiTextKey.UnknownBattleCardDesc);

            if (record.IsSkill)
            {
                try
                {
                    if (StaticConfigure.Skill != null &&
                        StaticConfigure.Skill.InfoDict.TryGetValue(record.CardId, out SkillInfoConfigure skillCfg) &&
                        skillCfg != null)
                    {
                        string sdesc = skillCfg.DescID.GetLocal(UIStringType.Skill);
                        if (!string.IsNullOrEmpty(sdesc)) return EscPanelLayout.CleanCardDescription(sdesc);
                    }
                }
                catch { }
                return Text(UiTextKey.NoDescription);
            }

            try
            {
                var cardActions = _lastGm?.card?.cardActions;
                if (cardActions != null && cardActions.TryGetValue(record.CardId, out Card cardAction) && cardAction != null)
                {
                    string dynamicDesc = cardAction.CardDescription(record.PlayerId, replaceDamage: true);
                    if (!string.IsNullOrEmpty(dynamicDesc)) return EscPanelLayout.CleanCardDescription(dynamicDesc);
                }
            }
            catch { }

            try
            {
                CardInfoConfigure cfg = record.CardId.GetCardConfigure();
                if (cfg != null)
                {
                    string cdesc = cfg.DescId.GetLocal(UIStringType.Card);
                    if (!string.IsNullOrEmpty(cdesc)) return EscPanelLayout.CleanCardDescription(cdesc);
                }
            }
            catch { }
            return Text(UiTextKey.NoDescription);
        }

        private static string ResolveCardNameOnly(int cardId)
        {
            if (cardId <= 0) return "?";
            try
            {
                CardInfoConfigure cfg = cardId.GetCardConfigure();
                if (cfg != null)
                {
                    string n = cfg.NameID.GetLocal(UIStringType.Card);
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            catch { }
            return "#" + cardId;
        }

        private static string ResolveSkillName(int skillId)
        {
            if (skillId <= 0) return Text(UiTextKey.KindSkill);
            try
            {
                if (StaticConfigure.Skill != null &&
                    StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out SkillInfoConfigure cfg) &&
                    cfg != null)
                {
                    string n = cfg.NameID.GetLocal(UIStringType.Skill);
                    if (!string.IsNullOrEmpty(n)) return n;
                }
            }
            catch { }
            return Text(UiTextKey.KindSkill) + " #" + skillId;
        }

        private static void ResolveModeBadge(GameLogicManager gm, bool isWatcher, bool isReplay, out string label, out string kind)
        {
            if (isReplay)
            {
                label = Text(UiTextKey.ModeReplay);
                kind = "REPLAY";
                return;
            }

            if (isWatcher)
            {
                label = Text(UiTextKey.ModeWatch);
                kind = "WATCH";
                return;
            }

            try
            {
                RoomInfo info = gm?.room?.curRoomInfo;
                if (info != null && info.IsPVE())
                {
                    label = "PVE";
                    kind = "PVE";
                    return;
                }
            }
            catch { }

            label = "PVP";
            kind = "PVP";
        }

        private static Color KindBadgeColor(CardPlayKind kind)
        {
            switch (kind)
            {
                case CardPlayKind.EffectCard: return KindEffectBg;
                case CardPlayKind.BattleAttack: return KindAttackBg;
                case CardPlayKind.BattleDefend: return KindDefendBg;
                case CardPlayKind.BattleCard: return KindBattleBg;
                case CardPlayKind.QuickCard: return KindQuickBg;
                case CardPlayKind.Skill: return KindSkillBg;
                default: return KindEffectBg;
            }
        }

        private static string KindShortLabel(CardPlayKind kind)
        {
            switch (kind)
            {
                case CardPlayKind.EffectCard: return Text(UiTextKey.KindEffect);
                case CardPlayKind.BattleAttack: return Text(UiTextKey.KindAttack);
                case CardPlayKind.BattleDefend: return Text(UiTextKey.KindDefend);
                case CardPlayKind.BattleCard: return Text(UiTextKey.KindBattle);
                case CardPlayKind.QuickCard: return Text(UiTextKey.KindQuick);
                case CardPlayKind.Skill: return Text(UiTextKey.KindSkill);
                default: return Text(UiTextKey.KindEffect);
            }
        }

        private static Color CardTypeColor(CardType type)
        {
            switch (type)
            {
                case CardType.Attack: return CardAttackTextColor;
                case CardType.Defend: return CardDefendTextColor;
                case CardType.Effect: return CardEffectTextColor;
                case CardType.Counter: return CardCounterTextColor;
                case CardType.Event:
                case CardType.Luck:
                case CardType.Jinx:
                case CardType.Curse:
                case CardType.Build:
                    return CardSpecialTextColor;
                default:
                    return TitleColor;
            }
        }

        private static string CardTypeLabel(CardType type)
        {
            switch (type)
            {
                case CardType.Attack: return Text(UiTextKey.CardTypeAttack);
                case CardType.Defend: return Text(UiTextKey.CardTypeDefend);
                case CardType.Effect: return Text(UiTextKey.CardTypeEffect);
                case CardType.Counter: return Text(UiTextKey.CardTypeCounter);
                case CardType.Event: return Text(UiTextKey.CardTypeEvent);
                case CardType.Build: return Text(UiTextKey.CardTypeBuild);
                default: return Text(UiTextKey.CardTypeOther);
            }
        }

        private static SettingInBattleWindow GetCachedWindow(UIManager uiManager)
        {
            if (uiManager == null || CachedSettingInBattleField == null) return null;
            return CachedSettingInBattleField.GetValue(uiManager) as SettingInBattleWindow;
        }

        private static void ConsiderAnchor(GObject obj, ref float minX, ref float maxX, ref float anchorY, bool preferTop)
        {
            if (obj == null || !obj.visible || obj.width <= 1f || obj.height <= 1f) return;
            float left = obj.x;
            float right = obj.x + obj.width;
            if (left < minX) minX = left;
            if (right > maxX) maxX = right;
            if (preferTop && anchorY < 0f) anchorY = obj.y;
        }

        private static string SafeGetHeadUrl(RoomPlayer player)
        {
            try { return player.HeadURL(); }
            catch { return null; }
        }

        private static string SafeGetNick(RoomPlayer player)
        {
            try
            {
                string nick = EscPanelLayout.NormalizeDisplayNick(player.GetNick(true));
                if (!string.IsNullOrEmpty(nick)) return nick;
            }
            catch { }
            return player.Id.ToString();
        }

        private static string ResolveFont(GTextField sample)
        {
            try
            {
                if (sample != null && sample.textFormat != null && !string.IsNullOrEmpty(sample.textFormat.font))
                    return sample.textFormat.font;
            }
            catch { }
            return null;
        }

        private static void ApplyFont(GTextField field, string fontName, int size, Color color, AlignType align, bool bold)
        {
            var tf = new TextFormat
            {
                size = size,
                color = color,
                bold = bold
            };
            if (!string.IsNullOrEmpty(fontName)) tf.font = fontName;
            field.textFormat = tf;
            field.align = align;
            field.verticalAlign = VertAlignType.Middle;
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text ?? string.Empty;
            return text.Substring(0, Math.Max(1, maxChars - 1)) + "\u2026";
        }

        private void HideEscPanel()
        {
            _friendOverlay.Close();
            UnhookStageDrag();
            UnhookPanelDrag();
            _nativeEsc.OnWindowHidden();
            if (_escPanel != null && !_escPanel.isDisposed)
                _escPanel.visible = false;
        }

        private void DisposeEscPanel()
        {
            UnhookStageDrag();
            UnhookPanelDrag();
            if (_classicHeaderDrag != null && !_classicHeaderDrag.isDisposed)
            {
                try { _classicHeaderDrag.onTouchBegin.Remove(OnTitleTouchBegin); } catch { }
            }
            if (_listViewport != null && !_listViewport.isDisposed)
            {
                try { _listViewport.rootContainer.onMouseWheel.Remove(OnListMouseWheel); } catch { }
                try { _listViewport.onTouchBegin.Remove(OnListTouchBegin); } catch { }
            }

            if (_previewCard != null)
            {
                try
                {
                    if (_previewCard.parent != null) _previewCard.parent.RemoveChild(_previewCard, true);
                    else if (!_previewCard.isDisposed) _previewCard.Dispose();
                }
                catch { }
            }
            _previewCard = null;
            _previewCardTried = false;
            _lastPreviewCardSeq = -1;

            if (_escPanel != null)
            {
                try
                {
                    if (_escPanel.parent != null)
                        _escPanel.parent.RemoveChild(_escPanel, true);
                    else if (!_escPanel.isDisposed)
                        _escPanel.Dispose();
                }
                catch { }
            }

            _escPanel = null;
            _shellBox = null;
            _classicHeaderDrag = null;
            _classicTitleText = null;
            _classicRestoreHubBtn = null;
            _headerDivider = null;
            _tabBar = null;
            _sortButton = null;
            _statsContainer = null;
            _kpiStripHost = null;
            _kpiItems = null;
            _statsCardsHost = null;
            _statsEmptyText = null;
            _filterBar = null;
            _listViewport = null;
            _listHitArea = null;
            _emptyText = null;
            _scrollTrack = null;
            _scrollThumb = null;
            _detailBox = null;
            _detailFrame = null;
            _detailSpotlight = null;
            _detailDivider = null;
            _previewCardHost = null;
            _detailTitle = null;
            _detailMeta = null;
            _detailBody = null;
            _detailPlaceholder = null;
            _footerStatus = null;
            _pageUpBtn = null;
            _pageDownBtn = null;
            _escParent = null;
            _lastGm = null;
            _lastStore = null;
            _lastStatsStore = null;
            _lastConfig = null;
            _tabButtons.Clear();
            _filterChips.Clear();
            _rowPool.Clear();
            _statsCards.Clear();
            _panelWidth = 0f;
            _panelHeight = 0f;
            _mountLogged = false;
        }

        // =====================================================================
        // 四语本地化文案
        // =====================================================================

        private enum UiTextKey
        {
            HubHeaderTitle,
            RailActionsCaption,
            BtnFriends,
            BtnUseClassicEsc,
            BtnUseUnifiedEsc,
            RailSummaryTitle,
            RailSummaryBodyFmt,
            RailHotkeyHintFmt,
            RailHotkeyEscOnly,
            ModeWatch,
            ModeReplay,
            PanelTitle,
            TabCardHistory,
            TabMatchStats,
            StatsEmpty,
            KpiDamage,
            KpiGold,
            KpiKills,
            KpiCards,
            KpiSteps,
            MetricDamage,
            RawDamageFmt,
            MetricGold,
            MetricTransfer,
            MetricKills,
            MetricDeaths,
            MetricCards,
            MetricSteps,
            SelfBadge,
            DeadBadge,
            BtnProfile,
            BtnLikeOnShort,
            BtnLikeSkipShort,
            BtnLikeMutedShort,
            BtnLikeBlacklistShort,
            BtnLikeOfflineShort,
            StatsFooterHintFmt,
            StatsFooterNoteOnly,
            SortNewest,
            SortOldest,
            FilterOthers,
            FilterAll,
            SelfSuffix,
            EmptyOthers,
            EmptyAll,
            KindEffect,
            KindAttack,
            KindDefend,
            KindBattle,
            KindQuick,
            KindSkill,
            CardTypeAttack,
            CardTypeDefend,
            CardTypeEffect,
            CardTypeCounter,
            CardTypeEvent,
            CardTypeBuild,
            CardTypeOther,
            CostPrefix,
            RespondsPrefix,
            TargetPrefix,
            UnknownBattleCard,
            UnknownTarget,
            PendingRevealHint,
            UnknownBattleCardDesc,
            NoDescription,
            DetailEmptyPreview,
            DetailHintTitle,
            DetailHintBody,
            FooterEmpty,
            FooterFormat
        }

        private static LanguageType ResolveLanguage()
        {
            try { return GameSettings.GetLanguagesType(); }
            catch { return LanguageType.SimplifiedChinese; }
        }

        private static string Text(UiTextKey key)
        {
            LanguageType lang = ResolveLanguage();

            switch (lang)
            {
                case LanguageType.TraditionalChinese:
                    switch (key)
                    {
                        case UiTextKey.HubHeaderTitle: return "對局選單 · 玩家行為統計";
                        case UiTextKey.RailActionsCaption: return "快速操作";
                        case UiTextKey.BtnFriends: return "好友";
                        case UiTextKey.BtnUseClassicEsc: return "原版介面";
                        case UiTextKey.BtnUseUnifiedEsc: return "新版選單";
                        case UiTextKey.RailSummaryTitle: return "本局速覽";
                        case UiTextKey.RailSummaryBodyFmt: return "回合 R{0} · 傷害 {1}\n累計出牌 {2} 張";
                        case UiTextKey.RailHotkeyHintFmt: return "ESC 返回 · [{0}] 懸浮窗";
                        case UiTextKey.RailHotkeyEscOnly: return "按 ESC 返回對局";
                        case UiTextKey.ModeWatch: return "觀戰";
                        case UiTextKey.ModeReplay: return "回放";
                        case UiTextKey.PanelTitle: return "玩家行為統計";
                        case UiTextKey.TabCardHistory: return "出牌紀錄";
                        case UiTextKey.TabMatchStats: return "本局數據";
                        case UiTextKey.StatsEmpty: return "暫無玩家數據";
                        case UiTextKey.KpiDamage: return "團隊有效傷害";
                        case UiTextKey.KpiGold: return "累計星幣";
                        case UiTextKey.KpiKills: return "擊倒怪物";
                        case UiTextKey.KpiCards: return "累計出牌";
                        case UiTextKey.KpiSteps: return "累計步數";
                        case UiTextKey.MetricDamage: return "有效傷害";
                        case UiTextKey.RawDamageFmt: return "(原始 {0})";
                        case UiTextKey.MetricGold: return "星幣";
                        case UiTextKey.MetricTransfer: return "轉帳 出/收";
                        case UiTextKey.MetricKills: return "擊怪";
                        case UiTextKey.MetricDeaths: return "倒地";
                        case UiTextKey.MetricCards: return "出牌";
                        case UiTextKey.MetricSteps: return "步數";
                        case UiTextKey.SelfBadge: return "我";
                        case UiTextKey.DeadBadge: return "已倒地";
                        case UiTextKey.BtnProfile: return "資料";
                        case UiTextKey.BtnLikeOnShort: return "自動讚";
                        case UiTextKey.BtnLikeSkipShort: return "本局不讚";
                        case UiTextKey.BtnLikeMutedShort: return "已屏蔽";
                        case UiTextKey.BtnLikeBlacklistShort: return "黑名單";
                        case UiTextKey.BtnLikeOfflineShort: return "斷線不讚";
                        case UiTextKey.StatsFooterHintFmt: return "局內按住 [{0}] 快速檢視 · 有效傷害去溢傷 · 步數不含傳送";
                        case UiTextKey.StatsFooterNoteOnly: return "有效傷害去溢傷與共享血量鏡像 · 轉帳含 ATM/漢娜 · 步數不含傳送";
                        case UiTextKey.SortNewest: return "↓ 最新在前";
                        case UiTextKey.SortOldest: return "↑ 時間順序";
                        case UiTextKey.FilterOthers: return "僅他人";
                        case UiTextKey.FilterAll: return "全部";
                        case UiTextKey.SelfSuffix: return "(我)";
                        case UiTextKey.EmptyOthers: return "目前尚無其他玩家的出牌紀錄";
                        case UiTextKey.EmptyAll: return "本局尚無出牌紀錄";
                        case UiTextKey.KindEffect: return "效果";
                        case UiTextKey.KindAttack: return "進攻";
                        case UiTextKey.KindDefend: return "防守";
                        case UiTextKey.KindBattle: return "戰鬥";
                        case UiTextKey.KindQuick: return "跟牌";
                        case UiTextKey.KindSkill: return "技能";
                        case UiTextKey.CardTypeAttack: return "攻擊牌";
                        case UiTextKey.CardTypeDefend: return "防禦牌";
                        case UiTextKey.CardTypeEffect: return "效果牌";
                        case UiTextKey.CardTypeCounter: return "反擊牌";
                        case UiTextKey.CardTypeEvent: return "事件牌";
                        case UiTextKey.CardTypeBuild: return "建築牌";
                        case UiTextKey.CardTypeOther: return "卡牌";
                        case UiTextKey.CostPrefix: return "費用 ";
                        case UiTextKey.RespondsPrefix: return "跟牌：";
                        case UiTextKey.TargetPrefix: return "目標：";
                        case UiTextKey.UnknownBattleCard: return "未知戰鬥牌";
                        case UiTextKey.UnknownTarget: return "未知目標";
                        case UiTextKey.PendingRevealHint: return "等待戰鬥快照揭曉卡面…";
                        case UiTextKey.UnknownBattleCardDesc: return "伺服器尚未下發此戰鬥牌的明牌資訊。";
                        case UiTextKey.NoDescription: return "暫無卡牌效果說明。";
                        case UiTextKey.DetailEmptyPreview: return "點選左側出牌紀錄\n預覽原生卡面與效果";
                        case UiTextKey.DetailHintTitle: return "卡牌詳情預覽";
                        case UiTextKey.DetailHintBody: return "點擊左側紀錄查看原生卡面與完整效果說明，支援滾輪/拖曳/翻頁。";
                        case UiTextKey.FooterEmpty: return "0 筆紀錄";
                        case UiTextKey.FooterFormat: return "共 {0} 筆 · 捲動 {1}%";
                    }
                    break;
                case LanguageType.English:
                    switch (key)
                    {
                        case UiTextKey.HubHeaderTitle: return "Battle Menu · Player Behavior Stats";
                        case UiTextKey.RailActionsCaption: return "ACTIONS";
                        case UiTextKey.BtnFriends: return "Friends";
                        case UiTextKey.BtnUseClassicEsc: return "Classic UI";
                        case UiTextKey.BtnUseUnifiedEsc: return "Unified UI";
                        case UiTextKey.RailSummaryTitle: return "Match Summary";
                        case UiTextKey.RailSummaryBodyFmt: return "Round R{0} · Dmg {1}\n{2} Cards Played";
                        case UiTextKey.RailHotkeyHintFmt: return "ESC Resume · Hold [{0}]";
                        case UiTextKey.RailHotkeyEscOnly: return "Press ESC to Resume";
                        case UiTextKey.ModeWatch: return "Spectate";
                        case UiTextKey.ModeReplay: return "Replay";
                        case UiTextKey.PanelTitle: return "Player Behavior Stats";
                        case UiTextKey.TabCardHistory: return "Card Plays";
                        case UiTextKey.TabMatchStats: return "Match Stats";
                        case UiTextKey.StatsEmpty: return "No player stats yet";
                        case UiTextKey.KpiDamage: return "Team Eff. Dmg";
                        case UiTextKey.KpiGold: return "Total Gold";
                        case UiTextKey.KpiKills: return "Monster KOs";
                        case UiTextKey.KpiCards: return "Total Cards";
                        case UiTextKey.KpiSteps: return "Total Steps";
                        case UiTextKey.MetricDamage: return "Eff. Dmg";
                        case UiTextKey.RawDamageFmt: return "(Raw {0})";
                        case UiTextKey.MetricGold: return "Gold";
                        case UiTextKey.MetricTransfer: return "Xfer S/R";
                        case UiTextKey.MetricKills: return "KOs";
                        case UiTextKey.MetricDeaths: return "Downs";
                        case UiTextKey.MetricCards: return "Cards";
                        case UiTextKey.MetricSteps: return "Steps";
                        case UiTextKey.SelfBadge: return "ME";
                        case UiTextKey.DeadBadge: return "DOWN";
                        case UiTextKey.BtnProfile: return "Profile";
                        case UiTextKey.BtnLikeOnShort: return "Auto Like";
                        case UiTextKey.BtnLikeSkipShort: return "Skip";
                        case UiTextKey.BtnLikeMutedShort: return "Muted";
                        case UiTextKey.BtnLikeBlacklistShort: return "Blocked";
                        case UiTextKey.BtnLikeOfflineShort: return "Offline";
                        case UiTextKey.StatsFooterHintFmt: return "Hold [{0}] for quick overlay · Eff dmg excl. overkill · Steps excl. teleports";
                        case UiTextKey.StatsFooterNoteOnly: return "Eff dmg excl. overkill & mirrors · Transfers incl. ATM/Hannah · Steps excl. teleports";
                        case UiTextKey.SortNewest: return "↓ Newest";
                        case UiTextKey.SortOldest: return "↑ Oldest";
                        case UiTextKey.FilterOthers: return "Others";
                        case UiTextKey.FilterAll: return "All";
                        case UiTextKey.SelfSuffix: return " (Me)";
                        case UiTextKey.EmptyOthers: return "No card plays from other players yet";
                        case UiTextKey.EmptyAll: return "No card plays recorded in this match";
                        case UiTextKey.KindEffect: return "Effect";
                        case UiTextKey.KindAttack: return "Atk";
                        case UiTextKey.KindDefend: return "Def";
                        case UiTextKey.KindBattle: return "Battle";
                        case UiTextKey.KindQuick: return "Quick";
                        case UiTextKey.KindSkill: return "Skill";
                        case UiTextKey.CardTypeAttack: return "Attack";
                        case UiTextKey.CardTypeDefend: return "Defense";
                        case UiTextKey.CardTypeEffect: return "Effect";
                        case UiTextKey.CardTypeCounter: return "Counter";
                        case UiTextKey.CardTypeEvent: return "Event";
                        case UiTextKey.CardTypeBuild: return "Build";
                        case UiTextKey.CardTypeOther: return "Card";
                        case UiTextKey.CostPrefix: return "Cost ";
                        case UiTextKey.RespondsPrefix: return "Follows: ";
                        case UiTextKey.TargetPrefix: return "Target: ";
                        case UiTextKey.UnknownBattleCard: return "Unknown Battle Card";
                        case UiTextKey.UnknownTarget: return "Unknown";
                        case UiTextKey.PendingRevealHint: return "Waiting for battle snapshot reveal...";
                        case UiTextKey.UnknownBattleCardDesc: return "The server has not revealed this battle card yet.";
                        case UiTextKey.NoDescription: return "No card description available.";
                        case UiTextKey.DetailEmptyPreview: return "Select a play on the left\nto preview the card";
                        case UiTextKey.DetailHintTitle: return "Card Preview";
                        case UiTextKey.DetailHintBody: return "Click a record to inspect the native card art and full effect details.";
                        case UiTextKey.FooterEmpty: return "0 plays";
                        case UiTextKey.FooterFormat: return "{0} plays · {1}%";
                    }
                    break;
                case LanguageType.Japanese:
                    switch (key)
                    {
                        case UiTextKey.HubHeaderTitle: return "対戦メニュー · プレイヤー行動統計";
                        case UiTextKey.RailActionsCaption: return "メニュー操作";
                        case UiTextKey.BtnFriends: return "フレンド";
                        case UiTextKey.BtnUseClassicEsc: return "従来UI";
                        case UiTextKey.BtnUseUnifiedEsc: return "新メニュー";
                        case UiTextKey.RailSummaryTitle: return "試合サマリー";
                        case UiTextKey.RailSummaryBodyFmt: return "ラウンド R{0} · ダメ {1}\n累計使用 {2} 枚";
                        case UiTextKey.RailHotkeyHintFmt: return "ESC 戻る · [{0}] 長押し";
                        case UiTextKey.RailHotkeyEscOnly: return "ESC で対戦に戻る";
                        case UiTextKey.ModeWatch: return "観戦";
                        case UiTextKey.ModeReplay: return "リプレイ";
                        case UiTextKey.PanelTitle: return "プレイヤー行動統計";
                        case UiTextKey.TabCardHistory: return "カード履歴";
                        case UiTextKey.TabMatchStats: return "試合データ";
                        case UiTextKey.StatsEmpty: return "プレイヤーデータなし";
                        case UiTextKey.KpiDamage: return "チーム有効ダメ";
                        case UiTextKey.KpiGold: return "累計星コイン";
                        case UiTextKey.KpiKills: return "撃破モンスター";
                        case UiTextKey.KpiCards: return "累計カード";
                        case UiTextKey.KpiSteps: return "累計歩数";
                        case UiTextKey.MetricDamage: return "有効ダメ";
                        case UiTextKey.RawDamageFmt: return "(総計 {0})";
                        case UiTextKey.MetricGold: return "星コイン";
                        case UiTextKey.MetricTransfer: return "送金 出/受";
                        case UiTextKey.MetricKills: return "撃破";
                        case UiTextKey.MetricDeaths: return "ダウン";
                        case UiTextKey.MetricCards: return "カード";
                        case UiTextKey.MetricSteps: return "歩数";
                        case UiTextKey.SelfBadge: return "自分";
                        case UiTextKey.DeadBadge: return "ダウン";
                        case UiTextKey.BtnProfile: return "詳細";
                        case UiTextKey.BtnLikeOnShort: return "自動いいね";
                        case UiTextKey.BtnLikeSkipShort: return "スキップ";
                        case UiTextKey.BtnLikeMutedShort: return "ミュート中";
                        case UiTextKey.BtnLikeBlacklistShort: return "除外済み";
                        case UiTextKey.BtnLikeOfflineShort: return "切断中";
                        case UiTextKey.StatsFooterHintFmt: return "対戦中に [{0}] 長押しで即表示 · 有効ダメは過剰除外 · 歩数は転移除く";
                        case UiTextKey.StatsFooterNoteOnly: return "有効ダメは過剰・鏡像除外 · 送金はATM/ハンナ含む · 歩数は転移除く";
                        case UiTextKey.SortNewest: return "↓ 新しい順";
                        case UiTextKey.SortOldest: return "↑ 古い順";
                        case UiTextKey.FilterOthers: return "他プレイヤー";
                        case UiTextKey.FilterAll: return "すべて";
                        case UiTextKey.SelfSuffix: return "(自分)";
                        case UiTextKey.EmptyOthers: return "他プレイヤーのカード使用履歴はまだありません";
                        case UiTextKey.EmptyAll: return "この試合のカード使用履歴はまだありません";
                        case UiTextKey.KindEffect: return "効果";
                        case UiTextKey.KindAttack: return "攻撃";
                        case UiTextKey.KindDefend: return "防御";
                        case UiTextKey.KindBattle: return "戦闘";
                        case UiTextKey.KindQuick: return "追従";
                        case UiTextKey.KindSkill: return "スキル";
                        case UiTextKey.CardTypeAttack: return "攻撃カード";
                        case UiTextKey.CardTypeDefend: return "防御カード";
                        case UiTextKey.CardTypeEffect: return "効果カード";
                        case UiTextKey.CardTypeCounter: return "反撃カード";
                        case UiTextKey.CardTypeEvent: return "イベント";
                        case UiTextKey.CardTypeBuild: return "建築";
                        case UiTextKey.CardTypeOther: return "カード";
                        case UiTextKey.CostPrefix: return "コスト ";
                        case UiTextKey.RespondsPrefix: return "対象カード：";
                        case UiTextKey.TargetPrefix: return "対象：";
                        case UiTextKey.UnknownBattleCard: return "不明な戦闘カード";
                        case UiTextKey.UnknownTarget: return "不明な対象";
                        case UiTextKey.PendingRevealHint: return "戦闘スナップショットでの公開待ち…";
                        case UiTextKey.UnknownBattleCardDesc: return "この戦闘カードの情報はまだ公開されていません。";
                        case UiTextKey.NoDescription: return "カード説明はありません。";
                        case UiTextKey.DetailEmptyPreview: return "左の履歴を選択すると\nカード詳細を表示します";
                        case UiTextKey.DetailHintTitle: return "カード詳細プレビュー";
                        case UiTextKey.DetailHintBody: return "項目クリックでネイティブカード画像と詳細効果を表示します。";
                        case UiTextKey.FooterEmpty: return "0 件";
                        case UiTextKey.FooterFormat: return "全 {0} 件 · {1}%";
                    }
                    break;
            }

            switch (key)
            {
                case UiTextKey.HubHeaderTitle: return "对局菜单 · 玩家行为统计";
                case UiTextKey.RailActionsCaption: return "快捷操作";
                case UiTextKey.BtnFriends: return "好友";
                case UiTextKey.BtnUseClassicEsc: return "原版界面";
                case UiTextKey.BtnUseUnifiedEsc: return "新版菜单";
                case UiTextKey.RailSummaryTitle: return "本局速览";
                case UiTextKey.RailSummaryBodyFmt: return "回合 R{0} · 伤害 {1}\n累计出牌 {2} 张";
                case UiTextKey.RailHotkeyHintFmt: return "ESC 返回 · [{0}] 悬浮窗";
                case UiTextKey.RailHotkeyEscOnly: return "按 ESC 返回对局";
                case UiTextKey.ModeWatch: return "观战";
                case UiTextKey.ModeReplay: return "回放";
                case UiTextKey.PanelTitle: return "玩家行为统计";
                case UiTextKey.TabCardHistory: return "出牌记录";
                case UiTextKey.TabMatchStats: return "本局数据";
                case UiTextKey.StatsEmpty: return "暂无玩家数据";
                case UiTextKey.KpiDamage: return "团队有效伤害";
                case UiTextKey.KpiGold: return "累计星币";
                case UiTextKey.KpiKills: return "击倒怪物";
                case UiTextKey.KpiCards: return "累计出牌";
                case UiTextKey.KpiSteps: return "累计步数";
                case UiTextKey.MetricDamage: return "有效伤害";
                case UiTextKey.RawDamageFmt: return "(原始 {0})";
                case UiTextKey.MetricGold: return "星币";
                case UiTextKey.MetricTransfer: return "转账 出/收";
                case UiTextKey.MetricKills: return "击怪";
                case UiTextKey.MetricDeaths: return "倒地";
                case UiTextKey.MetricCards: return "出牌";
                case UiTextKey.MetricSteps: return "步数";
                case UiTextKey.SelfBadge: return "我";
                case UiTextKey.DeadBadge: return "已倒地";
                case UiTextKey.BtnProfile: return "资料";
                case UiTextKey.BtnLikeOnShort: return "自动赞";
                case UiTextKey.BtnLikeSkipShort: return "本局不赞";
                case UiTextKey.BtnLikeMutedShort: return "已屏蔽";
                case UiTextKey.BtnLikeBlacklistShort: return "黑名单";
                case UiTextKey.BtnLikeOfflineShort: return "离线不赞";
                case UiTextKey.StatsFooterHintFmt: return "局内按住 [{0}] 快速查看 · 有效伤害去溢伤 · 步数不含传送";
                case UiTextKey.StatsFooterNoteOnly: return "有效伤害去溢伤与共享血量镜像 · 转账含 ATM/汉娜 · 步数不含传送";
                case UiTextKey.SortNewest: return "↓ 最新在前";
                case UiTextKey.SortOldest: return "↑ 时间顺序";
                case UiTextKey.FilterOthers: return "仅他人";
                case UiTextKey.FilterAll: return "全部";
                case UiTextKey.SelfSuffix: return "(我)";
                case UiTextKey.EmptyOthers: return "当前暂无其他玩家的出牌记录";
                case UiTextKey.EmptyAll: return "本局暂无出牌记录";
                case UiTextKey.KindEffect: return "效果";
                case UiTextKey.KindAttack: return "进攻";
                case UiTextKey.KindDefend: return "防守";
                case UiTextKey.KindBattle: return "战斗";
                case UiTextKey.KindQuick: return "跟牌";
                case UiTextKey.KindSkill: return "技能";
                case UiTextKey.CardTypeAttack: return "攻击牌";
                case UiTextKey.CardTypeDefend: return "防御牌";
                case UiTextKey.CardTypeEffect: return "效果牌";
                case UiTextKey.CardTypeCounter: return "反击牌";
                case UiTextKey.CardTypeEvent: return "事件牌";
                case UiTextKey.CardTypeBuild: return "建筑牌";
                case UiTextKey.CardTypeOther: return "卡牌";
                case UiTextKey.CostPrefix: return "费用 ";
                case UiTextKey.RespondsPrefix: return "跟牌：";
                case UiTextKey.TargetPrefix: return "目标：";
                case UiTextKey.UnknownBattleCard: return "未知战斗牌";
                case UiTextKey.UnknownTarget: return "未知目标";
                case UiTextKey.PendingRevealHint: return "等待战斗快照揭晓卡面…";
                case UiTextKey.UnknownBattleCardDesc: return "服务器尚未下发此战斗牌的明牌信息。";
                case UiTextKey.NoDescription: return "暂无卡牌效果说明。";
                case UiTextKey.DetailEmptyPreview: return "点选左侧出牌记录\n预览原生卡面与效果";
                case UiTextKey.DetailHintTitle: return "卡牌详情预览";
                case UiTextKey.DetailHintBody: return "点击左侧记录查看原生卡面与完整效果说明，支持滚轮/拖动/翻页。";
                case UiTextKey.FooterEmpty: return "0 条记录";
                case UiTextKey.FooterFormat: return "共 {0} 条 · 滚动 {1}%";
                default: return string.Empty;
            }
        }
    }
}
