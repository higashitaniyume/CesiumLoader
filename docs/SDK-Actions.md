# SDK 操作与窗口探针 — GameActions / GameOperationProbe

命名空间：`CesiumLoader.SDK.Gameplay`

> ⚠️ **警告**：`GameActions` 的方法会**真实影响对局** —— 让 mod 像玩家一样向服务器发送 C2S 指令（投骰子/移动/用牌/商店购买等）。仅在模组确实需要时调用，滥用可能导致对局异常或封号风险。

内部复刻游戏 UI 的真实发送路径（`NetManager.RPC.xxxCall`），与玩家手动操作走**同一条链路**，服务器按正常逻辑处理。

## 权限与通用行为

- **权限门控**：`GameActions` 全部上行方法受 `ModPermission.GameActions` 保护，需在 `[ModManifest(Permissions = ModPermission.GameActions)]` 声明。
- **空保护**：不在战斗/房间或参数非法时**静默失败返回 `false`**，绝不抛异常。
- **操作序列号（`sn`）**：多数局内操作支持可选 `long? sn = null` 参数，未传时默认取 `GameActions.CurrentSn`（`ActionLogic.throwDiceSn`）。发送前会调用 `battle.RecordFinishSn(sn)`，并取消该 `sn` 的客户端超时自动代答计时器（`AtmTransfer` 除外，转账不关闭商店）。

## 核心属性

| 成员 | 类型 | 说明 |
|---|---|---|
| `CurrentSn` | `long` (get) | 当前待响应的操作序列号（`ActionLogic.throwDiceSn`）。不在回合/无操作时为 0 |
| `CanThrowDice` | `bool` (get) | 是否能投骰子（轮到自己的行动回合，`throwDiceSn > 0`） |
| `CanSelectHero` | `bool` (get) | 当前是否处于选人阶段（房间状态 `RoomStateType.CHOICE`） |

## 房间与选人

```csharp
public static bool RoomReady(bool ready);
public static bool StartGame(bool addBot = false);
public static bool SelectHero(int heroId);
public static bool ConfirmHero(bool auto = false);
public static bool ChooseSkin(int heroId, int adornId = 0, bool affirmed = true);
```

- `SelectHero` 选择角色后需调用 `ConfirmHero` 确认，结果通过 `GameEvents.HeroSelected(playerId, heroId, heroTaken)` 返回。

## 回合与战斗动作

```csharp
public static bool ThrowDice(bool isNoOper = false, bool isMoveNow = false, long? sn = null);
public static bool BattleThrowDice(long? sn = null);
public static bool Move(int targetLandId, long? sn = null);
public static bool AskBattle(bool isBattle, long? sn = null);
public static bool BattleChoice(bool dodge, long? sn = null);
```

## 用牌与技能

```csharp
public static bool UseCard(int cardUid, long? sn = null);
public static bool UseEffectCard(int cardId, IEnumerable<long> targetIds = null,
    IEnumerable<int> landIds = null, int chooseEffectIndex = 0, long? sn = null);
public static bool UseEffectCard(int cardId, IEnumerable<long> targetIds,
    IEnumerable<int> landIds, IEnumerable<int> buildingIds, int chooseEffectIndex = 0, long? sn = null);
public static bool ReleaseSkill(int skillId, IEnumerable<long> targetPlayerIds = null,
    IEnumerable<int> bestowCardIds = null, IEnumerable<long> targetSummons = null,
    int dicePoint = 0, IEnumerable<int> landIds = null, long? sn = null);
public static bool UseQuickCard(int cardId, long targetId, long? sn = null);
public static bool AbandonCards(IEnumerable<int> cardIds, long? sn = null);
public static bool AbandonCard(int cardId, long? sn = null);
public static bool SelectPoint(int point, long? sn = null);
public static bool BombThrowDice(long? sn = null);
```

- **注意 `UseCard` 参数语义**：战斗出牌发送的是**手牌实例 `Guid`**（`HandCardData.Guid`），传 `0` 表示本轮不出牌（跳过）；`UseEffectCard` / `UseQuickCard` 传的是卡牌配置 `CardId`。

## 商店 / ATM / 筹码 / 奖励与选卡

```csharp
public static bool ShopBuy(IEnumerable<int> cardIndexes = null, long? sn = null);
public static bool PveShopBuy(IEnumerable<int> cardIndexes = null, bool? isClose = null, long? sn = null);
public static bool PveShopLeave(long? sn = null);
public static bool AtmTransfer(long targetPlayerId, long? sn = null);
public static bool SelectRewardCard(IEnumerable<int> cardIds, int selectedIndex, long? sn = null);
public static bool SelectCard(IEnumerable<int> cardIds, int selectedIndex = 0, long? sn = null);
public static bool SelectRelic(IEnumerable<int> relicIds, int selectedIndex = 0, long? sn = null);
public static bool SelectRelic(int relicId, long? sn = null);
public static bool RerollRelic(long? sn = null);
public static bool BuyRelic(bool buy = true, long? sn = null);
public static bool BuyPlant(bool buy = true, long? sn = null);
public static bool SelectPlantCard(IEnumerable<int> cardIds, int selectedIndex = 0, long? sn = null);
public static bool RelicContendSelect(int relicId);
public static bool RelicContendConfirm(long? sn = null);
```

## 棋盘地块与合作投票

```csharp
public static bool SelectEvent(IEnumerable<int> events, int selectedIndex, long? sn = null);
public static bool StopOrContinue(bool stop, long? sn = null);
public static bool ReviveTeammate(bool revive, long? sn = null);
public static bool SelectMechanism(bool select, long? sn = null);
public static bool HospitalCheck(long? sn = null);
public static bool PursueMonster(long monsterId, long? sn = null);
public static bool PursuePlayer(long playerId, long? sn = null);
public static bool VendorBuyCard(bool buy, long? sn = null);
public static bool LandChoiceTarget(long[] targetIds, long? sn = null);
public static bool BatteryLeave(long? sn = null);
public static bool TriggerDivination(int divinationId, long? sn = null);
public static bool StartGamble(bool isExec, int guess, long? sn = null);
public static bool GambleThrowDice(long? sn = null);
public static bool LotteryChoice(int[] numbers, long? sn = null);
public static bool MoveAgain(long? sn = null);
public static bool RollGold(long? sn = null);
public static bool TriggerEvent(long? sn = null);
public static bool TriggerDestiny(long? sn = null);
public static bool AssistVoteSelect(int monsterId);
public static bool AssistVoteSure(long? sn = null);
```

## 交互状态探针 — `GameOperationProbe`

`GameOperationProbe` 提供与游戏客户端同口径的只读候选与倒计时查询（必须在主线程调用，脱离游戏环境安全降级）：

| 方法 / 属性 | 说明 |
|---|---|
| `IsOperationTimerAvailable` | `OperationTimer` 探针是否可用 |
| `GetRemainingMs(long sn)` | 读取指定 `sn` 剩余倒计时毫秒（`-1` 表示无或不可用） |
| `GetActiveOperationSns()` | 读取当前活跃倒计时的 `sn` 数组 |
| `CancelOperationTimer(long sn)` | 取消客户端超时自动代答计时器 |
| `TryReadCardWindow(...)` | 读取 `ActionLogic.CardSN`、`UsableCards`、`NotMove` |
| `GetMovableLandIds()` | 按棋盘拓扑计算可移动到的下一步地块 ID |
| `TryGetFightCards(...)` | 按攻/守过滤当前战斗可用手牌 `Guid` 与战斗消耗 |
| `TryGetPursuitMonsters(...)` | 过滤 5213 怪物追击合法怪物 `playerId` |
| `TryGetPursuitPlayers(...)` | 过滤 5033 追击地块合法敌方英雄 `playerId` |
| `TryGetBatteryTargets(...)` | 过滤 5063 炮台选目标合法英雄 `playerId` |
| `TryGetGambleHallState(...)` | 读取 5083 赌场大厅参与态与可操作态 |
| `TryGetLotteryState(...)` | 读取 5041 抽奖号码上限与已占号码 |
| `TryGetAssistVoteSlots(...)` | 读取 5309 助力投票右/左/中三路怪物 ID |
| `GetStandLandKind()` | 读取自己脚下地块类型（`born`/`fillingStation`/`other`） |
