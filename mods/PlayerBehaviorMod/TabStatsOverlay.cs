using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using CesiumLoader.SDK;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.UserInterface;
using Core;
using FairyGUI;
using GameLogic;
using UI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 局内长按快捷键（默认 Tab）呼出的「本局玩家数据」顶层悬浮统计表。
    ///
    /// <para>
    /// 挂载于 <c>GRoot.inst</c> 顶层（<c>sortingOrder = 40000</c>）且 <c>touchable = false</c>，松开按键即隐藏，
    /// 不阻塞局内鼠标与操作；ESC 菜单打开、输入框获焦、窗口失焦或按下 Alt+Tab 时自动避让。
    /// </para>
    /// </summary>
    internal sealed class TabStatsOverlay
    {
        private const string OverlayName = "__CesiumPlayerBehavior_TabStatsOverlay";

        /// <summary>
        /// Tab 悬浮窗在 <c>GRoot.inst</c> 下的排序层级：
        /// 高于局内原生 HUD / 弹窗（<c>BattleInfo</c>=2、<c>HandCard</c>=40、<c>Fight</c>/<c>Land*</c>=2000~2600、
        /// <c>Tips</c>/<c>Replay</c>/<c>OperateTime</c>≈20000）以及各模组常驻面板与悬停浮框
        /// （<c>ShopRelicPeek</c>/<c>MapPeek</c>/<c>PvePanel</c>=25000~25030、<c>CombatOdds</c>/<c>PinnedRelics</c>/<c>ToysBadge</c>/<c>InMatchChat</c>=30000），
        /// 同时低于系统确认弹窗、切场加载遮罩与网络等待层（<c>MessageBox</c>=159980、<c>Loading</c>=180020、<c>_modalWaitPane</c>=999999）。
        /// </summary>
        internal const int OverlaySortingOrder = 40000;

        private static readonly FieldInfo CachedSettingInBattleField =
            typeof(UIManager).GetField("_cachedSettingInBattle", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly Color PanelBgColor = new Color(0.07f, 0.09f, 0.13f, 0.93f);
        private static readonly Color PanelBorderColor = new Color(0.55f, 0.76f, 0.98f, 0.36f);
        private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color HeaderBgColor = new Color(1f, 1f, 1f, 0.05f);
        private static readonly Color RowBgColor = new Color(1f, 1f, 1f, 0.045f);
        private static readonly Color SelfRowBgColor = new Color(0.18f, 0.35f, 0.56f, 0.34f);
        private static readonly Color SelfRowBorderColor = new Color(0.45f, 0.74f, 0.98f, 0.65f);
        private static readonly Color AvatarBgColor = new Color(0.14f, 0.16f, 0.22f, 0.95f);

        private static readonly Color TitleColor = new Color(0.96f, 0.98f, 1f, 0.98f);
        private static readonly Color ColHeaderColor = new Color(0.72f, 0.79f, 0.90f, 0.95f);
        private static readonly Color SubTextColor = new Color(0.68f, 0.74f, 0.84f, 0.88f);
        private static readonly Color NameColor = new Color(0.95f, 0.97f, 1f, 0.98f);
        private static readonly Color DamageColor = new Color(1.00f, 0.64f, 0.48f, 1f);
        private static readonly Color GoldColor = new Color(1.00f, 0.85f, 0.42f, 1f);
        private static readonly Color TransferColor = new Color(0.48f, 0.88f, 0.96f, 1f);
        private static readonly Color KillColor = new Color(0.54f, 0.94f, 0.68f, 1f);
        private static readonly Color DeathActiveColor = new Color(1.00f, 0.50f, 0.54f, 1f);
        private static readonly Color DeathZeroColor = new Color(0.68f, 0.73f, 0.82f, 0.80f);
        private static readonly Color CardsColor = new Color(0.76f, 0.66f, 1.00f, 1f);
        private static readonly Color StepsColor = new Color(0.56f, 0.80f, 1.00f, 1f);

        private static readonly float[] PanelRadius = new[] { 12f, 12f, 12f, 12f };
        private static readonly float[] RowRadius = new[] { 8f, 8f, 8f, 8f };
        private static readonly float[] AvatarRadius = new[] { 6f, 6f, 6f, 6f };

        private const float PanelPadX = 20f;
        private const float HeaderHeight = 48f;
        private const float ColHeaderHeight = 34f;
        private const float RowHeight = 66f;
        private const float RowGap = 8f;
        private const float FooterHeight = 28f;
        private const float PanelPadBottom = 14f;

        // 实时入场 / 出场动画参数（按 DateTime.UtcNow 驱动，不受变速倍率影响）
        private const float EnterDurationSeconds = 0.15f;
        private const float ExitDurationSeconds = 0.11f;
        private const float EnterSlideOffsetY = -14f;
        private const float ExitSlideOffsetY = -10f;

        private sealed class PlayerRowData
        {
            public long PlayerId;
            public int Slot;
            public bool IsSelf;
            public string Nick;
            public string AvatarUrl;
            public PlayerMatchStats Stats;
        }

        private sealed class RowVisual
        {
            public GComponent Root;
            public GGraph Border;
            public GGraph Bg;
            public GGraph AvatarBg;
            public TextureLoader Avatar;
            public GTextField NameText;
            public GTextField DamageText;
            public GTextField GoldText;
            public GTextField TransferText;
            public GTextField KillText;
            public GTextField DeathText;
            public GTextField CardsText;
            public GTextField StepsText;
            public string LastAvatarUrl;
            public float LastWidth;
            public bool LastIsSelf;
        }

        private readonly List<PlayerRowData> _rowsData = new List<PlayerRowData>(8);
        private readonly List<RowVisual> _rowVisuals = new List<RowVisual>(8);
        private readonly StringBuilder _keyBuilder = new StringBuilder(128);

        private GRoot _parent;
        private GComponent _root;
        private GGraph _border;
        private GGraph _bg;
        private GTextField _titleText;
        private GTextField _roundText;
        private GTextField _hintText;
        private GGraph _divider;
        private GGraph _colHeaderBg;
        private GTextField _colPlayer;
        private GTextField _colDamage;
        private GTextField _colGold;
        private GTextField _colTransfer;
        private GTextField _colKills;
        private GTextField _colDeaths;
        private GTextField _colCards;
        private GTextField _colSteps;
        private GTextField _emptyText;
        private GTextField _footerText;

        private float _panelW;
        private float _panelH;
        private float _baseX;
        private float _baseY;
        private float _animProgress;
        private long _lastAnimTicks;
        private string _lastFont;
        private long _lastStatsVersion = -1;
        private string _lastRenderKey;

        internal void Tick(
            GameLogicManager gm,
            UIManager uiManager,
            long selfPlayerId,
            int round,
            MatchPlayerStatsStore store,
            PlayerBehaviorConfig config,
            KeyCode holdKey)
        {
            if (gm == null || store == null || config == null || !config.Enabled || !config.EnableStatsOverlay || holdKey == KeyCode.None)
            {
                HideImmediate();
                return;
            }

            // 移动端无物理 Tab 长按悬浮窗（玩家通过局内暂停/Esc 面板查看统计），空闲时直接跳过每帧按键与反射探测
            if (MobilePlatform.IsMobile)
            {
                if (_root != null && !_root.isDisposed && (_root.visible || _animProgress > 0.001f))
                {
                    HideImmediate();
                }
                return;
            }

            bool wantVisible = ShouldShowNow(holdKey);
            if (!wantVisible && (_root == null || _root.isDisposed || _animProgress <= 0.001f))
            {
                HideImmediate();
                return;
            }

            RoomInfo roomInfo = gm.room?.curRoomInfo;
            if (roomInfo != null && roomInfo.IsNovice())
            {
                HideImmediate();
                return;
            }

            if (IsEscMenuShowing(uiManager))
            {
                HideImmediate();
                return;
            }

            GRoot groot = GRoot.inst;
            if (groot == null)
            {
                HideImmediate();
                return;
            }

            if (wantVisible)
            {
                EnsureOverlay(groot);
                if (_root == null) return;

                bool isWatcher = gm.watch != null && gm.watch.PlayerIsWatcher();
                long effectiveSelf = isWatcher ? 0 : selfPlayerId;
                CollectPlayers(gm.battle, store, effectiveSelf);

                string fontName = ResolveFont();
                float panelW = Math.Max(780f, Math.Min(1160f, groot.width - 48f));
                int rowCount = _rowsData.Count;
                float bodyH = rowCount > 0
                    ? (rowCount * RowHeight + Math.Max(0, rowCount - 1) * RowGap)
                    : 56f;
                float panelH = HeaderHeight + 6f + ColHeaderHeight + 8f + bodyH + 10f + FooterHeight + PanelPadBottom;

                bool sizeChanged = Math.Abs(_panelW - panelW) > 0.5f || Math.Abs(_panelH - panelH) > 0.5f;
                if (sizeChanged)
                {
                    ResizeFrame(panelW, panelH);
                }

                _baseX = Math.Max(24f, (groot.width - panelW) * 0.5f);
                _baseY = Math.Max(24f, Math.Min((groot.height - panelH) * 0.34f, groot.height - panelH - 24f));

                long version = store.Version;
                LanguageType lang = ResolveLanguage();
                string renderKey = BuildRenderKey(round, config.StatsHoldKeyName, fontName, panelW, lang);
                if (sizeChanged || version != _lastStatsVersion || !string.Equals(_lastRenderKey, renderKey, StringComparison.Ordinal))
                {
                    _lastStatsVersion = version;
                    _lastRenderKey = renderKey;
                    _lastFont = fontName;
                    RenderContent(panelW, round, config.StatsHoldKeyName, fontName);
                }
            }

            StepAnimation(groot, wantVisible);
        }

        internal void Hide()
        {
            HideImmediate();
        }

        internal void ResetSession()
        {
            HideImmediate();
            _rowsData.Clear();
            _lastStatsVersion = -1;
            _lastRenderKey = null;
        }

        internal void HideImmediate()
        {
            if (_animProgress == 0f && _lastAnimTicks == 0 && (_root == null || _root.isDisposed || !_root.visible))
            {
                return;
            }
            _animProgress = 0f;
            _lastAnimTicks = 0;
            if (_root != null && !_root.isDisposed)
            {
                _root.visible = false;
                _root.alpha = 0f;
                _root.SetScale(1f, 1f);
            }
        }

        internal void Reset()
        {
            DisposeOverlay();
            _rowsData.Clear();
            _animProgress = 0f;
            _lastAnimTicks = 0;
            _lastStatsVersion = -1;
            _lastRenderKey = null;
        }

        private void StepAnimation(GRoot groot, bool wantVisible)
        {
            if (_root == null || _root.isDisposed || !ReferenceEquals(_root.parent, groot)) return;

            long nowTicks = DateTime.UtcNow.Ticks;
            float dt = _lastAnimTicks > 0
                ? (float)((nowTicks - _lastAnimTicks) / (double)TimeSpan.TicksPerSecond)
                : 0.016f;
            _lastAnimTicks = nowTicks;
            if (dt < 0f) dt = 0f;
            if (dt > 0.08f) dt = 0.08f; // 切回前台或卡顿帧夹紧，避免跳帧闪烁

            if (wantVisible)
            {
                _animProgress = Math.Min(1f, _animProgress + dt / EnterDurationSeconds);
            }
            else
            {
                _animProgress = Math.Max(0f, _animProgress - dt / ExitDurationSeconds);
            }

            if (!wantVisible && _animProgress <= 0.001f)
            {
                _animProgress = 0f;
                _root.visible = false;
                _root.alpha = 0f;
                _root.SetScale(1f, 1f);
                return;
            }

            // 入场：三次缓出（先快后稳）；出场：二次缓出（利落收起）
            float t = _animProgress;
            float eased = wantVisible
                ? (1f - (1f - t) * (1f - t) * (1f - t))
                : (t * t);

            float scale = wantVisible
                ? (0.93f + 0.07f * eased)
                : (0.95f + 0.05f * eased);
            float slideY = (1f - eased) * (wantVisible ? EnterSlideOffsetY : ExitSlideOffsetY);

            _root.alpha = eased;
            _root.SetScale(scale, scale);
            _root.SetXY(_baseX, _baseY + slideY);
            _root.visible = true;

            // FairyGUI 中 GRoot 子节点按 sortingOrder 升序渲染，SetChildIndex 仅对 sortingOrder == 0 生效且会被夹在所有正层级节点之下；
            // 因此固定维护高 sortingOrder 置顶，避免被 BattleInfoPanel 内的头顶攻防标签、罪证数及其他 HUD/模组覆盖层遮挡。
            if (_root.sortingOrder != OverlaySortingOrder)
            {
                _root.sortingOrder = OverlaySortingOrder;
            }
        }

        private static bool ShouldShowNow(KeyCode holdKey)
        {
            // 先查目标键（常态 99.9% 帧为 false），短路掉后续的窗口焦点 ECall、FairyGUI 焦点及 Alt 键查询
            if (!InputService.IsKeyHeld(holdKey)) return false;
            if (!IsAppFocusedSafe()) return false;
            if (FairyGuiHelper.IsAnyTextInputFocused()) return false;
            if (InputService.IsKeyHeld(KeyCode.LeftAlt) || InputService.IsKeyHeld(KeyCode.RightAlt)) return false;
            return true;
        }

        private static bool IsAppFocusedSafe()
        {
            try
            {
                return ReadApplicationIsFocused();
            }
            catch
            {
                return true;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ReadApplicationIsFocused()
        {
            return Application.isFocused;
        }

        private static bool IsEscMenuShowing(UIManager uiManager)
        {
            if (uiManager == null || CachedSettingInBattleField == null) return false;
            try
            {
                var win = CachedSettingInBattleField.GetValue(uiManager) as SettingInBattleWindow;
                return win != null && win.isShowing;
            }
            catch
            {
                return false;
            }
        }

        private void EnsureOverlay(GRoot groot)
        {
            if (ReferenceEquals(_parent, groot) && _root != null && !_root.isDisposed && ReferenceEquals(_root.parent, groot)) return;

            DisposeOverlay();
            GObject stale = groot.GetChild(OverlayName);
            if (stale != null)
            {
                groot.RemoveChild(stale, true);
            }

            _parent = groot;
            _root = new GComponent
            {
                name = OverlayName,
                visible = false,
                touchable = false,
                alpha = 0f,
                sortingOrder = OverlaySortingOrder
            };
            _root.SetPivot(0.5f, 0.5f, asAnchor: false);
            _border = new GGraph { touchable = false };
            _bg = new GGraph { touchable = false };
            _titleText = CreateShrinkLabel();
            _roundText = CreateShrinkLabel();
            _hintText = CreateShrinkLabel();
            _divider = new GGraph { touchable = false };
            _colHeaderBg = new GGraph { touchable = false };
            _colPlayer = CreateShrinkLabel();
            _colDamage = CreateShrinkLabel();
            _colGold = CreateShrinkLabel();
            _colTransfer = CreateShrinkLabel();
            _colKills = CreateShrinkLabel();
            _colDeaths = CreateShrinkLabel();
            _colCards = CreateShrinkLabel();
            _colSteps = CreateShrinkLabel();
            _emptyText = CreateShrinkLabel();
            _emptyText.visible = false;
            _footerText = CreateShrinkLabel();

            _root.AddChild(_border);
            _root.AddChild(_bg);
            _root.AddChild(_titleText);
            _root.AddChild(_roundText);
            _root.AddChild(_hintText);
            _root.AddChild(_divider);
            _root.AddChild(_colHeaderBg);
            _root.AddChild(_colPlayer);
            _root.AddChild(_colDamage);
            _root.AddChild(_colGold);
            _root.AddChild(_colTransfer);
            _root.AddChild(_colKills);
            _root.AddChild(_colDeaths);
            _root.AddChild(_colCards);
            _root.AddChild(_colSteps);
            _root.AddChild(_emptyText);
            _root.AddChild(_footerText);

            groot.AddChild(_root);
            _panelW = 0f;
            _panelH = 0f;
            _lastRenderKey = null;
        }

        private void ResizeFrame(float panelW, float panelH)
        {
            _panelW = panelW;
            _panelH = panelH;

            _root.SetSize(panelW, panelH);
            _border.SetSize(panelW, panelH);
            _border.DrawRoundRect(panelW, panelH, PanelBorderColor, PanelRadius);

            _bg.SetXY(1f, 1f);
            _bg.SetSize(panelW - 2f, panelH - 2f);
            _bg.DrawRoundRect(panelW - 2f, panelH - 2f, PanelBgColor, PanelRadius);

            float contentW = panelW - PanelPadX * 2f;
            _titleText.SetXY(PanelPadX, 10f);
            _titleText.SetSize(220f, 28f);

            _roundText.SetXY(PanelPadX + 226f, 12f);
            _roundText.SetSize(160f, 24f);

            _hintText.SetXY(panelW - PanelPadX - 240f, 12f);
            _hintText.SetSize(240f, 24f);

            _divider.SetXY(PanelPadX, HeaderHeight);
            _divider.SetSize(contentW, 1f);
            _divider.DrawRect(contentW, 1f, 0, Color.clear, DividerColor);

            float colY = HeaderHeight + 6f;
            _colHeaderBg.SetXY(PanelPadX, colY);
            _colHeaderBg.SetSize(contentW, ColHeaderHeight);
            _colHeaderBg.DrawRoundRect(contentW, ColHeaderHeight, HeaderBgColor, AvatarRadius);

            ComputeColumnLayout(contentW, out float xPlayer, out float wPlayer, out float xDmg, out float wDmg,
                out float xGold, out float wGold, out float xTrans, out float wTrans, out float xKill, out float wKill,
                out float xDeath, out float wDeath, out float xCards, out float wCards, out float xSteps, out float wSteps);

            _colPlayer.SetXY(PanelPadX + xPlayer, colY);
            _colPlayer.SetSize(wPlayer, ColHeaderHeight);
            _colDamage.SetXY(PanelPadX + xDmg, colY);
            _colDamage.SetSize(wDmg, ColHeaderHeight);
            _colGold.SetXY(PanelPadX + xGold, colY);
            _colGold.SetSize(wGold, ColHeaderHeight);
            _colTransfer.SetXY(PanelPadX + xTrans, colY);
            _colTransfer.SetSize(wTrans, ColHeaderHeight);
            _colKills.SetXY(PanelPadX + xKill, colY);
            _colKills.SetSize(wKill, ColHeaderHeight);
            _colDeaths.SetXY(PanelPadX + xDeath, colY);
            _colDeaths.SetSize(wDeath, ColHeaderHeight);
            _colCards.SetXY(PanelPadX + xCards, colY);
            _colCards.SetSize(wCards, ColHeaderHeight);
            _colSteps.SetXY(PanelPadX + xSteps, colY);
            _colSteps.SetSize(wSteps, ColHeaderHeight);

            float listY = colY + ColHeaderHeight + 8f;
            _emptyText.SetXY(PanelPadX, listY + 10f);
            _emptyText.SetSize(contentW, 32f);

            float footerY = panelH - PanelPadBottom - FooterHeight;
            _footerText.SetXY(PanelPadX, footerY);
            _footerText.SetSize(contentW, FooterHeight);
        }

        private void RenderContent(float panelW, int round, string keyName, string fontName)
        {
            ApplyFont(_titleText, fontName, 22, TitleColor, AlignType.Left, bold: true);
            _titleText.text = Text(UiKey.Title);

            ApplyFont(_roundText, fontName, 16, SubTextColor, AlignType.Left, bold: false);
            _roundText.text = round > 0 ? string.Format(Text(UiKey.RoundFmt), round) : string.Empty;

            ApplyFont(_hintText, fontName, 14, SubTextColor, AlignType.Right, bold: false);
            _hintText.text = string.Format(Text(UiKey.ReleaseHintFmt), string.IsNullOrEmpty(keyName) ? "Tab" : keyName);

            ApplyFont(_colPlayer, fontName, 15, ColHeaderColor, AlignType.Left, bold: true);
            _colPlayer.text = Text(UiKey.ColPlayer);
            ApplyFont(_colDamage, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colDamage.text = Text(UiKey.ColDamage);
            ApplyFont(_colGold, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colGold.text = Text(UiKey.ColGold);
            ApplyFont(_colTransfer, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colTransfer.text = Text(UiKey.ColTransfer);
            ApplyFont(_colKills, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colKills.text = Text(UiKey.ColKills);
            ApplyFont(_colDeaths, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colDeaths.text = Text(UiKey.ColDeaths);
            ApplyFont(_colCards, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colCards.text = Text(UiKey.ColCards);
            ApplyFont(_colSteps, fontName, 15, ColHeaderColor, AlignType.Center, bold: true);
            _colSteps.text = Text(UiKey.ColSteps);

            ApplyFont(_footerText, fontName, 13, SubTextColor, AlignType.Left, bold: false);
            _footerText.text = Text(UiKey.FooterNote);

            float contentW = panelW - PanelPadX * 2f;
            ComputeColumnLayout(contentW, out float xPlayer, out float wPlayer, out float xDmg, out float wDmg,
                out float xGold, out float wGold, out float xTrans, out float wTrans, out float xKill, out float wKill,
                out float xDeath, out float wDeath, out float xCards, out float wCards, out float xSteps, out float wSteps);

            if (_rowsData.Count == 0)
            {
                _emptyText.visible = true;
                ApplyFont(_emptyText, fontName, 15, SubTextColor, AlignType.Center, bold: false);
                _emptyText.text = Text(UiKey.Empty);
            }
            else
            {
                _emptyText.visible = false;
            }

            while (_rowVisuals.Count < _rowsData.Count)
            {
                RowVisual created = CreateRowVisual();
                _root.AddChild(created.Root);
                _rowVisuals.Add(created);
            }

            float listY = HeaderHeight + 6f + ColHeaderHeight + 8f;
            for (int i = 0; i < _rowVisuals.Count; i++)
            {
                RowVisual rv = _rowVisuals[i];
                if (i >= _rowsData.Count)
                {
                    rv.Root.visible = false;
                    continue;
                }

                PlayerRowData data = _rowsData[i];
                rv.Root.visible = true;
                rv.Root.SetXY(PanelPadX, listY + i * (RowHeight + RowGap));

                if (Math.Abs(rv.LastWidth - contentW) > 0.5f || rv.LastIsSelf != data.IsSelf)
                {
                    rv.LastWidth = contentW;
                    rv.LastIsSelf = data.IsSelf;
                    rv.Root.SetSize(contentW, RowHeight);
                    rv.Border.SetSize(contentW, RowHeight);
                    rv.Border.visible = data.IsSelf;
                    if (data.IsSelf)
                    {
                        rv.Border.DrawRoundRect(contentW, RowHeight, SelfRowBorderColor, RowRadius);
                    }
                    rv.Bg.SetXY(1f, 1f);
                    rv.Bg.SetSize(contentW - 2f, RowHeight - 2f);
                    rv.Bg.DrawRoundRect(contentW - 2f, RowHeight - 2f, data.IsSelf ? SelfRowBgColor : RowBgColor, RowRadius);
                }

                if (rv.LastAvatarUrl != data.AvatarUrl)
                {
                    rv.LastAvatarUrl = data.AvatarUrl;
                    rv.Avatar.url = data.AvatarUrl ?? string.Empty;
                }

                float nameLeft = xPlayer + 52f;
                float nameW = Math.Max(80f, wPlayer - 56f);
                rv.NameText.SetXY(nameLeft, 8f);
                rv.NameText.SetSize(nameW, RowHeight - 16f);
                ApplyFont(rv.NameText, fontName, 19, NameColor, AlignType.Left, bold: data.IsSelf);
                rv.NameText.text = data.IsSelf ? (data.Nick + Text(UiKey.SelfSuffix)) : data.Nick;

                PlayerMatchStats st = data.Stats;
                rv.DamageText.SetXY(xDmg, 6f);
                rv.DamageText.SetSize(wDmg, RowHeight - 12f);
                ApplyFont(rv.DamageText, fontName, 23, DamageColor, AlignType.Center, bold: true);
                rv.DamageText.text = st.EffectiveDamage + " / " + st.RawDamage;

                rv.GoldText.SetXY(xGold, 6f);
                rv.GoldText.SetSize(wGold, RowHeight - 12f);
                ApplyFont(rv.GoldText, fontName, 25, GoldColor, AlignType.Center, bold: true);
                rv.GoldText.text = st.TotalGoldEarned.ToString();

                rv.TransferText.SetXY(xTrans, 6f);
                rv.TransferText.SetSize(wTrans, RowHeight - 12f);
                ApplyFont(rv.TransferText, fontName, 23, TransferColor, AlignType.Center, bold: true);
                rv.TransferText.text = st.TransferGoldSent + " / " + st.TransferGoldReceived;

                rv.KillText.SetXY(xKill, 6f);
                rv.KillText.SetSize(wKill, RowHeight - 12f);
                ApplyFont(rv.KillText, fontName, 25, KillColor, AlignType.Center, bold: true);
                rv.KillText.text = st.MonstersKilled.ToString();

                rv.DeathText.SetXY(xDeath, 6f);
                rv.DeathText.SetSize(wDeath, RowHeight - 12f);
                ApplyFont(rv.DeathText, fontName, 25, st.TimesKnockedDown > 0 ? DeathActiveColor : DeathZeroColor, AlignType.Center, bold: true);
                rv.DeathText.text = st.TimesKnockedDown.ToString();

                rv.CardsText.SetXY(xCards, 6f);
                rv.CardsText.SetSize(wCards, RowHeight - 12f);
                ApplyFont(rv.CardsText, fontName, 25, CardsColor, AlignType.Center, bold: true);
                rv.CardsText.text = st.CardsPlayed.ToString();

                rv.StepsText.SetXY(xSteps, 6f);
                rv.StepsText.SetSize(wSteps, RowHeight - 12f);
                ApplyFont(rv.StepsText, fontName, 25, StepsColor, AlignType.Center, bold: true);
                rv.StepsText.text = st.StepsWalked.ToString();
            }
        }

        private static void ComputeColumnLayout(
            float contentW,
            out float xPlayer, out float wPlayer,
            out float xDmg, out float wDmg,
            out float xGold, out float wGold,
            out float xTrans, out float wTrans,
            out float xKill, out float wKill,
            out float xDeath, out float wDeath,
            out float xCards, out float wCards,
            out float xSteps, out float wSteps)
        {
            const float padL = 10f;
            const float padR = 10f;
            const float gap = 8f;
            float usable = Math.Max(580f, contentW - padL - padR - gap * 7f);

            // 分配比例：玩家 23%、伤害(有效/原始) 15%、累计星币 10%、转账(转出/收到) 14%、击倒怪物 9%、被击倒 9%、出牌数 10%、累计步数 10%
            wPlayer = Math.Max(140f, usable * 0.23f);
            wDmg = Math.Max(84f, usable * 0.15f);
            wGold = Math.Max(64f, usable * 0.10f);
            wTrans = Math.Max(82f, usable * 0.14f);
            wKill = Math.Max(56f, usable * 0.09f);
            wDeath = Math.Max(56f, usable * 0.09f);
            wCards = Math.Max(56f, usable * 0.10f);
            wSteps = Math.Max(56f, usable - wPlayer - wDmg - wGold - wTrans - wKill - wDeath - wCards);

            xPlayer = padL;
            xDmg = xPlayer + wPlayer + gap;
            xGold = xDmg + wDmg + gap;
            xTrans = xGold + wGold + gap;
            xKill = xTrans + wTrans + gap;
            xDeath = xKill + wKill + gap;
            xCards = xDeath + wDeath + gap;
            xSteps = xCards + wCards + gap;
        }

        private static RowVisual CreateRowVisual()
        {
            var rv = new RowVisual();
            rv.Root = new GComponent { touchable = false };
            rv.Border = new GGraph { touchable = false, visible = false };
            rv.Bg = new GGraph { touchable = false };

            rv.AvatarBg = new GGraph { touchable = false };
            rv.AvatarBg.SetXY(10f, (RowHeight - 44f) * 0.5f);
            rv.AvatarBg.SetSize(44f, 44f);
            rv.AvatarBg.DrawRoundRect(44f, 44f, AvatarBgColor, AvatarRadius);

            rv.Avatar = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            rv.Avatar.SetXY(12f, (RowHeight - 40f) * 0.5f);
            rv.Avatar.SetSize(40f, 40f);

            rv.NameText = CreateShrinkLabel();
            rv.DamageText = CreateShrinkLabel();
            rv.GoldText = CreateShrinkLabel();
            rv.TransferText = CreateShrinkLabel();
            rv.KillText = CreateShrinkLabel();
            rv.DeathText = CreateShrinkLabel();
            rv.CardsText = CreateShrinkLabel();
            rv.StepsText = CreateShrinkLabel();

            rv.Root.AddChild(rv.Border);
            rv.Root.AddChild(rv.Bg);
            rv.Root.AddChild(rv.AvatarBg);
            rv.Root.AddChild(rv.Avatar);
            rv.Root.AddChild(rv.NameText);
            rv.Root.AddChild(rv.DamageText);
            rv.Root.AddChild(rv.GoldText);
            rv.Root.AddChild(rv.TransferText);
            rv.Root.AddChild(rv.KillText);
            rv.Root.AddChild(rv.DeathText);
            rv.Root.AddChild(rv.CardsText);
            rv.Root.AddChild(rv.StepsText);
            return rv;
        }

        private static GTextField CreateShrinkLabel()
        {
            return new GTextField
            {
                autoSize = AutoSizeType.Shrink,
                singleLine = true,
                touchable = false
            };
        }

        private void CollectPlayers(BattleLogic battle, MatchPlayerStatsStore store, long selfPlayerId)
        {
            _rowsData.Clear();
            List<BattlePlayerData> list = battle?.PlayerDatas;
            if (list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                BattlePlayerData pd = list[i];
                RoomPlayer player = pd?.player;
                if (player == null || player.Id == 0 || pd.characterType != CharacterType.Hero) continue;

                string heroPhoto = player.standingPainting != null ? player.standingPainting.ProfilePhoto : null;
                string headUrl = null;
                try { headUrl = player.HeadURL(); } catch { }
                string avatar = !string.IsNullOrEmpty(heroPhoto) ? heroPhoto : headUrl;

                string nick = null;
                try { nick = EscPanelLayout.NormalizeDisplayNick(player.GetNick(true)); } catch { }
                if (string.IsNullOrEmpty(nick)) nick = player.Id.ToString();

                _rowsData.Add(new PlayerRowData
                {
                    PlayerId = player.Id,
                    Slot = player.Slot,
                    IsSelf = selfPlayerId != 0 && player.Id == selfPlayerId,
                    Nick = nick,
                    AvatarUrl = avatar,
                    Stats = store.GetPlayerStats(player.Id)
                });
            }

            // 按座位号稳定排序，保持与局内 HUD 座位一致
            _rowsData.Sort((a, b) =>
            {
                int slotCmp = a.Slot.CompareTo(b.Slot);
                return slotCmp != 0 ? slotCmp : a.PlayerId.CompareTo(b.PlayerId);
            });
        }

        private string BuildRenderKey(int round, string keyName, string fontName, float panelW, LanguageType lang)
        {
            _keyBuilder.Clear();
            _keyBuilder.Append(round).Append('|').Append(keyName).Append('|').Append(fontName).Append('|').Append((int)panelW).Append('|').Append((int)lang);
            for (int i = 0; i < _rowsData.Count; i++)
            {
                PlayerRowData r = _rowsData[i];
                _keyBuilder.Append('|').Append(r.PlayerId).Append(':').Append(r.IsSelf ? '1' : '0').Append(':').Append(r.Nick);
            }
            return _keyBuilder.ToString();
        }

        private static LanguageType ResolveLanguage()
        {
            try { return GameSettings.GetLanguagesType(); }
            catch { return LanguageType.SimplifiedChinese; }
        }

        private string ResolveFont()
        {
            if (!string.IsNullOrEmpty(_lastFont)) return _lastFont;
            try
            {
                if (!string.IsNullOrEmpty(UIConfig.defaultFont)) return UIConfig.defaultFont;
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

        private void DisposeOverlay()
        {
            if (_root != null)
            {
                try
                {
                    if (_root.parent != null)
                        _root.parent.RemoveChild(_root, true);
                    else if (!_root.isDisposed)
                        _root.Dispose();
                }
                catch { }
            }

            _parent = null;
            _root = null;
            _border = null;
            _bg = null;
            _titleText = null;
            _roundText = null;
            _hintText = null;
            _divider = null;
            _colHeaderBg = null;
            _colPlayer = null;
            _colDamage = null;
            _colGold = null;
            _colTransfer = null;
            _colKills = null;
            _colDeaths = null;
            _colCards = null;
            _colSteps = null;
            _emptyText = null;
            _footerText = null;
            _rowVisuals.Clear();
            _panelW = 0f;
            _panelH = 0f;
            _lastRenderKey = null;
        }

        private enum UiKey
        {
            Title,
            RoundFmt,
            ReleaseHintFmt,
            ColPlayer,
            ColDamage,
            ColGold,
            ColTransfer,
            ColKills,
            ColDeaths,
            ColCards,
            ColSteps,
            SelfSuffix,
            Empty,
            FooterNote
        }

        private static string Text(UiKey key)
        {
            LanguageType lang = ResolveLanguage();

            switch (lang)
            {
                case LanguageType.TraditionalChinese:
                    switch (key)
                    {
                        case UiKey.Title: return "本局玩家數據";
                        case UiKey.RoundFmt: return "第 {0} 回合";
                        case UiKey.ReleaseHintFmt: return "放開 [{0}] 隱藏";
                        case UiKey.ColPlayer: return "玩家";
                        case UiKey.ColDamage: return "傷害 (有效 / 原始)";
                        case UiKey.ColGold: return "累計星幣";
                        case UiKey.ColTransfer: return "轉帳 (轉出 / 收到)";
                        case UiKey.ColKills: return "擊倒怪物";
                        case UiKey.ColDeaths: return "被擊倒";
                        case UiKey.ColCards: return "出牌數";
                        case UiKey.ColSteps: return "累計步數";
                        case UiKey.SelfSuffix: return " (我)";
                        case UiKey.Empty: return "暫無玩家數據";
                        case UiKey.FooterNote: return "有效傷害已排除溢傷與共享血量鏡像 · 轉帳含商店 ATM 與漢娜技能 · 步數按實際移動格數統計（不含傳送）";
                    }
                    break;
                case LanguageType.English:
                    switch (key)
                    {
                        case UiKey.Title: return "Match Player Stats";
                        case UiKey.RoundFmt: return "Round {0}";
                        case UiKey.ReleaseHintFmt: return "Release [{0}] to hide";
                        case UiKey.ColPlayer: return "Player";
                        case UiKey.ColDamage: return "Damage (Eff / Raw)";
                        case UiKey.ColGold: return "Gold Earned";
                        case UiKey.ColTransfer: return "Transfer (Sent / Recv)";
                        case UiKey.ColKills: return "Monsters KO";
                        case UiKey.ColDeaths: return "Knockdowns";
                        case UiKey.ColCards: return "Cards";
                        case UiKey.ColSteps: return "Steps";
                        case UiKey.SelfSuffix: return " (Me)";
                        case UiKey.Empty: return "No player data yet";
                        case UiKey.FooterNote: return "Eff dmg excludes overkill & shared-HP mirrors · Transfers include ATM & Hannah · Steps count tiles walked (excl. teleports)";
                    }
                    break;
                case LanguageType.Japanese:
                    switch (key)
                    {
                        case UiKey.Title: return "試合プレイヤーデータ";
                        case UiKey.RoundFmt: return "ラウンド {0}";
                        case UiKey.ReleaseHintFmt: return "[{0}] を離すと非表示";
                        case UiKey.ColPlayer: return "プレイヤー";
                        case UiKey.ColDamage: return "ダメージ (有効 / 総計)";
                        case UiKey.ColGold: return "獲得星コイン";
                        case UiKey.ColTransfer: return "送金 (送出 / 受取)";
                        case UiKey.ColKills: return "撃破数";
                        case UiKey.ColDeaths: return "ダウン";
                        case UiKey.ColCards: return "カード使用";
                        case UiKey.ColSteps: return "累計歩数";
                        case UiKey.SelfSuffix: return " (自分)";
                        case UiKey.Empty: return "プレイヤーデータなし";
                        case UiKey.FooterNote: return "有効ダメは過剰・共有HP鏡像除外 · 送金はATMとハンナ含む · 歩数は実移動マス数（転移除く）";
                    }
                    break;
            }

            switch (key)
            {
                case UiKey.Title: return "本局玩家数据";
                case UiKey.RoundFmt: return "第 {0} 回合";
                case UiKey.ReleaseHintFmt: return "松开 [{0}] 隐藏";
                case UiKey.ColPlayer: return "玩家";
                case UiKey.ColDamage: return "伤害 (有效 / 原始)";
                case UiKey.ColGold: return "累计星币";
                case UiKey.ColTransfer: return "转账 (转出 / 收到)";
                case UiKey.ColKills: return "击倒怪物";
                case UiKey.ColDeaths: return "被击倒";
                case UiKey.ColCards: return "出牌数";
                case UiKey.ColSteps: return "累计步数";
                case UiKey.SelfSuffix: return " (我)";
                case UiKey.Empty: return "暂无玩家数据";
                case UiKey.FooterNote: return "有效伤害已排除溢伤与共享血量镜像 · 转账含商店 ATM 与汉娜技能 · 步数按实际移动格数统计（不含传送）";
                default: return string.Empty;
            }
        }
    }
}
