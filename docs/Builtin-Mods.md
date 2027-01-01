# 内置模组清单

CesiumLoader 发布包默认随附以下 30 个内置模组（唯一清单见 [`tools/builtin-mods.json`](../tools/builtin-mods.json)）。所有内置模组的 `config.json` 均附带简中、繁中、英文、日文四语说明，AstralParty.Toys 会按界面语言自动展示；第三方模组可参考 [配置与元数据](SDK-ConfigAndMetadata.md) 使用 `ConfigDoc` 与 `[ModConfigDefaults]` 提供同类说明。

| 模组 | 功能说明 |
| --- | --- |
| `AutoThanksMod` | 队友治疗、给牌、转星币后自动感谢，结算逐人点赞 |
| `ContentPatcherMod` | 统一声明式资源补丁引擎：读取内容包目录，覆盖卡面与 UI 贴图、角色皮肤多页动作图集、`.usm` 动态视频、配表与多格式音频（支持登录/大厅提前加载与动态 BGM 状态切歌） |
| `CombatOddsMod` | 战斗胜率分析（可选开启防御/闪避双按钮上方原生风格的概率、预计受伤与不死骰点提示）、头顶攻防数字与悬停详情，可选显示角色卡与玩家头顶的移速加成，怪物名字/血量旁显示技能 CD，梅加斯技能按钮上方显示轨道轰炸理论伤害（回放可见），标记与摩西精密技巧闪避显示，对局结束与场景切换时自动释放状态缓存 |
| `FreeCameraMod` | 滚轮沿视线缩放，`←`/`→` 绕观察点旋转地图，默认 `F1` 恢复视角；锁定镜头默认关闭，需手动设置 `autoFollow=false` |
| `SpeedHackMod` | 游戏内调整倍率，切换正常速度与上次倍率 |
| `TurnClockMod` | 变速时把自己的操作倒计时、选人界面、结算界面、房间等待与剧情自动播放按真实时间走，动画、战斗与其他玩家回合照常加速 |
| `ActivityLogMod` | 记录出牌、投骰、回合等行为并转发到控制台 |
| [`ForkDirectionMod`](../mods/ForkDirectionMod/README.md) | PVE 岔路三个相邻地块按顺序显示红 A、黄 B、蓝 C 与地块 ID |
| [`PveWaveForecastMod`](../mods/PveWaveForecastMod/README.md) | 在 PVE 地图上按回合显示任务波次的刷新内容与地块预告 |
| `HideHudMod` | 长按反引号键（Tab 上方）隐藏战斗 HUD，可改为按一下切换；手牌、怪物信息、头像与其他 HUD 可分别开关 |
| [`TurnFocusMod`](../mods/TurnFocusMod/README.md) | 轮到自己回合、选择筹码、参与地图投票或筹码争夺、战斗出牌、攻击或防御、匹配成功、收到房间邀请，或开房后有人发准备消息时把游戏窗口切到前台，可选播放提示音 |
| [`QuickChatPlusMod`](../mods/QuickChatPlusMod/README.md) | 战斗内快捷短语面板补入房间等待、结算与其他模式的既有短语，可按类别与模式开关 |
| [`ChatDurationMod`](../mods/ChatDurationMod/README.md) | 战斗中的快捷消息与表情按真实时间停留（默认 15 秒），不受变速影响 |
| [`HomeBottomBarMod`](../mods/HomeBottomBarMod/README.md) | 主页底栏隐藏公告，设置左移一位，最右侧增加退出按钮 |
| [`UnlockFrameRateMod`](../mods/UnlockFrameRateMod/README.md) | 在游戏帧率列表追加 144/165/240/360/不限帧 选项，选中后由游戏自己应用 |
| [`LanguageUnlockMod`](../mods/LanguageUnlockMod/README.md) | 国服（PC / 安卓国服）和安卓日服可切换简中 / 英文 / 日文 / 繁中，默认保留客户端原生语言 |
| [`StarCoinShopMod`](../mods/StarCoinShopMod/README.md) | 主界面商城星币商店一键顺序购买全部商品，带可配置的冷却间隔与槽位开关 |
| [`CharacterTransparencyMod`](../mods/CharacterTransparencyMod/README.md) | 按 H 使游戏中角色半透明化（默认 36% 不透明度），支持长按与点击切换 |
| [`ShopRelicPeekMod`](../mods/ShopRelicPeekMod/README.md) | 在游戏右上角展示玩家进店卡牌与选筹码候选历史，显示角色名与刚刚/X秒前，按一至四楼红绿蓝黄排列 |
| [`MapPeekMod`](../mods/MapPeekMod/README.md) | 选人阶段左上角显示本局地图名、模式、难度与人数，开赛后自动隐藏 |
| [`PinnedRelicsMod`](../mods/PinnedRelicsMod/README.md) | 持有指定筹码后，在左侧玩家星币下方横排显示游戏原生图标，支持中文名自定义名单、大小与位置 |
| [`PvePanelMod`](../mods/PvePanelMod/README.md) | PVE 对局合并面板：左栏头像/血量/星币/星级/技能冷却/buff，右栏波次与商店筹码，手牌抽屉与战斗胜率读数 |
| [`AngelModeUnlockMod`](../mods/AngelModeUnlockMod/README.md) | 解除审核渠道对「天使模式」开关的封锁，恢复设置页开关并可固定开关状态 |
| [`UpdateNoticeMod`](../mods/UpdateNoticeMod/README.md) | 加载器发现新版本时在游戏内弹面板：显示当前/最新版本、打开发布页、忽略此版本或稍后再看（模组自身不联网） |
| [`FontMod`](../mods/FontMod/README.md) | 把游戏界面字体替换成系统已安装的字体，在 Toys「自定义 → 字体」里挑选，游戏内即时生效 |
| [`ToysBadgeMod`](../mods/ToysBadgeMod/README.md) | 联机对局中通过房间服务识别同样使用 AstralParty.Toys 的玩家，在头像左侧固定显示圆形工具箱图标并支持悬停提示，默认复用 InMatchChatMod 的 ClientId |
| `HubBridgeMod` | 连接 AstralParty.Toys 组队大厅：房主开房自动捕获房间码与密码、队员一键进房、对局结束自动回传即时战报与回放 ID |
| `GameStallDetectorMod` | 监测游戏层软卡死（推送队列阻塞、上行 RPC 超时、局内状态停滞与未捕获异常），按进程隔离写入诊断日志（默认 `F9` 手动抓拍） |
| `PlayerBehaviorMod` | 在局内 Esc 菜单旁停靠玩家行为统计看板（支持 `rewriteEscMenu` / 面板内按钮切换原生漫画风统一对局菜单，默认关闭），包含「本局数据」仪表盘（伤害占比与 MVP、星币、转账、击倒怪物、被击倒、出牌数与累计步数）与「出牌记录」主从原生卡牌预览，同时提供长按 Tab 悬浮窗，兼容正常对局、观战与回放 |
| `ModSettingsMod` | 游戏内实时模组配置中心（原生设置底栏入口与 PC 默认 `F7` 快捷键）：按分组与关键词检索已加载模组，支持开关、滑块/步进/直输、下拉选单、快捷键录制（含跨模组冲突提示）、会话撤销、恢复默认、重读磁盘、原版浅色/星趴深色主题切换与透视停靠模式，修改即时热生效并保注释写回 `config.json` |

更多社区第三方模组与皮肤资源包可前往 [CesiumLoader 模组市场（forge.hiynet.com）](https://forge.hiynet.com) 浏览下载。
