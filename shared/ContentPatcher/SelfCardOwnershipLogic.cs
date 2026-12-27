using System;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>
    /// 追踪 CardWindow.com_CardResult 屏幕正中展示卡（主展示卡 com_ShowCard 与反制原卡 com_reverseCard）的出牌归属，
    /// 供 CardVideo SelfOnly: true 精确区分「本地玩家自己打出的展示卡」与「他人打出的展示卡」（纯逻辑，无 Unity 依赖）。
    /// </summary>
    public sealed class SelfCardOwnershipTracker
    {
        public long ShowCardPlayerId { get; private set; }
        public int ShowCardId { get; private set; }
        public long ReverseCardPlayerId { get; private set; }
        public int ReverseCardId { get; private set; }

        /// <summary>收到 UseEffectCardS2C（非技能效果牌）时更新当前屏幕正中展示卡归属。</summary>
        public void ObserveEffectCard(long playerId, int cardId)
        {
            if (playerId == 0 || cardId == 0) return;
            ShowCardPlayerId = playerId;
            ShowCardId = cardId;
            // 若该效果牌可被反制，CardWindow 会在 1.5s 后把同一张牌移到 com_reverseCard 等待反制
            ReverseCardPlayerId = playerId;
            ReverseCardId = cardId;
        }

        /// <summary>收到 UseQuickCardS2C（快速卡/反制卡）时更新主展示卡与被反制原卡的归属。</summary>
        public void ObserveQuickCard(long playerId, int cardId, int originalCardId)
        {
            if (playerId == 0 || cardId == 0) return;

            // 反制发生时，com_reverseCard 保留原先被反制牌的真实打出者（若 originalCardId 与上一次出牌一致）
            if (originalCardId != 0)
            {
                if (ReverseCardId == originalCardId && ReverseCardPlayerId != 0)
                {
                    // 保留原出牌者
                }
                else if (ShowCardId == originalCardId && ShowCardPlayerId != 0)
                {
                    ReverseCardPlayerId = ShowCardPlayerId;
                    ReverseCardId = originalCardId;
                }
                else
                {
                    // 无法确认被反制原卡的归属（例如断线重连后首次反制），保守置 0 避免误判为自己
                    ReverseCardPlayerId = 0;
                    ReverseCardId = originalCardId;
                }
            }

            ShowCardPlayerId = playerId;
            ShowCardId = cardId;
        }

        public void Reset()
        {
            ShowCardPlayerId = 0;
            ShowCardId = 0;
            ReverseCardPlayerId = 0;
            ReverseCardId = 0;
        }

        /// <summary>
        /// 判断 com_CardResult 中的展示卡是否属于本地玩家。
        /// 优先依据已捕获的 RPC 归属；若尚未捕获 RPC（如教程/重连），仅对主展示卡允许使用 com_Self 槽位兜底。
        /// </summary>
        public bool IsCardResultOwnedBySelf(
            bool isReverseSlot,
            long selfPlayerId,
            bool hasTargetRelation,
            int selfSlot,
            int displayedSelfSlot)
        {
            if (selfPlayerId == 0) return false;

            if (isReverseSlot)
            {
                return ReverseCardPlayerId != 0 && ReverseCardPlayerId == selfPlayerId;
            }

            if (ShowCardPlayerId != 0)
                return ShowCardPlayerId == selfPlayerId;

            if (hasTargetRelation && selfSlot >= 0 && displayedSelfSlot >= 0)
                return displayedSelfSlot == selfSlot;

            return false;
        }

        /// <summary>判断战斗结算面板 UIFight_Com_Value 中的出牌列表卡片是否属于本地玩家。</summary>
        public static bool IsFightValueCardOwnedBySelf(
            bool isAttackerList,
            long selfPlayerId,
            long attackerId,
            long defenderId)
        {
            if (selfPlayerId == 0) return false;
            long owner = isAttackerList ? attackerId : defenderId;
            return owner != 0 && owner == selfPlayerId;
        }
    }
}
