using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class ForegroundVideoLogicTests
    {
        [Fact]
        public void ForegroundVideoGuard_PreventsInterruptAndCrossKeyReentryWithinSameAttack()
        {
            var guard = new ForegroundVideoGuard();
            guard.SyncBattleState(directorActive: true, attackerId: 1001, defenderId: 2002);

            // 第一次触发 VFight_307_00_01 放行
            Assert.True(guard.TryAcceptTrigger("VFight_307_00_01", dedupePerAttack: true, isCurrentlyActiveOrPending: false, oncePerAttack: true));

            // 正在播放/排队期间，任何后续触发（同 Key 或 VFight_307_00_02）均被吞掉，绝不腰斩
            Assert.False(guard.TryAcceptTrigger("VFight_307_00_01", dedupePerAttack: true, isCurrentlyActiveOrPending: true, oncePerAttack: true));
            Assert.False(guard.TryAcceptTrigger("VFight_307_00_02", dedupePerAttack: true, isCurrentlyActiveOrPending: true, oncePerAttack: false));

            // OncePerAttack=true 时，即使第一段播完，同次攻击内第二个 Key 仍被吞掉
            Assert.False(guard.TryAcceptTrigger("VFight_307_00_02", dedupePerAttack: true, isCurrentlyActiveOrPending: false, oncePerAttack: true));

            // 反击攻守互换 -> 自动开启新攻击代次，允许再次播放
            Assert.True(guard.SyncBattleState(directorActive: true, attackerId: 2002, defenderId: 1001));
            Assert.True(guard.TryAcceptTrigger("VFight_307_00_01", dedupePerAttack: true, isCurrentlyActiveOrPending: false, oncePerAttack: true));

            // 战斗台关闭重开 -> 允许新战斗播放
            Assert.True(guard.SyncBattleState(directorActive: false, attackerId: 0, defenderId: 0));
            Assert.True(guard.SyncBattleState(directorActive: true, attackerId: 1001, defenderId: 2002));
            Assert.True(guard.TryAcceptTrigger("VFight_307_00_01", dedupePerAttack: true, isCurrentlyActiveOrPending: false, oncePerAttack: true));
        }

        [Fact]
        public void ForegroundVideoTransition_ComputesFadeInFadeOutAndRemainingMs()
        {
            // 50ms 淡入：起点 alpha=0, scale=1.06；终点 alpha=1, scale=1.0
            ForegroundVideoTransition.ComputeFadeIn(0, 50, 1.06f, out float a0, out float s0);
            Assert.Equal(0f, a0, 3);
            Assert.Equal(1.06f, s0, 3);

            ForegroundVideoTransition.ComputeFadeIn(25, 50, 1.06f, out float aMid, out float sMid);
            Assert.Equal(0.5f, aMid, 3);
            Assert.InRange(sMid, 1.01f, 1.02f); // EaseOutQuad: 1.06 - 0.06 * 0.75 = 1.015

            ForegroundVideoTransition.ComputeFadeIn(50, 50, 1.06f, out float aEnd, out float sEnd);
            Assert.Equal(1f, aEnd, 3);
            Assert.Equal(1f, sEnd, 3);

            // 100ms 淡出：起点 alpha=1, scale=1.0；终点 alpha=0, scale=1.04 且返回 done=true
            Assert.False(ForegroundVideoTransition.ComputeFadeOut(0, 100, 1.04f, out float fa0, out float fs0));
            Assert.Equal(1f, fa0, 3);
            Assert.Equal(1f, fs0, 3);

            Assert.False(ForegroundVideoTransition.ComputeFadeOut(50, 100, 1.04f, out float faMid, out float fsMid));
            Assert.Equal(0.5f, faMid, 3);
            Assert.InRange(fsMid, 1.009f, 1.011f); // EaseInQuad: 1.0 + 0.04 * 0.25 = 1.01

            Assert.True(ForegroundVideoTransition.ComputeFadeOut(100, 100, 1.04f, out float faEnd, out float fsEnd));
            Assert.Equal(0f, faEnd, 3);
            Assert.Equal(1.04f, fsEnd, 3);

            // 剩余时长估算：60 帧 @30fps，当前第 56 帧，剩 3 帧 = 100ms（1x）或 50ms（2x）
            Assert.Equal(100.0, ForegroundVideoTransition.EstimateRemainingMs(56, 60, 30000, 1000, 1f), 1);
            Assert.Equal(50.0, ForegroundVideoTransition.EstimateRemainingMs(56, 60, 30000, 1000, 2f), 1);
            Assert.Equal(-1.0, ForegroundVideoTransition.EstimateRemainingMs(0, 0, 30000, 1000, 1f), 1);
        }

        [Fact]
        public void Resolvers_HandleAllAliasesAndDefaults()
        {
            // RespectTimeScale 优先级：UseUnscaledTime > RespectTimeScale > RespectBattleSpeed > defaultValue
            Assert.False(ForegroundVideoTransition.ResolveRespectTimeScale(true, true, true, true));
            Assert.True(ForegroundVideoTransition.ResolveRespectTimeScale(false, false, false, false));
            Assert.False(ForegroundVideoTransition.ResolveRespectTimeScale(null, false, true, true));
            Assert.False(ForegroundVideoTransition.ResolveRespectTimeScale(null, null, false, true));
            Assert.False(ForegroundVideoTransition.ResolveRespectTimeScale(null, null, null, defaultValue: false));
            Assert.True(ForegroundVideoTransition.ResolveRespectTimeScale(null, null, null, defaultValue: true));

            // 淡入淡出：ms 优先，其次 sec，最后默认
            Assert.Equal(50, ForegroundVideoTransition.ResolveFadeDurationMs(null, null, 50));
            Assert.Equal(50, ForegroundVideoTransition.ResolveFadeDurationMs(null, 0.05f, 100));
            Assert.Equal(100, ForegroundVideoTransition.ResolveFadeDurationMs(null, 0.10f, 50));
            Assert.Equal(0, ForegroundVideoTransition.ResolveFadeDurationMs(null, 0f, 100));
            Assert.Equal(75, ForegroundVideoTransition.ResolveFadeDurationMs(75, 0.2f, 50));

            Assert.Equal(4.0, ForegroundVideoTransition.ResolveMaxWaitSec(null), 3);
            Assert.Equal(2.5, ForegroundVideoTransition.ResolveMaxWaitSec(2.5f), 3);
        }

        [Fact]
        public void ContentPatchDocument_DeserializesNewTimingAndForegroundFields()
        {
            var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
            {
              "Changes": [
                {
                  "Action": "Load",
                  "Target": "CharacterAnim:307/Fight-draw",
                  "AtlasFile": "anims/draw.png",
                  "AtlasData": "anims/draw.json",
                  "TriggerPhase": "AttackerRolled",
                  "CompleteBeforeYield": true,
                  "RespectTimeScale": false,
                  "UseUnscaledTime": true
                },
                {
                  "Action": "Load",
                  "Target": "Video:VFight_307_00_01",
                  "FromFile": "videos/slash.usm",
                  "Foreground": true,
                  "WaitForPhaseAnim": true,
                  "MaxWaitSec": 3.5,
                  "OncePerAttack": true,
                  "FadeInSec": 0.05,
                  "FadeOutSec": 0.10,
                  "FadeInScale": 1.08,
                  "FadeOutScale": 1.03
                },
                {
                  "Action": "Load",
                  "Target": "Video:VSkill_Hero307",
                  "FromFile": "videos/skill.usm",
                  "FullScreen": true,
                  "RespectBattleSpeed": false,
                  "MaxFrameDrop": 0
                },
                {
                  "Action": "Load",
                  "Target": "CharacterAnim:307/Fight-sheath",
                  "AtlasFile": "anims/sheath.png",
                  "AtlasData": "anims/sheath.json",
                  "TriggerPhase": "ForegroundVideoEnded",
                  "TriggerVideoKey": "VFight_307_00_01",
                  "RespectBattleSpeed": false
                }
              ]
            }
            """);

            Assert.Equal(4, doc.Changes.Count);
            Assert.False(doc.Changes[0].RespectTimeScale);
            Assert.True(doc.Changes[0].UseUnscaledTime);

            var fg = doc.Changes[1];
            Assert.True(fg.WaitForPhaseAnim);
            Assert.Equal(3.5f, fg.MaxWaitSec);
            Assert.True(fg.OncePerAttack);
            Assert.Equal(0.05f, fg.FadeInSec);
            Assert.Equal(0.10f, fg.FadeOutSec);
            Assert.Equal(1.08f, fg.FadeInScale);
            Assert.Equal(1.03f, fg.FadeOutScale);

            var sk = doc.Changes[2];
            Assert.False(sk.RespectBattleSpeed);
            Assert.Equal(0, sk.MaxFrameDrop);

            var sh = doc.Changes[3];
            Assert.Equal("ForegroundVideoEnded", sh.TriggerPhase);
            Assert.Equal("VFight_307_00_01", sh.TriggerVideoKey);
            Assert.False(sh.RespectBattleSpeed);
        }

        [Fact]
        public void AssetGateway_VideoSpeedProtection_SupportsRefCountingAndCaseInsensitivity()
        {
            const string key = "VSkill_Hero307_TestKey";
            Assert.False(AssetGateway.IsVideoProtectedFromSpeedHack(key));

            AssetGateway.SetVideoSpeedProtected(key, true);
            AssetGateway.SetVideoSpeedProtected(key.ToLowerInvariant(), true);
            Assert.True(AssetGateway.IsVideoProtectedFromSpeedHack(key));
            Assert.True(AssetGateway.IsVideoProtectedFromSpeedHack(key.ToUpperInvariant()));

            AssetGateway.SetVideoSpeedProtected(key, false);
            Assert.True(AssetGateway.IsVideoProtectedFromSpeedHack(key));

            AssetGateway.SetVideoSpeedProtected(key, false);
            Assert.False(AssetGateway.IsVideoProtectedFromSpeedHack(key));
        }
    }
}
