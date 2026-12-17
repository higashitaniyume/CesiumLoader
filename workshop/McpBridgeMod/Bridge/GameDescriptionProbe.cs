using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using CesiumLoader.SDK.Gameplay;
using FairyGUI;
using GameLogic;
using Tools;
using UI;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 游戏实体描述探针：统一解析卡牌、技能、筹码、Buff、怪物、角色、事件、占卜牌的本地化说明，
    /// 并经 <see cref="CommonUIManager.MatchSkillTextContent"/> 与 <see cref="DescriptionText.Clean"/> 清理为纯文本。
    /// 全部访问均做 <c>hasInstance</c> 保护与 <c>NoInlining</c> 隔离，主线程调用安全降级。
    /// </summary>
    internal static class GameDescriptionProbe
    {
        // ============================== 卡牌描述 ==============================

        public static string ResolveCardDescription(long selfId, int cardId, HandCardData handCard = null)
        {
            if (cardId <= 0) return null;
            try { return ResolveCardDescriptionCore(selfId, cardId, handCard); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveCardDescriptionCore(long selfId, int cardId, HandCardData handCard)
        {
            string raw = null;
            int difficulty = GetCurrentDifficultyCore();

            // 1. 优先走 Card.CardDescription，保留当前玩家属性加成（攻击/射程等动态替换）
            if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
            {
                try
                {
                    var actions = SimpleSingletonProvider<GameLogicManager>.inst?.card?.cardActions;
                    if (actions != null && actions.TryGetValue(cardId, out var act) && act != null)
                    {
                        if (handCard != null && selfId != 0)
                            raw = act.CardDescription(selfId, handCard);
                        else if (selfId != 0)
                            raw = act.CardDescription(selfId, replaceDamage: true);
                        else
                            raw = act.CardDescription(0L);
                    }
                }
                catch { }
            }

            // 2. 兜底读静态卡牌配置表
            if (string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    var cfg = cardId.GetCardConfigure();
                    if (cfg != null && cfg.DescId != 0)
                        raw = cfg.DescId.GetLocal(UIStringType.Card);
                }
                catch { }
            }

            // 3. 卡表查不到时尝试技能表（与 Names.Card 口径一致）
            if (string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    if (StaticConfigure.Skill.InfoDict.TryGetValue(cardId, out var sk) && sk != null && sk.DescID != 0)
                        raw = sk.DescID.GetLocal(UIStringType.Skill);
                }
                catch { }
            }

            return FormatRichTextCore(raw, difficulty);
        }

        // ============================== 技能描述 ==============================

        public static string ResolveSkillDescription(int skillId, bool isMonster = false, int? difficultyOverride = null)
        {
            if (skillId <= 0) return null;
            try { return ResolveSkillDescriptionCore(skillId, isMonster, difficultyOverride); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveSkillDescriptionCore(int skillId, bool isMonster, int? difficultyOverride)
        {
            if (!StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out var cfg) || cfg == null || cfg.DescID == 0)
                return null;
            string raw = cfg.DescID.GetLocal(UIStringType.Skill);
            int diff = difficultyOverride ?? (isMonster ? GetCurrentDifficultyCore() : 0);
            return FormatRichTextCore(raw, diff);
        }

        // ============================== 筹码 / Buff / 事件 / 占卜 ==============================

        public static string ResolveRelicDescription(int relicId)
        {
            if (relicId <= 0) return null;
            try { return ResolveRelicDescriptionCore(relicId); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveRelicDescriptionCore(int relicId)
        {
            var cfg = relicId.GetRelicInfoConfigure();
            if (cfg == null || cfg.DescID == 0) return null;
            string desc = FormatRichTextCore(cfg.DescID.GetLocal(UIStringType.Relic), GetCurrentDifficultyCore());
            if (string.IsNullOrEmpty(desc)) return null;

            string kwName = ResolveRelicKeywordNameCore(cfg.KeyWordType);
            if (!string.IsNullOrEmpty(kwName) && desc.IndexOf(kwName, StringComparison.Ordinal) < 0)
            {
                desc = "[" + kwName + "体系] " + desc;
            }
            return desc;
        }

        public static bool TryResolveBuffInfo(int buffId, out string name, out string description)
        {
            name = null;
            description = null;
            if (buffId <= 0) return false;
            try { return TryResolveBuffInfoCore(buffId, out name, out description); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryResolveBuffInfoCore(int buffId, out string name, out string description)
        {
            name = null;
            description = null;
            var cfg = buffId.GetBuffConfigure();
            if (cfg == null) return false;
            int diff = GetCurrentDifficultyCore();
            if (cfg.NameId != 0)
                name = DescriptionText.Clean(cfg.NameId.GetLocal(UIStringType.Buff));
            if (cfg.DescId != 0)
                description = FormatRichTextCore(cfg.DescId.GetLocal(UIStringType.Buff), diff);
            return !string.IsNullOrEmpty(name) || !string.IsNullOrEmpty(description);
        }

        public static string ResolveEventDescription(int eventId)
        {
            if (eventId <= 0) return null;
            try { return ResolveEventDescriptionCore(eventId); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveEventDescriptionCore(int eventId)
        {
            var cfg = eventId.GetEventConfigure();
            if (cfg == null || cfg.DescId == 0) return null;
            return FormatRichTextCore(cfg.DescId.GetLocal(UIStringType.Event), GetCurrentDifficultyCore());
        }

        public static string ResolveDivinationDescription(int divinationId)
        {
            if (divinationId <= 0) return null;
            try { return ResolveDivinationDescriptionCore(divinationId); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveDivinationDescriptionCore(int divinationId)
        {
            if (!StaticConfigure.Divination.InfoDict.TryGetValue(divinationId, out var cfg) || cfg == null || cfg.DescId == 0)
                return null;
            return FormatRichTextCore(cfg.DescId.GetLocal(UIStringType.Divination), GetCurrentDifficultyCore());
        }

        // ============================== 场上单位（玩家/怪物）详情 ==============================

        public static bool TryReadUnitDetails(
            long unitId,
            out int characterId,
            out string characterName,
            out string description,
            out List<AgentUnitSkill> skills,
            out List<AgentBuff> buffs)
        {
            characterId = 0;
            characterName = null;
            description = null;
            skills = null;
            buffs = null;
            if (unitId == 0) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryReadUnitDetailsCore(unitId, out characterId, out characterName, out description, out skills, out buffs);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadUnitDetailsCore(
            long unitId,
            out int characterId,
            out string characterName,
            out string description,
            out List<AgentUnitSkill> skills,
            out List<AgentBuff> buffs)
        {
            characterId = 0;
            characterName = null;
            description = null;
            skills = null;
            buffs = null;

            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var pd = gm?.battle?.GetPlayerDataById(unitId);
            var rp = pd?.player;
            if (rp == null || rp.Hero == null) return false;

            characterId = rp.Hero.HeroId;
            if (characterId <= 0) return false;

            int difficulty = GetCurrentDifficultyCore();
            bool isMonster = rp.characterType == CharacterType.Monster;

            try { characterName = CharacterHandle.GetCharacterName(characterId, difficulty, rp.characterType); }
            catch { }
            if (string.IsNullOrEmpty(characterName))
            {
                try { characterName = CharacterHandle.GetCharacterName(characterId); } catch { }
            }

            if (isMonster)
            {
                var info = CharacterHandle.GetMonsterCharacterConfigure(characterId);
                if (info != null)
                {
                    if (info.MechanismID != 0)
                        description = FormatRichTextCore(info.MechanismID.GetLocal(UIStringType.Monster), difficulty);
                    if (string.IsNullOrEmpty(description) && info.BiographyID != 0)
                        description = FormatRichTextCore(info.BiographyID.GetLocal(UIStringType.Monster), difficulty);

                    skills = ReadMonsterSkillsCore(info, difficulty);
                }
            }
            else
            {
                var info = CharacterHandle.GetHeroCharacterConfigure(characterId);
                if (info != null && info.MechanismID != 0)
                    description = FormatRichTextCore(info.MechanismID.GetLocal(UIStringType.Character), 0);

                skills = ReadHeroSkillsFromPlayerCore(rp);
            }

            // 读取单位身上的 Buff（附带名称与描述）
            try
            {
                var rawBuffs = Players.BuffsOf(unitId);
                if (rawBuffs != null && rawBuffs.Count > 0)
                {
                    buffs = new List<AgentBuff>(rawBuffs.Count);
                    for (int i = 0; i < rawBuffs.Count; i++)
                    {
                        var b = rawBuffs[i];
                        string bName;
                        string bDesc;
                        TryResolveBuffInfoCore(b.BuffId, out bName, out bDesc);
                        buffs.Add(new AgentBuff
                        {
                            BuffId = b.BuffId,
                            Name = bName,
                            Description = bDesc,
                            Layers = b.Layers,
                            KeepRound = b.KeepRound
                        });
                    }
                }
            }
            catch { }

            return true;
        }

        /// <summary>
        /// 为追击怪物 / 追击玩家 / 炮台 / 助力投票候选项生成一行精简说明（机制 + 技能摘要）。
        /// 兼容两类 id：场上单位的 playerId，或静态怪物配置 ID（如助力投票 5309）。
        /// </summary>
        public static string ResolveUnitCandidateSummary(long id, bool isMonsterHint)
        {
            if (id == 0) return null;
            try { return ResolveUnitCandidateSummaryCore(id, isMonsterHint); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveUnitCandidateSummaryCore(long id, bool isMonsterHint)
        {
            int charId;
            string charName;
            string desc;
            List<AgentUnitSkill> skills;
            List<AgentBuff> buffs;
            if (TryReadUnitDetailsCore(id, out charId, out charName, out desc, out skills, out buffs))
            {
                return BuildCompactUnitSummary(desc, skills);
            }

            // 兜底：助力投票等窗口的候选 id 直接是怪物配置 ID（int）
            if (isMonsterHint && id > 0 && id <= int.MaxValue)
            {
                int monsterId = (int)id;
                var info = CharacterHandle.GetMonsterCharacterConfigure(monsterId);
                if (info != null)
                {
                    int diff = GetCurrentDifficultyCore();
                    string mDesc = info.MechanismID != 0
                        ? FormatRichTextCore(info.MechanismID.GetLocal(UIStringType.Monster), diff)
                        : null;
                    var mSkills = ReadMonsterSkillsCore(info, diff);
                    return BuildCompactUnitSummary(mDesc, mSkills);
                }
            }
            return null;
        }

        private static string BuildCompactUnitSummary(string mechanism, List<AgentUnitSkill> skills)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(mechanism))
                sb.Append(mechanism);

            if (skills != null && skills.Count > 0)
            {
                for (int i = 0; i < skills.Count; i++)
                {
                    var s = skills[i];
                    if (s == null) continue;
                    if (string.IsNullOrEmpty(s.Name) && string.IsNullOrEmpty(s.Description)) continue;
                    if (sb.Length > 0) sb.Append(" | ");
                    if (!string.IsNullOrEmpty(s.Name))
                    {
                        sb.Append('[').Append(s.Name).Append(']');
                        if (!string.IsNullOrEmpty(s.Description)) sb.Append(' ');
                    }
                    if (!string.IsNullOrEmpty(s.Description))
                        sb.Append(s.Description);
                }
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }

        // ============================== 按需查询（供 aptmcp_lookup 使用） ==============================

        public static Dictionary<string, object> LookupEntity(string kind, int id, long selfId, int? difficultyOverride)
        {
            try { return LookupEntityCore(kind, id, selfId, difficultyOverride); }
            catch (Exception e)
            {
                return new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "id", id },
                    { "found", false },
                    { "error", e.GetType().Name + ": " + e.Message }
                };
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Dictionary<string, object> LookupEntityCore(string kind, int id, long selfId, int? difficultyOverride)
        {
            string k = (kind ?? string.Empty).Trim().ToLowerInvariant();
            int diff = difficultyOverride ?? GetCurrentDifficultyCore();

            switch (k)
            {
                case "card":
                    {
                        var cfg = id.GetCardConfigure();
                        if (cfg == null) return NotFound(id);
                        string name = cfg.NameID != 0 ? DescriptionText.Clean(cfg.NameID.GetLocal(UIStringType.Card)) : null;
                        string cardType = cfg.CardType != CardType.None ? cfg.CardType.ToString() : null;
                        string effectType = cfg.EffectType != EffectType.None ? cfg.EffectType.ToString() : null;
                        int? battleCost = CardCostRules.ResolveBattleCost(cardType, effectType, -1, cfg.Cost);
                        string desc = ResolveCardDescriptionCore(selfId, id, null);
                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "cardType", cardType },
                            { "effectType", effectType },
                            { "battleCost", battleCost },
                            { "description", desc }
                        };
                    }

                case "skill":
                    {
                        if (!StaticConfigure.Skill.InfoDict.TryGetValue(id, out var cfg) || cfg == null)
                            return NotFound(id);
                        string name = cfg.NameID != 0 ? DescriptionText.Clean(cfg.NameID.GetLocal(UIStringType.Skill)) : null;
                        string desc = cfg.DescID != 0 ? FormatRichTextCore(cfg.DescID.GetLocal(UIStringType.Skill), diff) : null;
                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "skillType", cfg.SkillType.ToString() },
                            { "cooldown", cfg.Round },
                            { "description", desc }
                        };
                    }

                case "relic":
                    {
                        var cfg = id.GetRelicInfoConfigure();
                        if (cfg == null) return NotFound(id);
                        string name = cfg.NameID != 0 ? DescriptionText.Clean(cfg.NameID.GetLocal(UIStringType.Relic)) : null;
                        string desc = cfg.DescID != 0 ? FormatRichTextCore(cfg.DescID.GetLocal(UIStringType.Relic), diff) : null;
                        string kwName = ResolveRelicKeywordNameCore(cfg.KeyWordType);
                        string kwDesc = ResolveRelicKeywordDescCore(cfg.KeyWordType, diff);
                        var dict = new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "description", desc }
                        };
                        if (!string.IsNullOrEmpty(kwName)) dict["keyword"] = kwName;
                        if (!string.IsNullOrEmpty(kwDesc)) dict["keywordDescription"] = kwDesc;
                        return dict;
                    }

                case "buff":
                    {
                        string name;
                        string desc;
                        if (!TryResolveBuffInfoCore(id, out name, out desc))
                            return NotFound(id);
                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "description", desc }
                        };
                    }

                case "monster":
                    {
                        var info = CharacterHandle.GetMonsterCharacterConfigure(id);
                        if (info == null) return NotFound(id);
                        string name = info.NameID != 0 ? DescriptionText.Clean(info.NameID.GetLocal(UIStringType.Monster)) : null;
                        string nick = info.NickID != 0 ? DescriptionText.Clean(info.NickID.GetLocal(UIStringType.Monster)) : null;
                        string mechanism = info.MechanismID != 0 ? FormatRichTextCore(info.MechanismID.GetLocal(UIStringType.Monster), diff) : null;
                        string bio = info.BiographyID != 0 ? FormatRichTextCore(info.BiographyID.GetLocal(UIStringType.Monster), diff) : null;

                        var attr = FindMonsterAttributeCore(info, diff);
                        int atk = attr != null ? attr.Attack : info.Attack;
                        int def = attr != null ? attr.Defense : info.Defense;
                        int hp = attr != null ? attr.Blood : info.Blood;
                        var skills = ReadMonsterSkillsCore(info, diff);

                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "nick", nick },
                            { "difficulty", diff },
                            { "atk", atk },
                            { "def", def },
                            { "hp", hp },
                            { "gold", info.Gold },
                            { "description", mechanism },
                            { "biography", bio },
                            { "skills", skills }
                        };
                    }

                case "hero":
                case "character":
                    {
                        var info = CharacterHandle.GetHeroCharacterConfigure(id);
                        if (info == null) return NotFound(id);
                        string name = info.NameID != 0 ? DescriptionText.Clean(info.NameID.GetLocal(UIStringType.Character)) : null;
                        string nick = info.NickID != 0 ? DescriptionText.Clean(info.NickID.GetLocal(UIStringType.Character)) : null;
                        string mechanism = info.MechanismID != 0 ? FormatRichTextCore(info.MechanismID.GetLocal(UIStringType.Character), 0) : null;
                        string bio = info.BiographyID != 0 ? FormatRichTextCore(info.BiographyID.GetLocal(UIStringType.Character), 0) : null;

                        int activeId = 0;
                        Google.Protobuf.Collections.RepeatedField<int> passiveIds = null;
                        try
                        {
                            activeId = CharacterHandle.GetBattleActiveSkillId(id, CharacterType.Hero, 0);
                            passiveIds = CharacterHandle.GetBattlePassiveSkills(id, CharacterType.Hero, 0);
                        }
                        catch { }
                        var skills = ConvertSkillConfigsCore(UIHelper.GetSkillConfigs(activeId, passiveIds), isMonster: false, difficulty: 0);

                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "nick", nick },
                            { "atk", CharacterHandle.GetCharacterAttack(id, CharacterType.Hero, 0) },
                            { "def", CharacterHandle.GetCharacterDefense(id, CharacterType.Hero, 0) },
                            { "hp", CharacterHandle.GetCharacterBlood(id, CharacterType.Hero, 0) },
                            { "description", mechanism },
                            { "biography", bio },
                            { "skills", skills }
                        };
                    }

                case "event":
                    {
                        var cfg = id.GetEventConfigure();
                        if (cfg == null) return NotFound(id);
                        string name = cfg.NameID != 0 ? DescriptionText.Clean(cfg.NameID.GetLocal(UIStringType.Event)) : null;
                        string desc = cfg.DescId != 0 ? FormatRichTextCore(cfg.DescId.GetLocal(UIStringType.Event), diff) : null;
                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "description", desc }
                        };
                    }

                case "divination":
                    {
                        if (!StaticConfigure.Divination.InfoDict.TryGetValue(id, out var cfg) || cfg == null)
                            return NotFound(id);
                        string name = cfg.NameID != 0 ? DescriptionText.Clean(cfg.NameID.GetLocal(UIStringType.Divination)) : null;
                        string desc = cfg.DescId != 0 ? FormatRichTextCore(cfg.DescId.GetLocal(UIStringType.Divination), diff) : null;
                        return new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "id", id },
                            { "found", true },
                            { "name", name },
                            { "description", desc }
                        };
                    }

                default:
                    return new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "id", id },
                        { "found", false },
                        { "error", "不支持的 kind: " + kind }
                    };
            }
        }

        private static Dictionary<string, object> NotFound(int id)
        {
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "id", id },
                { "found", false }
            };
        }

        // ============================== 内部辅助 ==============================

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetCurrentDifficultyCore()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return 0;
                return SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?.Difficulty ?? 0;
            }
            catch { return 0; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string FormatRichTextCore(string raw, int difficulty)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string expanded = raw;
            try { expanded = CommonUIManager.MatchSkillTextContent(raw, difficulty); }
            catch { expanded = raw; }
            return DescriptionText.Clean(expanded, ResolveIconLabel);
        }

        private static Dictionary<string, string> _iconLabelCache;
        private static int _iconLabelCacheLang = -1;

        private static string ResolveIconLabel(string src)
        {
            if (string.IsNullOrWhiteSpace(src)) return null;
            try { return ResolveIconLabelCore(src.Trim()); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveIconLabelCore(string src)
        {
            string iconName = src;
            if (src.StartsWith("ui://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var item = UIPackage.GetItemByURL(src);
                    if (item != null && !string.IsNullOrEmpty(item.name))
                        iconName = item.name;
                }
                catch { }
            }

            if (string.IsNullOrEmpty(iconName)) return null;

            var cache = EnsureIconLabelCacheCore();
            if (cache != null)
            {
                string label;
                if (cache.TryGetValue(iconName, out label) && !string.IsNullOrEmpty(label))
                    return label;
                if (!string.Equals(iconName, src, StringComparison.OrdinalIgnoreCase) &&
                    cache.TryGetValue(src, out label) && !string.IsNullOrEmpty(label))
                    return label;
            }

            string fallback;
            if (DescriptionText.TryResolveKnownIconLabel(iconName, out fallback))
                return fallback;
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Dictionary<string, string> EnsureIconLabelCacheCore()
        {
            int curLang = -1;
            try { curLang = (int)Core.GameSettings.languageType; } catch { }
            if (_iconLabelCache != null && _iconLabelCache.Count > 0 && curLang == _iconLabelCacheLang)
                return _iconLabelCache;

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 1. 筹码体系关键词图标（UT_Buff_Heal / UT_Buff_Lock / UT_Buff_StarLight / UT_Buff_Charge 等）
            try
            {
                var kwDict = StaticConfigure.Relic?.KeywordsDict;
                if (kwDict != null)
                {
                    foreach (var kv in kwDict)
                    {
                        var kw = kv.Value;
                        if (kw == null || string.IsNullOrEmpty(kw.Icon) || kw.KeywordNameID == 0) continue;
                        string label = DescriptionText.Clean(kw.KeywordNameID.GetLocal(UIStringType.Relic));
                        if (!string.IsNullOrEmpty(label) && !map.ContainsKey(kw.Icon))
                            map[kw.Icon] = label;
                    }
                }
            }
            catch { }

            // 2. Buff 图标（如 UT_Buff_10150101 炒热气氛 / UT_Buff_10131101 越战越勇 等）
            try
            {
                var buffDict = StaticConfigure.Buff?.InfoDict;
                if (buffDict != null)
                {
                    foreach (var kv in buffDict)
                    {
                        var b = kv.Value;
                        if (b == null || string.IsNullOrEmpty(b.Icon) || b.NameId == 0) continue;
                        if (map.ContainsKey(b.Icon)) continue;
                        string label = DescriptionText.Clean(b.NameId.GetLocal(UIStringType.Buff));
                        if (!string.IsNullOrEmpty(label))
                            map[b.Icon] = label;
                    }
                }
            }
            catch { }

            // 3. 道具/货币图标（如 UT_Item_Currency_1 星币 等）
            try
            {
                var itemDict = StaticConfigure.Item?.InfoDict;
                if (itemDict != null)
                {
                    foreach (var kv in itemDict)
                    {
                        var it = kv.Value;
                        if (it == null || string.IsNullOrEmpty(it.ShowIcon) || it.NameID == 0) continue;
                        if (map.ContainsKey(it.ShowIcon)) continue;
                        string label = DescriptionText.Clean(it.NameID.GetLocal(UIStringType.Item));
                        if (!string.IsNullOrEmpty(label))
                            map[it.ShowIcon] = label;
                    }
                }
            }
            catch { }

            if (map.Count > 0)
            {
                _iconLabelCache = map;
                _iconLabelCacheLang = curLang;
            }
            return map;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveRelicKeywordNameCore(RelicKeyWordType keywordType)
        {
            if (keywordType == RelicKeyWordType.None) return null;
            try
            {
                var kwDict = StaticConfigure.Relic?.KeywordsDict;
                if (kwDict != null && kwDict.TryGetValue((int)keywordType, out var kw) && kw != null && kw.KeywordNameID != 0)
                    return DescriptionText.Clean(kw.KeywordNameID.GetLocal(UIStringType.Relic));
            }
            catch { }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveRelicKeywordDescCore(RelicKeyWordType keywordType, int difficulty)
        {
            if (keywordType == RelicKeyWordType.None) return null;
            try
            {
                var kwDict = StaticConfigure.Relic?.KeywordsDict;
                if (kwDict != null && kwDict.TryGetValue((int)keywordType, out var kw) && kw != null && kw.KeywordDesID != 0)
                    return FormatRichTextCore(kw.KeywordDesID.GetLocal(UIStringType.Relic), difficulty);
            }
            catch { }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MonsterAttributeConfigureItem FindMonsterAttributeCore(MonsterInfoConfigure info, int difficulty)
        {
            if (info == null) return null;
            try
            {
                if (!StaticConfigure.Monster.AttributeDict.TryGetValue(info.Id, out var attrCfg) || attrCfg == null)
                    return null;
                var items = attrCfg.MonsterAttributeConfigureItems;
                if (items == null || items.Count == 0) return null;

                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && items[i].Index == difficulty)
                        return items[i];
                }
                if (difficulty >= 0 && difficulty < items.Count)
                    return items[difficulty];
            }
            catch { }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<AgentUnitSkill> ReadMonsterSkillsCore(MonsterInfoConfigure info, int difficulty)
        {
            if (info == null) return null;
            try
            {
                var attr = FindMonsterAttributeCore(info, difficulty);
                List<SkillInfoConfigure> cfgs = attr != null
                    ? UIHelper.GetSkillConfigs(attr.PveActiveSkill, attr.PvePassiveSkills, attr.PveActiveSkillExtra)
                    : UIHelper.GetSkillConfigs(info.ActiveSkill, info.PassiveSkills);
                return ConvertSkillConfigsCore(cfgs, isMonster: true, difficulty: difficulty);
            }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<AgentUnitSkill> ReadHeroSkillsFromPlayerCore(RoomPlayer rp)
        {
            if (rp == null) return null;
            try
            {
                int activeId = rp.GetBattleActiveSkillId();
                var passiveIds = rp.GetBattlePassiveSkillId();
                var cfgs = UIHelper.GetSkillConfigs(activeId, passiveIds);
                var result = ConvertSkillConfigsCore(cfgs, isMonster: false, difficulty: 0) ?? new List<AgentUnitSkill>();

                // PVE 突破天赋效果（对齐 BattlePlayerInfoWindow.RefreshHeroInfo_PVE）
                if (rp.GetTalentId() > 0 && rp.characterConfig != null && rp.characterConfig.PveBreak != null)
                {
                    foreach (int breakId in rp.characterConfig.PveBreak)
                    {
                        if (StaticConfigure.PVENurturance.BreakDict.TryGetValue(breakId, out var brk) && brk != null && brk.DescriptionID != 0)
                        {
                            string desc = FormatRichTextCore(brk.DescriptionID.GetLocal(UIStringType.PVENurturance), 0);
                            if (!string.IsNullOrEmpty(desc))
                            {
                                result.Add(new AgentUnitSkill
                                {
                                    SkillId = breakId,
                                    Name = "星辉突破",
                                    Type = "Talent",
                                    Cooldown = 0,
                                    Description = desc
                                });
                            }
                        }
                    }
                }

                return result.Count > 0 ? result : null;
            }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<AgentUnitSkill> ConvertSkillConfigsCore(List<SkillInfoConfigure> cfgs, bool isMonster, int difficulty)
        {
            if (cfgs == null || cfgs.Count == 0) return null;
            var list = new List<AgentUnitSkill>(cfgs.Count);
            int diff = isMonster ? difficulty : 0;
            for (int i = 0; i < cfgs.Count; i++)
            {
                var cfg = cfgs[i];
                if (cfg == null) continue;
                string name = cfg.NameID != 0 ? DescriptionText.Clean(cfg.NameID.GetLocal(UIStringType.Skill)) : null;
                string desc = cfg.DescID != 0 ? FormatRichTextCore(cfg.DescID.GetLocal(UIStringType.Skill), diff) : null;
                list.Add(new AgentUnitSkill
                {
                    SkillId = cfg.Id,
                    Name = name,
                    Type = cfg.SkillType.ToString(),
                    Cooldown = cfg.Round,
                    Description = desc
                });
            }
            return list.Count > 0 ? list : null;
        }
    }
}
