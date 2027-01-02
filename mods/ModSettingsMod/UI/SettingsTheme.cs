using System;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>
    /// 《吉星派对》原生设置界面视觉主题（日耀金 #FFB800 + 荧光玫红 #FF2B91 + 黑炭圆角底板 + 亮色/深色双变体）。
    /// </summary>
    internal sealed class SettingsTheme
    {
        internal bool IsDark { get; }
        internal float Opacity { get; }
        internal float PeekOpacity { get; }
        internal float FontScale { get; }
        internal float Scale { get; }
        internal bool IsTouchDevice { get; }

        internal Color Scrim { get; }
        internal Color WindowBg { get; }
        internal Color WindowBorder { get; }
        internal Color HeaderBg { get; }
        internal Color HeaderText { get; }
        internal Color HeaderBtnBg { get; }
        internal Color HeaderBtnText { get; }
        internal Color HeaderBtnBorder { get; }

        internal Color SidebarBg { get; }
        internal Color SidebarTextPrimary { get; }
        internal Color SidebarTextMuted { get; }
        internal Color ModRowBg { get; }
        internal Color ModRowBorder { get; }
        internal Color ModRowSelectedBg { get; }
        internal Color ModRowSelectedText { get; }
        internal Color ModRowSelectedSub { get; }

        internal Color EditorTrayBg { get; }
        internal Color TrayTextPrimary { get; }
        internal Color TrayTextSecondary { get; }
        internal Color TrayTextMuted { get; }

        internal Color CardBg { get; }
        internal Color CardHoverBg { get; }
        internal Color CardSelectedBg { get; }
        internal Color CardBorder { get; }

        internal Color Primary { get; }
        internal Color PrimaryHover { get; }
        internal Color PrimarySoft { get; }
        internal Color OnPrimary { get; }

        internal Color Gold { get; }
        internal Color GoldText { get; }

        internal Color PillBg { get; }
        internal Color PillBorder { get; }
        internal Color PillText { get; }
        internal Color PillAccentText { get; }

        internal Color InputBg { get; }
        internal Color InputBorder { get; }
        internal Color InputText { get; }

        internal Color TextPrimary { get; }
        internal Color TextSecondary { get; }
        internal Color TextMuted { get; }

        internal Color ToggleOffBg { get; }
        internal Color ToggleKnob { get; }

        internal Color StatusBarBg { get; }
        internal Color StatusBarText { get; }
        internal Color StatusWarningText { get; }

        internal Color WarningBg { get; }
        internal Color WarningText { get; }
        internal Color DangerBg { get; }
        internal Color DangerText { get; }
        internal Color SuccessText { get; }
        internal Color Divider { get; }

        internal SettingsTheme(
            bool isDark,
            float opacity,
            float peekOpacity,
            float fontScale,
            float rootWidth,
            float rootHeight,
            bool isTouchDevice)
        {
            IsDark = isDark;
            Opacity = Mathf.Clamp(opacity, 0.35f, 1.0f);
            PeekOpacity = Mathf.Clamp(peekOpacity, 0.30f, 1.0f);
            FontScale = Mathf.Clamp(fontScale, 0.85f, 1.50f);
            IsTouchDevice = isTouchDevice;

            float baseScale = Mathf.Clamp(Mathf.Min(rootWidth / 1920f, rootHeight / 1080f), 0.72f, 1.30f);
            if (isTouchDevice) baseScale = Mathf.Max(baseScale, 0.92f);
            Scale = baseScale;

            float panelAlpha = Opacity;

            Primary = new Color(1f, 0.1686f, 0.5686f, 1f);
            PrimaryHover = new Color(1f, 0.30f, 0.65f, 1f);
            PrimarySoft = new Color(1f, 0.1686f, 0.5686f, 0.18f);
            OnPrimary = Color.white;

            Gold = new Color(1f, 0.72f, 0.0f, 1f);
            GoldText = new Color(0.16f, 0.11f, 0.03f, 1f);

            PillBg = new Color(0.075f, 0.075f, 0.10f, 0.96f);
            PillBorder = new Color(0.24f, 0.24f, 0.30f, 0.92f);
            PillText = Color.white;
            PillAccentText = Primary;

            InputBg = PillBg;
            InputBorder = new Color(0.30f, 0.30f, 0.38f, 0.95f);
            InputText = Color.white;

            HeaderText = Color.white;
            HeaderBtnBg = new Color(0.22f, 0.22f, 0.28f, 0.96f);
            HeaderBtnText = Color.white;
            HeaderBtnBorder = new Color(0.36f, 0.36f, 0.45f, 0.85f);

            ModRowSelectedBg = Gold;
            ModRowSelectedText = GoldText;
            ModRowSelectedSub = new Color(0.28f, 0.20f, 0.05f, 1f);

            TrayTextPrimary = Color.white;
            TrayTextSecondary = new Color(0.84f, 0.85f, 0.90f, 1f);
            TrayTextMuted = new Color(0.64f, 0.66f, 0.74f, 1f);

            ToggleKnob = Color.white;
            StatusWarningText = new Color(1.0f, 0.82f, 0.34f, 1f);
            SuccessText = new Color(0.38f, 0.90f, 0.58f, 1f);

            if (isDark)
            {
                Scrim = new Color(0.03f, 0.03f, 0.06f, 0.48f);
                WindowBg = new Color(0.122f, 0.122f, 0.153f, panelAlpha);
                WindowBorder = new Color(0.28f, 0.28f, 0.35f, 0.85f);
                HeaderBg = new Color(0.095f, 0.095f, 0.122f, Math.Min(1f, panelAlpha + 0.04f));

                SidebarBg = new Color(0.114f, 0.114f, 0.145f, Math.Min(1f, panelAlpha + 0.03f));
                SidebarTextPrimary = new Color(0.961f, 0.961f, 0.980f, 1f);
                SidebarTextMuted = new Color(0.557f, 0.565f, 0.643f, 1f);
                ModRowBg = new Color(0.173f, 0.173f, 0.220f, 0.96f);
                ModRowBorder = new Color(0.259f, 0.259f, 0.329f, 0.90f);

                EditorTrayBg = new Color(0.114f, 0.114f, 0.145f, Math.Min(1f, panelAlpha + 0.03f));
                CardBg = new Color(0.188f, 0.188f, 0.235f, Math.Min(1f, panelAlpha + 0.04f));
                CardHoverBg = new Color(0.235f, 0.235f, 0.290f, Math.Min(1f, panelAlpha + 0.05f));
                CardSelectedBg = Gold;
                CardBorder = new Color(0.282f, 0.282f, 0.345f, 0.85f);

                TextPrimary = new Color(0.965f, 0.965f, 0.980f, 1f);
                TextSecondary = new Color(0.753f, 0.761f, 0.816f, 1f);
                TextMuted = new Color(0.541f, 0.549f, 0.620f, 1f);

                ToggleOffBg = new Color(0.306f, 0.306f, 0.376f, 1f);
                StatusBarBg = new Color(0.085f, 0.085f, 0.110f, 0.96f);
                StatusBarText = new Color(0.78f, 0.79f, 0.86f, 1f);

                WarningBg = new Color(0.38f, 0.27f, 0.08f, 0.85f);
                WarningText = new Color(1.0f, 0.82f, 0.34f, 1f);
                DangerBg = new Color(0.44f, 0.14f, 0.18f, 0.85f);
                DangerText = new Color(1.0f, 0.54f, 0.58f, 1f);
                Divider = new Color(1f, 1f, 1f, 0.10f);
            }
            else
            {
                Scrim = new Color(0.05f, 0.04f, 0.10f, 0.36f);
                WindowBg = new Color(0.168f, 0.168f, 0.204f, panelAlpha);
                WindowBorder = new Color(0.34f, 0.34f, 0.42f, 0.88f);
                HeaderBg = new Color(0.135f, 0.135f, 0.17f, Math.Min(1f, panelAlpha + 0.04f));

                SidebarBg = new Color(0.988f, 0.988f, 1.0f, Math.Min(1f, panelAlpha + 0.06f));
                SidebarTextPrimary = new Color(0.118f, 0.118f, 0.157f, 1f);
                SidebarTextMuted = new Color(0.431f, 0.431f, 0.510f, 1f);
                ModRowBg = new Color(1.0f, 0.949f, 0.973f, 0.98f);
                ModRowBorder = new Color(1.0f, 0.816f, 0.902f, 0.95f);

                EditorTrayBg = new Color(0.137f, 0.137f, 0.169f, Math.Min(1f, panelAlpha + 0.03f));
                CardBg = new Color(0.953f, 0.953f, 0.969f, Math.Min(1f, panelAlpha + 0.06f));
                CardHoverBg = new Color(0.906f, 0.906f, 0.941f, Math.Min(1f, panelAlpha + 0.06f));
                CardSelectedBg = Gold;
                CardBorder = new Color(0.863f, 0.863f, 0.902f, 0.95f);

                TextPrimary = new Color(0.110f, 0.110f, 0.141f, 1f);
                TextSecondary = new Color(0.298f, 0.298f, 0.369f, 1f);
                TextMuted = new Color(0.455f, 0.455f, 0.533f, 1f);

                ToggleOffBg = new Color(0.769f, 0.769f, 0.824f, 1f);
                StatusBarBg = new Color(0.115f, 0.115f, 0.148f, 0.96f);
                StatusBarText = new Color(0.84f, 0.84f, 0.90f, 1f);

                WarningBg = new Color(1.0f, 0.94f, 0.78f, 0.96f);
                WarningText = new Color(0.66f, 0.40f, 0.02f, 1f);
                DangerBg = new Color(0.99f, 0.87f, 0.89f, 0.96f);
                DangerText = new Color(0.78f, 0.15f, 0.22f, 1f);
                Divider = new Color(0.08f, 0.08f, 0.14f, 0.12f);
            }
        }

        internal Color ActivePanelBg(bool isPeek)
        {
            return new Color(WindowBg.r, WindowBg.g, WindowBg.b, isPeek ? PeekOpacity : Opacity);
        }

        internal float ControlScale => Scale * Mathf.Clamp(FontScale, 0.92f, 1.35f);

        internal float Px(float logical) => Mathf.Round(logical * Scale);

        internal float TextPx(float logical) => Mathf.Round(logical * ControlScale);

        internal int Font(int baseSize)
        {
            int scaled = Mathf.RoundToInt(baseSize * Scale * FontScale);
            return Mathf.Clamp(scaled, 13, 54);
        }

        internal float MinControlHeight(float baseHeight)
        {
            float scaled = TextPx(baseHeight);
            return IsTouchDevice ? Mathf.Max(scaled, Px(44f)) : scaled;
        }
    }
}
