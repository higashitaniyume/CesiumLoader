using CesiumLoader.SDK.Configuration;

namespace CombatOddsMod
{
    /// <summary>config.json 里各字段的多语言说明。</summary>
    internal static class CombatOddsConfigDocs
    {
        internal static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;
            changed |= config.Describe("Enabled", D(
                "总开关：关闭后不显示胜率读数与覆盖层。",
                "總開關：關閉後不顯示勝率讀數與覆蓋層。",
                "Master switch: hides all odds readouts and overlays when off.",
                "全体スイッチ：オフにすると勝率表示とオーバーレイを出しません。"));
            changed |= config.Describe("ShowForOthers", D(
                "也为队友或观战对象的战斗显示读数。",
                "也為隊友或觀戰對象的戰鬥顯示讀數。",
                "Also show odds for teammates' and spectated players' battles.",
                "味方や観戦対象の戦闘でも勝率を表示します。"));
            changed |= config.Describe("ShowPreBattlePreview", D(
                "遇到目标弹出「是否挑战」确认窗口时，提前显示模拟开战属性后的胜率预估；若遮挡左侧怪物属性信息可关闭。",
                "遇到目標彈出「是否挑戰」確認視窗時，提前顯示模擬開戰屬性後的勝率預估；若遮擋左側怪物屬性資訊可關閉。",
                "Show simulated pre-battle combat odds on the challenge confirmation screen before confirming; turn off if it overlaps target stats on the left.",
                "戦闘確認（挑戦選択）画面で交戦時ステータスを反映した事前勝率を表示します。左側のモンスター情報と重なる場合はオフにしてください。"));
            changed |= config.Describe("PopupNotification", D(
                "用游戏内通知显示战斗结论。",
                "用遊戲內通知顯示戰鬥結論。",
                "Show battle conclusions as in-game notifications.",
                "戦闘結果をゲーム内通知で表示します。"));
            changed |= config.Describe("NotificationTtl", D(
                "通知停留的秒数，默认 8。",
                "通知停留的秒數，預設 8。",
                "How long notifications stay visible, in seconds (default 8).",
                "通知を表示しておく秒数（既定 8）。"));
            changed |= config.Describe("DodgeKeepsBaseDefense", D(
                "闪避失败时仍保留基础防御减伤；默认关闭，按承受全额攻击计算。",
                "閃避失敗時仍保留基礎防禦減傷；預設關閉，按承受完整攻擊計算。",
                "Keep base defense reduction even when dodge fails; off by default for a conservative estimate.",
                "回避失敗時も基礎防御の軽減を残します（既定オフ、被弾全額で計算）。"));
            changed |= config.Describe("ColorHighlight", D(
                "用颜色高亮结论与关键数字。",
                "用顏色突顯結論與關鍵數字。",
                "Highlight conclusions and key numbers with color.",
                "結果と重要な数値を色で強調します。"));
            changed |= config.Describe("ShowBuffBreakdown", D(
                "显示目标身上的受伤/减伤 Buff 明细，并计入结果。",
                "顯示目標身上的受傷/減傷 Buff 明細，並計入結果。",
                "Show incoming damage/reduction buffs on the target and include them in the result.",
                "対象のダメージ増減バフを表示し、計算に含めます。"));
            changed |= config.Describe("ShowMosesDodge", D(
                "玩摩西时，把【精密技巧】层数对应的闪避最小骰点计入闪避概率，并在战斗面板显示闪避骰范围。",
                "玩摩西時，把【精密技巧】層數對應的閃避最小骰點計入閃避機率，並在戰鬥面板顯示閃避骰範圍。",
                "When playing Moses, include the dodge-die floor from Precision Technique in the dodge odds and show the dodge range on the battle panel.",
                "モーゼス使用時、【精密無比】のスタック数による回避ダイスの下限を回避確率に反映し、戦闘パネルに回避ダイスの範囲を表示します。"));
            changed |= config.Describe("InGameOverlay", D(
                "在战斗窗口显示 FairyGUI 覆盖层；失败时自动降级到通知或控制台。",
                "在戰鬥視窗顯示 FairyGUI 覆蓋層；失敗時自動降級到通知或主控台。",
                "Draw a FairyGUI overlay on the battle window; falls back to notifications or the console on failure.",
                "戦闘ウィンドウに FairyGUI オーバーレイを表示します（失敗時は通知やコンソールへ自動降格）。"));
            changed |= config.Describe("HandOddsFontSize", D(
                "手牌概率字号，范围 8–96，默认 24。",
                "手牌機率字級，範圍 8–96，預設 24。",
                "Font size for hand card odds (8–96, default 24).",
                "手札の確率表示の文字サイズ（8～96、既定値は24）。"));
            changed |= config.Describe("HandOddsOffsetX", D(
                "手牌概率相对卡牌顶部中央的水平偏移，正数向右。",
                "手牌機率相對卡牌頂部中央的水平偏移，正數向右。",
                "Horizontal offset from the top center of each card (positive moves right).",
                "各カードの上辺中央からの水平オフセット（正で右へ）。"));
            changed |= config.Describe("HandOddsOffsetY", D(
                "手牌概率相对卡牌上方默认位置的垂直偏移，正数向下。",
                "手牌機率相對卡牌上方預設位置的垂直偏移，正數向下。",
                "Vertical offset from the default position above each card (positive moves down).",
                "各カード上方の既定位置からの垂直オフセット（正で下へ）。"));
            changed |= config.Describe("ShowDefenseChoiceButtons", D(
                "防御选择阶段在「防御」「闪避」两个按钮正上方显示原生风格的概率、预计受伤与不死骰点提示（默认关闭）。",
                "防禦選擇階段在「防禦」「閃避」兩個按鈕正上方顯示原生風格的機率、預計受傷與不死骰點提示（預設關閉）。",
                "Show native-styled probability, expected damage, and safe dice roll hints above the Defend and Dodge buttons during the defense choice step (off by default).",
                "防御／回避選択画面で「防御」「回避」ボタンの真上にネイティブ風の確率・被ダメージ・生存ダイス目を表示します（既定オフ）。"));
            changed |= config.Describe("DefenseChoiceFontSize", D(
                "防御/闪避按钮上方提示卡片的字号，范围 12–40，默认 20。",
                "防禦/閃避按鈕上方提示卡片的字級，範圍 12–40，預設 20。",
                "Font size for the Defend/Dodge button hints (12–40, default 20).",
                "防御／回避ボタン上方のヒントカードの文字サイズ（12～40、既定 20）。"));
            changed |= config.Describe("DefenseChoiceOffsetY", D(
                "防御/闪避按钮上方提示卡片的垂直微调（像素，负数上移、正数下移）。",
                "防禦/閃避按鈕上方提示卡片的垂直微調（像素，負數上移、正數下移）。",
                "Vertical offset for the Defend/Dodge button hints in pixels (negative moves up, positive moves down).",
                "防御／回避ボタン上方のヒントカードの垂直オフセット（ピクセル、負で上へ、正で下へ）。"));
            changed |= config.Describe("OverlayFontScale", D(
                "覆盖层字号缩放，1.0 为默认，建议 0.8–1.5。",
                "覆蓋層字級縮放，1.0 為預設，建議 0.8–1.5。",
                "Overlay font scale (1.0 = default; 0.8–1.5 recommended).",
                "オーバーレイの文字倍率（1.0 が既定、0.8～1.5 推奨）。"));
            changed |= config.Describe("OverlayAnchor", D(
                "覆盖层锚点：left-center / top-left / top-center / top-right / right-center。",
                "覆蓋層錨點：left-center / top-left / top-center / top-right / right-center。",
                "Overlay anchor: left-center, top-left, top-center, top-right, or right-center.",
                "オーバーレイの基準位置：left-center / top-left / top-center / top-right / right-center。"));
            changed |= config.Describe("OverlayOffsetX", D(
                "覆盖层水平微调（像素，正数右移）。",
                "覆蓋層水平微調（像素，正數右移）。",
                "Overlay horizontal offset in pixels (positive moves right).",
                "オーバーレイの水平方向の微調整（ピクセル、正で右へ）。"));
            changed |= config.Describe("OverlayOffsetY", D(
                "覆盖层垂直微调（像素，正数下移）。",
                "覆蓋層垂直微調（像素，正數下移）。",
                "Overlay vertical offset in pixels (positive moves down).",
                "オーバーレイの垂直方向の微調整（ピクセル、正で下へ）。"));
            changed |= config.Describe("ShowRelicAtkBonus", D(
                "在主 HUD 的攻击力后显示筹码提供的攻击加成。",
                "在主 HUD 的攻擊力後顯示籌碼提供的攻擊加成。",
                "Append the attack bonus from chips after the main HUD attack value.",
                "メイン HUD の攻撃力の後ろにチップによる攻撃ボーナスを表示します。"));
            changed |= config.Describe("AtkBonusIcons", D(
                "主界面攻击力旁边，每个加攻筹码显示一个图标，右下角写 +N；关闭则只显示加成后的总攻击。",
                "主介面攻擊力旁邊，每個加攻籌碼顯示一個圖示，右下角寫 +N；關閉則只顯示加成後的總攻擊。",
                "Next to the main HUD attack, show one icon per attack-boosting chip with +N in its corner; when off, show only the boosted total.",
                "メイン HUD の攻撃力の横に、攻撃力を上げるチップごとにアイコンを表示し右下に +N を書きます。オフなら加算後の合計のみ表示します。"));
            changed |= config.Describe("LabelBackground", D(
                "棋盘上的经典头顶攻防、怪物技能 CD 后面垫一块深色底，压在地图上也看得清。",
                "棋盤上的經典頭頂攻防、怪物技能 CD 後面墊一塊深色底，壓在地圖上也看得清。",
                "Draw a dark backdrop behind classic on-board ATK/DEF and monster skill cooldown labels so they stay readable over the map.",
                "盤面上のクラシック頭上攻防・モンスターのスキル CD の後ろに暗い下地を敷き、マップ上でも読みやすくします。"));
            changed |= config.Describe("ShowBoardPlayerAttrs", D(
                "在棋盘上为所有角色（含自己）显示头顶信息：默认复用原生怪物风格信息条（常显攻防、血量、额外移速与自身 Buff），也可开启 UseClassicBoardPlayerAttrs 切回经典简洁「攻 / 防」标签。",
                "在棋盤上為所有角色（含自己）顯示頭頂資訊：預設復用原生怪物風格資訊條（常顯攻防、血量、額外移速與自身 Buff），也可開啟 UseClassicBoardPlayerAttrs 切回經典簡潔「攻 / 防」標籤。",
                "Show overhead stats for all heroes (including yourself): uses the native monster-style info bar by default (ATK/DEF, HP, extra move, and buffs), or switch back to the classic compact ATK/DEF label via UseClassicBoardPlayerAttrs.",
                "盤面上の全キャラクター（自分を含む）に頭上情報を表示します：既定ではネイティブのモンスター風バー（攻防・HP・追加移動・バフ）を使い、UseClassicBoardPlayerAttrs でクラシックな「攻 / 防」ラベルに戻せます。"));
            changed |= config.Describe("UseClassicBoardPlayerAttrs", D(
                "恢复经典头顶简洁「攻 / 防」悬浮标签（悬停看筹码加攻明细）；默认关闭（使用原生 UICom_AttrInfo 信息条）。",
                "恢復經典頭頂簡潔「攻 / 防」懸浮標籤（懸停看籌碼加攻明細）；預設關閉（使用原生 UICom_AttrInfo 資訊條）。",
                "Restore the classic compact overhead ATK/DEF floating label (hover for chip bonus breakdown); off by default (uses the native UICom_AttrInfo bar).",
                "クラシックな頭上の「攻 / 防」シンプルラベルに戻します（ホバーでチップ加算内訳）。既定オフ（ネイティブの UICom_AttrInfo バーを使用）。"));
            changed |= config.Describe("PlayerAttrOffsetX", D(
                "经典头顶攻防标签的水平偏移（像素，正数右移；仅开启 UseClassicBoardPlayerAttrs 时生效）。",
                "經典頭頂攻防標籤的水平偏移（像素，正數右移；僅開啟 UseClassicBoardPlayerAttrs 時生效）。",
                "Horizontal offset of the classic overhead ATK/DEF label in pixels (positive moves right; applies only when UseClassicBoardPlayerAttrs is on).",
                "クラシック頭上攻防ラベルの水平オフセット（ピクセル、正で右へ。UseClassicBoardPlayerAttrs 有効時のみ）。"));
            changed |= config.Describe("PlayerAttrOffsetY", D(
                "经典头顶攻防标签的垂直偏移（像素，正数下移；仅开启 UseClassicBoardPlayerAttrs 时生效）。",
                "經典頭頂攻防標籤的垂直偏移（像素，正數下移；僅開啟 UseClassicBoardPlayerAttrs 時生效）。",
                "Vertical offset of the classic overhead ATK/DEF label in pixels (positive moves down; applies only when UseClassicBoardPlayerAttrs is on).",
                "クラシック頭上攻防ラベルの垂直オフセット（ピクセル、正で下へ。UseClassicBoardPlayerAttrs 有効時のみ）。"));
            changed |= config.Describe("PlayerAttrFontSize", D(
                "经典头顶攻防标签的字号（12–64，默认 28；仅开启 UseClassicBoardPlayerAttrs 时生效）。",
                "經典頭頂攻防標籤的字級（12–64，預設 28；僅開啟 UseClassicBoardPlayerAttrs 時生效）。",
                "Font size of the classic overhead ATK/DEF label (12–64, default 28; applies only when UseClassicBoardPlayerAttrs is on).",
                "クラシック頭上攻防ラベルの文字サイズ（12～64、既定 28。UseClassicBoardPlayerAttrs 有効時のみ）。"));
            changed |= config.Describe("LogAtkBonusDetail", D(
                "把攻击力加成明细写入加载器日志。",
                "把攻擊力加成明細寫入載入器日誌。",
                "Write detailed attack bonus calculations to the loader log.",
                "攻撃力ボーナスの内訳をローダーログへ出力します。"));
            changed |= config.Describe("LogBattleOdds", D(
                "把每次战斗读数写入加载器日志；默认关闭。",
                "把每次戰鬥讀數寫入載入器日誌；預設關閉。",
                "Write each battle odds readout to the loader log (off by default).",
                "各戦闘の勝率表示をローダーログへ出力します（既定オフ）。"));
            changed |= config.Describe("ShowSkillCooldown", D(
                "在左上角玩家信息栏显示切角充能样式主动技能冷却（按就绪/即将就绪/冷却中分色并带充能进度条），位置由 PlayerChipsPosition 控制。",
                "在左上角玩家資訊欄顯示切角充能樣式主動技能冷卻（按就緒/即將就緒/冷卻中分色並帶充能進度條），位置由 PlayerChipsPosition 控制。",
                "Show chamfered charge-bar active skill cooldown chips on each player card (color-coded by readiness with progress meter); row position is controlled by PlayerChipsPosition.",
                "左上の各プレイヤー欄にスキルCDのチャージゲージ付きチップを表示します（準備完了／残り1／冷却中で色分け、位置は PlayerChipsPosition で設定）。"));
            changed |= config.Describe("LogCdDetail", D(
                "把技能冷却数据与最终显示值写入日志。",
                "把技能冷卻資料與最終顯示值寫入日誌。",
                "Write skill cooldown data and the final displayed values to the log.",
                "スキルクールダウンのデータと最終表示値をログへ出力します。"));
            changed |= config.Describe("ShowHandCount", D(
                "在左上角玩家信息栏显示切角战术样式剩余手牌数（左刃随槽位色），位置由 PlayerChipsPosition 控制。",
                "在左上角玩家資訊欄顯示切角戰術樣式剩餘手牌數（左刃隨槽位色），位置由 PlayerChipsPosition 控制。",
                "Show chamfered tactical remaining hand-count chips on each player card (slot-colored accent edge); row position is controlled by PlayerChipsPosition.",
                "左上の各プレイヤー欄にスロット色の残り手札チップを表示します（位置は PlayerChipsPosition で設定）。"));
            changed |= config.Describe("PlayerChipsPosition", D(
                "左侧玩家剩余手牌与技能冷却面板位置（1=名字上方-上层，2=名字上方-贴昵称，3=名字下方-贴星币，4=名字下方-下层；默认 3；与筹码同号时手牌与冷却优先占内层 2/3，筹码避让到外层 1/4；1 与上一名玩家的 3 重叠，4 与下一名玩家的 2 重叠）。",
                "左側玩家剩餘手牌與技能冷卻面板位置（1=名字上方-上層，2=名字上方-貼暱稱，3=名字下方-貼星幣，4=名字下方-下層；預設 3；與籌碼同號時手牌與冷卻優先佔內層 2/3，籌碼避讓到外層 1/4；1 與上一位玩家的 3 重疊，4 與下一位玩家的 2 重疊）。",
                "Row position for both remaining hand-count and skill cooldown chips (1=Above name (outer), 2=Above name (near nickname), 3=Below name (under coin bar), 4=Below name (outer); default 3. When colliding with PinnedRelicsMod on the same slot, chips keep inner rows 2/3 and relics shift to outer rows 1/4).",
                "残り手札とスキルCDの表示行位置（1=名前の上・外側，2=名前の上・名前寄り，3=名前の下・コインバー直下，4=名前の下・外側；既定 3。チップと同番号の場合は手札・CDが内側 2/3 を優先し、チップが外側 1/4 に退避します）。"));
            changed |= config.Describe("LogHandDetail", D(
                "把手牌数变化写入日志。",
                "把手牌數變化寫入日誌。",
                "Write hand-count changes to the log.",
                "手札数の変化をログへ出力します。"));
            changed |= config.Describe("ShowMegasDamage", D(
                "玩梅加斯时显示轨道轰炸的理论伤害。",
                "玩梅加斯時顯示軌道轟炸的理論傷害。",
                "Show theoretical orbital bombardment damage while playing Megas.",
                "メガス使用時に軌道爆撃の理論ダメージを表示します。"));
            changed |= config.Describe("MegasDamageOffsetX", D(
                "梅加斯理论伤害读数相对技能按钮上方居中的水平偏移（像素，正数右移）。",
                "梅加斯理論傷害讀數相對技能按鈕上方居中的水平偏移（像素，正數右移）。",
                "Horizontal offset of the Megas bombardment readout from its default centered position above the skill button (pixels, positive moves right).",
                "メガスの理論ダメージ表示の、スキルボタン上方の中央位置からの水平オフセット（ピクセル、正で右へ）。"));
            changed |= config.Describe("MegasDamageOffsetY", D(
                "梅加斯理论伤害读数相对技能按钮上方居中的垂直偏移（像素，正数下移）。",
                "梅加斯理論傷害讀數相對技能按鈕上方居中的垂直偏移（像素，正數下移）。",
                "Vertical offset of the Megas bombardment readout from its default centered position above the skill button (pixels, positive moves down).",
                "メガスの理論ダメージ表示の、スキルボタン上方の中央位置からの垂直オフセット（ピクセル、正で下へ）。"));
            changed |= config.Describe("MegasDamageFontSize", D(
                "梅加斯理论伤害读数的字号，范围 12–48；填 0 表示自动跟随 HUD「出牌」文字的字号。",
                "梅加斯理論傷害讀數的字級，範圍 12–48；填 0 表示自動跟隨 HUD「出牌」文字的字級。",
                "Font size of the Megas bombardment readout (12–48; 0 means automatically follow the HUD \"card state\" text size).",
                "メガスの理論ダメージ表示の文字サイズ（12～48。0 は HUD の「カード状態」文字に自動追従）。"));
            changed |= config.Describe("ShowZhaoPursuit", D(
                "PVE 玩照或队友带【降神】时，计入照的追击伤害并在战斗面板、手牌预览及照技能按钮上方显示追击读数。",
                "PVE 玩照或隊友帶【降神】時，計入照的追擊傷害並在戰鬥面板、手牌預覽及照技能按鈕上方顯示追擊讀數。",
                "In PVE, include Zhao's Divine Descent pursuit damage in battle/hand odds and show her pursuit attack above her skill button.",
                "PVE で照を使用中または味方に【降神】が付与されている時、追撃ダメージを勝率・手札予測に反映し、スキルボタン上方に追撃攻撃を表示します。"));
            changed |= config.Describe("ZhaoPursuitOffsetX", D(
                "照追击攻击读数相对技能按钮上方居中的水平偏移（像素，正数右移）。",
                "照追擊攻擊讀數相對技能按鈕上方居中的水平偏移（像素，正數右移）。",
                "Horizontal offset of Zhao's pursuit readout from its default centered position above the skill button (pixels, positive moves right).",
                "照の追撃表示の、スキルボタン上方の中央位置からの水平オフセット（ピクセル、正で右へ）。"));
            changed |= config.Describe("ZhaoPursuitOffsetY", D(
                "照追击攻击读数相对技能按钮上方居中的垂直偏移（像素，正数下移）。",
                "照追擊攻擊讀數相對技能按鈕上方居中的垂直偏移（像素，正數下移）。",
                "Vertical offset of Zhao's pursuit readout from its default centered position above the skill button (pixels, positive moves down).",
                "照の追撃表示の、スキルボタン上方の中央位置からの垂直オフセット（ピクセル、正で下へ）。"));
            changed |= config.Describe("ZhaoPursuitFontSize", D(
                "照追击攻击读数的字号，范围 12–48；填 0 表示自动跟随 HUD「出牌」文字的字号。",
                "照追擊攻擊讀數的字級，範圍 12–48；填 0 表示自動跟隨 HUD「出牌」文字的字級。",
                "Font size of Zhao's pursuit readout (12–48; 0 means automatically follow the HUD \"card state\" text size).",
                "照の追撃表示の文字サイズ（12～48。0 は HUD の「カード状態」文字に自動追従）。"));
            changed |= config.Describe("ShowMonsterSkillCooldown", D(
                "在怪物信息条旁显示主动技能冷却。",
                "在怪物資訊條旁顯示主動技能冷卻。",
                "Show active skill cooldowns next to monster info bars.",
                "モンスター情報バーの横にアクティブスキルのクールダウンを表示します。"));
            changed |= config.Describe("ShowMonsterCdForAllMonsters", D(
                "连普通/精英怪也显示技能冷却；默认只显示 BOSS 与带主动技能的怪。",
                "連普通/精英怪也顯示技能冷卻；預設只顯示 BOSS 與帶主動技能的怪。",
                "Also show cooldowns for normal/elite monsters; by default only bosses and monsters with active skills.",
                "通常/エリートモンスターにもクールダウンを表示します（既定はボスとアクティブスキル持ちのみ）。"));
            changed |= config.Describe("MonsterCdOffsetX", D(
                "怪物冷却文本的水平微调（像素，正数右移）。",
                "怪物冷卻文字的水平微調（像素，正數右移）。",
                "Horizontal offset of monster cooldown text in pixels (positive moves right).",
                "モンスターのクールダウン表示の水平微調整（ピクセル、正で右へ）。"));
            changed |= config.Describe("MonsterCdOffsetY", D(
                "怪物冷却文本的垂直微调（像素，正数下移）。",
                "怪物冷卻文字的垂直微調（像素，正數下移）。",
                "Vertical offset of monster cooldown text in pixels (positive moves down).",
                "モンスターのクールダウン表示の垂直微調整（ピクセル、正で下へ）。"));
            changed |= config.Describe("ShowMonsterKillGold", D(
                "在棋盘怪物信息条与战斗面板显示击败该怪物可获得的星币数（含小偷/大盗 Buff 额外星币）。",
                "在棋盤怪物資訊條與戰鬥面板顯示擊敗該怪物可獲得的星幣數（含小偷/大盜 Buff 額外星幣）。",
                "Show the Star Coins earned from defeating each monster on its board bar and in the battle panel (including Thief/Bandit bonus coins).",
                "盤面のモンスター情報バーと戦闘パネルに撃破時の獲得スターコイン数を表示します（泥棒／大泥棒のバフ追加分も含む）。"));
            changed |= config.Describe("ShowOfflineTeammate", D(
                "玩家掉线时将左侧昵称显示为黑白并在头像下缘显示「离线」标记，重连后自动恢复（支持对局、回放与观战）。",
                "玩家斷線時將左側暱稱顯示為黑白並在頭像下緣顯示「離線」標記，重連後自動恢復（支援對局、回放與觀戰）。",
                "When a player disconnects, show their name in grayscale and display an OFFLINE badge at the bottom of their portrait while keeping the avatar in color; restores automatically on reconnect (works in live matches, replays, and spectator mode).",
                "プレイヤーが切断した時、左側の名前をモノクロ化してアイコン下端に「オフライン」バッジを表示します（アイコン自体はカラーのまま、再接続で自動復帰、対局・リプレイ・観戦に対応）。"));
            changed |= config.Describe("AlwaysShowTileDistance", D(
                "常显以自己为中心到所有地块的步数距离（默认关闭；拖动放大镜测距或选牌点数提示时自动暂时避让，自己脚下格不显示 0）。",
                "常顯以自己為中心到所有地塊的步數距離（預設關閉；拖動放大鏡測距或選牌點數提示時自動暫時避讓，自己腳下格不顯示 0）。",
                "Always display step distances from yourself to every tile using the native distance calculation (off by default; automatically yields to the native magnifier/dice-select distance overlay and hides 0 on your own tile).",
                "自分を中心とした全マスまでの歩数距離を常時表示します（既定オフ。虫眼鏡の測距や出目選択ヒントの表示中は自動で譲り、自分の足元の 0 は非表示）。"));
            changed |= config.Describe("ToggleTileDistanceKey", D(
                "PC 端快速切换「地块距离常显」开关的热键（默认 F6，填 None 禁用）。切换后自动保存配置。",
                "PC 端快速切換「地塊距離常顯」開關的熱鍵（預設 F6，填 None 停用）。切換後自動儲存設定。",
                "PC hotkey to toggle the always-on tile distance overlay and save the updated setting (default F6; set to None to disable).",
                "PC でマス距離の常時表示を切り替えて設定へ保存するホットキー（既定 F6、None で無効）。"));

            RegisterMeta(config);
            return changed;
        }

        private static void RegisterMeta(ModConfig config)
        {
            var secBasic = D("基础与战斗预估", "基礎與戰鬥預估", "General & Battle Odds", "基本設定・戦闘予測");
            var secHandDef = D("手牌与防御提示", "手牌與防禦提示", "Hand & Defense Hints", "手札・防御ヒント");
            var secOverlay = D("战斗悬浮面板", "戰鬥懸浮面板", "Battle Overlay", "戦闘オーバーレイ");
            var secBoard = D("棋盘与角色属性", "棋盤與角色屬性", "Board & Player HUD", "盤面・キャラ表示");
            var secHeroes = D("英雄专属与怪物", "英雄專屬與怪物", "Hero & Monster Intel", "固有・モンスター");
            var secMisc = D("距离与调试日志", "距離與除錯日誌", "Distance & Logs", "距離表示・ログ");

            // Section 1: General & Battle Odds
            config.DescribeMeta("Enabled", ConfigFieldMeta.SectionOf(secBasic, order: 1));
            config.DescribeMeta("ShowForOthers", ConfigFieldMeta.SectionOf(secBasic, order: 2));
            config.DescribeMeta("ShowPreBattlePreview", ConfigFieldMeta.SectionOf(secBasic, order: 3));
            config.DescribeMeta("PopupNotification", ConfigFieldMeta.SectionOf(secBasic, order: 4));
            config.DescribeMeta("NotificationTtl", ConfigFieldMeta.Range(1.0, 30.0, 0.5, secBasic, order: 5));
            config.DescribeMeta("DodgeKeepsBaseDefense", ConfigFieldMeta.SectionOf(secBasic, order: 6));
            config.DescribeMeta("ColorHighlight", ConfigFieldMeta.SectionOf(secBasic, order: 7));
            config.DescribeMeta("ShowBuffBreakdown", ConfigFieldMeta.SectionOf(secBasic, order: 8));
            config.DescribeMeta("ShowMosesDodge", ConfigFieldMeta.SectionOf(secBasic, order: 9));

            // Section 2: Hand & Defense Hints
            config.DescribeMeta("HandOddsFontSize", ConfigFieldMeta.Range(8, 96, 1, secHandDef, order: 20));
            config.DescribeMeta("HandOddsOffsetX", ConfigFieldMeta.Range(-300, 300, 5, secHandDef, order: 21));
            config.DescribeMeta("HandOddsOffsetY", ConfigFieldMeta.Range(-300, 300, 5, secHandDef, order: 22));
            config.DescribeMeta("ShowDefenseChoiceButtons", ConfigFieldMeta.SectionOf(secHandDef, order: 23));
            config.DescribeMeta("DefenseChoiceFontSize", ConfigFieldMeta.Range(12, 40, 1, secHandDef, order: 24));
            config.DescribeMeta("DefenseChoiceOffsetY", ConfigFieldMeta.Range(-200, 200, 5, secHandDef, order: 25));

            // Section 3: Battle Overlay
            config.DescribeMeta("InGameOverlay", ConfigFieldMeta.SectionOf(secOverlay, order: 30));
            config.DescribeMeta("OverlayFontScale", ConfigFieldMeta.Range(0.5, 2.0, 0.05, secOverlay, order: 31));
            config.DescribeMeta("OverlayAnchor", ConfigFieldMeta.Select(
                new[] { "left-center", "top-left", "top-center", "top-right", "right-center" }, secOverlay, order: 32));
            config.DescribeMeta("OverlayOffsetX", ConfigFieldMeta.Range(-500, 500, 10, secOverlay, order: 33));
            config.DescribeMeta("OverlayOffsetY", ConfigFieldMeta.Range(-500, 500, 10, secOverlay, order: 34));

            // Section 4: Board & Player HUD
            config.DescribeMeta("ShowRelicAtkBonus", ConfigFieldMeta.SectionOf(secBoard, order: 40));
            config.DescribeMeta("AtkBonusIcons", ConfigFieldMeta.SectionOf(secBoard, order: 41));
            config.DescribeMeta("ShowBoardPlayerAttrs", ConfigFieldMeta.SectionOf(secBoard, order: 42));
            config.DescribeMeta("UseClassicBoardPlayerAttrs", ConfigFieldMeta.SectionOf(secBoard, order: 43));
            config.DescribeMeta("LabelBackground", ConfigFieldMeta.SectionOf(secBoard, order: 44));
            config.DescribeMeta("PlayerAttrFontSize", ConfigFieldMeta.Range(12, 64, 1, secBoard, order: 45));
            config.DescribeMeta("PlayerAttrOffsetX", ConfigFieldMeta.Range(-300, 300, 5, secBoard, order: 46));
            config.DescribeMeta("PlayerAttrOffsetY", ConfigFieldMeta.Range(-300, 300, 5, secBoard, order: 47));
            config.DescribeMeta("ShowSkillCooldown", ConfigFieldMeta.SectionOf(secBoard, order: 48));
            config.DescribeMeta("ShowHandCount", ConfigFieldMeta.SectionOf(secBoard, order: 49));
            config.DescribeMeta("PlayerChipsPosition", ConfigFieldMeta.Select(
                new[]
                {
                    new ConfigChoice("1", D("1: 名字上方-上层", "1: 名字上方-上層", "1: Above name (outer)", "1: 名前の上・外側")),
                    new ConfigChoice("2", D("2: 名字上方-贴昵称", "2: 名字上方-貼暱稱", "2: Above name (near)", "2: 名前の上・内側")),
                    new ConfigChoice("3", D("3: 名字下方-贴星币", "3: 名字下方-貼星幣", "3: Below name (near)", "3: 名前の下・内側")),
                    new ConfigChoice("4", D("4: 名字下方-下层", "4: 名字下方-下層", "4: Below name (outer)", "4: 名前の下・外側"))
                }, secBoard, order: 50));
            config.DescribeMeta("ShowOfflineTeammate", ConfigFieldMeta.SectionOf(secBoard, order: 51));

            // Section 5: Hero & Monster Intel
            config.DescribeMeta("ShowMegasDamage", ConfigFieldMeta.SectionOf(secHeroes, order: 60));
            config.DescribeMeta("MegasDamageFontSize", ConfigFieldMeta.Range(0, 48, 1, secHeroes, order: 61));
            config.DescribeMeta("MegasDamageOffsetX", ConfigFieldMeta.Range(-300, 300, 5, secHeroes, order: 62));
            config.DescribeMeta("MegasDamageOffsetY", ConfigFieldMeta.Range(-300, 300, 5, secHeroes, order: 63));
            config.DescribeMeta("ShowZhaoPursuit", ConfigFieldMeta.SectionOf(secHeroes, order: 64));
            config.DescribeMeta("ZhaoPursuitFontSize", ConfigFieldMeta.Range(0, 48, 1, secHeroes, order: 65));
            config.DescribeMeta("ZhaoPursuitOffsetX", ConfigFieldMeta.Range(-300, 300, 5, secHeroes, order: 66));
            config.DescribeMeta("ZhaoPursuitOffsetY", ConfigFieldMeta.Range(-300, 300, 5, secHeroes, order: 67));
            config.DescribeMeta("ShowMonsterSkillCooldown", ConfigFieldMeta.SectionOf(secHeroes, order: 68));
            config.DescribeMeta("ShowMonsterCdForAllMonsters", ConfigFieldMeta.SectionOf(secHeroes, order: 69));
            config.DescribeMeta("MonsterCdOffsetX", ConfigFieldMeta.Range(-300, 300, 5, secHeroes, order: 70));
            config.DescribeMeta("MonsterCdOffsetY", ConfigFieldMeta.Range(-300, 300, 5, secHeroes, order: 71));
            config.DescribeMeta("ShowMonsterKillGold", ConfigFieldMeta.SectionOf(secHeroes, order: 72));

            // Section 6: Distance & Logs
            config.DescribeMeta("AlwaysShowTileDistance", ConfigFieldMeta.SectionOf(secMisc, order: 80));
            config.DescribeMeta("ToggleTileDistanceKey", ConfigFieldMeta.SectionOf(secMisc, kindHint: ConfigFieldKindHint.KeyBinding, order: 81));
            config.DescribeMeta("LogAtkBonusDetail", ConfigFieldMeta.SectionOf(secMisc, order: 82));
            config.DescribeMeta("LogBattleOdds", ConfigFieldMeta.SectionOf(secMisc, order: 83));
            config.DescribeMeta("LogCdDetail", ConfigFieldMeta.SectionOf(secMisc, order: 84));
            config.DescribeMeta("LogHandDetail", ConfigFieldMeta.SectionOf(secMisc, order: 85));
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
