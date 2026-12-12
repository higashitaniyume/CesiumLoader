using CesiumLoader.SDK.Configuration;

namespace AutoThanksMod
{
    /// <summary>config.json 里各字段的多语言说明。</summary>
    internal static class AutoThanksConfigDocs
    {
        internal static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;
            changed |= config.Describe("enabled", D(
                "总开关：关闭后不发送感谢，也不自动点赞。",
                "總開關：關閉後不傳送感謝，也不自動按讚。",
                "Master switch: disables thank-you messages and automatic likes.",
                "全体スイッチ：オフにすると感謝メッセージと自動いいねを行いません。"));
            changed |= config.Describe("thankForHealing", D(
                "队友治疗你时发送感谢。",
                "隊友治療你時傳送感謝。",
                "Send thanks when a teammate heals you.",
                "味方が回復してくれたときに感謝を送ります。"));
            changed |= config.Describe("thankForCards", D(
                "队友给你牌时发送感谢。",
                "隊友給你牌時傳送感謝。",
                "Send thanks when a teammate gives you cards.",
                "味方がカードを渡してくれたときに感謝を送ります。"));
            changed |= config.Describe("thankForTransfers", D(
                "队友转星币给你时发送感谢。",
                "隊友轉星幣給你時傳送感謝。",
                "Send thanks when a teammate transfers Star Coins to you.",
                "味方がスターコインを送ってくれたときに感謝を送ります。"));
            changed |= config.Describe("cooldownSeconds", D(
                "两次感谢之间的最短间隔（秒），范围 0–30，默认 2。",
                "兩次感謝之間的最短間隔（秒），範圍 0–30，預設 2。",
                "Minimum interval between thank-you messages in seconds (0–30, default 2).",
                "感謝メッセージの最短間隔（秒、0～30、既定 2）。"));
            changed |= config.Describe("thankDelayMilliseconds", D(
                "收到帮助后等待多少毫秒再发送感谢，范围 0–3000，默认 1000。",
                "收到幫助後等待多少毫秒再傳送感謝，範圍 0–3000，預設 1000。",
                "Delay before sending thanks after help is received, in milliseconds (0–3000, default 1000).",
                "助けを受けてから感謝を送るまでの待ち時間（ミリ秒、0～3000、既定 1000）。"));
            changed |= config.Describe("autoLikeOnGameEnd", D(
                "游戏结束后自动点赞其他真人玩家。",
                "遊戲結束後自動按讚其他真人玩家。",
                "Automatically like other human players after the game ends.",
                "ゲーム終了後に他の人間プレイヤーへ自動でいいねします。"));
            changed |= config.Describe("likeIntervalMilliseconds", D(
                "自动点赞的间隔（毫秒），默认 500。",
                "自動按讚的間隔（毫秒），預設 500。",
                "Interval between automatic likes in milliseconds (default 500).",
                "自動いいねの間隔（ミリ秒、既定 500）。"));
            changed |= config.Describe("skipMutedPlayers", D(
                "局内屏蔽某玩家表情时，结算自动点赞也跳过该玩家（默认开启）。",
                "局內屏蔽某玩家表情時，結算自動按讚也跳過該玩家（預設開啟）。",
                "Also skip automatic likes for players muted via the in-battle mute list (enabled by default).",
                "対戦中にスタンプをミュートしたプレイヤーを自動いいね対象から除外します（既定オン）。"));
            changed |= config.Describe("skipOfflinePlayers", D(
                "玩家在对局结束前仍处于掉线状态时，结算自动点赞跳过该玩家（结束前重连则恢复点赞，默认开启）。",
                "玩家在對局結束前仍處於斷線狀態時，結算自動按讚跳過該玩家（結束前重連則恢復按讚，預設開啟）。",
                "Skip automatic likes for players who are still disconnected when the match ends (resumes if they reconnect before the end; enabled by default).",
                "試合終了時点でまだ切断中のプレイヤーを自動いいね対象から除外します（終了前に再接続した場合は対象に戻ります。既定オン）。"));
            changed |= config.Describe("excludedPlayerIds", D(
                "永久跳过自动点赞的玩家 UID 列表，多个可用逗号、分号或换行分隔，留空不排除；结算时仍可手动点赞。",
                "永久跳過自動按讚的玩家 UID 清單，多個可用逗號、分號或換行分隔，留空不排除；結算時仍可手動按讚。",
                "Permanent list of player UIDs to skip for automatic likes (separated by commas, semicolons, or newlines). Manual likes still work.",
                "自動いいねを常にスキップするプレイヤー UID 一覧（カンマ・セミコロン・改行区切り）。手動いいねは引き続き可能です。"));
            changed |= config.Describe("allowOpenProfileInEscMenu", D(
                "在局内 Esc 菜单的玩家列表中显示“资料”按钮，点击可调用游戏原生个人资料页（默认开启）。",
                "在局內 Esc 選單的玩家清單中顯示「資料」按鈕，點擊可開啟遊戲原生個人資料頁（預設開啟）。",
                "Show a Profile button in the in-battle Esc menu to open the player's native profile window (enabled by default).",
                "対戦中の Esc メニューに「詳細」ボタンを表示し、ゲーム標準のプロフィール画面を開けるようにします（既定オン）。"));
            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
