using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;

namespace ModSettingsMod.Core
{
    /// <summary>已知内置模组的四语显示名称与简介（工坊/未知模组自动回退到 ModContext 元数据）。</summary>
    public static class ModCatalogInfo
    {
        private static readonly Dictionary<string, ConfigDoc> Names =
            new Dictionary<string, ConfigDoc>(StringComparer.OrdinalIgnoreCase)
        {
            { "ModSettingsMod", D("模组设置", "模組設定", "Mod Settings", "Mod 設定") },
            { "SpeedHackMod", D("游戏全局变速", "遊戲全域變速", "Game Speedhack", "ゲーム倍速") },
            { "CombatOddsMod", D("战斗胜率助手", "戰鬥勝率助手", "Combat Odds Assistant", "戦闘勝率アシスタント") },
            { "PvePanelMod", D("PVE 对局面板", "PVE 對局面板", "PVE Match Panel", "PVE 対局パネル") },
            { "HideHudMod", D("隐藏 HUD", "隱藏 HUD", "Hide HUD", "HUD 非表示") },
            { "CharacterTransparencyMod", D("角色半透明", "角色半透明", "Character Transparency", "キャラ半透明") },
            { "AngelModeUnlockMod", D("天使模式解锁", "天使模式解鎖", "Angel Mode Unlock", "天使モード解除") },
            { "ShopRelicPeekMod", D("商店与筹码看板", "商店與籌碼看板", "Shop & Relic Peek", "ショップ・チップ履歴") },
            { "PinnedRelicsMod", D("关键筹码置顶", "關鍵籌碼置頂", "Pinned Relics", "重要チップ固定") },
            { "PlayerBehaviorMod", D("玩家行为统计", "玩家行為統計", "Player Behavior Stats", "プレイヤー行動統計") },
            { "UpdateNoticeMod", D("更新提示", "更新提示", "Update Notice", "更新通知") },
            { "AutoThanksMod", D("自动感谢", "自動感謝", "Auto Thanks", "自動お礼") },
            { "PveWaveForecastMod", D("PVE 波次预告", "PVE 波次預告", "PVE Wave Forecast", "PVE ウェーブ予報") },
            { "ActivityLogMod", D("行为日志", "行為日誌", "Activity Log", "行動ログ") },
            { "ChatDurationMod", D("消息停留时间", "訊息停留時間", "Chat Duration", "チャット表示時間") },
            { "ContentPatcherMod", D("内容包替换", "內容包替換", "Content Patcher", "コンテンツパッチ") },
            { "FontMod", D("系统字体替换", "系統字型替換", "Font Replacement", "フォント置換") },
            { "AndroidFontMod", D("安卓字体替换", "安卓字型替換", "Android Font", "Android フォント") },
            { "ForkDirectionMod", D("岔路地块标记", "岔路地塊標記", "Fork Direction", "分岐方向表示") },
            { "FreeCameraMod", D("自由相机", "自由相機", "Free Camera", "フリーカメラ") },
            { "GameStallDetectorMod", D("卡死检测诊断", "卡死檢測診斷", "Stall Detector", "フリーズ検知") },
            { "HomeBottomBarMod", D("主页底栏调整", "主頁底欄調整", "Home Bottom Bar", "ホーム下部バー調整") },
            { "HubBridgeMod", D("组队大厅桥接", "組隊大廳橋接", "Hub Bridge", "ロビー連携") },
            { "LanguageUnlockMod", D("语言解锁", "語言解鎖", "Language Unlock", "言語ロック解除") },
            { "MapPeekMod", D("选人地图预览", "選角地圖預覽", "Map Peek", "マッププレビュー") },
            { "QuickChatPlusMod", D("快捷短语扩展", "快捷短語擴展", "Quick Chat Plus", "定型文拡張") },
            { "StarCoinShopMod", D("星币商店助手", "星幣商店助手", "Star Coin Shop Helper", "スターコインショップ") },
            { "ToysBadgeMod", D("Toys 联动徽章", "Toys 聯動徽章", "Toys Badge", "Toys バッジ") },
            { "TurnClockMod", D("回合时钟", "回合時鐘", "Turn Clock", "ターンクロック") },
            { "TurnFocusMod", D("回合置前提醒", "回合置前提醒", "Turn Focus", "ターン前面化") },
            { "UnlockFrameRateMod", D("帧率解锁", "影格率解鎖", "Unlock Frame Rate", "フレームレート解除") },
            { "CesiumOverlayMod", D("安卓悬浮工具箱", "安卓懸浮工具箱", "Android Overlay", "Android オーバーレイ") }
        };

        public static string GetDisplayName(ModContext ctx, string language)
        {
            if (ctx == null) return string.Empty;
            if (Names.TryGetValue(ctx.ModId, out ConfigDoc doc))
            {
                string resolved = doc.Resolve(language);
                if (!string.IsNullOrEmpty(resolved)) return resolved;
            }
            if (!string.IsNullOrEmpty(ctx.Description) && ctx.Description.Length <= 18 && !ctx.Description.Contains("。"))
            {
                // Keep ModId primary for long descriptions
                return ctx.ModId;
            }
            return ctx.ModId;
        }

        public static string GetDescription(ModContext ctx)
        {
            if (ctx == null) return string.Empty;
            return !string.IsNullOrEmpty(ctx.Description) ? ctx.Description : ctx.ModId;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
