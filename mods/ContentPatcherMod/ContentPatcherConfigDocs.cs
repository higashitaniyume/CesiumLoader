using CesiumLoader.SDK.Configuration;

namespace ContentPatcherMod
{
    internal static class ContentPatcherConfigDocs
    {
        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja) =>
            new ConfigDoc { ZhHans = zhHans, ZhHant = zhHant, En = en, Ja = ja };

        public static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.Describe("Enabled", D(
                "启用 ContentPatcher 资源补丁引擎；关闭后不加载任何内容包。",
                "啟用 ContentPatcher 資源補丁引擎；關閉後不載入任何內容包。",
                "Enable the ContentPatcher asset engine; when false, no content packs are loaded.",
                "ContentPatcher リソースパッチエンジンを有効にします。"));

            changed |= config.Describe("FixCharacterFlicker", D(
                "启用角色动画缺帧防闪回保护：帧数不一致时按比例重采样并锁定渲染前最后一帧，避免闪现原版皮肤。",
                "啟用角色動畫缺幀防閃回保護：幀數不一致時按比例重採樣並鎖定渲染前最後一幀，避免閃現原版皮膚。",
                "Prevent vanilla skin flicker when custom character animations have fewer frames than vanilla.",
                "キャラクターアニメーションのフレーム数不足による元スキンちらつきを防止します。"));

            changed |= config.Describe("EnableUsmCardVideos", D(
                "允许通过内容包把普通静态卡牌切换为原生 .usm 动态卡面。",
                "允許透過內容包將普通靜態卡牌切換為原生 .usm 動態卡面。",
                "Allow content packs to replace static cards with native .usm video cards.",
                "静的カードをネイティブの .usm 動画カードに置き換える機能を有効にします。"));

            changed |= config.Describe("CardVideoSelfOnly", D(
                "仅对自己的手牌应用内容包动态卡面，其他玩家打出的牌、商店与图鉴保持原版显示。",
                "僅對自己的手牌套用內容包動態卡面，其他玩家打出的牌、商店與圖鑑保持原版顯示。",
                "Apply custom dynamic card videos only to your own hand cards, keeping other players' played cards and previews vanilla.",
                "カスタム動的カードを自分の手札にのみ適用し、他プレイヤーのカードやショップ表示は元のままにします。"));

            changed |= config.Describe("PrewarmCharacterAnims", D(
                "启用角色动作后台异步读盘与分帧预热：在选人/加载界面与进图初期按优先级每帧最多上传 1 页图集，消除动作首次播放时的瞬间卡顿。",
                "啟用角色動作背景非同步讀盤與分幀預熱：在選角/載入介面與進圖初期按優先順序每幀最多上傳 1 頁圖集，消除動作首次播放時的瞬間卡頓。",
                "Pre-read character animation atlases in the background and upload at most one atlas page per frame during hero select / map entry to eliminate first-play hitches.",
                "キャラクターアニメ図鑑をバックグラウンドで先読みし、1フレーム最大1ページずつ段階的にGPU転送して初回再生時のカクつきを解消します。"));

            changed |= config.Describe("CompressCharacterAtlases", D(
                "桌面端加载角色动作图集时在主线程进行 CPU DXT5 显存压缩；默认关闭以大幅加速首帧解码并保持锐利描边，低显存设备可开启。",
                "桌面端載入角色動作圖集時在主執行緒進行 CPU DXT5 顯存壓縮；預設關閉以大幅加速首幀解碼並保持銳利描邊，低顯存裝置可開啟。",
                "Run CPU DXT5 compression on desktop when loading character animation atlases; disabled by default for 5x-8x faster hitch-free loading and sharper outlines (enable on low-VRAM GPUs).",
                "デスクトップでアニメ図鑑読込時にCPU DXT5圧縮を行います。初回ロード高速化と輪郭品質維持のため既定でオフ（低VRAM環境ではオン推奨）。"));

            changed |= config.Describe("DisabledPacks", D(
                "需要停用的内容包 ID 列表。",
                "需要停用的內容包 ID 列表。",
                "List of content pack IDs to disable.",
                "無効化するコンテンツパック ID の一覧。"));

            changed |= config.Describe("PackOptions", D(
                "各内容包的子选项覆盖（PackId -> OptionKey -> Value）。",
                "各內容包的子選項覆寫（PackId -> OptionKey -> Value）。",
                "Per-pack config overrides (PackId -> OptionKey -> Value).",
                "各コンテンツパックの個別設定（PackId -> OptionKey -> Value）。"));

            changed |= config.Describe("DebugLogging", D(
                "输出详细的内容包规划与补丁命中日志，用于排查资源规则。",
                "輸出詳細的內容包規劃與補丁命中日誌，用於排查資源規則。",
                "Emit verbose pack planning and patch hit logs for troubleshooting.",
                "コンテンツパックの計画と適用ログを詳細出力します。"));

            return changed;
        }
    }
}
