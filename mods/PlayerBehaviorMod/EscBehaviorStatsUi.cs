using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 主线程 FairyGUI 适配器：在局内 Esc 界面（<c>SettingInBattleWindow</c>）右侧挂载「玩家行为统计」面板。
    ///
    /// <para>
    /// 面板按“顶部标题 + 行为页签栏 + 内容区”的可扩展结构设计，当前开放「出牌记录」页签：
    /// 含玩家筛选胶囊（带出牌计数）、排序切换、虚拟化可滚动列表（支持滚轮 / 触屏拖拽 / 翻页按钮）
    /// 与底部卡牌效果详情预览，支持正常对局、观战与回放，并与左侧 AutoThanksMod 面板和谐共存。
    /// </para>
    /// </summary>
    internal sealed class EscBehaviorStatsUi
    {
        private const string EscPanelName = "__CesiumPlayerBehavior_EscPanel";
        private const string AutoThanksEscPanelName = "__CesiumAutoThanks_EscPanel";

        private static readonly FieldInfo CachedSettingInBattleField =
            typeof(UIManager).GetField("_cachedSettingInBattle", BindingFlags.Instance | BindingFlags.NonPublic);

        // 视觉色板（与 AutoThanksMod ESC 面板风格统一，保证原生视觉协调）
        private static readonly Color PanelBgColor = new Color(0.08f, 0.10f, 0.14f, 0.92f);
        private static readonly Color PanelBorderColor = new Color(1f, 1f, 1f, 0.22f);
        private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color TitleColor = new Color(0.95f, 0.97f, 1f, 0.96f);
        private static readonly Color SubTextColor = new Color(0.73f, 0.78f, 0.86f, 0.92f);
        private static readonly Color EmptyTextColor = new Color(0.70f, 0.75f, 0.83f, 0.88f);

        private static readonly Color TabActiveBg = new Color(0.20f, 0.36f, 0.58f, 0.92f);
        private static readonly Color TabActiveBorder = new Color(0.45f, 0.72f, 0.98f, 0.92f);
        private static readonly Color TabInactiveBg = new Color(1f, 1f, 1f, 0.06f);
        private static readonly Color TabInactiveBorder = new Color(1f, 1f, 1f, 0.15f);

        private static readonly Color FilterActiveBg = new Color(0.18f, 0.50f, 0.38f, 0.94f);
        private static readonly Color FilterActiveBorder = new Color(0.38f, 0.82f, 0.62f, 0.90f);
        private static readonly Color FilterIdleBg = new Color(1f, 1f, 1f, 0.07f);
        private static readonly Color FilterIdleBorder = new Color(1f, 1f, 1f, 0.16f);

        private static readonly Color SortBtnBg = new Color(0.17f, 0.22f, 0.30f, 0.95f);
        private static readonly Color SortBtnBorder = new Color(0.42f, 0.50f, 0.64f, 0.85f);

        private static readonly Color RowBgColor = new Color(1f, 1f, 1f, 0.055f);
        private static readonly Color RowSelectedBgColor = new Color(0.20f, 0.36f, 0.58f, 0.35f);
        private static readonly Color RowSelectedBorderColor = new Color(0.46f, 0.74f, 0.98f, 0.80f);
        private static readonly Color RoundBadgeBg = new Color(0.16f, 0.20f, 0.28f, 0.95f);
        private static readonly Color AvatarBgColor = new Color(0.14f, 0.16f, 0.22f, 0.95f);
        private static readonly Color CardThumbBgColor = new Color(0.12f, 0.14f, 0.20f, 0.95f);

        private static readonly Color DetailBoxBg = new Color(0.05f, 0.07f, 0.10f, 0.86f);
        private static readonly Color DetailBoxBorder = new Color(1f, 1f, 1f, 0.14f);
        private static readonly Color ScrollTrackColor = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color ScrollThumbColor = new Color(0.62f, 0.72f, 0.86f, 0.68f);

        // 出牌类别胶囊色
        private static readonly Color KindEffectBg = new Color(0.14f, 0.44f, 0.29f, 0.95f);
        private static readonly Color KindAttackBg = new Color(0.62f, 0.20f, 0.22f, 0.95f);
        private static readonly Color KindDefendBg = new Color(0.16f, 0.38f, 0.64f, 0.95f);
        private static readonly Color KindBattleBg = new Color(0.42f, 0.26f, 0.58f, 0.95f);
        private static readonly Color KindQuickBg = new Color(0.62f, 0.38f, 0.14f, 0.95f);
        private static readonly Color KindSkillBg = new Color(0.56f, 0.44f, 0.14f, 0.95f);

        // 卡牌类型文字色
        private static readonly Color CardAttackTextColor = new Color(1.00f, 0.54f, 0.54f, 1f);
        private static readonly Color CardDefendTextColor = new Color(0.48f, 0.78f, 1.00f, 1f);
        private static readonly Color CardEffectTextColor = new Color(0.50f, 0.92f, 0.66f, 1f);
        private static readonly Color CardCounterTextColor = new Color(1.00f, 0.74f, 0.42f, 1f);
        private static readonly Color CardSpecialTextColor = new Color(0.84f, 0.68f, 1.00f, 1f);
        private static readonly Color CardSkillTextColor = new Color(1.00f, 0.84f, 0.46f, 1f);
        private static readonly Color CardUnknownTextColor = new Color(0.76f, 0.80f, 0.88f, 0.92f);

        // 本局数据卡片颜色
        private static readonly Color StatDamageColor = new Color(1.00f, 0.64f, 0.48f, 1f);
        private static readonly Color StatGoldColor = new Color(1.00f, 0.85f, 0.42f, 1f);
        private static readonly Color StatTransferColor = new Color(0.48f, 0.88f, 0.96f, 1f);
        private static readonly Color StatKillColor = new Color(0.54f, 0.94f, 0.68f, 1f);
        private static readonly Color StatDeathActiveColor = new Color(1.00f, 0.50f, 0.54f, 1f);
        private static readonly Color StatDeathZeroColor = new Color(0.70f, 0.75f, 0.84f, 0.82f);

        private static readonly float[] PanelRadius = new[] { 10f, 10f, 10f, 10f };
        private static readonly float[] BoxRadius = new[] { 8f, 8f, 8f, 8f };
        private static readonly float[] PillRadius = new[] { 6f, 6f, 6f, 6f };
        private static readonly float[] BadgeRadius = new[] { 4f, 4f, 4f, 4f };

        private const float PanelPadX = 14f;
        private const float HeaderHeight = 42f;
        private const float TabBarHeight = 32f;
        private const float FilterChipHeight = 28f;
        private const float FilterChipGapX = 6f;
        private const float FilterChipGapY = 6f;
        private const float RowHeight = 62f;
        private const float RowGap = 6f;
        private const float DetailBoxHeight = 82f;
        private const float FooterHeight = 26f;
        private const float ScrollBarWidth = 6f;
        private const int RowPoolSize = 11;
        private const float DragThresholdPixels = 8f;

        private sealed class PillButtonVisual
        {
            internal GComponent Root;
            internal GGraph Border;
            internal GGraph Bg;
            internal GTextField Label;
            internal float Width;
            internal float Height;
            internal int StyleKey = int.MinValue;
            internal string LastText;
            internal int LastFontSize;
            internal string LastFontName;
            internal CardHistoryFilter BoundFilter;
            internal BehaviorTabId BoundTab;
        }

        private sealed class RecordRowVisual
        {
            internal GComponent Root;
            internal GGraph Border;
            internal GGraph Bg;
            internal GGraph RoundBg;
            internal GTextField RoundText;
            internal GGraph AvatarBg;
            internal TextureLoader Avatar;
            internal GGraph CardBg;
            internal TextureLoader CardThumb;
            internal GTextField CardFallbackGlyph;
            internal GTextField PlayerNameText;
            internal GGraph KindBg;
            internal GTextField KindText;
            internal GTextField CardNameText;
            internal GTextField DetailText;

            internal long BoundSequence;
            internal string LastAvatarUrl;
            internal string LastCardUrl;
            internal float LastWidth;
            internal bool LastSelected;
            internal int LastKindStyle = int.MinValue;
        }

        private sealed class PlayerEntry
        {
            internal long PlayerId;
            internal int Slot;
            internal bool IsSelf;
            internal string Nick;
            internal string AvatarUrl;
        }

        private sealed class StatsCardVisual
        {
            internal GComponent Root;
            internal GGraph Border;
            internal GGraph Bg;
            internal GGraph AvatarBg;
            internal TextureLoader Avatar;
            internal GTextField NameText;
            internal GTextField DamageText;
            internal GTextField GoldText;
            internal GTextField TransferText;
            internal GTextField KillText;
            internal GTextField DeathText;
            internal string LastAvatarUrl;
            internal float LastWidth;
            internal float LastHeight;
            internal bool LastIsSelf;
        }

        private readonly List<PlayerEntry> _players = new List<PlayerEntry>(8);
        private readonly Dictionary<long, PlayerEntry> _playerLookup = new Dictionary<long, PlayerEntry>(8);
        private readonly Dictionary<long, PlayerCardSummary> _summaries = new Dictionary<long, PlayerCardSummary>(8);
        private readonly List<CardPlayRecord> _filtered = new List<CardPlayRecord>(64);
        private readonly List<PillButtonVisual> _tabButtons = new List<PillButtonVisual>(4);
        private readonly List<PillButtonVisual> _filterChips = new List<PillButtonVisual>(8);
        private readonly List<RecordRowVisual> _rowPool = new List<RecordRowVisual>(RowPoolSize);
        private readonly List<StatsCardVisual> _statsCards = new List<StatsCardVisual>(8);
        private readonly List<PlayerEntry> _orderedStatsPlayers = new List<PlayerEntry>(8);

        private UISettingInBattleWindow _escParent;
        private GameLogicManager _lastGm;
        private CardPlayHistoryStore _lastStore;
        private MatchPlayerStatsStore _lastStatsStore;
        private PlayerBehaviorConfig _lastConfig;
        private GComponent _escPanel;
        private GGraph _escBorder;
        private GGraph _escBg;
        private GGraph _titleDragHandle;
        private GTextField _titleText;
        private PillButtonVisual _sortButton;
        private GGraph _headerDivider;
        private GComponent _tabBar;
        private GComponent _filterBar;
        private GComponent _listViewport;
        private GGraph _listHitArea;
        private GTextField _emptyText;
        private GGraph _scrollTrack;
        private GGraph _scrollThumb;
        private GComponent _detailBox;
        private GGraph _detailBorder;
        private GGraph _detailBg;
        private GTextField _detailTitle;
        private GTextField _detailBody;
        private GComponent _statsContainer;
        private GTextField _statsEmptyText;
        private GTextField _footerStatus;
        private PillButtonVisual _pageUpBtn;
        private PillButtonVisual _pageDownBtn;

        private float _panelWidth;
        private float _panelHeight;
        private float _filterBarHeight = FilterChipHeight;
        private float _viewportWidth;
        private float _viewportHeight;
        private float _viewportY;
        private string _fontName;
        private bool _mountLogged;

        private BehaviorTabId _activeTab = BehaviorTabId.CardHistory;
        private CardHistoryFilter _filter = CardHistoryFilter.OthersOnly;
        private bool _filterUserOverridden;
        private bool _newestFirst = true;
        private bool _sortUserOverridden;
        private long _selectedSequence;
        private float _scrollY;
        private float _maxScrollY;

        private long _lastRenderedVersion = -1;
        private long _lastStatsVersion = -1;
        private bool _lastIncludeSkills;
        private long _lastSelfId = long.MinValue;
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

        // 标题栏拖动窗口位置状态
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

        internal void ResetSessionState(PlayerBehaviorConfig config)
        {
            _filterUserOverridden = false;
            _sortUserOverridden = false;
            _activeTab = BehaviorTabId.CardHistory;
            ApplyConfigDefaults(config);
            _selectedSequence = 0;
            _scrollY = 0f;
            _maxScrollY = 0f;
            _lastRenderedVersion = -1;
            _lastStatsVersion = -1;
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
            CardPlayHistoryStore store,
            MatchPlayerStatsStore statsStore,
            PlayerBehaviorConfig config,
            Action<string> onInfo)
        {
            if (gm == null || uiManager == null || store == null || statsStore == null || config == null || !config.Enabled)
            {
                HideEscPanel();
                return;
            }

            RoomInfo roomInfo = gm.room?.curRoomInfo;
            if (roomInfo != null && roomInfo.IsNovice())
            {
                HideEscPanel();
                return;
            }

            SettingInBattleWindow settingWin = GetCachedWindow(uiManager);
            UISettingInBattleWindow ui = settingWin != null && settingWin.isShowing
                ? settingWin.contentPane as UISettingInBattleWindow
                : null;

            if (ui == null || !ui.onStage)
            {
                HideEscPanel();
                return;
            }

            bool isWatcher = ui.playerType != null && ui.playerType.selectedIndex != 0;
            long effectiveSelfId = isWatcher ? 0 : selfPlayerId;
            if (isWatcher && !_filterUserOverridden && _filter.Mode == CardHistoryFilterMode.OthersOnly)
            {
                _filter = CardHistoryFilter.All;
            }

            EnsureEscPanel(ui);
            if (_escPanel == null) return;

            _lastGm = gm;
            _lastStore = store;
            _lastStatsStore = statsStore;
            _lastConfig = config;
            _fontName = ResolveFont(ui.txt_Tip);
            CollectPlayers(gm.battle, effectiveSelfId);

            PanelRect rect = ComputePanelRect(ui, isWatcher);
            bool sizeChanged = Math.Abs(_panelWidth - rect.Width) > 0.5f || Math.Abs(_panelHeight - rect.Height) > 0.5f;
            if (sizeChanged)
            {
                ResizePanelFrame(rect.Width, rect.Height);
                _uiDirty = true;
            }

            if (_hasUserPosition)
            {
                PanelRect clamped = EscPanelLayout.ClampPanelPosition(_userPosX, _userPosY, _panelWidth, _panelHeight, ui.width, ui.height);
                _userPosX = clamped.X;
                _userPosY = clamped.Y;
                _escPanel.SetXY(_userPosX, _userPosY);
            }
            else
            {
                _escPanel.SetXY(rect.X, rect.Y);
            }

            long storeVersion = store.Version;
            long statsVersion = statsStore.Version;
            if (_uiDirty ||
                storeVersion != _lastRenderedVersion ||
                statsVersion != _lastStatsVersion ||
                _lastIncludeSkills != config.IncludeSkills ||
                _lastSelfId != effectiveSelfId)
            {
                _lastRenderedVersion = storeVersion;
                _lastStatsVersion = statsVersion;
                _lastIncludeSkills = config.IncludeSkills;
                _lastSelfId = effectiveSelfId;
                _uiDirty = false;
                RefreshContent(store, statsStore, effectiveSelfId, config.IncludeSkills);
            }

            _escPanel.visible = true;
            if (_escPanel.parent == ui && ui.GetChildIndex(_escPanel) != ui.numChildren - 1)
            {
                ui.SetChildIndex(_escPanel, ui.numChildren - 1);
            }

            if (!_mountLogged)
            {
                _mountLogged = true;
                onInfo?.Invoke("已挂载 Esc 玩家行为统计面板：位置=(" + (int)_escPanel.x + "," + (int)_escPanel.y +
                    ")，尺寸=(" + (int)_panelWidth + "x" + (int)_panelHeight + ")，观战模式=" + isWatcher);
            }
        }

        internal void Reset()
        {
            DisposeEscPanel();
            _players.Clear();
            _playerLookup.Clear();
            _summaries.Clear();
            _filtered.Clear();
            _selectedSequence = 0;
            _scrollY = 0f;
            _maxScrollY = 0f;
            _lastRenderedVersion = -1;
            _lastStatsVersion = -1;
            _lastPlayersSignature = null;
            _uiDirty = true;
        }

        // =====================================================================
        // 面板构建与定位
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
            _escBorder = new GGraph { touchable = false };
            _escBg = new GGraph { touchable = true };
            _titleDragHandle = new GGraph { touchable = true };
            _titleDragHandle.onTouchBegin.Add(OnTitleTouchBegin);
            _titleText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _sortButton = CreatePillButton();
            _sortButton.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                _sortUserOverridden = true;
                _newestFirst = !_newestFirst;
                _scrollY = 0f;
                _uiDirty = true;
            });

            _headerDivider = new GGraph { touchable = false };
            _tabBar = new GComponent { touchable = true };
            _filterBar = new GComponent { touchable = true };

            _listViewport = new GComponent { touchable = true };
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

            _scrollTrack = new GGraph { touchable = false, visible = false };
            _scrollThumb = new GGraph { touchable = false, visible = false };

            _detailBox = new GComponent { touchable = false };
            _detailBorder = new GGraph { touchable = false };
            _detailBg = new GGraph { touchable = false };
            _detailTitle = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _detailBody = new GTextField { autoSize = AutoSizeType.None, touchable = false };
            _detailBox.AddChild(_detailBorder);
            _detailBox.AddChild(_detailBg);
            _detailBox.AddChild(_detailTitle);
            _detailBox.AddChild(_detailBody);

            _statsContainer = new GComponent { touchable = false, visible = false };
            _statsEmptyText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };
            _statsContainer.AddChild(_statsEmptyText);

            _footerStatus = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _pageUpBtn = CreatePillButton();
            _pageUpBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                ScrollBy(-Math.Max(RowHeight + RowGap, _viewportHeight * 0.75f));
            });
            _pageDownBtn = CreatePillButton();
            _pageDownBtn.Root.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                ScrollBy(Math.Max(RowHeight + RowGap, _viewportHeight * 0.75f));
            });

            _escPanel.AddChild(_escBorder);
            _escPanel.AddChild(_escBg);
            _escPanel.AddChild(_titleDragHandle);
            _escPanel.AddChild(_titleText);
            _escPanel.AddChild(_sortButton.Root);
            _escPanel.AddChild(_headerDivider);
            _escPanel.AddChild(_tabBar);
            _escPanel.AddChild(_filterBar);
            _escPanel.AddChild(_listViewport);
            _escPanel.AddChild(_scrollTrack);
            _escPanel.AddChild(_scrollThumb);
            _escPanel.AddChild(_detailBox);
            _escPanel.AddChild(_statsContainer);
            _escPanel.AddChild(_footerStatus);
            _escPanel.AddChild(_pageUpBtn.Root);
            _escPanel.AddChild(_pageDownBtn.Root);

            ui.AddChild(_escPanel);

            _panelWidth = 0f;
            _panelHeight = 0f;
            _mountLogged = false;
            _uiDirty = true;
        }

        private PanelRect ComputePanelRect(UISettingInBattleWindow ui, bool isWatcher)
        {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float anchorY = -1f;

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
                ConsiderAnchor(ui.list_lockExpression, ref minX, ref maxX, ref anchorY, preferTop: true);
                ConsiderAnchor(ui.txt_Tip, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_MonsterLibrary, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_OpenSetting, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_LeaveRoom, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_QuitGame, ref minX, ref maxX, ref anchorY, preferTop: false);
                ConsiderAnchor(ui.btn_Continue, ref minX, ref maxX, ref anchorY, preferTop: false);
            }

            GObject leftModPanel = ui.GetChild(AutoThanksEscPanelName);
            bool leftOccupied = leftModPanel != null && leftModPanel.visible;

            return EscPanelLayout.ComputeEscPanelRect(
                ui.width,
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
            _escBorder.SetSize(panelW, panelH);
            _escBorder.DrawRoundRect(panelW, panelH, PanelBorderColor, PanelRadius);

            _escBg.SetXY(1f, 1f);
            _escBg.SetSize(panelW - 2f, panelH - 2f);
            _escBg.DrawRoundRect(panelW - 2f, panelH - 2f, PanelBgColor, PanelRadius);

            float sortW = 104f;
            float dragHandleW = Math.Max(80f, panelW - PanelPadX - sortW - 8f);
            _titleDragHandle.SetXY(0f, 0f);
            _titleDragHandle.SetSize(dragHandleW, HeaderHeight);
            _titleDragHandle.DrawRect(dragHandleW, HeaderHeight, 0, Color.clear, new Color(1f, 1f, 1f, 0.001f));

            _titleText.SetXY(PanelPadX, 8f);
            _titleText.SetSize(panelW - PanelPadX * 2f - sortW - 8f, 28f);
            _sortButton.Root.SetXY(panelW - PanelPadX - sortW, 8f);

            _headerDivider.SetXY(PanelPadX, HeaderHeight);
            _headerDivider.SetSize(panelW - PanelPadX * 2f, 1f);
            _headerDivider.DrawRect(panelW - PanelPadX * 2f, 1f, 0, Color.clear, DividerColor);

            _tabBar.SetXY(PanelPadX, HeaderHeight + 6f);
            _tabBar.SetSize(panelW - PanelPadX * 2f, TabBarHeight);

            _filterBar.SetXY(PanelPadX, HeaderHeight + 6f + TabBarHeight + 6f);
            _filterBar.SetSize(panelW - PanelPadX * 2f, _filterBarHeight);

            LayoutVerticalRegions();
        }

        private void LayoutVerticalRegions()
        {
            float contentW = _panelWidth - PanelPadX * 2f;
            _filterBar.SetSize(contentW, _filterBarHeight);

            _viewportY = _filterBar.y + _filterBarHeight + 8f;
            float detailY = _panelHeight - FooterHeight - 8f - DetailBoxHeight - 6f;
            _viewportHeight = Math.Max(110f, detailY - _viewportY - 8f);
            _viewportWidth = Math.Max(120f, contentW - ScrollBarWidth - 6f);

            _listViewport.SetXY(PanelPadX, _viewportY);
            _listViewport.SetSize(_viewportWidth, _viewportHeight);
            _listViewport.rootContainer.clipRect = new Rect(0f, 0f, _viewportWidth, _viewportHeight);

            _listHitArea.SetSize(_viewportWidth, _viewportHeight);
            _listHitArea.DrawRect(_viewportWidth, _viewportHeight, 0, Color.clear, new Color(0f, 0f, 0f, 0.001f));

            _emptyText.SetXY(8f, Math.Max(16f, (_viewportHeight - 40f) * 0.35f));
            _emptyText.SetSize(_viewportWidth - 16f, 48f);

            _scrollTrack.SetXY(PanelPadX + _viewportWidth + 6f, _viewportY);
            _scrollTrack.SetSize(ScrollBarWidth, _viewportHeight);
            _scrollTrack.DrawRoundRect(ScrollBarWidth, _viewportHeight, ScrollTrackColor, BadgeRadius);

            _detailBox.SetXY(PanelPadX, detailY);
            _detailBox.SetSize(contentW, DetailBoxHeight);
            _detailBorder.SetSize(contentW, DetailBoxHeight);
            _detailBorder.DrawRoundRect(contentW, DetailBoxHeight, DetailBoxBorder, BoxRadius);
            _detailBg.SetXY(1f, 1f);
            _detailBg.SetSize(contentW - 2f, DetailBoxHeight - 2f);
            _detailBg.DrawRoundRect(contentW - 2f, DetailBoxHeight - 2f, DetailBoxBg, BoxRadius);
            _detailTitle.SetXY(10f, 6f);
            _detailTitle.SetSize(contentW - 20f, 22f);
            _detailBody.SetXY(10f, 28f);
            _detailBody.SetSize(contentW - 20f, DetailBoxHeight - 34f);

            float footerY = _panelHeight - FooterHeight - 6f;
            float statsY = _tabBar.y + TabBarHeight + 8f;
            float statsH = Math.Max(140f, footerY - statsY - 8f);
            _statsContainer.SetXY(PanelPadX, statsY);
            _statsContainer.SetSize(contentW, statsH);
            _statsEmptyText.SetXY(8f, Math.Max(16f, (statsH - 36f) * 0.4f));
            _statsEmptyText.SetSize(contentW - 16f, 36f);

            float pageBtnW = 46f;
            float pageBtnH = 24f;
            _footerStatus.SetXY(PanelPadX, footerY);
            _footerStatus.SetSize(_activeTab == BehaviorTabId.MatchStats ? contentW : (contentW - pageBtnW * 2f - 14f), pageBtnH);
            _pageUpBtn.Root.SetXY(_panelWidth - PanelPadX - pageBtnW * 2f - 6f, footerY);
            _pageDownBtn.Root.SetXY(_panelWidth - PanelPadX - pageBtnW, footerY);
        }

        // =====================================================================
        // 数据刷新与渲染
        // =====================================================================

        private void RefreshContent(CardPlayHistoryStore store, MatchPlayerStatsStore statsStore, long selfPlayerId, bool includeSkills)
        {
            ApplyFont(_titleText, _fontName, 20, TitleColor, AlignType.Left, bold: true);
            _titleText.text = "\u22EE\u22EE " + Text(UiTextKey.PanelTitle);

            UpdatePillVisual(
                _sortButton,
                _fontName,
                104f,
                28f,
                _newestFirst ? 10 : 11,
                SortBtnBg,
                SortBtnBorder,
                _newestFirst ? Text(UiTextKey.SortNewest) : Text(UiTextKey.SortOldest),
                14);

            store.BuildCounts(selfPlayerId, includeSkills, out int totalCount, out int othersCount, _summaries);
            RenderTabBar(totalCount);

            bool isStatsTab = _activeTab == BehaviorTabId.MatchStats;
            _sortButton.Root.visible = !isStatsTab;
            _filterBar.visible = !isStatsTab;
            _listViewport.visible = !isStatsTab;
            _detailBox.visible = !isStatsTab;
            _pageUpBtn.Root.visible = !isStatsTab;
            _pageDownBtn.Root.visible = !isStatsTab;
            _statsContainer.visible = isStatsTab;

            float contentW = _panelWidth - PanelPadX * 2f;
            float pageBtnW = 46f;
            _footerStatus.SetSize(isStatsTab ? contentW : (contentW - pageBtnW * 2f - 14f), 24f);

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
            RenderRecordRows();
            RenderDetailBox();
            RenderFooter();
        }

        private void RenderTabBar(int cardTotalCount)
        {
            EnsureTabButtonCount(2);
            float contentW = Math.Max(200f, _panelWidth - PanelPadX * 2f);

            // 页签 0：出牌记录
            PillButtonVisual cardTab = _tabButtons[0];
            bool cardActive = _activeTab == BehaviorTabId.CardHistory;
            string cardLabel = Text(UiTextKey.TabCardHistory) + " (" + cardTotalCount + ")";
            float cardW = Math.Max(112f, Math.Min(contentW * 0.56f, EscPanelLayout.EstimateTextWidth(cardLabel, 15, bold: true, extraPadding: 24f)));
            cardTab.BoundTab = BehaviorTabId.CardHistory;
            cardTab.Root.SetXY(0f, 2f);
            cardTab.Root.visible = true;
            UpdatePillVisual(
                cardTab,
                _fontName,
                cardW,
                28f,
                cardActive ? 20 : 21,
                cardActive ? TabActiveBg : TabInactiveBg,
                cardActive ? TabActiveBorder : TabInactiveBorder,
                cardLabel,
                15);

            // 页签 1：本局数据
            PillButtonVisual statsTab = _tabButtons[1];
            bool statsActive = _activeTab == BehaviorTabId.MatchStats;
            string statsLabel = Text(UiTextKey.TabMatchStats);
            float maxStatsW = Math.Max(92f, contentW - cardW - 8f);
            float statsW = Math.Max(92f, Math.Min(maxStatsW, EscPanelLayout.EstimateTextWidth(statsLabel, 15, bold: true, extraPadding: 24f)));
            statsTab.BoundTab = BehaviorTabId.MatchStats;
            statsTab.Root.SetXY(cardW + 8f, 2f);
            statsTab.Root.visible = true;
            UpdatePillVisual(
                statsTab,
                _fontName,
                statsW,
                28f,
                statsActive ? 22 : 23,
                statsActive ? TabActiveBg : TabInactiveBg,
                statsActive ? TabActiveBorder : TabInactiveBorder,
                statsLabel,
                15);
        }

        private void RenderMatchStatsTab(MatchPlayerStatsStore statsStore)
        {
            float contentW = Math.Max(200f, _statsContainer.width);
            float areaH = Math.Max(140f, _statsContainer.height);

            // 本局数据页签按座位号排序（含自己），方便与局内 HUD 及 Tab 面板对照
            _orderedStatsPlayers.Clear();
            _orderedStatsPlayers.AddRange(_players);
            _orderedStatsPlayers.Sort((a, b) =>
            {
                int slotCmp = a.Slot.CompareTo(b.Slot);
                return slotCmp != 0 ? slotCmp : a.PlayerId.CompareTo(b.PlayerId);
            });
            List<PlayerEntry> ordered = _orderedStatsPlayers;

            if (ordered.Count == 0)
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
                while (_statsCards.Count < ordered.Count)
                {
                    StatsCardVisual created = CreateStatsCard();
                    _statsContainer.AddChild(created.Root);
                    _statsCards.Add(created);
                }

                const float cardGap = 8f;
                float cardH = Math.Max(76f, Math.Min(100f, (areaH - Math.Max(0, ordered.Count - 1) * cardGap) / ordered.Count));
                float row1Y = Math.Min(36f, cardH * 0.37f);
                float row2Y = Math.Min(66f, cardH * 0.67f);
                float metricH = Math.Max(22f, (cardH - row1Y - 4f) * 0.49f);

                for (int i = 0; i < _statsCards.Count; i++)
                {
                    StatsCardVisual card = _statsCards[i];
                    if (i >= ordered.Count)
                    {
                        card.Root.visible = false;
                        continue;
                    }

                    PlayerEntry p = ordered[i];
                    PlayerMatchStats st = statsStore.GetPlayerStats(p.PlayerId);
                    card.Root.visible = true;
                    card.Root.SetXY(0f, i * (cardH + cardGap));

                    if (Math.Abs(card.LastWidth - contentW) > 0.5f ||
                        Math.Abs(card.LastHeight - cardH) > 0.5f ||
                        card.LastIsSelf != p.IsSelf)
                    {
                        card.LastWidth = contentW;
                        card.LastHeight = cardH;
                        card.LastIsSelf = p.IsSelf;
                        card.Root.SetSize(contentW, cardH);
                        card.Border.SetSize(contentW, cardH);
                        card.Border.visible = p.IsSelf;
                        if (p.IsSelf)
                        {
                            card.Border.DrawRoundRect(contentW, cardH, RowSelectedBorderColor, BoxRadius);
                        }
                        card.Bg.SetXY(1f, 1f);
                        card.Bg.SetSize(contentW - 2f, cardH - 2f);
                        card.Bg.DrawRoundRect(contentW - 2f, cardH - 2f, p.IsSelf ? RowSelectedBgColor : RowBgColor, BoxRadius);
                    }

                    if (card.LastAvatarUrl != p.AvatarUrl)
                    {
                        card.LastAvatarUrl = p.AvatarUrl;
                        card.Avatar.url = p.AvatarUrl ?? string.Empty;
                    }

                    const float padX = 10f;
                    card.NameText.SetXY(46f, 6f);
                    card.NameText.SetSize(Math.Max(100f, contentW - 56f), 26f);
                    ApplyFont(card.NameText, _fontName, 16, TitleColor, AlignType.Left, bold: p.IsSelf);
                    card.NameText.text = p.IsSelf ? (p.Nick + Text(UiTextKey.SelfSuffix)) : p.Nick;

                    float innerW = Math.Max(160f, contentW - padX * 2f);
                    float dmgW = innerW * 0.58f;
                    float goldW = innerW - dmgW - 8f;
                    card.DamageText.SetXY(padX, row1Y);
                    card.DamageText.SetSize(dmgW, metricH);
                    ApplyFont(card.DamageText, _fontName, 19, StatDamageColor, AlignType.Left, bold: true);
                    card.DamageText.text = string.Format(Text(UiTextKey.StatDamageFmt), st.EffectiveDamage, st.RawDamage);

                    card.GoldText.SetXY(padX + dmgW + 8f, row1Y);
                    card.GoldText.SetSize(goldW, metricH);
                    ApplyFont(card.GoldText, _fontName, 19, StatGoldColor, AlignType.Left, bold: true);
                    card.GoldText.text = string.Format(Text(UiTextKey.StatGoldFmt), st.TotalGoldEarned);

                    float transW = innerW * 0.48f;
                    float killW = innerW * 0.28f;
                    float deathW = Math.Max(50f, innerW - transW - killW - 12f);
                    card.TransferText.SetXY(padX, row2Y);
                    card.TransferText.SetSize(transW, metricH);
                    ApplyFont(card.TransferText, _fontName, 18, StatTransferColor, AlignType.Left, bold: true);
                    card.TransferText.text = string.Format(Text(UiTextKey.StatTransferFmt), st.TransferGoldSent, st.TransferGoldReceived);

                    card.KillText.SetXY(padX + transW + 6f, row2Y);
                    card.KillText.SetSize(killW, metricH);
                    ApplyFont(card.KillText, _fontName, 18, StatKillColor, AlignType.Left, bold: true);
                    card.KillText.text = string.Format(Text(UiTextKey.StatKillsFmt), st.MonstersKilled);

                    card.DeathText.SetXY(padX + transW + killW + 12f, row2Y);
                    card.DeathText.SetSize(deathW, metricH);
                    ApplyFont(card.DeathText, _fontName, 18, st.TimesKnockedDown > 0 ? StatDeathActiveColor : StatDeathZeroColor, AlignType.Left, bold: true);
                    card.DeathText.text = string.Format(Text(UiTextKey.StatDeathsFmt), st.TimesKnockedDown);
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

        private static StatsCardVisual CreateStatsCard()
        {
            var card = new StatsCardVisual();
            card.Root = new GComponent { touchable = false };
            card.Border = new GGraph { touchable = false, visible = false };
            card.Bg = new GGraph { touchable = false };

            card.AvatarBg = new GGraph { touchable = false };
            card.AvatarBg.SetXY(10f, 5f);
            card.AvatarBg.SetSize(30f, 30f);
            card.AvatarBg.DrawRoundRect(30f, 30f, AvatarBgColor, PillRadius);

            card.Avatar = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            card.Avatar.SetXY(11f, 6f);
            card.Avatar.SetSize(28f, 28f);

            card.NameText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            card.DamageText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, UBBEnabled = true };
            card.GoldText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, UBBEnabled = true };
            card.TransferText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, UBBEnabled = true };
            card.KillText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, UBBEnabled = true };
            card.DeathText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, UBBEnabled = true };

            card.Root.AddChild(card.Border);
            card.Root.AddChild(card.Bg);
            card.Root.AddChild(card.AvatarBg);
            card.Root.AddChild(card.Avatar);
            card.Root.AddChild(card.NameText);
            card.Root.AddChild(card.DamageText);
            card.Root.AddChild(card.GoldText);
            card.Root.AddChild(card.TransferText);
            card.Root.AddChild(card.KillText);
            card.Root.AddChild(card.DeathText);
            return card;
        }

        private bool RenderFilterBar(long selfPlayerId, int totalCount, int othersCount)
        {
            float contentW = Math.Max(200f, _panelWidth - PanelPadX * 2f);
            int chipIndex = 0;
            float cursorX = 0f;
            float cursorY = 0f;

            // 1. 「仅他人」胶囊（观战无自己视角时不重复显示）
            if (selfPlayerId != 0)
            {
                string othersLabel = Text(UiTextKey.FilterOthers) + " (" + othersCount + ")";
                PlaceFilterChip(ref chipIndex, ref cursorX, ref cursorY, contentW,
                    othersLabel, CardHistoryFilter.OthersOnly, isActive: _filter.Equals(CardHistoryFilter.OthersOnly));
            }

            // 2. 「全部」胶囊
            string allLabel = Text(UiTextKey.FilterAll) + " (" + totalCount + ")";
            PlaceFilterChip(ref chipIndex, ref cursorX, ref cursorY, contentW,
                allLabel, CardHistoryFilter.All, isActive: _filter.Equals(CardHistoryFilter.All));

            // 3. 按本局玩家生成独立筛选胶囊（显示完整昵称与出牌计数，超宽时胶囊自动换行并由 Shrink 兜底）
            for (int i = 0; i < _players.Count; i++)
            {
                PlayerEntry p = _players[i];
                _summaries.TryGetValue(p.PlayerId, out PlayerCardSummary summary);
                string displayNick = p.Nick ?? string.Empty;
                if (p.IsSelf) displayNick += Text(UiTextKey.SelfSuffix);
                string label = displayNick + " (" + summary.TotalCount + ")";
                CardHistoryFilter pf = CardHistoryFilter.ForPlayer(p.PlayerId);
                PlaceFilterChip(ref chipIndex, ref cursorX, ref cursorY, contentW,
                    label, pf, isActive: _filter.Equals(pf));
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
            bool isActive)
        {
            while (_filterChips.Count <= chipIndex)
            {
                PillButtonVisual created = CreatePillButton();
                PillButtonVisual captured = created;
                created.Root.onClick.Set((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    _filterUserOverridden = true;
                    _filter = captured.BoundFilter;
                    _scrollY = 0f;
                    _uiDirty = true;
                });
                _filterBar.AddChild(created.Root);
                _filterChips.Add(created);
            }

            PillButtonVisual chip = _filterChips[chipIndex++];
            float desiredChipW = EscPanelLayout.EstimateTextWidth(label, 14, bold: true, extraPadding: 24f);
            float chipW = Math.Max(68f, Math.Min(maxWidth, desiredChipW));
            if (cursorX > 0f && cursorX + chipW > maxWidth)
            {
                cursorX = 0f;
                cursorY += FilterChipHeight + FilterChipGapY;
            }

            chip.BoundFilter = filter;
            chip.Root.SetXY(cursorX, cursorY);
            chip.Root.visible = true;
            UpdatePillVisual(
                chip,
                _fontName,
                chipW,
                FilterChipHeight,
                isActive ? 30 : 31,
                isActive ? FilterActiveBg : FilterIdleBg,
                isActive ? FilterActiveBorder : FilterIdleBorder,
                label,
                14);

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

            row.BoundSequence = record.Sequence;
            row.Root.visible = true;
            row.Root.SetXY(0f, rowY);

            if (Math.Abs(row.LastWidth - w) > 0.5f || row.LastSelected != selected)
            {
                row.LastWidth = w;
                row.LastSelected = selected;
                row.Root.SetSize(w, RowHeight);
                row.Border.SetSize(w, RowHeight);
                row.Border.visible = selected;
                if (selected)
                {
                    row.Border.DrawRoundRect(w, RowHeight, RowSelectedBorderColor, BoxRadius);
                }
                row.Bg.SetXY(1f, 1f);
                row.Bg.SetSize(w - 2f, RowHeight - 2f);
                row.Bg.DrawRoundRect(w - 2f, RowHeight - 2f, selected ? RowSelectedBgColor : RowBgColor, BoxRadius);
            }

            // 1. 回合徽章
            string roundStr = record.Round > 0 ? ("R" + record.Round) : ("#" + record.Sequence);
            ApplyFont(row.RoundText, _fontName, 13, SubTextColor, AlignType.Center, bold: true);
            row.RoundText.text = roundStr;

            // 2. 玩家头像
            string nick = ResolvePlayerNick(record.PlayerId, out string avatarUrl);
            if (row.LastAvatarUrl != avatarUrl)
            {
                row.LastAvatarUrl = avatarUrl;
                row.Avatar.url = avatarUrl ?? string.Empty;
            }

            // 3. 卡牌缩略图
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

            // 4. 文本区域
            float textLeft = 140f;
            float textRightPad = 10f;
            float textWidth = Math.Max(120f, w - textLeft - textRightPad);

            string kindLabel = KindShortLabel(record.Kind);
            string cardName = ResolveRecordTitle(record, out Color nameColor);
            float nickDesired = EscPanelLayout.EstimateTextWidth(nick, 15, bold: false, extraPadding: 10f);
            float kindDesired = Math.Max(40f, EscPanelLayout.EstimateTextWidth(kindLabel, 12, bold: true, extraPadding: 16f));
            float cardDesired = EscPanelLayout.EstimateTextWidth(cardName, 16, bold: true, extraPadding: 10f);
            EscPanelLayout.ComputeRowHeaderWidths(
                textWidth,
                nickDesired,
                kindDesired,
                cardDesired,
                6f,
                out float nickW,
                out float kindW,
                out float cardNameW);

            // 上行左侧：玩家完整昵称（动态配宽 + Shrink 兜底，不硬截断）
            row.PlayerNameText.SetXY(textLeft, 6f);
            row.PlayerNameText.SetSize(nickW, 24f);
            ApplyFont(row.PlayerNameText, _fontName, 15, TitleColor, AlignType.Left, bold: false);
            row.PlayerNameText.text = nick;

            // 上行中部：出牌类别胶囊
            float kindX = textLeft + nickW + 6f;
            row.KindBg.SetXY(kindX, 8f);
            row.KindBg.SetSize(kindW, 20f);
            int kindStyle = ((int)record.Kind * 1000) + (int)kindW;
            if (row.LastKindStyle != kindStyle)
            {
                row.LastKindStyle = kindStyle;
                row.KindBg.DrawRoundRect(kindW, 20f, KindBadgeColor(record.Kind), BadgeRadius);
            }
            row.KindText.SetXY(kindX, 8f);
            row.KindText.SetSize(kindW, 20f);
            ApplyFont(row.KindText, _fontName, 12, Color.white, AlignType.Center, bold: true);
            row.KindText.text = kindLabel;

            // 上行右侧：卡名（按 CardType 着色）
            float cardNameX = kindX + kindW + 6f;
            row.CardNameText.SetXY(cardNameX, 6f);
            row.CardNameText.SetSize(cardNameW, 24f);
            ApplyFont(row.CardNameText, _fontName, 16, nameColor, AlignType.Left, bold: true);
            row.CardNameText.text = cardName;

            // 下行：目标 / 跟牌原卡 / 简短摘要
            row.DetailText.SetXY(textLeft, 33f);
            row.DetailText.SetSize(textWidth, 22f);
            ApplyFont(row.DetailText, _fontName, 13, SubTextColor, AlignType.Left, bold: false);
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
                ApplyFont(_detailTitle, _fontName, 14, TitleColor, AlignType.Left, bold: true);
                _detailTitle.text = Text(UiTextKey.DetailHintTitle);
                ApplyFont(_detailBody, _fontName, 13, SubTextColor, AlignType.Left, bold: false);
                _detailBody.verticalAlign = VertAlignType.Top;
                _detailBody.text = Text(UiTextKey.DetailHintBody);
                return;
            }

            string title = ResolveRecordTitle(selected, out Color titleColor);
            string nick = ResolvePlayerNick(selected.PlayerId, out _);
            string roundTag = selected.Round > 0 ? ("R" + selected.Round + " · ") : string.Empty;
            string meta = BuildCardMetaTag(selected);
            ApplyFont(_detailTitle, _fontName, 15, titleColor, AlignType.Left, bold: true);
            _detailTitle.text = title + (string.IsNullOrEmpty(meta) ? string.Empty : "  " + meta) + "  —  " + roundTag + nick;

            ApplyFont(_detailBody, _fontName, 13, TitleColor, AlignType.Left, bold: false);
            _detailBody.verticalAlign = VertAlignType.Top;
            _detailBody.text = ResolveRecordDescription(selected);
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
            UpdatePillVisual(_pageUpBtn, _fontName, 46f, 24f, canUp ? 40 : 41,
                canUp ? SortBtnBg : TabInactiveBg, canUp ? SortBtnBorder : TabInactiveBorder, "▲", 13);
            UpdatePillVisual(_pageDownBtn, _fontName, 46f, 24f, canDown ? 42 : 43,
                canDown ? SortBtnBg : TabInactiveBg, canDown ? SortBtnBorder : TabInactiveBorder, "▼", 13);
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
        // 滚轮与触屏拖拽滚动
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

        // =====================================================================
        // 标题栏拖动定位（双击标题栏可复位到默认右侧位置）
        // =====================================================================

        private void OnTitleTouchBegin(EventContext ctx)
        {
            if (ctx == null || _escParent == null || _escPanel == null) return;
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
                    // 双击标题栏：复位回默认右侧停靠位置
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
                PillButtonVisual btn = CreatePillButton();
                PillButtonVisual captured = btn;
                btn.Root.onClick.Set((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    _activeTab = captured.BoundTab;
                    _uiDirty = true;
                });
                _tabBar.AddChild(btn.Root);
                _tabButtons.Add(btn);
            }
        }

        private static PillButtonVisual CreatePillButton()
        {
            var btn = new PillButtonVisual();
            btn.Root = new GComponent { touchable = true };
            btn.Border = new GGraph { touchable = false };
            btn.Bg = new GGraph { touchable = true };
            btn.Label = new GTextField
            {
                autoSize = AutoSizeType.Shrink,
                singleLine = true,
                touchable = false
            };
            btn.Root.AddChild(btn.Border);
            btn.Root.AddChild(btn.Bg);
            btn.Root.AddChild(btn.Label);
            return btn;
        }

        private static void UpdatePillVisual(
            PillButtonVisual btn,
            string fontName,
            float width,
            float height,
            int styleKey,
            Color bg,
            Color border,
            string text,
            int fontSize)
        {
            bool sizeChanged = Math.Abs(btn.Width - width) > 0.5f || Math.Abs(btn.Height - height) > 0.5f;
            if (sizeChanged || btn.StyleKey != styleKey)
            {
                btn.Width = width;
                btn.Height = height;
                btn.StyleKey = styleKey;
                btn.Root.SetSize(width, height);
                btn.Border.SetSize(width, height);
                btn.Border.DrawRoundRect(width, height, border, PillRadius);
                btn.Bg.SetXY(1f, 1f);
                btn.Bg.SetSize(width - 2f, height - 2f);
                btn.Bg.DrawRoundRect(width - 2f, height - 2f, bg, PillRadius);
                btn.Label.SetXY(4f, 0f);
                btn.Label.SetSize(width - 8f, height);
            }

            if (btn.LastText != text || btn.LastFontSize != fontSize || btn.LastFontName != fontName)
            {
                btn.LastText = text;
                btn.LastFontSize = fontSize;
                btn.LastFontName = fontName;
                ApplyFont(btn.Label, fontName, fontSize, Color.white, AlignType.Center, bold: true);
                btn.Label.text = text;
            }
        }

        private RecordRowVisual CreateRecordRow()
        {
            var row = new RecordRowVisual();
            row.Root = new GComponent { touchable = true };
            row.Border = new GGraph { touchable = false, visible = false };
            row.Bg = new GGraph { touchable = true };

            row.RoundBg = new GGraph { touchable = false };
            row.RoundBg.SetXY(8f, (RowHeight - 24f) * 0.5f);
            row.RoundBg.SetSize(38f, 24f);
            row.RoundBg.DrawRoundRect(38f, 24f, RoundBadgeBg, BadgeRadius);

            row.RoundText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.RoundText.SetXY(8f, (RowHeight - 24f) * 0.5f);
            row.RoundText.SetSize(38f, 24f);

            row.AvatarBg = new GGraph { touchable = false };
            row.AvatarBg.SetXY(52f, (RowHeight - 40f) * 0.5f);
            row.AvatarBg.SetSize(40f, 40f);
            row.AvatarBg.DrawRoundRect(40f, 40f, AvatarBgColor, PillRadius);

            row.Avatar = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            row.Avatar.SetXY(54f, (RowHeight - 36f) * 0.5f);
            row.Avatar.SetSize(36f, 36f);

            row.CardBg = new GGraph { touchable = false };
            row.CardBg.SetXY(98f, (RowHeight - 48f) * 0.5f);
            row.CardBg.SetSize(34f, 48f);
            row.CardBg.DrawRoundRect(34f, 48f, CardThumbBgColor, BadgeRadius);

            row.CardThumb = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            row.CardThumb.SetXY(99f, (RowHeight - 46f) * 0.5f);
            row.CardThumb.SetSize(32f, 46f);

            row.CardFallbackGlyph = new GTextField { autoSize = AutoSizeType.None, singleLine = true, touchable = false, visible = false };
            row.CardFallbackGlyph.SetXY(98f, (RowHeight - 48f) * 0.5f);
            row.CardFallbackGlyph.SetSize(34f, 48f);

            row.PlayerNameText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.KindBg = new GGraph { touchable = false };
            row.KindText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.CardNameText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            row.DetailText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };

            row.Root.AddChild(row.Border);
            row.Root.AddChild(row.Bg);
            row.Root.AddChild(row.RoundBg);
            row.Root.AddChild(row.RoundText);
            row.Root.AddChild(row.AvatarBg);
            row.Root.AddChild(row.Avatar);
            row.Root.AddChild(row.CardBg);
            row.Root.AddChild(row.CardThumb);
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
                _selectedSequence = _selectedSequence == captured.BoundSequence ? 0 : captured.BoundSequence;
                RenderRecordRows();
                RenderDetailBox();
            });

            return row;
        }

        // =====================================================================
        // 游戏数据解析辅助
        // =====================================================================

        private void CollectPlayers(BattleLogic battle, long selfPlayerId)
        {
            _players.Clear();
            _playerLookup.Clear();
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

                var entry = new PlayerEntry
                {
                    PlayerId = player.Id,
                    Slot = player.Slot,
                    IsSelf = selfPlayerId != 0 && player.Id == selfPlayerId,
                    Nick = SafeGetNick(player),
                    AvatarUrl = avatar
                };
                _players.Add(entry);
                _playerLookup[entry.PlayerId] = entry;
            }

            // 其他玩家排在前、自己排在后，各自按座位号稳定排序
            _players.Sort((a, b) =>
            {
                if (a.IsSelf != b.IsSelf) return a.IsSelf ? 1 : -1;
                int slotCmp = a.Slot.CompareTo(b.Slot);
                return slotCmp != 0 ? slotCmp : a.PlayerId.CompareTo(b.PlayerId);
            });

            var sig = new StringBuilder(_players.Count * 24);
            for (int i = 0; i < _players.Count; i++)
            {
                PlayerEntry p = _players[i];
                if (i > 0) sig.Append('|');
                sig.Append(p.PlayerId).Append(':').Append(p.IsSelf ? '1' : '0').Append(':').Append(p.Nick);
            }
            string signature = sig.ToString();
            if (!string.Equals(_lastPlayersSignature, signature, StringComparison.Ordinal))
            {
                _lastPlayersSignature = signature;
                _uiDirty = true;
            }
        }

        private string ResolvePlayerNick(long playerId, out string avatarUrl)
        {
            if (_playerLookup.TryGetValue(playerId, out PlayerEntry entry))
            {
                avatarUrl = entry.AvatarUrl;
                return entry.Nick;
            }

            avatarUrl = null;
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
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(Text(UiTextKey.TargetPrefix));
                for (int i = 0; i < record.TargetPlayerIds.Length; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(ResolvePlayerNick(record.TargetPlayerIds[i], out _));
                }
            }

            if (sb.Length > 0) return sb.ToString();

            if (!record.IsResolved)
            {
                return Text(UiTextKey.PendingRevealHint);
            }

            string desc = ResolveRecordDescription(record);
            return Truncate(desc, 32);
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
                    return "[" + typeText + " · " + Text(UiTextKey.CostPrefix) + cfg.Cost + "]";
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

            // 优先走原版 Card.CardDescription(playerId, replaceDamage: true) 计算出牌人增伤后的伤害数值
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
            TextFormat tf = new TextFormat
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
            UnhookStageDrag();
            UnhookPanelDrag();
            if (_escPanel != null && !_escPanel.isDisposed)
                _escPanel.visible = false;
        }

        private void DisposeEscPanel()
        {
            UnhookStageDrag();
            UnhookPanelDrag();
            if (_titleDragHandle != null && !_titleDragHandle.isDisposed)
            {
                try { _titleDragHandle.onTouchBegin.Remove(OnTitleTouchBegin); } catch { }
            }
            if (_listViewport != null && !_listViewport.isDisposed)
            {
                try { _listViewport.rootContainer.onMouseWheel.Remove(OnListMouseWheel); } catch { }
                try { _listViewport.onTouchBegin.Remove(OnListTouchBegin); } catch { }
            }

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
            _escBorder = null;
            _escBg = null;
            _titleDragHandle = null;
            _titleText = null;
            _lastGm = null;
            _lastStore = null;
            _lastStatsStore = null;
            _lastConfig = null;
            _sortButton = null;
            _headerDivider = null;
            _tabBar = null;
            _filterBar = null;
            _listViewport = null;
            _listHitArea = null;
            _emptyText = null;
            _scrollTrack = null;
            _scrollThumb = null;
            _detailBox = null;
            _detailBorder = null;
            _detailBg = null;
            _detailTitle = null;
            _detailBody = null;
            _statsContainer = null;
            _statsEmptyText = null;
            _footerStatus = null;
            _pageUpBtn = null;
            _pageDownBtn = null;
            _escParent = null;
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
            PanelTitle,
            TabCardHistory,
            TabMatchStats,
            StatsEmpty,
            StatDamageFmt,
            StatGoldFmt,
            StatTransferFmt,
            StatKillsFmt,
            StatDeathsFmt,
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
            DetailHintTitle,
            DetailHintBody,
            FooterEmpty,
            FooterFormat
        }

        private static string Text(UiTextKey key)
        {
            LanguageType lang = LanguageType.SimplifiedChinese;
            try { lang = GameSettings.GetLanguagesType(); }
            catch { }

            switch (lang)
            {
                case LanguageType.TraditionalChinese:
                    switch (key)
                    {
                        case UiTextKey.PanelTitle: return "玩家行為統計";
                        case UiTextKey.TabCardHistory: return "出牌紀錄";
                        case UiTextKey.TabMatchStats: return "本局數據";
                        case UiTextKey.StatsEmpty: return "暫無玩家數據";
                        case UiTextKey.StatDamageFmt: return "[color=#A8B5C8][size=13]傷害(有效/原始) [/size][/color]{0} / {1}";
                        case UiTextKey.StatGoldFmt: return "[color=#A8B5C8][size=13]星幣 [/size][/color]{0}";
                        case UiTextKey.StatTransferFmt: return "[color=#A8B5C8][size=13]轉帳(出/收) [/size][/color]{0} / {1}";
                        case UiTextKey.StatKillsFmt: return "[color=#A8B5C8][size=13]擊怪 [/size][/color]{0}";
                        case UiTextKey.StatDeathsFmt: return "[color=#A8B5C8][size=13]倒地 [/size][/color]{0}";
                        case UiTextKey.StatsFooterHintFmt: return "局內按住 [{0}] 可隨時快速查看 · 有效傷害已去溢傷與共享血量鏡像";
                        case UiTextKey.StatsFooterNoteOnly: return "有效傷害已排除溢傷與共享血量鏡像 · 轉帳含商店 ATM 與漢娜技能";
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
                        case UiTextKey.DetailHintTitle: return "卡牌詳情預覽";
                        case UiTextKey.DetailHintBody: return "點擊上方紀錄查看效果；按住標題列拖曳移動（雙擊復位），支援滾輪/拖曳/翻頁。";
                        case UiTextKey.FooterEmpty: return "0 筆紀錄";
                        case UiTextKey.FooterFormat: return "共 {0} 筆 · 捲動 {1}%";
                    }
                    break;
                case LanguageType.English:
                    switch (key)
                    {
                        case UiTextKey.PanelTitle: return "Player Behavior Stats";
                        case UiTextKey.TabCardHistory: return "Card Plays";
                        case UiTextKey.TabMatchStats: return "Match Stats";
                        case UiTextKey.StatsEmpty: return "No player stats yet";
                        case UiTextKey.StatDamageFmt: return "[color=#A8B5C8][size=13]Dmg(E/R) [/size][/color]{0} / {1}";
                        case UiTextKey.StatGoldFmt: return "[color=#A8B5C8][size=13]Gold [/size][/color]{0}";
                        case UiTextKey.StatTransferFmt: return "[color=#A8B5C8][size=13]Xfer(S/R) [/size][/color]{0} / {1}";
                        case UiTextKey.StatKillsFmt: return "[color=#A8B5C8][size=13]KO [/size][/color]{0}";
                        case UiTextKey.StatDeathsFmt: return "[color=#A8B5C8][size=13]Down [/size][/color]{0}";
                        case UiTextKey.StatsFooterHintFmt: return "Hold [{0}] in match for quick overlay · Eff dmg excludes overkill & mirrors";
                        case UiTextKey.StatsFooterNoteOnly: return "Eff dmg excludes overkill & shared-HP mirrors · Transfers include ATM & Hannah";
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
                        case UiTextKey.DetailHintTitle: return "Card Detail Preview";
                        case UiTextKey.DetailHintBody: return "Click a play above for details; drag title bar to move (double-click to reset).";
                        case UiTextKey.FooterEmpty: return "0 plays";
                        case UiTextKey.FooterFormat: return "{0} plays · {1}%";
                    }
                    break;
                case LanguageType.Japanese:
                    switch (key)
                    {
                        case UiTextKey.PanelTitle: return "プレイヤー行動統計";
                        case UiTextKey.TabCardHistory: return "カード履歴";
                        case UiTextKey.TabMatchStats: return "試合データ";
                        case UiTextKey.StatsEmpty: return "プレイヤーデータなし";
                        case UiTextKey.StatDamageFmt: return "[color=#A8B5C8][size=13]ダメ(有/総) [/size][/color]{0} / {1}";
                        case UiTextKey.StatGoldFmt: return "[color=#A8B5C8][size=13]星コイン [/size][/color]{0}";
                        case UiTextKey.StatTransferFmt: return "[color=#A8B5C8][size=13]送金(出/受) [/size][/color]{0} / {1}";
                        case UiTextKey.StatKillsFmt: return "[color=#A8B5C8][size=13]撃破 [/size][/color]{0}";
                        case UiTextKey.StatDeathsFmt: return "[color=#A8B5C8][size=13]ダウン [/size][/color]{0}";
                        case UiTextKey.StatsFooterHintFmt: return "対戦中に [{0}] 長押しで即表示 · 有効ダメは過剰・鏡像除外";
                        case UiTextKey.StatsFooterNoteOnly: return "有効ダメは過剰・共有HP鏡像除外 · 送金はATMとハンナスキルを含む";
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
                        case UiTextKey.DetailHintTitle: return "カード詳細プレビュー";
                        case UiTextKey.DetailHintBody: return "項目クリックで詳細表示。タイトルバーをドラッグして移動（ダブルクリックで位置リセット）。";
                        case UiTextKey.FooterEmpty: return "0 件";
                        case UiTextKey.FooterFormat: return "全 {0} 件 · {1}%";
                    }
                    break;
            }

            switch (key)
            {
                case UiTextKey.PanelTitle: return "玩家行为统计";
                case UiTextKey.TabCardHistory: return "出牌记录";
                case UiTextKey.TabMatchStats: return "本局数据";
                case UiTextKey.StatsEmpty: return "暂无玩家数据";
                case UiTextKey.StatDamageFmt: return "[color=#A8B5C8][size=13]伤害(有效/原始) [/size][/color]{0} / {1}";
                case UiTextKey.StatGoldFmt: return "[color=#A8B5C8][size=13]星币 [/size][/color]{0}";
                case UiTextKey.StatTransferFmt: return "[color=#A8B5C8][size=13]转账(出/收) [/size][/color]{0} / {1}";
                case UiTextKey.StatKillsFmt: return "[color=#A8B5C8][size=13]击怪 [/size][/color]{0}";
                case UiTextKey.StatDeathsFmt: return "[color=#A8B5C8][size=13]倒地 [/size][/color]{0}";
                case UiTextKey.StatsFooterHintFmt: return "局内按住 [{0}] 可随时快速查看 · 有效伤害已去溢伤与共享血量镜像";
                case UiTextKey.StatsFooterNoteOnly: return "有效伤害已排除溢伤与共享血量镜像 · 转账含商店 ATM 与汉娜技能";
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
                case UiTextKey.DetailHintTitle: return "卡牌详情预览";
                case UiTextKey.DetailHintBody: return "点击上方记录查看效果；按住标题栏可拖动位置（双击复位），支持滚轮/拖动/翻页。";
                case UiTextKey.FooterEmpty: return "0 条记录";
                case UiTextKey.FooterFormat: return "共 {0} 条 · 滚动 {1}%";
                default: return string.Empty;
            }
        }
    }
}
