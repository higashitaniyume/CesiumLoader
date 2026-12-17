using System;
using System.Collections;
using System.Collections.Generic;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Networking;
using CesiumLoader.SDK.Scheduling;
using CesiumLoader.SDK.UserInterface;
using Core.Net;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using party.protocol;
using Tools;
using UI;
using UnityEngine;

namespace StarCoinShopMod
{
    public sealed class StarCoinShopController : ModBase
    {
        private static readonly string[] NativeButtonCandidates =
        {
            "Common|Button_ConfirmRounded",
            "Common|Button_Confirm"
        };

        // 回退自绘按钮色板（仅在 Common 包尚未就绪时使用）
        private static readonly Color BgNormalColor = new Color(0.18f, 0.72f, 0.37f, 0.98f);
        private static readonly Color BgHoverColor = new Color(0.22f, 0.78f, 0.42f, 1.0f);
        private static readonly Color BgBusyColor = new Color(0.46f, 0.50f, 0.55f, 0.95f);
        private static readonly Color BorderNormalColor = new Color(0.11f, 0.50f, 0.25f, 0.98f);
        private static readonly Color BorderBusyColor = new Color(0.32f, 0.35f, 0.40f, 0.95f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.24f);
        private static readonly Color TextStrokeColor = new Color(0.06f, 0.26f, 0.13f, 0.60f);

        private const string DefaultButtonText = "一键购买";
        private const double RewardSuppressRequestSeconds = 5.0;
        private const double RewardSuppressTailSeconds = 2.0;

        private readonly StarCoinShopConfig _cfg = new StarCoinShopConfig();
        private readonly RewardSuppressionWindow _rewardSuppression = new RewardSuppressionWindow();
        private IDisposable _bagChangeSub;
        private bool _isPurchasing;
        private bool _isHovered;
        private string _buttonStatusText = DefaultButtonText;

        private UIManager _cachedUiManager;
        private object _injectedPanel;

        // 外层动画容器（pivot=0.5,0.5 且 pivotAsAnchor=true），与内层原生 GButton 的 downEffect 缩放完全解耦
        private GComponent _buttonHost;
        private GButton _nativeButton;
        private int _nativeBaseFontSize = 46;

        // 回退自绘控件
        private GGraph _fallbackShadow;
        private GGraph _fallbackBorder;
        private GGraph _fallbackBg;
        private GTextField _fallbackText;

        private float _buttonWidth = ShopButtonLayout.ExchangeButtonWidth;
        private float _buttonHeight = ShopButtonLayout.ExchangeButtonHeight;
        private float _buttonRadius = ShopButtonLayout.ExchangeCornerRadius;

        // 低开销布局缓存
        private float _lastAnchorX = float.NaN;
        private float _lastAnchorY = float.NaN;
        private float _lastAnchorTextWidth = float.NaN;
        private float _lastTabsRight = float.NaN;
        private float _lastOffsetX = float.NaN;

        public override string Name => "星币商店助手";
        public override string Version => "2.1.0";
        public override string Author => "CesiumLoader";
        public override string Description => "主界面商城星币商店一键顺序购买所选每日商品，适配新版兑换商店界面，带可配置的冷却间隔、槽位过滤与奖励弹窗屏蔽。";

        public override void OnInitialize()
        {
            ReadConfig(isInitial: true);
            _bagChangeSub = RpcCallbackHub.Intercept<BagItemChangeS2CRPC, BagItemChangeS2C>(
                OnBagItemChangeIntercept,
                priority: 0,
                label: nameof(StarCoinShopMod));
            Context?.RegisterCleanup(OnCleanup);
            Log.Info("星币商店助手已启用：进入星币商店（新版兑换商店或推荐商城）可一键顺序购买所选每日商品。");
        }

        public override void OnConfigChanged()
        {
            ReadConfig(isInitial: false);
            _lastOffsetX = float.NaN;
            if (!_cfg.Enabled || !_cfg.SuppressRewardPopup)
            {
                _rewardSuppression.Clear();
            }
            if (_buttonHost != null && (!_cfg.Enabled || !_cfg.ShowButton))
            {
                HideButtonHost();
            }
        }

        public override void OnUpdate()
        {
            if (!_cfg.Enabled)
            {
                HideButtonHost();
                return;
            }

            var mgr = _cachedUiManager ?? (_cachedUiManager = SimpleSingletonProvider<UIManager>.inst);
            if (mgr == null) return;

            var current = mgr.currentPanel;

            // 新版商店 UI：StorePanel -> StoreExchangePanel（星币商店在 ShopTabType.Groceries 分页）
            var exchangePanel = current as StoreExchangePanel;
            if (exchangePanel != null && exchangePanel.IsOpen() && exchangePanel.UIObject != null)
            {
                HandleStoreExchangePanel(exchangePanel);
                return;
            }

            // 兼容回退：旧版 ProductRecommendationPanel
            var legacyPanel = current as ProductRecommendationPanel;
            if (legacyPanel != null && legacyPanel.IsOpen() && legacyPanel.UIObject != null)
            {
                HandleLegacyRecommendationPanel(legacyPanel);
                return;
            }

            ResetInjectedState();
        }

        private void HandleStoreExchangePanel(StoreExchangePanel panel)
        {
            var ui = panel.UIObject;
            bool isGroceriesTab = IsGroceriesTabActive(ui);

            if (!isGroceriesTab)
            {
                if (_injectedPanel == panel)
                {
                    HideButtonHost();
                }
                return;
            }

            if (_cfg.ShowButton)
            {
                EnsureExchangeButtonInjected(panel, ui);
            }
            else
            {
                HideButtonHost();
            }

            if (!_isPurchasing && !FairyGuiHelper.IsAnyTextInputFocused() && InputService.IsKeyPressed(_cfg.ParsedQuickBuyKey))
            {
                TriggerQuickBuy(fromHotkey: true);
            }
        }

        private void HandleLegacyRecommendationPanel(ProductRecommendationPanel panel)
        {
            if (_cfg.ShowButton)
            {
                EnsureLegacyButtonInjected(panel);
            }
            else
            {
                HideButtonHost();
            }

            if (!_isPurchasing && !FairyGuiHelper.IsAnyTextInputFocused() && InputService.IsKeyPressed(_cfg.ParsedQuickBuyKey))
            {
                TriggerQuickBuy(fromHotkey: true);
            }
        }

        private static bool IsGroceriesTabActive(UIStoreExchangePanel ui)
        {
            if (ui == null) return false;
            // StoreExchangePanel 仅在 curShopData.tabType == ShopTabType.Groceries 时显示 txt_RefreshTime 与 btn_BuyAll
            if (ui.txt_RefreshTime != null && ui.txt_RefreshTime.visible) return true;
            if (ui.btn_BuyAll != null && ui.btn_BuyAll.visible) return true;
            return false;
        }

        private void HideButtonHost()
        {
            if (_buttonHost == null || _buttonHost.isDisposed) return;
            _isHovered = false;
            try { GTween.Kill(_buttonHost, false); } catch { }
            _buttonHost.visible = false;
            _buttonHost.SetScale(1f, 1f);
            _buttonHost.alpha = 1f;
        }

        private void ResetInjectedState()
        {
            if (_injectedPanel == null && _buttonHost == null) return;
            if (_buttonHost != null && !_buttonHost.isDisposed)
            {
                try { GTween.Kill(_buttonHost, false); } catch { }
            }
            _injectedPanel = null;
            _cachedUiManager = null;
            _buttonHost = null;
            _nativeButton = null;
            _fallbackShadow = null;
            _fallbackBorder = null;
            _fallbackBg = null;
            _fallbackText = null;
            _isHovered = false;
            ResetLayoutCache();
        }

        private void ResetLayoutCache()
        {
            _lastAnchorX = float.NaN;
            _lastAnchorY = float.NaN;
            _lastAnchorTextWidth = float.NaN;
            _lastTabsRight = float.NaN;
            _lastOffsetX = float.NaN;
        }

        private void ReadConfig(bool isInitial = false)
        {
            if (Config == null) return;

            if (isInitial)
            {
                StarCoinShopConfigDocs.Apply(Config);
                Config.SetDefault("enabled", true);
                Config.SetDefault("cooldownSeconds", 0.8f);
                Config.SetDefault("quickBuyKey", "F");
                Config.SetDefault("showButton", true);
                Config.SetDefault("buttonOffsetX", 0f);
                Config.SetDefault("notifyOnComplete", true);
                Config.SetDefault("suppressRewardPopup", true);
                Config.SetDefault("buySlot1", true);
                Config.SetDefault("buySlot2", true);
                Config.SetDefault("buySlot3", false);
                Config.SetDefault("buySlot4", false);
                Config.SetDefault("buySlot5", false);
                Config.SetDefault("buySlot6", false);
                Config.SetDefault("buySlot7", true);
                Config.SetDefault("buySlot8", true);
            }

            _cfg.Enabled = Config.GetBool("enabled", true);
            _cfg.CooldownSeconds = Math.Max(0.2f, Math.Min(5.0f, Config.GetFloat("cooldownSeconds", 0.8f)));
            _cfg.QuickBuyKey = Config.GetString("quickBuyKey", "F");
            _cfg.ShowButton = Config.GetBool("showButton", true);
            _cfg.ButtonOffsetX = Config.GetFloat("buttonOffsetX", 0f);
            _cfg.NotifyOnComplete = Config.GetBool("notifyOnComplete", true);
            _cfg.SuppressRewardPopup = Config.GetBool("suppressRewardPopup", true);
            _cfg.BuySlot1 = Config.GetBool("buySlot1", Config.GetBool("buyItem1", true));
            _cfg.BuySlot2 = Config.GetBool("buySlot2", Config.GetBool("buyItem2", true));
            _cfg.BuySlot3 = Config.GetBool("buySlot3", Config.GetBool("buyItem3", false));
            _cfg.BuySlot4 = Config.GetBool("buySlot4", Config.GetBool("buyItem4", false));
            _cfg.BuySlot5 = Config.GetBool("buySlot5", Config.GetBool("buyItem5", false));
            _cfg.BuySlot6 = Config.GetBool("buySlot6", Config.GetBool("buyItem6", false));
            _cfg.BuySlot7 = Config.GetBool("buySlot7", Config.GetBool("buyItem7", true));
            _cfg.BuySlot8 = Config.GetBool("buySlot8", Config.GetBool("buyItem8", true));

            if (isInitial) Config.SaveIfDirty();
        }

        private void EnsureExchangeButtonInjected(StoreExchangePanel panel, UIStoreExchangePanel ui)
        {
            try
            {
                var txtRefresh = ui.txt_RefreshTime;
                var listTabs = ui.list_ShopTab;

                bool hasRefresh = txtRefresh != null;
                float refreshX = hasRefresh ? txtRefresh.x : 0f;
                float refreshY = hasRefresh ? txtRefresh.y : 0f;
                float refreshW = hasRefresh ? txtRefresh.width : 0f;
                float refreshH = hasRefresh ? txtRefresh.height : 0f;
                float refreshTw = hasRefresh ? txtRefresh.textWidth : 0f;

                bool hasVisibleTabs = false;
                float tabsRight = 0f;
                if (listTabs != null && listTabs.visible && listTabs.numChildren > 0)
                {
                    tabsRight = listTabs.x;
                    for (int i = 0; i < listTabs.numChildren; i++)
                    {
                        var child = listTabs.GetChildAt(i);
                        if (child != null && child.visible)
                        {
                            float right = listTabs.x + child.x + child.width;
                            if (right > tabsRight) tabsRight = right;
                            hasVisibleTabs = true;
                        }
                    }
                }

                bool needCreateOrAttach = _injectedPanel != panel || _buttonHost == null || _buttonHost.isDisposed || _buttonHost.parent != ui;
                bool layoutChanged = needCreateOrAttach
                    || !NearlyEqual(_lastAnchorX, refreshX)
                    || !NearlyEqual(_lastAnchorY, refreshY)
                    || !NearlyEqual(_lastAnchorTextWidth, refreshTw)
                    || !NearlyEqual(_lastTabsRight, hasVisibleTabs ? tabsRight : -1f)
                    || !NearlyEqual(_lastOffsetX, _cfg.ButtonOffsetX);

                if (!layoutChanged)
                {
                    if (_buttonHost != null && !_buttonHost.visible)
                    {
                        ShowButtonWithPopIn();
                    }
                    return;
                }

                var rect = ShopButtonLayout.ComputeForStoreExchange(
                    hasRefresh,
                    refreshX,
                    refreshY,
                    refreshW,
                    refreshH,
                    refreshTw,
                    hasRefresh ? MapAlign(txtRefresh.align) : TextHorizontalAlign.Right,
                    hasVisibleTabs,
                    tabsRight,
                    _cfg.ButtonOffsetX);

                AttachOrUpdateButton(panel, ui, rect, bindCenterRelations: true);

                _lastAnchorX = refreshX;
                _lastAnchorY = refreshY;
                _lastAnchorTextWidth = refreshTw;
                _lastTabsRight = hasVisibleTabs ? tabsRight : -1f;
                _lastOffsetX = _cfg.ButtonOffsetX;

                Log.Info($"[StarCoinShop] 新版商店按钮布局({(_nativeButton != null ? "原生" : "回退")}): pos=({rect.X:F1}, {rect.Y:F1}), size=({rect.Width:F0}x{rect.Height:F0}), refreshX={refreshX:F1}, refreshTw={refreshTw:F1}, tabsRight={(hasVisibleTabs ? tabsRight : 0f):F1}");
            }
            catch (Exception e)
            {
                Log.Warn("注入新版商店一键购买按钮异常: " + e.Message);
            }
        }

        private void EnsureLegacyButtonInjected(ProductRecommendationPanel panel)
        {
            try
            {
                var comGoods = panel?.UIObject?.com_Goods;
                if (comGoods == null) return;

                var txtTitle = comGoods.txt_Title;
                var txtTime = comGoods.txt_Time;

                bool hasTitle = txtTitle != null;
                float titleX = hasTitle ? txtTitle.x : 0f;
                float titleY = hasTitle ? txtTitle.y : 0f;
                float titleTw = hasTitle ? txtTitle.textWidth : 0f;
                float timeTw = txtTime != null ? txtTime.textWidth : 0f;

                bool needCreateOrAttach = _injectedPanel != panel || _buttonHost == null || _buttonHost.isDisposed || _buttonHost.parent != comGoods;
                bool layoutChanged = needCreateOrAttach
                    || !NearlyEqual(_lastAnchorX, titleX)
                    || !NearlyEqual(_lastAnchorY, titleY)
                    || !NearlyEqual(_lastAnchorTextWidth, titleTw)
                    || !NearlyEqual(_lastTabsRight, timeTw)
                    || !NearlyEqual(_lastOffsetX, _cfg.ButtonOffsetX);

                if (!layoutChanged)
                {
                    if (_buttonHost != null && !_buttonHost.visible)
                    {
                        ShowButtonWithPopIn();
                    }
                    return;
                }

                var rect = ShopButtonLayout.ComputeForProductRecommendation(
                    hasTitle,
                    titleX,
                    titleY,
                    hasTitle ? txtTitle.width : 0f,
                    hasTitle ? txtTitle.height : 0f,
                    titleTw,
                    hasTitle ? MapAlign(txtTitle.align) : TextHorizontalAlign.Left,
                    txtTime != null,
                    txtTime != null ? txtTime.x : 0f,
                    timeTw,
                    _cfg.ButtonOffsetX);

                AttachOrUpdateButton(panel, comGoods, rect, bindCenterRelations: false);

                _lastAnchorX = titleX;
                _lastAnchorY = titleY;
                _lastAnchorTextWidth = titleTw;
                _lastTabsRight = timeTw;
                _lastOffsetX = _cfg.ButtonOffsetX;

                Log.Info($"[StarCoinShop] 旧版商城按钮布局({(_nativeButton != null ? "原生" : "回退")}): pos=({rect.X:F1}, {rect.Y:F1}), size=({rect.Width:F0}x{rect.Height:F0})");
            }
            catch (Exception e)
            {
                Log.Warn("注入一键购买按钮异常: " + e.Message);
            }
        }

        private void AttachOrUpdateButton(object panel, GComponent container, ShopButtonRect rect, bool bindCenterRelations)
        {
            _buttonWidth = rect.Width;
            _buttonHeight = rect.Height;
            _buttonRadius = rect.CornerRadius;

            float centerX = rect.X + rect.Width / 2f;
            float centerY = rect.Y + rect.Height / 2f;

            var existing = container.GetChild("btn_QuickBuy") as GComponent;
            if (existing != null)
            {
                bool wasHidden = !existing.visible;
                _buttonHost = existing;
                _nativeButton = existing.GetChild("native_btn") as GButton;
                _fallbackShadow = existing.GetChild("shadow") as GGraph;
                _fallbackBorder = existing.GetChild("border") as GGraph;
                _fallbackBg = existing.GetChild("bg") as GGraph;
                _fallbackText = existing.GetChild("title") as GTextField;

                _buttonHost.SetPivot(0.5f, 0.5f, true);
                ApplyHostAndChildSizing(rect);
                _buttonHost.SetPosition(centerX, centerY, 0f);
                _injectedPanel = panel;

                if (wasHidden)
                {
                    ShowButtonWithPopIn();
                }
                else
                {
                    _buttonHost.visible = true;
                }
                UpdateButtonUi(_isPurchasing, _buttonStatusText);
                return;
            }

            _buttonHost = new GComponent { name = "btn_QuickBuy" };
            _buttonHost.SetSize(rect.Width, rect.Height);
            _buttonHost.SetPivot(0.5f, 0.5f, true);

            // 优先借用游戏原生圆角确认按钮（自带京南波波黑居中标题、原版美术、点击音效与按压缩放）
            _nativeButton = TryCreateNativeButton();
            if (_nativeButton != null)
            {
                _nativeButton.name = "native_btn";
                _nativeButton.SetPivot(0.5f, 0.5f, true);
                _buttonHost.AddChild(_nativeButton);

                var tf = _nativeButton.GetTextField();
                if (tf != null)
                {
                    if (tf.textFormat != null && tf.textFormat.size > 0)
                    {
                        _nativeBaseFontSize = tf.textFormat.size;
                    }
                    tf.autoSize = AutoSizeType.None;
                    tf.align = AlignType.Center;
                    tf.verticalAlign = VertAlignType.Middle;
                }
                _nativeButton.title = _buttonStatusText;

                _nativeButton.onClick.Add(() => TriggerQuickBuy(fromHotkey: false));
                _nativeButton.onRollOver.Add(OnButtonHoverEnter);
                _nativeButton.onRollOut.Add(OnButtonHoverExit);
            }
            else
            {
                BuildFallbackVisuals(rect);
                _buttonHost.touchable = true;
                _buttonHost.onClick.Add(() => TriggerQuickBuy(fromHotkey: false));
                _buttonHost.onRollOver.Add(OnButtonHoverEnter);
                _buttonHost.onRollOut.Add(OnButtonHoverExit);
            }

            ApplyHostAndChildSizing(rect);

            container.AddChild(_buttonHost);
            _buttonHost.SetPosition(centerX, centerY, 0f);
            if (bindCenterRelations)
            {
                // 与 StoreExchangePanel 原生子控件一致，保证窗口缩放或超宽屏下同步居中定位
                _buttonHost.relations.Add(container, FairyGUI.RelationType.Center_Center);
                _buttonHost.relations.Add(container, FairyGUI.RelationType.Middle_Middle);
            }

            _injectedPanel = panel;
            ShowButtonWithPopIn();
            UpdateButtonUi(_isPurchasing, _buttonStatusText);
        }

        private GButton TryCreateNativeButton()
        {
            var created = FairyGuiHelper.TryCreateFirstAvailable(NativeButtonCandidates) as GButton;
            return created;
        }

        private void BuildFallbackVisuals(ShopButtonRect rect)
        {
            _fallbackShadow = new GGraph { name = "shadow", touchable = false };
            _buttonHost.AddChild(_fallbackShadow);

            _fallbackBorder = new GGraph { name = "border", touchable = false };
            _buttonHost.AddChild(_fallbackBorder);

            _fallbackBg = new GGraph { name = "bg", touchable = false };
            _buttonHost.AddChild(_fallbackBg);

            // 关键：必须显式设置 autoSize = AutoSizeType.None，否则 SetSize 不会生效导致文字挤在左上角
            _fallbackText = new GTextField
            {
                name = "title",
                autoSize = AutoSizeType.None,
                text = _buttonStatusText,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                touchable = false,
                stroke = 1f,
                strokeColor = TextStrokeColor
            };
            _buttonHost.AddChild(_fallbackText);
        }

        private void ApplyHostAndChildSizing(ShopButtonRect rect)
        {
            if (_buttonHost != null)
            {
                _buttonHost.SetSize(rect.Width, rect.Height);
            }

            if (_nativeButton != null)
            {
                float nativeW = _nativeButton.sourceWidth > 0 ? _nativeButton.sourceWidth : 298f;
                float nativeH = _nativeButton.sourceHeight > 0 ? _nativeButton.sourceHeight : 101f;
                float scale = Math.Min(rect.Width / nativeW, rect.Height / nativeH);
                _nativeButton.SetPosition(rect.Width / 2f, rect.Height / 2f, 0f);
                _nativeButton.SetScale(scale, scale);
                return;
            }

            float[] outerCorners = { rect.CornerRadius, rect.CornerRadius, rect.CornerRadius, rect.CornerRadius };
            float innerRadius = Math.Max(4f, rect.CornerRadius - 2f);
            float[] innerCorners = { innerRadius, innerRadius, innerRadius, innerRadius };

            if (_fallbackShadow != null)
            {
                _fallbackShadow.SetPosition(0f, 3f, 0f);
                _fallbackShadow.SetSize(rect.Width, rect.Height);
                _fallbackShadow.DrawRoundRect(rect.Width, rect.Height, ShadowColor, outerCorners);
            }

            if (_fallbackBorder != null)
            {
                _fallbackBorder.SetPosition(0f, 0f, 0f);
                _fallbackBorder.SetSize(rect.Width, rect.Height);
            }

            if (_fallbackBg != null)
            {
                _fallbackBg.SetPosition(2f, 2f, 0f);
                _fallbackBg.SetSize(rect.Width - 4f, rect.Height - 4f);
            }

            if (_fallbackText != null)
            {
                _fallbackText.autoSize = AutoSizeType.None;
                _fallbackText.align = AlignType.Center;
                _fallbackText.verticalAlign = VertAlignType.Middle;
                _fallbackText.SetPosition(0f, 0f, 0f);
                _fallbackText.SetSize(rect.Width, rect.Height);
                _fallbackText.textFormat = new TextFormat { size = rect.FontSize, bold = true, color = Color.white };
            }

            RedrawFallbackFill(outerCorners, innerCorners);
        }

        // =====================================================================
        // 动画反馈（运行在外层 _buttonHost 上，不与原生 GButton.downEffect 冲突）
        // =====================================================================

        private void ShowButtonWithPopIn()
        {
            if (_buttonHost == null || _buttonHost.isDisposed) return;
            _buttonHost.visible = true;
            try
            {
                GTween.Kill(_buttonHost, false);
                _buttonHost.SetScale(0.78f, 0.78f);
                _buttonHost.alpha = 0f;
                _buttonHost.TweenScale(Vector2.one, 0.26f).SetEase(EaseType.BackOut);
                _buttonHost.TweenFade(1f, 0.18f).SetEase(EaseType.QuadOut);
            }
            catch
            {
                _buttonHost.SetScale(1f, 1f);
                _buttonHost.alpha = 1f;
            }
        }

        private void OnButtonHoverEnter()
        {
            _isHovered = true;
            if (_isPurchasing || _buttonHost == null || _buttonHost.isDisposed) return;
            try
            {
                GTween.Kill(_buttonHost, TweenPropType.Scale, false);
                _buttonHost.TweenScale(new Vector2(1.06f, 1.06f), 0.14f).SetEase(EaseType.BackOut);
            }
            catch { }
            RedrawFallbackFill();
        }

        private void OnButtonHoverExit()
        {
            _isHovered = false;
            if (_buttonHost == null || _buttonHost.isDisposed) return;
            try
            {
                GTween.Kill(_buttonHost, TweenPropType.Scale, false);
                _buttonHost.TweenScale(Vector2.one, 0.16f).SetEase(EaseType.QuadOut);
            }
            catch { }
            RedrawFallbackFill();
        }

        private void PlayPulse(float peakScale, float duration)
        {
            if (_buttonHost == null || _buttonHost.isDisposed) return;
            try
            {
                GTween.Kill(_buttonHost, TweenPropType.Scale, false);
                _buttonHost.SetScale(peakScale, peakScale);
                _buttonHost.TweenScale(Vector2.one, duration).SetEase(EaseType.BackOut);
            }
            catch
            {
                _buttonHost.SetScale(1f, 1f);
            }
        }

        private void RedrawFallbackFill()
        {
            if (_nativeButton != null) return;
            float[] outerCorners = { _buttonRadius, _buttonRadius, _buttonRadius, _buttonRadius };
            float innerRadius = Math.Max(4f, _buttonRadius - 2f);
            float[] innerCorners = { innerRadius, innerRadius, innerRadius, innerRadius };
            RedrawFallbackFill(outerCorners, innerCorners);
        }

        private void RedrawFallbackFill(float[] outerCorners, float[] innerCorners)
        {
            if (_fallbackBorder != null && !_fallbackBorder.isDisposed)
            {
                var borderColor = _isPurchasing ? BorderBusyColor : BorderNormalColor;
                _fallbackBorder.DrawRoundRect(_buttonWidth, _buttonHeight, borderColor, outerCorners);
            }

            if (_fallbackBg != null && !_fallbackBg.isDisposed)
            {
                var bgColor = _isPurchasing
                    ? BgBusyColor
                    : (_isHovered ? BgHoverColor : BgNormalColor);
                _fallbackBg.DrawRoundRect(_buttonWidth - 4f, _buttonHeight - 4f, bgColor, innerCorners);
            }
        }

        private static TextHorizontalAlign MapAlign(AlignType align)
        {
            switch (align)
            {
                case AlignType.Right: return TextHorizontalAlign.Right;
                case AlignType.Center: return TextHorizontalAlign.Center;
                default: return TextHorizontalAlign.Left;
            }
        }

        private static bool NearlyEqual(float a, float b)
        {
            if (float.IsNaN(a) || float.IsNaN(b)) return false;
            return Math.Abs(a - b) < 0.5f;
        }

        public void TriggerQuickBuy(bool fromHotkey = false)
        {
            if (_isPurchasing) return;
            if (fromHotkey && _nativeButton != null)
            {
                // 快捷键触发时也播放原生按钮按压反馈（clickCall=false 避免递归）
                try { _nativeButton.FireClick(downEffect: true, clickCall: false); } catch { }
            }
            PlayPulse(0.93f, 0.18f);
            CoroutineService.StartCoroutine(RunPurchaseRoutine(), Context);
        }

        private IEnumerator RunPurchaseRoutine()
        {
            bool sentAnyRequest = false;
            bool completedNormally = false;
            int successCount = 0;
            int failCount = 0;

            try
            {
                _isPurchasing = true;
                UpdateButtonUi(purchasing: true, "正在检索...");

                var store = SimpleSingletonProvider<GameLogicManager>.inst?.store;
                var bag = SimpleSingletonProvider<GameLogicManager>.inst?.bag;
                if (store == null || bag == null)
                {
                    Notify("无法获取商店或背包数据");
                    yield break;
                }

                var dailyGoods = store.GetDailyRefresh();
                if (dailyGoods == null || dailyGoods.Count == 0)
                {
                    Notify("未获取到星币商店商品数据");
                    yield break;
                }

                // 规范化货架顺序，使 8 个商品严格对应槽位 1~8：
                // 格 1,2: 每日免费道具 (Price == 0)
                // 格 3,4: 50 星币道具 (Price == 50)
                // 格 5,6: 300 星币礼物 (Price == 300, 非徽章)
                // 格 7,8: 300 星币徽章 (Price == 300, 徽章)
                var sortedGoods = new List<DailRefreshGoods>(dailyGoods);
                sortedGoods.Sort(CanonicalSlotCompare);

                var candidates = new List<ShopItemCandidate>();
                for (int i = 0; i < sortedGoods.Count; i++)
                {
                    var g = sortedGoods[i];
                    if (g == null) continue;
                    int slotIndex = i + 1;
                    candidates.Add(new ShopItemCandidate
                    {
                        SlotIndex = slotIndex,
                        GoodsId = g.goodsId,
                        Name = g.GetName(),
                        ShopTabType = (int)g.shopTabType,
                        CurrencyId = g.currencyID,
                        Price = g.SalePrice,
                        RemainingCount = g.RemainingNum(),
                        IsSoldOut = g.SellOut(),
                        IsOwned = g.IsOwn()
                    });
                }

                var plan = ShopPurchasePlanner.PlanPurchase(
                    candidates,
                    (currencyId) => bag.GetItemCount(currencyId),
                    (slot) => _cfg.IsSlotEnabled(slot));

                if (plan.ItemsToBuy.Count == 0)
                {
                    if (plan.AlreadyCompleted)
                    {
                        Notify("星币商店所选商品已全部购买或已售罄");
                    }
                    else if (plan.SkippedDueToBalance.Count > 0)
                    {
                        Notify("星币余额不足，无法购买所选商品");
                    }
                    else
                    {
                        Notify("当前未勾选任何待购买的商品槽位");
                    }
                    yield break;
                }

                if (_cfg.SuppressRewardPopup)
                {
                    try { RpcCallbackHub.EnsureAllHooked(); } catch { }
                }

                for (int i = 0; i < plan.ItemsToBuy.Count; i++)
                {
                    var item = plan.ItemsToBuy[i];
                    UpdateButtonUi(purchasing: true, $"购买中 ({i + 1}/{plan.ItemsToBuy.Count})");

                    if (item.Price > 0 && item.CurrencyId > 0)
                    {
                        int currentBalance = bag.GetItemCount(item.CurrencyId);
                        if (currentBalance < item.Price * item.RemainingCount)
                        {
                            Log.Warn($"星币不足，跳过购买 {item.Name} (需要 {item.Price * item.RemainingCount}，持有 {currentBalance})");
                            failCount++;
                            continue;
                        }
                    }

                    // 发包前开启/续期屏蔽窗，覆盖服务端推送的 BagItemChangeS2C（可能早于或晚于回包到达）
                    _rewardSuppression.ExtendForPurchase(DateTime.UtcNow, RewardSuppressRequestSeconds);
                    sentAnyRequest = true;

                    var req = store.RequestMallBuy(item.ShopTabType, item.GoodsId, item.RemainingCount, 0);

                    var deadline = DateTime.UtcNow.AddSeconds(5);
                    while (req != null && req.keepWaiting && DateTime.UtcNow < deadline)
                    {
                        yield return null;
                    }

                    if (req != null && !req.keepWaiting && req.errId == 0)
                    {
                        successCount++;
                        Log.Info($"成功购买商品: {item.Name} (id={item.GoodsId}) x{item.RemainingCount}");
                    }
                    else
                    {
                        failCount++;
                        int err = req != null ? req.errId : -1;
                        Log.Warn($"购买商品失败: {item.Name} (id={item.GoodsId}), errId={err}");
                    }

                    if (_cfg.CooldownSeconds > 0f)
                    {
                        yield return new RoutineWaitSeconds(_cfg.CooldownSeconds);
                    }
                }

                try
                {
                    store.signal.refreshCurShelf.Dispatch(0);
                }
                catch { }

                completedNormally = true;
            }
            finally
            {
                _rewardSuppression.FinishBatch(DateTime.UtcNow, sentAnyRequest, RewardSuppressTailSeconds);
                _isPurchasing = false;
                UpdateButtonUi(purchasing: false, DefaultButtonText);
            }

            if (completedNormally)
            {
                PlayPulse(1.08f, 0.24f);

                if (_cfg.NotifyOnComplete)
                {
                    string msg = $"星币商店购买完成：成功 {successCount} 件";
                    if (failCount > 0) msg += $"，跳过/失败 {failCount} 件";
                    Notify(msg);
                }
            }
        }

        private UniTask OnBagItemChangeIntercept(RpcCallbackContext<BagItemChangeS2C> context, Func<UniTask> next)
        {
            if (context?.Model != null
                && _rewardSuppression.ShouldSuppress(_cfg.Enabled, _cfg.SuppressRewardPopup, context.ErrorId, DateTime.UtcNow))
            {
                context.Model.IsNotShow = true;
            }
            return next();
        }

        private void UpdateButtonUi(bool purchasing, string text)
        {
            _buttonStatusText = string.IsNullOrEmpty(text) ? DefaultButtonText : text;

            if (_nativeButton != null && !_nativeButton.isDisposed)
            {
                _nativeButton.touchable = !purchasing;
                _nativeButton.grayed = purchasing;
                var tf = _nativeButton.GetTextField();
                if (tf != null)
                {
                    // 较长进度文本（如“购买中 (4/8)”）略微缩小字号，保证单行居中不溢出
                    int targetSize = _buttonStatusText.Length > 5
                        ? Math.Max(28, _nativeBaseFontSize - 10)
                        : _nativeBaseFontSize;
                    var fmt = tf.textFormat;
                    if (fmt != null && fmt.size != targetSize)
                    {
                        fmt.size = targetSize;
                        tf.textFormat = fmt;
                    }
                    tf.autoSize = AutoSizeType.None;
                    tf.align = AlignType.Center;
                    tf.verticalAlign = VertAlignType.Middle;
                }
                _nativeButton.title = _buttonStatusText;
                return;
            }

            if (_buttonHost != null && !_buttonHost.isDisposed)
            {
                _buttonHost.touchable = !purchasing;
            }
            if (_fallbackText != null && !_fallbackText.isDisposed)
            {
                _fallbackText.text = _buttonStatusText;
            }
            RedrawFallbackFill();
        }

        private void Notify(string message)
        {
            Log.Info(message);
            try
            {
                UiService.Notify(message, UiNotificationLevel.Info, 3.0f, Context);
            }
            catch { }
        }

        private static int CanonicalSlotCompare(DailRefreshGoods a, DailRefreshGoods b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return -1;
            if (b == null) return 1;

            bool aBadge = IsBadgeItem(a);
            bool bBadge = IsBadgeItem(b);
            int aTier = a.SalePrice == 0 ? 0 : (a.SalePrice == 50 ? 1 : (aBadge ? 3 : 2));
            int bTier = b.SalePrice == 0 ? 0 : (b.SalePrice == 50 ? 1 : (bBadge ? 3 : 2));
            if (aTier != bTier) return aTier.CompareTo(bTier);

            return a.goodsId.CompareTo(b.goodsId);
        }

        private static bool IsBadgeItem(DailRefreshGoods g)
        {
            if (g == null) return false;
            if (g.goodsConfig != null && g.goodsConfig.ItemID >= 78000 && g.goodsConfig.ItemID < 79000)
            {
                return true;
            }
            if (g.itemConfig != null && g.itemConfig.ItemType == ItemType.Material)
            {
                return true;
            }
            return false;
        }

        private void OnCleanup()
        {
            try { _bagChangeSub?.Dispose(); } catch { }
            _bagChangeSub = null;
            _rewardSuppression.Clear();
            _isPurchasing = false;
            _buttonStatusText = DefaultButtonText;

            if (_buttonHost != null)
            {
                if (!_buttonHost.isDisposed)
                {
                    try { GTween.Kill(_buttonHost, false); } catch { }
                    try { _buttonHost.Dispose(); } catch { }
                }
                _buttonHost = null;
            }
            _nativeButton = null;
            _fallbackShadow = null;
            _fallbackBorder = null;
            _fallbackBg = null;
            _fallbackText = null;
            _injectedPanel = null;
            _cachedUiManager = null;
            _isHovered = false;
            ResetLayoutCache();
        }
    }
}
