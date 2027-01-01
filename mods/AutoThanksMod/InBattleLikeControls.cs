using System;
using System.Collections.Generic;
using System.Reflection;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using Core;
using FairyGUI;
using GameLogic;
using UI;
using UnityEngine;

namespace AutoThanksMod
{
    // Main-thread FairyGUI adapter for in-battle per-player auto-like toggles
    // (SettingInBattleWindow / BattlePlayerInfoWindow) and optional native profile opening.
    internal sealed class InBattleLikeControls
    {
        private const string EscPanelName = "__CesiumAutoThanks_EscPanel";
        private const string HeroButtonName = "__CesiumAutoThanks_HeroLikeBtn";
        private const string UnifiedEscChromeName = "__CesiumPlayerBehavior_EscChrome";

        private static readonly FieldInfo CachedSettingInBattleField =
            typeof(UIManager).GetField("_cachedSettingInBattle", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CachedBattlePlayerInfoField =
            typeof(UIManager).GetField("_cachedBattlePlayerInfoWindow", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CachedAccountInfoField =
            typeof(UIManager).GetField("_cachedAccountInfoWindow", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ShowPlayerField =
            typeof(BattlePlayerInfoWindow).GetField("ShowPlayer", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly Color PanelBgColor = new Color(0.08f, 0.10f, 0.14f, 0.90f);
        private static readonly Color PanelBorderColor = new Color(1f, 1f, 1f, 0.20f);
        private static readonly Color RowBgColor = new Color(1f, 1f, 1f, 0.06f);
        private static readonly Color HeadBgColor = new Color(0.14f, 0.16f, 0.22f, 0.95f);
        private static readonly Color TitleColor = new Color(0.95f, 0.97f, 1f, 0.96f);
        private static readonly Color NameColor = new Color(0.93f, 0.95f, 0.99f, 0.95f);
        private static readonly Color EmptyTextColor = new Color(0.74f, 0.78f, 0.85f, 0.92f);
        private static readonly Color BtnTextColor = Color.white;

        private static readonly Color LikeOnBg = new Color(0.16f, 0.56f, 0.37f, 0.95f);
        private static readonly Color LikeOnBorder = new Color(0.36f, 0.82f, 0.58f, 0.90f);
        private static readonly Color LikeSkipBg = new Color(0.66f, 0.21f, 0.25f, 0.95f);
        private static readonly Color LikeSkipBorder = new Color(0.92f, 0.43f, 0.47f, 0.90f);
        private static readonly Color LikeMutedBg = new Color(0.56f, 0.40f, 0.16f, 0.92f);
        private static readonly Color LikeMutedBorder = new Color(0.88f, 0.68f, 0.32f, 0.85f);
        private static readonly Color LikeBlackBg = new Color(0.34f, 0.31f, 0.42f, 0.92f);
        private static readonly Color LikeBlackBorder = new Color(0.62f, 0.57f, 0.74f, 0.82f);
        private static readonly Color LikeOfflineBg = new Color(0.36f, 0.25f, 0.28f, 0.92f);
        private static readonly Color LikeOfflineBorder = new Color(0.76f, 0.52f, 0.56f, 0.85f);
        private static readonly Color ProfileBg = new Color(0.20f, 0.40f, 0.66f, 0.95f);
        private static readonly Color ProfileBorder = new Color(0.45f, 0.69f, 0.95f, 0.90f);

        private static readonly float[] PanelRadius = new[] { 10f, 10f, 10f, 10f };
        private static readonly float[] RowRadius = new[] { 8f, 8f, 8f, 8f };
        private static readonly float[] ButtonRadius = new[] { 6f, 6f, 6f, 6f };

        private sealed class ButtonVisual
        {
            internal GComponent Root;
            internal GGraph Border;
            internal GGraph Bg;
            internal GTextField Label;
            internal float Width;
            internal float Height;
            internal int LastStyleKey = int.MinValue;
            internal string LastText;
        }

        private sealed class EscRowVisual
        {
            internal GComponent Root;
            internal GGraph Bg;
            internal GGraph HeadBg;
            internal TextureLoader Head;
            internal GGraph HeroBadgeBg;
            internal TextureLoader HeroBadge;
            internal GTextField NameText;
            internal ButtonVisual LikeBtn;
            internal ButtonVisual ProfileBtn;
            internal long LikeBoundPlayerId;
            internal long ProfileBoundPlayerId;
            internal string LastHeadUrl;
            internal string LastHeroUrl;
            internal string LastName;
            internal string LastFontName;
        }

        private readonly List<BattlePlayerData> _candidates = new List<BattlePlayerData>(4);
        private readonly List<EscRowVisual> _escRows = new List<EscRowVisual>(4);
        private bool _skipMutedPlayers = true;

        private UISettingInBattleWindow _escParent;
        private GComponent _escPanel;
        private GGraph _escBorder;
        private GGraph _escBg;
        private GTextField _escTitle;
        private GTextField _escEmptyText;
        private float _escPanelWidth;
        private float _escPanelHeight;
        private bool _escMountLogged;

        private UIBattlePlayerInfo_Com_HeroInfo _heroParent;
        private ButtonVisual _heroLikeBtn;
        private long _heroTargetId;
        private bool _heroMountLogged;

        private bool _profileRequestPending;
        private DateTime _profileRequestExpireUtc = DateTime.MinValue;
        private DateTime _bringProfileFrontUntilUtc = DateTime.MinValue;
        private AccountInfoWindow _elevatedAccountWin;
        private int _savedAccountSortingOrder;
        private bool _hasSavedAccountSortingOrder;

        internal bool HasActiveUi =>
            (_escPanel != null && !_escPanel.isDisposed && _escPanel.visible) ||
            (_heroLikeBtn != null && _heroLikeBtn.Root != null && !_heroLikeBtn.Root.isDisposed && _heroLikeBtn.Root.visible) ||
            _elevatedAccountWin != null ||
            _profileRequestPending ||
            DateTime.UtcNow <= _bringProfileFrontUntilUtc;

        internal void Tick(
            GameLogicManager gm,
            UIManager uiManager,
            long accountId,
            LikeExclusionPolicy exclusions,
            bool showLikeToggle,
            bool skipMutedPlayers,
            bool skipOfflinePlayers,
            bool allowOpenProfileInEscMenu,
            Action<string> onInfo,
            Action<string> onWarn)
        {
            if (gm == null || uiManager == null || exclusions == null)
            {
                Reset();
                return;
            }

            _skipMutedPlayers = skipMutedPlayers;

            bool isNovice = gm.room?.curRoomInfo != null && gm.room.curRoomInfo.IsNovice();
            if (isNovice || (!showLikeToggle && !allowOpenProfileInEscMenu))
            {
                HideEscPanel();
                HideHeroButton();
                SyncElevatedAccountWindow(uiManager, null);
                return;
            }

            if (_profileRequestPending && DateTime.UtcNow >= _profileRequestExpireUtc)
                _profileRequestPending = false;

            SettingInBattleWindow settingWin = GetCachedWindow<SettingInBattleWindow>(uiManager, CachedSettingInBattleField);
            SyncEscPanel(gm, uiManager, settingWin, accountId, exclusions, showLikeToggle, skipMutedPlayers, skipOfflinePlayers, allowOpenProfileInEscMenu, onInfo, onWarn);
            SyncElevatedAccountWindow(uiManager, settingWin);

            BattlePlayerInfoWindow heroWin = GetCachedWindow<BattlePlayerInfoWindow>(uiManager, CachedBattlePlayerInfoField);
            SyncHeroButton(gm, uiManager, heroWin, accountId, exclusions, showLikeToggle, skipMutedPlayers, skipOfflinePlayers, onInfo);
        }

        internal void Reset()
        {
            DisposeEscPanel();
            DisposeHeroButton();
            RestoreElevatedAccountWindow();
            _profileRequestPending = false;
            _profileRequestExpireUtc = DateTime.MinValue;
            _bringProfileFrontUntilUtc = DateTime.MinValue;
            _candidates.Clear();
        }

        private void SyncEscPanel(
            GameLogicManager gm,
            UIManager uiManager,
            SettingInBattleWindow settingWin,
            long accountId,
            LikeExclusionPolicy exclusions,
            bool showLikeToggle,
            bool skipMutedPlayers,
            bool skipOfflinePlayers,
            bool allowOpenProfileInEscMenu,
            Action<string> onInfo,
            Action<string> onWarn)
        {
            UISettingInBattleWindow ui = settingWin != null && settingWin.isShowing
                ? settingWin.contentPane as UISettingInBattleWindow
                : null;
            if (ui == null || !ui.onStage || (ui.playerType != null && ui.playerType.selectedIndex != 0))
            {
                HideEscPanel();
                return;
            }

            if (IsUnifiedEscHubTakingOver(ui))
            {
                HideEscPanel();
                return;
            }

            CollectHumanTargets(gm.battle, accountId, _candidates);
            EnsureEscPanel(ui);
            if (_escPanel == null) return;

            string fontName = ResolveFont(ui.txt_Tip);
            CollectAnchors(ui, out bool hasAnchors, out float anchorMinX, out float anchorMaxX, out float anchorY);

            float likeBtnW = showLikeToggle ? 122f : 0f;
            float profileBtnW = allowOpenProfileInEscMenu ? 84f : 0f;
            float btnGap = (showLikeToggle && allowOpenProfileInEscMenu) ? 10f : 0f;
            float rowPadX = 14f;
            float headSize = 56f;
            float btnHeight = 44f;
            float panelPadX = 18f;
            float fixedOuterW = panelPadX * 2f + rowPadX * 2f + headSize + 14f + 14f + likeBtnW + btnGap + profileBtnW;
            float nameWidth = EscLikePanelLayout.ComputeNameWidth(ui.width, hasAnchors, anchorMinX, anchorMaxX, fixedOuterW);
            float rowWidth = rowPadX + headSize + 14f + nameWidth + 14f + likeBtnW + btnGap + profileBtnW + rowPadX;
            float headerHeight = 46f;
            float rowHeight = 74f;
            float rowGap = 10f;
            float panelPadBottom = 18f;
            float panelW = _candidates.Count > 0 ? rowWidth + panelPadX * 2f : 380f;
            float panelH = _candidates.Count > 0
                ? headerHeight + _candidates.Count * rowHeight + Math.Max(0, _candidates.Count - 1) * rowGap + panelPadBottom
                : headerHeight + 44f + panelPadBottom;

            if (Math.Abs(_escPanelWidth - panelW) > 0.5f || Math.Abs(_escPanelHeight - panelH) > 0.5f)
            {
                _escPanelWidth = panelW;
                _escPanelHeight = panelH;
                _escPanel.SetSize(panelW, panelH);
                _escBorder.SetSize(panelW, panelH);
                _escBorder.DrawRoundRect(panelW, panelH, PanelBorderColor, PanelRadius);
                _escBg.SetXY(1f, 1f);
                _escBg.SetSize(panelW - 2f, panelH - 2f);
                _escBg.DrawRoundRect(panelW - 2f, panelH - 2f, PanelBgColor, PanelRadius);
                _escTitle.SetXY(panelPadX, 10f);
                _escTitle.SetSize(panelW - panelPadX * 2f, 30f);
                _escEmptyText.SetXY(panelPadX, headerHeight + 6f);
                _escEmptyText.SetSize(panelW - panelPadX * 2f, 32f);
            }

            string titleText = showLikeToggle ? Text(UiTextKey.EscHeaderAutoLike) : Text(UiTextKey.EscHeaderProfileOnly);
            if (_escTitle.text != titleText)
            {
                ApplyFont(_escTitle, fontName, 22, TitleColor, AlignType.Left, bold: true);
                _escTitle.text = titleText;
            }

            if (_candidates.Count == 0)
            {
                string emptyText = Text(UiTextKey.EscNoHumans);
                if (_escEmptyText.text != emptyText)
                {
                    ApplyFont(_escEmptyText, fontName, 17, EmptyTextColor, AlignType.Left, bold: false);
                    _escEmptyText.text = emptyText;
                }
                _escEmptyText.visible = true;
            }
            else
            {
                _escEmptyText.visible = false;
            }

            while (_escRows.Count < _candidates.Count)
                _escRows.Add(CreateEscRow(fontName));

            for (int i = 0; i < _escRows.Count; i++)
            {
                EscRowVisual row = _escRows[i];
                if (i >= _candidates.Count)
                {
                    row.Root.visible = false;
                    row.LikeBoundPlayerId = 0;
                    row.ProfileBoundPlayerId = 0;
                    continue;
                }

                BattlePlayerData data = _candidates[i];
                RoomPlayer player = data.player;
                long pid = player.Id;
                row.Root.visible = true;
                float ry = headerHeight + i * (rowHeight + rowGap);
                row.Root.SetXY(panelPadX, ry);
                if (Math.Abs(row.Root.width - rowWidth) > 0.5f)
                {
                    row.Root.SetSize(rowWidth, rowHeight);
                    row.Bg.SetSize(rowWidth, rowHeight);
                    row.Bg.DrawRoundRect(rowWidth, rowHeight, RowBgColor, RowRadius);
                }

                string accountHeadUrl = SafeGetHeadUrl(player);
                string heroPhotoUrl = player.standingPainting != null ? player.standingPainting.ProfilePhoto : null;
                string primaryHeadUrl = !string.IsNullOrEmpty(accountHeadUrl) ? accountHeadUrl : heroPhotoUrl;
                if (row.LastHeadUrl != primaryHeadUrl)
                {
                    row.LastHeadUrl = primaryHeadUrl;
                    row.Head.url = primaryHeadUrl ?? string.Empty;
                }

                bool showHeroBadge = !string.IsNullOrEmpty(heroPhotoUrl) && !string.Equals(heroPhotoUrl, primaryHeadUrl, StringComparison.Ordinal);
                row.HeroBadgeBg.visible = showHeroBadge;
                row.HeroBadge.visible = showHeroBadge;
                if (showHeroBadge && row.LastHeroUrl != heroPhotoUrl)
                {
                    row.LastHeroUrl = heroPhotoUrl;
                    row.HeroBadge.url = heroPhotoUrl;
                }

                const float nameHeight = 58f;
                row.NameText.SetXY(rowPadX + headSize + 14f, (rowHeight - nameHeight) * 0.5f);
                if (Math.Abs(row.NameText.width - nameWidth) > 0.5f || Math.Abs(row.NameText.height - nameHeight) > 0.5f)
                {
                    row.NameText.SetSize(nameWidth, nameHeight);
                }

                string nick = SafeGetNick(player, showRemark: true);
                if (row.LastName != nick || row.LastFontName != fontName)
                {
                    row.LastName = nick;
                    row.LastFontName = fontName;
                    ApplyFont(row.NameText, fontName, 20, NameColor, AlignType.Left, bold: false);
                    row.NameText.text = nick;
                }

                float cursorX = rowPadX + headSize + 14f + nameWidth + 14f;
                bool isMuted = gm.lockExpressionPlayerID != null && gm.lockExpressionPlayerID.Contains(pid);
                bool isOffline = IsPlayerOffline(data);
                LikeSkipReason reason = exclusions.GetSkipReason(pid, isMuted, skipMutedPlayers, isOffline, skipOfflinePlayers);

                if (showLikeToggle)
                {
                    row.LikeBtn.Root.visible = true;
                    row.LikeBtn.Root.SetXY(cursorX, (rowHeight - btnHeight) * 0.5f);
                    UpdateLikeButtonVisual(row.LikeBtn, fontName, likeBtnW, btnHeight, reason, compact: true);
                    if (row.LikeBoundPlayerId != pid)
                    {
                        row.LikeBoundPlayerId = pid;
                        long capturedId = pid;
                        string capturedNick = SafeGetNick(player, showRemark: true);
                        row.LikeBtn.Root.onClick.Set((EventContext ctx) =>
                        {
                            ctx.StopPropagation();
                            HandleLikeToggleClick(gm, uiManager, exclusions, capturedId, capturedNick, _skipMutedPlayers, onInfo);
                        });
                    }
                    cursorX += likeBtnW + btnGap;
                }
                else
                {
                    row.LikeBtn.Root.visible = false;
                    row.LikeBoundPlayerId = 0;
                }

                if (allowOpenProfileInEscMenu)
                {
                    row.ProfileBtn.Root.visible = true;
                    row.ProfileBtn.Root.SetXY(cursorX, (rowHeight - btnHeight) * 0.5f);
                    string profileLabel = Text(UiTextKey.BtnProfile);
                    UpdateButtonVisual(row.ProfileBtn, fontName, profileBtnW, btnHeight, 100, ProfileBg, ProfileBorder, profileLabel);
                    if (row.ProfileBoundPlayerId != pid)
                    {
                        row.ProfileBoundPlayerId = pid;
                        BattlePlayerData capturedData = data;
                        row.ProfileBtn.Root.onClick.Set((EventContext ctx) =>
                        {
                            ctx.StopPropagation();
                            TryOpenNativeProfile(gm, uiManager, settingWin, capturedData, onInfo, onWarn);
                        });
                    }
                }
                else
                {
                    row.ProfileBtn.Root.visible = false;
                    row.ProfileBoundPlayerId = 0;
                }
            }

            PositionEscPanel(ui, panelW, panelH, hasAnchors, anchorMinX, anchorMaxX, anchorY);
            _escPanel.visible = true;
            if (_escPanel.parent == ui && ui.GetChildIndex(_escPanel) != ui.numChildren - 1)
                ui.SetChildIndex(_escPanel, ui.numChildren - 1);
            if (!_escMountLogged)
            {
                _escMountLogged = true;
                onInfo?.Invoke("已挂载 Esc 局内自动点赞面板：真人目标=" + _candidates.Count +
                    "，位置=(" + (int)_escPanel.x + "," + (int)_escPanel.y + ")，窗口=(" + (int)ui.width + "x" + (int)ui.height + ")");
            }
        }

        private void SyncHeroButton(
            GameLogicManager gm,
            UIManager uiManager,
            BattlePlayerInfoWindow heroWin,
            long accountId,
            LikeExclusionPolicy exclusions,
            bool showLikeToggle,
            bool skipMutedPlayers,
            bool skipOfflinePlayers,
            Action<string> onInfo)
        {
            if (!showLikeToggle || heroWin == null || !heroWin.isShowing)
            {
                HideHeroButton();
                return;
            }

            UIBattlePlayerInfoWindow infoWin = heroWin.contentPane as UIBattlePlayerInfoWindow;
            UIBattlePlayerInfo_Com_HeroInfo comHero = infoWin != null && infoWin.onStage && infoWin.type != null && infoWin.type.selectedIndex == 0
                ? infoWin.com_Hero
                : null;
            if (comHero == null || !comHero.visible)
            {
                HideHeroButton();
                return;
            }

            BattlePlayerData showPlayer = ShowPlayerField != null ? ShowPlayerField.GetValue(heroWin) as BattlePlayerData : null;
            RoomPlayer player = showPlayer?.player;
            if (player == null || player.Id == 0 || player.Id == accountId || player.IsBot ||
                showPlayer.characterType != CharacterType.Hero)
            {
                HideHeroButton();
                return;
            }

            EnsureHeroButton(comHero);
            if (_heroLikeBtn == null) return;

            string fontName = ResolveFont(comHero.txt_CharaterName);
            long pid = player.Id;
            bool isMuted = gm.lockExpressionPlayerID != null && gm.lockExpressionPlayerID.Contains(pid);
            bool isOffline = IsPlayerOffline(showPlayer);
            LikeSkipReason reason = exclusions.GetSkipReason(pid, isMuted, skipMutedPlayers, isOffline, skipOfflinePlayers);

            const float btnW = 168f;
            const float btnH = 44f;
            UpdateLikeButtonVisual(_heroLikeBtn, fontName, btnW, btnH, reason, compact: false);

            if (comHero.btn_Quit != null)
            {
                float x = comHero.btn_Quit.x - btnW - 14f;
                float y = comHero.btn_Quit.y + (comHero.btn_Quit.height - btnH) * 0.5f;
                if (x < 16f) x = 16f;
                if (y < 8f) y = 8f;
                _heroLikeBtn.Root.SetXY(x, y);
            }
            else
            {
                _heroLikeBtn.Root.SetXY(Math.Max(16f, comHero.width - btnW - 80f), 16f);
            }

            if (_heroTargetId != pid)
            {
                _heroTargetId = pid;
                long capturedId = pid;
                string capturedNick = SafeGetNick(player, showRemark: true);
                _heroLikeBtn.Root.onClick.Set((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    HandleLikeToggleClick(gm, uiManager, exclusions, capturedId, capturedNick, _skipMutedPlayers, onInfo);
                });
            }

            _heroLikeBtn.Root.visible = true;
            if (_heroLikeBtn.Root.parent == comHero && comHero.GetChildIndex(_heroLikeBtn.Root) != comHero.numChildren - 1)
                comHero.SetChildIndex(_heroLikeBtn.Root, comHero.numChildren - 1);
            if (!_heroMountLogged)
            {
                _heroMountLogged = true;
                onInfo?.Invoke("已挂载玩家详情窗自动点赞按钮：位置=(" + (int)_heroLikeBtn.Root.x + "," + (int)_heroLikeBtn.Root.y + ")");
            }
        }

        private void HandleLikeToggleClick(
            GameLogicManager gm,
            UIManager uiManager,
            LikeExclusionPolicy exclusions,
            long playerId,
            string nick,
            bool skipMutedPlayers,
            Action<string> onInfo)
        {
            if (exclusions.IsConfigExcluded(playerId))
            {
                ShowTip(uiManager, Text(UiTextKey.TipInBlacklist));
                return;
            }

            bool isMuted = gm.lockExpressionPlayerID != null && gm.lockExpressionPlayerID.Contains(playerId);
            if (skipMutedPlayers && isMuted && !exclusions.IsMatchSkipped(playerId))
            {
                ShowTip(uiManager, Text(UiTextKey.TipSkippedByMute));
                return;
            }

            bool nowSkipped = exclusions.ToggleMatchSkip(playerId);
            onInfo?.Invoke((nowSkipped ? "已标记本局跳过自动点赞：" : "已恢复本局自动点赞：") + nick + " (" + playerId + ")");
            ShowTip(uiManager, nowSkipped ? Text(UiTextKey.TipMarkedSkip) : Text(UiTextKey.TipRestoredLike));
        }

        private void TryOpenNativeProfile(
            GameLogicManager gm,
            UIManager uiManager,
            SettingInBattleWindow settingWin,
            BattlePlayerData data,
            Action<string> onInfo,
            Action<string> onWarn)
        {
            RoomPlayer player = data?.player;
            if (player == null || player.Id == 0 || player.IsBot) return;
            if (_profileRequestPending && DateTime.UtcNow < _profileRequestExpireUtc) return;
            if (!Permissions.Require(ModPermission.ReadGameState, "AutoThanksMod.OpenPlayerProfile")) return;

            try
            {
                _profileRequestPending = true;
                _profileRequestExpireUtc = DateTime.UtcNow.AddSeconds(2.5);
                _bringProfileFrontUntilUtc = DateTime.UtcNow.AddSeconds(4.0);

                long targetId = player.Id;
                string nick = SafeGetNick(player, showRemark: false, normalizeForDisplay: false);
                int level = player.Level;
                string headUrl = player.HeadURL() ?? string.Empty;
                (string, bool) labelData = player.AccountBackgroundURL();

                onInfo?.Invoke("正在从局内菜单打开原生玩家资料页：" + nick + " (" + targetId + ")");
                gm.account.RequestGetShowPlayerC2S(targetId, nick, level, headUrl, labelData, () =>
                {
                    _profileRequestPending = false;
                });

                SyncElevatedAccountWindow(uiManager, settingWin);
            }
            catch (Exception e)
            {
                _profileRequestPending = false;
                onWarn?.Invoke("打开玩家原生资料页失败：" + e.Message);
            }
        }

        private void SyncElevatedAccountWindow(UIManager uiManager, SettingInBattleWindow settingWin)
        {
            if (_elevatedAccountWin == null && DateTime.UtcNow > _bringProfileFrontUntilUtc)
            {
                return;
            }

            AccountInfoWindow accountWin = GetCachedWindow<AccountInfoWindow>(uiManager, CachedAccountInfoField);
            if (accountWin == null || !accountWin.isShowing)
            {
                RestoreElevatedAccountWindow();
                return;
            }

            if (DateTime.UtcNow <= _bringProfileFrontUntilUtc && settingWin != null && settingWin.isShowing)
            {
                int targetOrder = settingWin.sortingOrder + 1;
                if (accountWin.sortingOrder < targetOrder)
                {
                    if (!ReferenceEquals(_elevatedAccountWin, accountWin))
                    {
                        RestoreElevatedAccountWindow();
                        _elevatedAccountWin = accountWin;
                        _savedAccountSortingOrder = accountWin.sortingOrder;
                        _hasSavedAccountSortingOrder = true;
                    }
                    accountWin.sortingOrder = targetOrder;
                }
                accountWin.BringToFront();
            }
        }

        private void RestoreElevatedAccountWindow()
        {
            if (_elevatedAccountWin != null && _hasSavedAccountSortingOrder)
            {
                try
                {
                    if (!_elevatedAccountWin.isDisposed)
                        _elevatedAccountWin.sortingOrder = _savedAccountSortingOrder;
                }
                catch { }
            }
            _elevatedAccountWin = null;
            _hasSavedAccountSortingOrder = false;
        }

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
            _escPanel = new GComponent { name = EscPanelName, visible = false };
            _escBorder = new GGraph { touchable = false };
            _escBg = new GGraph { touchable = true };
            _escTitle = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _escEmptyText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false, visible = false };

            _escPanel.AddChild(_escBorder);
            _escPanel.AddChild(_escBg);
            _escPanel.AddChild(_escTitle);
            _escPanel.AddChild(_escEmptyText);
            ui.AddChild(_escPanel);
            _escPanelWidth = 0f;
            _escPanelHeight = 0f;
            _escMountLogged = false;
        }

        private EscRowVisual CreateEscRow(string fontName)
        {
            var row = new EscRowVisual();
            row.Root = new GComponent();
            row.Bg = new GGraph { touchable = false };
            row.HeadBg = new GGraph { touchable = false };
            row.HeadBg.SetXY(14f, 9f);
            row.HeadBg.SetSize(56f, 56f);
            row.HeadBg.DrawRoundRect(56f, 56f, HeadBgColor, RowRadius);

            row.Head = new TextureLoader
            {
                touchable = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            row.Head.SetXY(16f, 11f);
            row.Head.SetSize(52f, 52f);

            row.HeroBadgeBg = new GGraph { touchable = false, visible = false };
            row.HeroBadgeBg.SetXY(48f, 43f);
            row.HeroBadgeBg.SetSize(24f, 24f);
            row.HeroBadgeBg.DrawRoundRect(24f, 24f, PanelBgColor, ButtonRadius);

            row.HeroBadge = new TextureLoader
            {
                touchable = false,
                visible = false,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                fill = FillType.ScaleFree
            };
            row.HeroBadge.SetXY(50f, 45f);
            row.HeroBadge.SetSize(20f, 20f);

            row.NameText = new GTextField
            {
                autoSize = AutoSizeType.Shrink,
                singleLine = false,
                touchable = false
            };
            ApplyFont(row.NameText, fontName, 20, NameColor, AlignType.Left, bold: false);

            row.LikeBtn = CreateButton(fontName);
            row.ProfileBtn = CreateButton(fontName);

            row.Root.AddChild(row.Bg);
            row.Root.AddChild(row.HeadBg);
            row.Root.AddChild(row.Head);
            row.Root.AddChild(row.HeroBadgeBg);
            row.Root.AddChild(row.HeroBadge);
            row.Root.AddChild(row.NameText);
            row.Root.AddChild(row.LikeBtn.Root);
            row.Root.AddChild(row.ProfileBtn.Root);
            _escPanel.AddChild(row.Root);
            return row;
        }

        private void EnsureHeroButton(UIBattlePlayerInfo_Com_HeroInfo comHero)
        {
            if (ReferenceEquals(_heroParent, comHero) && _heroLikeBtn != null && !_heroLikeBtn.Root.isDisposed)
                return;

            DisposeHeroButton();
            GObject stale = comHero.GetChild(HeroButtonName);
            if (stale != null)
            {
                comHero.RemoveChild(stale, true);
            }

            _heroParent = comHero;
            _heroLikeBtn = CreateButton(ResolveFont(comHero.txt_CharaterName));
            _heroLikeBtn.Root.name = HeroButtonName;
            _heroLikeBtn.Root.visible = false;
            comHero.AddChild(_heroLikeBtn.Root);
            _heroTargetId = 0;
        }

        private static ButtonVisual CreateButton(string fontName)
        {
            var btn = new ButtonVisual();
            btn.Root = new GComponent { touchable = true };
            btn.Border = new GGraph { touchable = false };
            btn.Bg = new GGraph { touchable = true };
            btn.Label = new GTextField
            {
                autoSize = AutoSizeType.Shrink,
                singleLine = true,
                touchable = false
            };
            ApplyFont(btn.Label, fontName, 17, BtnTextColor, AlignType.Center, bold: true);
            btn.Root.AddChild(btn.Border);
            btn.Root.AddChild(btn.Bg);
            btn.Root.AddChild(btn.Label);
            return btn;
        }

        private static void UpdateLikeButtonVisual(
            ButtonVisual btn,
            string fontName,
            float width,
            float height,
            LikeSkipReason reason,
            bool compact)
        {
            Color bg;
            Color border;
            string text;
            int styleKey = (int)reason * 10 + (compact ? 1 : 2);
            switch (reason)
            {
                case LikeSkipReason.MatchSkipped:
                    bg = LikeSkipBg;
                    border = LikeSkipBorder;
                    text = Text(compact ? UiTextKey.BtnSkipShort : UiTextKey.BtnSkipFull);
                    break;
                case LikeSkipReason.MutedInBattle:
                    bg = LikeMutedBg;
                    border = LikeMutedBorder;
                    text = Text(compact ? UiTextKey.BtnMutedShort : UiTextKey.BtnMutedFull);
                    break;
                case LikeSkipReason.ConfigExcluded:
                    bg = LikeBlackBg;
                    border = LikeBlackBorder;
                    text = Text(compact ? UiTextKey.BtnBlacklistShort : UiTextKey.BtnBlacklistFull);
                    break;
                case LikeSkipReason.OfflineBeforeEnd:
                    bg = LikeOfflineBg;
                    border = LikeOfflineBorder;
                    text = Text(compact ? UiTextKey.BtnOfflineShort : UiTextKey.BtnOfflineFull);
                    break;
                default:
                    bg = LikeOnBg;
                    border = LikeOnBorder;
                    text = Text(compact ? UiTextKey.BtnLikeOnShort : UiTextKey.BtnLikeOnFull);
                    break;
            }
            UpdateButtonVisual(btn, fontName, width, height, styleKey, bg, border, text);
        }

        private static void UpdateButtonVisual(
            ButtonVisual btn,
            string fontName,
            float width,
            float height,
            int styleKey,
            Color bg,
            Color border,
            string text)
        {
            bool sizeChanged = Math.Abs(btn.Width - width) > 0.5f || Math.Abs(btn.Height - height) > 0.5f;
            if (sizeChanged || btn.LastStyleKey != styleKey)
            {
                btn.Width = width;
                btn.Height = height;
                btn.LastStyleKey = styleKey;
                btn.Root.SetSize(width, height);
                btn.Border.SetSize(width, height);
                btn.Border.DrawRoundRect(width, height, border, ButtonRadius);
                btn.Bg.SetXY(1f, 1f);
                btn.Bg.SetSize(width - 2f, height - 2f);
                btn.Bg.DrawRoundRect(width - 2f, height - 2f, bg, ButtonRadius);
                btn.Label.SetXY(4f, 0f);
                btn.Label.SetSize(width - 8f, height);
            }

            if (btn.LastText != text)
            {
                btn.LastText = text;
                ApplyFont(btn.Label, fontName, 17, BtnTextColor, AlignType.Center, bold: true);
                btn.Label.text = text;
            }
        }

        private static void CollectAnchors(
            UISettingInBattleWindow ui,
            out bool hasAnchors,
            out float minX,
            out float maxX,
            out float anchorY)
        {
            minX = float.MaxValue;
            maxX = float.MinValue;
            anchorY = -1f;

            ConsiderAnchor(ui.list_lockExpression, ref minX, ref maxX, ref anchorY, preferTop: true);
            ConsiderAnchor(ui.txt_Tip, ref minX, ref maxX, ref anchorY, preferTop: false);
            ConsiderAnchor(ui.btn_MonsterLibrary, ref minX, ref maxX, ref anchorY, preferTop: false);
            ConsiderAnchor(ui.btn_OpenSetting, ref minX, ref maxX, ref anchorY, preferTop: false);
            ConsiderAnchor(ui.btn_LeaveRoom, ref minX, ref maxX, ref anchorY, preferTop: false);
            ConsiderAnchor(ui.btn_QuitGame, ref minX, ref maxX, ref anchorY, preferTop: false);
            ConsiderAnchor(ui.btn_Continue, ref minX, ref maxX, ref anchorY, preferTop: false);
            hasAnchors = minX < maxX;
        }

        private void PositionEscPanel(
            UISettingInBattleWindow ui,
            float panelW,
            float panelH,
            bool hasAnchors,
            float minX,
            float maxX,
            float anchorY)
        {
            float margin = EscLikePanelLayout.Margin;
            float gap = EscLikePanelLayout.AnchorGap;
            float x;
            if (hasAnchors)
            {
                if (minX - gap - panelW >= margin)
                    x = minX - gap - panelW;
                else if (margin + panelW <= minX - 8f)
                    x = margin;
                else if (maxX + gap + panelW + margin <= ui.width)
                    x = maxX + gap;
                else
                    x = margin;
            }
            else
            {
                x = margin;
            }

            float y = anchorY >= 0f ? anchorY : (ui.height - panelH) * 0.5f;
            float maxAllowedX = Math.Max(margin, ui.width - panelW - margin);
            float maxAllowedY = Math.Max(margin, ui.height - panelH - margin);
            x = Math.Max(margin, Math.Min(x, maxAllowedX));
            y = Math.Max(margin, Math.Min(y, maxAllowedY));
            _escPanel.SetXY(x, y);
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

        private static void CollectHumanTargets(BattleLogic battle, long accountId, List<BattlePlayerData> output)
        {
            output.Clear();
            List<BattlePlayerData> players = battle?.PlayerDatas;
            if (players == null) return;
            for (int i = 0; i < players.Count; i++)
            {
                BattlePlayerData item = players[i];
                RoomPlayer player = item?.player;
                if (player == null || player.Id == 0 || player.Id == accountId || player.IsBot ||
                    item.characterType != CharacterType.Hero) continue;
                output.Add(item);
            }
        }

        private static T GetCachedWindow<T>(UIManager uiManager, FieldInfo field) where T : class
        {
            if (uiManager == null || field == null) return null;
            return field.GetValue(uiManager) as T;
        }

        private static string SafeGetHeadUrl(RoomPlayer player)
        {
            try
            {
                return player.HeadURL();
            }
            catch
            {
                return null;
            }
        }

        private static string SafeGetNick(RoomPlayer player, bool showRemark, bool normalizeForDisplay = true)
        {
            try
            {
                string nick = player.GetNick(showRemark);
                if (normalizeForDisplay)
                    nick = EscLikePanelLayout.NormalizeDisplayNick(nick);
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
            if (!string.IsNullOrEmpty(fontName))
                tf.font = fontName;
            field.textFormat = tf;
            field.align = align;
            field.verticalAlign = VertAlignType.Middle;
        }

        internal void ShowExternalTip(UIManager uiManager, int tipKind)
        {
            switch (tipKind)
            {
                case 0:
                    ShowTip(uiManager, Text(UiTextKey.TipRestoredLike));
                    break;
                case 1:
                    ShowTip(uiManager, Text(UiTextKey.TipMarkedSkip));
                    break;
                case 2:
                    ShowTip(uiManager, Text(UiTextKey.TipSkippedByMute));
                    break;
                case 3:
                    ShowTip(uiManager, Text(UiTextKey.TipInBlacklist));
                    break;
            }
        }

        private static bool IsUnifiedEscHubTakingOver(UISettingInBattleWindow ui)
        {
            if (ui != null)
            {
                try
                {
                    GObject chrome = ui.GetChild(UnifiedEscChromeName);
                    if (chrome != null && !chrome.isDisposed && chrome.visible)
                    {
                        return true;
                    }
                }
                catch { }
            }

            try
            {
                ModContext pb = ModRegistry.Get("PlayerBehaviorMod");
                if (pb != null && !pb.IsCleaned && pb.Mod != null && pb.Config != null)
                {
                    return pb.Config.GetBool("enabled", true) && pb.Config.GetBool("rewriteEscMenu", false);
                }
            }
            catch { }

            return false;
        }

        private static void ShowTip(UIManager uiManager, string text)
        {
            try
            {
                if (uiManager?.systemTips != null && !string.IsNullOrEmpty(text))
                    uiManager.systemTips.ShowTips(text, 1.8f);
            }
            catch { }
        }

        private void HideEscPanel()
        {
            if (_escPanel != null && !_escPanel.isDisposed)
                _escPanel.visible = false;
        }

        private void HideHeroButton()
        {
            if (_heroLikeBtn != null && _heroLikeBtn.Root != null && !_heroLikeBtn.Root.isDisposed)
                _heroLikeBtn.Root.visible = false;
            _heroTargetId = 0;
        }

        private void DisposeEscPanel()
        {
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
            _escTitle = null;
            _escEmptyText = null;
            _escParent = null;
            _escRows.Clear();
            _escPanelWidth = 0f;
            _escPanelHeight = 0f;
            _escMountLogged = false;
        }

        private void DisposeHeroButton()
        {
            if (_heroLikeBtn != null && _heroLikeBtn.Root != null)
            {
                try
                {
                    if (_heroLikeBtn.Root.parent != null)
                        _heroLikeBtn.Root.parent.RemoveChild(_heroLikeBtn.Root, true);
                    else if (!_heroLikeBtn.Root.isDisposed)
                        _heroLikeBtn.Root.Dispose();
                }
                catch { }
            }
            _heroLikeBtn = null;
            _heroParent = null;
            _heroTargetId = 0;
            _heroMountLogged = false;
        }

        private static bool IsPlayerOffline(BattlePlayerData data)
        {
            try
            {
                var online = data?.Property?.Online;
                return online != null && !online.Value;
            }
            catch
            {
                return false;
            }
        }

        private enum UiTextKey
        {
            EscHeaderAutoLike,
            EscHeaderProfileOnly,
            EscNoHumans,
            BtnLikeOnShort,
            BtnSkipShort,
            BtnMutedShort,
            BtnBlacklistShort,
            BtnOfflineShort,
            BtnLikeOnFull,
            BtnSkipFull,
            BtnMutedFull,
            BtnBlacklistFull,
            BtnOfflineFull,
            BtnProfile,
            TipMarkedSkip,
            TipRestoredLike,
            TipSkippedByMute,
            TipInBlacklist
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
                        case UiTextKey.EscHeaderAutoLike: return "結算自動按讚";
                        case UiTextKey.EscHeaderProfileOnly: return "局內玩家資料";
                        case UiTextKey.EscNoHumans: return "本局無其他真人玩家（AI 不參與按讚）";
                        case UiTextKey.BtnLikeOnShort: return "自動讚";
                        case UiTextKey.BtnSkipShort: return "本局不讚";
                        case UiTextKey.BtnMutedShort: return "已屏蔽";
                        case UiTextKey.BtnBlacklistShort: return "黑名單";
                        case UiTextKey.BtnOfflineShort: return "斷線不讚";
                        case UiTextKey.BtnLikeOnFull: return "自動按讚：開";
                        case UiTextKey.BtnSkipFull: return "本局不按讚";
                        case UiTextKey.BtnMutedFull: return "已屏蔽(不讚)";
                        case UiTextKey.BtnBlacklistFull: return "黑名單(不讚)";
                        case UiTextKey.BtnOfflineFull: return "斷線(不讚)";
                        case UiTextKey.BtnProfile: return "資料";
                        case UiTextKey.TipMarkedSkip: return "本局結算將跳過自動按讚該玩家";
                        case UiTextKey.TipRestoredLike: return "已恢復本局自動按讚該玩家";
                        case UiTextKey.TipSkippedByMute: return "已屏蔽該玩家表情，結算將自動跳過按讚";
                        case UiTextKey.TipInBlacklist: return "該玩家已在永久不按讚名單中";
                    }
                    break;
                case LanguageType.English:
                    switch (key)
                    {
                        case UiTextKey.EscHeaderAutoLike: return "Auto-Like";
                        case UiTextKey.EscHeaderProfileOnly: return "Player Profiles";
                        case UiTextKey.EscNoHumans: return "No other human players (AI skipped)";
                        case UiTextKey.BtnLikeOnShort: return "Auto Like";
                        case UiTextKey.BtnSkipShort: return "Skip";
                        case UiTextKey.BtnMutedShort: return "Muted";
                        case UiTextKey.BtnBlacklistShort: return "Blocked";
                        case UiTextKey.BtnOfflineShort: return "Offline";
                        case UiTextKey.BtnLikeOnFull: return "Auto Like: On";
                        case UiTextKey.BtnSkipFull: return "Skip This Match";
                        case UiTextKey.BtnMutedFull: return "Muted (Skip)";
                        case UiTextKey.BtnBlacklistFull: return "Blocked (Skip)";
                        case UiTextKey.BtnOfflineFull: return "Offline (Skip)";
                        case UiTextKey.BtnProfile: return "Profile";
                        case UiTextKey.TipMarkedSkip: return "Will skip auto-like for this player this match";
                        case UiTextKey.TipRestoredLike: return "Restored auto-like for this player this match";
                        case UiTextKey.TipSkippedByMute: return "Player is muted; auto-like will skip them";
                        case UiTextKey.TipInBlacklist: return "Player is in the permanent skip list";
                    }
                    break;
                case LanguageType.Japanese:
                    switch (key)
                    {
                        case UiTextKey.EscHeaderAutoLike: return "自動いいね";
                        case UiTextKey.EscHeaderProfileOnly: return "プロフィール";
                        case UiTextKey.EscNoHumans: return "他の人間プレイヤーなし（AIは対象外）";
                        case UiTextKey.BtnLikeOnShort: return "自動いいね";
                        case UiTextKey.BtnSkipShort: return "スキップ";
                        case UiTextKey.BtnMutedShort: return "ミュート中";
                        case UiTextKey.BtnBlacklistShort: return "除外済み";
                        case UiTextKey.BtnOfflineShort: return "切断中";
                        case UiTextKey.BtnLikeOnFull: return "自動いいね: ON";
                        case UiTextKey.BtnSkipFull: return "今回スキップ";
                        case UiTextKey.BtnMutedFull: return "ミュート(除外)";
                        case UiTextKey.BtnBlacklistFull: return "除外リスト";
                        case UiTextKey.BtnOfflineFull: return "切断中(除外)";
                        case UiTextKey.BtnProfile: return "詳細";
                        case UiTextKey.TipMarkedSkip: return "この試合の自動いいね対象から除外しました";
                        case UiTextKey.TipRestoredLike: return "この試合の自動いいね対象に戻しました";
                        case UiTextKey.TipSkippedByMute: return "ミュート中のため自動いいねをスキップします";
                        case UiTextKey.TipInBlacklist: return "永続スキップリストに登録済みです";
                    }
                    break;
            }

            switch (key)
            {
                case UiTextKey.EscHeaderAutoLike: return "结算自动点赞";
                case UiTextKey.EscHeaderProfileOnly: return "局内玩家资料";
                case UiTextKey.EscNoHumans: return "本局无其他真人玩家（AI 不参与点赞）";
                case UiTextKey.BtnLikeOnShort: return "自动赞";
                case UiTextKey.BtnSkipShort: return "本局不赞";
                case UiTextKey.BtnMutedShort: return "已屏蔽";
                case UiTextKey.BtnBlacklistShort: return "黑名单";
                case UiTextKey.BtnOfflineShort: return "离线不赞";
                case UiTextKey.BtnLikeOnFull: return "自动点赞：开";
                case UiTextKey.BtnSkipFull: return "本局不点赞";
                case UiTextKey.BtnMutedFull: return "已屏蔽(不赞)";
                case UiTextKey.BtnBlacklistFull: return "黑名单(不赞)";
                case UiTextKey.BtnOfflineFull: return "掉线(不赞)";
                case UiTextKey.BtnProfile: return "资料";
                case UiTextKey.TipMarkedSkip: return "本局结算将跳过自动点赞该玩家";
                case UiTextKey.TipRestoredLike: return "已恢复本局自动点赞该玩家";
                case UiTextKey.TipSkippedByMute: return "已屏蔽该玩家表情，结算将自动跳过点赞";
                case UiTextKey.TipInBlacklist: return "该玩家已在永久不点赞名单中";
                default: return string.Empty;
            }
        }
    }
}
