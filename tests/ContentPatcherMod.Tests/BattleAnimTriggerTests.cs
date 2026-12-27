using System.Collections.Generic;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class BattleAnimTriggerTests
    {
        private sealed class FakeRule
        {
            public string Name;
            public BattleAnimTriggerSpec Spec;
        }

        [Theory]
        [InlineData("AttackerRolled", BattleAnimTriggerPhase.AttackerRolled)]
        [InlineData("attackerrolled", BattleAnimTriggerPhase.AttackerRolled)]
        [InlineData("DefenderChosen", BattleAnimTriggerPhase.DefenderChosen)]
        [InlineData("DefenderDefend", BattleAnimTriggerPhase.DefenderDefend)]
        [InlineData("DefenderGuard", BattleAnimTriggerPhase.DefenderDefend)]
        [InlineData("DefenderBlock", BattleAnimTriggerPhase.DefenderDefend)]
        [InlineData("DefenderDodge", BattleAnimTriggerPhase.DefenderDodge)]
        [InlineData("DefenderEvade", BattleAnimTriggerPhase.DefenderDodge)]
        [InlineData("ForegroundVideoEnded", BattleAnimTriggerPhase.ForegroundVideoEnded)]
        [InlineData("VideoEnded", BattleAnimTriggerPhase.ForegroundVideoEnded)]
        [InlineData("AfterForegroundVideo", BattleAnimTriggerPhase.ForegroundVideoEnded)]
        public void TryParseTriggerPhase_RecognizesCanonicalNamesAndAliases(string raw, BattleAnimTriggerPhase expected)
        {
            Assert.True(BattleAnimTriggerLogic.TryParseTriggerPhase(raw, out var phase));
            Assert.Equal(expected, phase);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("UnknownPhase")]
        public void TryParseTriggerPhase_RejectsInvalidInput(string raw)
        {
            Assert.False(BattleAnimTriggerLogic.TryParseTriggerPhase(raw, out var phase));
            Assert.Equal(BattleAnimTriggerPhase.None, phase);
        }

        [Fact]
        public void ResolveEffectiveRole_DefaultsByPhaseAndHonorsExplicitOverride()
        {
            Assert.Equal(BattleAnimRole.Attacker,
                BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Auto, BattleAnimTriggerPhase.AttackerRolled));
            Assert.Equal(BattleAnimRole.Defender,
                BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Auto, BattleAnimTriggerPhase.DefenderChosen));
            Assert.Equal(BattleAnimRole.Defender,
                BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Auto, BattleAnimTriggerPhase.DefenderDefend));
            Assert.Equal(BattleAnimRole.Defender,
                BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Auto, BattleAnimTriggerPhase.DefenderDodge));

            // 攻方投骰时可显式指定 BattleRole=Defender，让守方立刻抬刀戒备
            Assert.Equal(BattleAnimRole.Defender,
                BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Defender, BattleAnimTriggerPhase.AttackerRolled));
        }

        [Fact]
        public void SelectPhaseTrigger_PrefersHigherSpecificityAndDiceMatchAndLaterDeclaration()
        {
            var rules = new List<FakeRule>
            {
                new FakeRule { Name = "atk_any", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Auto) },
                new FakeRule { Name = "atk_high", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Attacker, minDice: 4) },
                new FakeRule { Name = "atk_zero", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Attacker, minDice: 0, maxDice: 0) },
                new FakeRule { Name = "def_on_enemy_roll", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Defender) },
                new FakeRule { Name = "def_chosen", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.DefenderChosen, BattleAnimRole.Auto) },
                new FakeRule { Name = "def_guard", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.DefenderDefend, BattleAnimRole.Auto) },
                new FakeRule { Name = "def_guard_override", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.DefenderDefend, BattleAnimRole.Defender) },
            };

            // 攻方高点命中带骰点条件的规则（优先于无条件）
            Assert.Equal("atk_high", BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Attacker, 5)?.Name);
            // 攻方 0 点命中 0 点特化规则
            Assert.Equal("atk_zero", BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Attacker, 0)?.Name);
            // 攻方 2 点回退到无条件规则
            Assert.Equal("atk_any", BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Attacker, 2)?.Name);
            // 攻方出骰同时可触发守方的戒备规则
            Assert.Equal("def_on_enemy_roll", BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.AttackerRolled, BattleAnimRole.Defender, 5)?.Name);
            // 守方防御：精确 DefenderDefend 优先于通配 DefenderChosen，且同特异度后来者胜出
            Assert.Equal("def_guard_override", BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.DefenderDefend, BattleAnimRole.Defender, 3)?.Name);
            // 守方闪避：无专用规则时命中通配 DefenderChosen
            Assert.Equal("def_chosen", BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.DefenderDodge, BattleAnimRole.Defender, 4)?.Name);
            // 阵营不匹配时不触发
            Assert.Null(BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.DefenderDefend, BattleAnimRole.Attacker, 3));
        }

        [Fact]
        public void ShouldEndPhaseOverride_HonorsCompletionHoldAfterAndVanillaActionTransitions()
        {
            // 非循环且 HoldAfter=false：播完 30 帧@30fps（1.0s）后立刻交回原版
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-attack", clipLoop: false, holdAfter: false, frameCount: 30, fps: 30f, elapsedSec: 0.99));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-attack", clipLoop: false, holdAfter: false, frameCount: 30, fps: 30f, elapsedSec: 1.0));

            // HoldAfter=true：播完后保持在尾帧，直到原版离开 Fight-idle-*
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-defense", clipLoop: false, holdAfter: true, frameCount: 15, fps: 30f, elapsedSec: 4.5));
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-defence", clipLoop: false, holdAfter: true, frameCount: 15, fps: 30f, elapsedSec: 4.5));

            // Loop=true：保持循环直到原版离开 Fight-idle-*
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-attack", clipLoop: true, holdAfter: false, frameCount: 15, fps: 30f, elapsedSec: 10.0));

            // 原版一旦进入冲锋/攻击/受击/闪避/阵亡，立刻打断覆写交回原版
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-move", clipLoop: true, holdAfter: true, frameCount: 15, fps: 30f, elapsedSec: 0.1));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", clipLoop: false, holdAfter: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-hit", clipLoop: false, holdAfter: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-dodge", clipLoop: false, holdAfter: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(false, "Fight-idle-attack", clipLoop: true, holdAfter: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
        }

        [Fact]
        public void ShouldEndPhaseOverride_CompleteBeforeYield_SurvivesFightMoveAndFinishesOnce()
        {
            // 非循环 + CompleteBeforeYield=true：未播满一遍前，Fight-movestart / Fight-move / Fight-attack-a 均不打断
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-movestart", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.5));
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-move", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.99));
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.99));

            // 播满一遍后：HoldAfter=false 立刻交回原版
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-move", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 1.0));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 1.0));

            // 播满一遍后 + HoldAfter=true：在 Fight-idle* 与 Fight-move* 期间保持尾帧，切入出招/受击/闪避时交回
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-attack", clipLoop: false, holdAfter: true, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 2.0));
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-move", clipLoop: false, holdAfter: true, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 2.0));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", clipLoop: false, holdAfter: true, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 1.0));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-hit", clipLoop: false, holdAfter: true, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 1.0));

            // Loop=true + CompleteBeforeYield=true：跨过 Fight-idle* 与 Fight-move*，进 Fight-attack-a 让出
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-move", clipLoop: true, holdAfter: false, completeBeforeYield: true, frameCount: 15, fps: 30f, elapsedSec: 3.0));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", clipLoop: true, holdAfter: false, completeBeforeYield: true, frameCount: 15, fps: 30f, elapsedSec: 0.1));

            // 终态（阵亡/胜利）或退战即使未播完也强制让出
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-dead", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-win", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(false, "Fight-move", clipLoop: false, holdAfter: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
        }

        [Fact]
        public void ForegroundVideoEnded_MatchesOptionalVideoKeyAndPlaysSheathToCompletion()
        {
            var rules = new List<FakeRule>
            {
                new FakeRule { Name = "sheath_any", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.ForegroundVideoEnded, BattleAnimRole.Auto) },
                new FakeRule { Name = "sheath_heavy", Spec = new BattleAnimTriggerSpec(BattleAnimTriggerPhase.ForegroundVideoEnded, BattleAnimRole.Attacker, minDice: 4, triggerVideoKey: "VFight_307_00_02") }
            };

            Assert.Equal("sheath_heavy",
                BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.ForegroundVideoEnded, BattleAnimRole.Attacker, 5, "VFight_307_00_02")?.Name);
            Assert.Equal("sheath_any",
                BattleAnimTriggerLogic.SelectPhaseTrigger(rules, r => r.Spec, BattleAnimTriggerPhase.ForegroundVideoEnded, BattleAnimRole.Attacker, 5, "VFight_307_00_01")?.Name);

            // 闪图后收刀即使未显式写 CompleteBeforeYield，也不被 Fight-attack-* 或 Fight-win 中断，直到播满一遍
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", BattleAnimTriggerPhase.ForegroundVideoEnded, clipLoop: false, holdAfter: false, completeBeforeYield: false, frameCount: 24, fps: 30f, elapsedSec: 0.3));
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-win", BattleAnimTriggerPhase.ForegroundVideoEnded, clipLoop: false, holdAfter: false, completeBeforeYield: false, frameCount: 24, fps: 30f, elapsedSec: 0.3));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-win", BattleAnimTriggerPhase.ForegroundVideoEnded, clipLoop: false, holdAfter: true, completeBeforeYield: false, frameCount: 24, fps: 30f, elapsedSec: 0.8));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-dead", BattleAnimTriggerPhase.ForegroundVideoEnded, clipLoop: false, holdAfter: false, completeBeforeYield: false, frameCount: 24, fps: 30f, elapsedSec: 0.1));

            // 仅非循环的常规 CompleteBeforeYield 阶段覆写（如 AttackerRolled 拔刀）阻塞顶层闪图；ForegroundVideoEnded 与播完态不阻塞
            Assert.True(BattleAnimTriggerLogic.IsIncompleteBlockingPhaseOverride(BattleAnimTriggerPhase.AttackerRolled, clipLoop: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.5));
            Assert.False(BattleAnimTriggerLogic.IsIncompleteBlockingPhaseOverride(BattleAnimTriggerPhase.AttackerRolled, clipLoop: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 1.0));
            Assert.False(BattleAnimTriggerLogic.IsIncompleteBlockingPhaseOverride(BattleAnimTriggerPhase.AttackerRolled, clipLoop: false, completeBeforeYield: false, frameCount: 30, fps: 30f, elapsedSec: 0.1));
            Assert.False(BattleAnimTriggerLogic.IsIncompleteBlockingPhaseOverride(BattleAnimTriggerPhase.ForegroundVideoEnded, clipLoop: false, completeBeforeYield: true, frameCount: 30, fps: 30f, elapsedSec: 0.1));
        }

        [Fact]
        public void ContentPatchDocument_DeserializesPhaseTriggerAndDiceFields()
        {
            var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
            {
              "Changes": [
                {
                  "Action": "Load",
                  "Target": "CharacterAnim:114/Fight-draw",
                  "AtlasFile": "anims/draw.png",
                  "AtlasData": "anims/draw.atlas.json",
                  "TriggerPhase": "AttackerRolled",
                  "BattleRole": "Attacker",
                  "Loop": false,
                  "HoldAfter": true,
                  "CompleteBeforeYield": true,
                  "MinDice": 4,
                  "MaxDice": 6
                },
                {
                  "Action": "Load",
                  "Target": "Video:VFight_307_00_01",
                  "FromFile": "videos/slash.usm",
                  "Foreground": true,
                  "SortingOrder": 1200,
                  "RespectBattleSpeed": false
                },
                {
                  "Action": "Load",
                  "Target": "VfxTexture:T_MagicCircle_122",
                  "Hide": true,
                  "TextureProperty": "_MainTex"
                }
              ]
            }
            """);

            Assert.Equal(3, doc.Changes.Count);
            var e = doc.Changes[0];
            Assert.Equal("AttackerRolled", e.TriggerPhase);
            Assert.Equal("Attacker", e.BattleRole);
            Assert.False(e.Loop);
            Assert.True(e.HoldAfter);
            Assert.True(e.CompleteBeforeYield);
            Assert.Equal(4, e.MinDice);
            Assert.Equal(6, e.MaxDice);

            var v = doc.Changes[1];
            Assert.True(v.Foreground);
            Assert.Equal(1200, v.SortingOrder);
            Assert.False(v.RespectBattleSpeed);

            var fx = doc.Changes[2];
            Assert.True(fx.Hide);
            Assert.Equal("_MainTex", fx.TextureProperty);
        }
    }
}
