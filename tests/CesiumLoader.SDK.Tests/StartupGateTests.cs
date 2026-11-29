using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Cysharp.Threading.Tasks;
using CesiumLoader.SDK.Mods;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    /// <summary>
    /// 启动门判定: 这里只覆盖纯逻辑(不碰 Unity / UniTask)。
    ///
    /// 语义约定(与 ModHost 的旧行为兼容):
    ///  - 游戏就绪 → 立即初始化(GameReady);
    ///  - 未就绪 → 最多等满上限(Timeout), 任何 mod 都不会比改动前更晚初始化;
    ///  - 上限 &lt;= 0 → 调用方显式要求不等待(Disabled)。
    /// </summary>
    [Collection("BootCoordinator")]
    public class StartupGateTests
    {
        public StartupGateTests()
        {
            StartupGate.ResetForTesting();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-30000)]
        public void Decide_DisabledWhenCapIsNotPositive(int capMs)
        {
            Assert.Equal(StartupOutcome.Disabled, StartupGate.Decide(false, 0, capMs));
            Assert.Equal(StartupOutcome.Disabled, StartupGate.Decide(true, 999999, capMs));
        }

        [Fact]
        public void Decide_GameReadyWinsEvenAfterCap()
        {
            // 就绪判定晚于上限也要按就绪处理(上限只是兜底, 不阻止就绪)
            Assert.Equal(StartupOutcome.GameReady, StartupGate.Decide(true, 40000, 30000));
        }

        [Fact]
        public void Decide_PendingBeforeCap()
        {
            Assert.Equal(StartupOutcome.Pending, StartupGate.Decide(false, 0, 30000));
            Assert.Equal(StartupOutcome.Pending, StartupGate.Decide(false, 29999, 30000));
        }

        [Fact]
        public void Decide_TimeoutAtAndAfterCap()
        {
            Assert.Equal(StartupOutcome.Timeout, StartupGate.Decide(false, 30000, 30000));
            Assert.Equal(StartupOutcome.Timeout, StartupGate.Decide(false, 30001, 30000));
        }

        [Fact]
        public void Decide_NegativeElapsedIsNotTreatedAsTimeout()
        {
            // 计时源异常(返回 0/负)时不应该提前触发超时
            Assert.Equal(StartupOutcome.Pending, StartupGate.Decide(false, -5, 30000));
        }

        [Fact]
        public void Enabled_DefaultsToTrue()
        {
            Assert.True(StartupGate.Enabled);
        }

        [Fact]
        public void Enabled_CanBeTurnedOff()
        {
            StartupGate.Enabled = false;
            Assert.False(StartupGate.Enabled);

            StartupGate.Enabled = true;
            Assert.True(StartupGate.Enabled);
        }

        [Fact]
        public void Defaults_AreTheDocumentedValues()
        {
            Assert.Equal(100, StartupGate.PollIntervalMs);
            Assert.Equal(200, StartupGate.SettleMs);
        }

        [Fact]
        public void MarkReady_LatchesAndRecordsWait()
        {
            Assert.False(StartupGate.IsGameReady);
            Assert.Equal(-1, StartupGate.ReadyAtMs);

            StartupGate.MarkReady(1234);

            Assert.True(StartupGate.IsGameReady);
            Assert.Equal(1234, StartupGate.ReadyAtMs);

            // 锁存: 第二次上报不覆盖第一次的实际等待时长
            StartupGate.MarkReady(9999);
            Assert.Equal(1234, StartupGate.ReadyAtMs);
        }

        [Fact]
        public void ResetForTesting_ClearsLatch()
        {
            StartupGate.MarkReady(500);
            StartupGate.Enabled = false;

            StartupGate.ResetForTesting();

            Assert.False(StartupGate.IsGameReady);
            Assert.Equal(-1, StartupGate.ReadyAtMs);
            Assert.True(StartupGate.Enabled);
        }

        [Fact]
        public void StartupGate_UsesNoDirectNativeImports()
        {
            // HybridCLR 在热更 SDK 执行直接 P/Invoke 时会抛 NotSupportManaged2NativeFunctionMethod。
            Assert.DoesNotContain(
                typeof(StartupGate).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static),
                method => (method.Attributes & MethodAttributes.PinvokeImpl) != 0);
        }

        [Fact]
        public void Sdk_DoesNotReferenceTheStrippedVolatileRead()
        {
            // Windows 游戏的 AOT 程序集缺少 Volatile.Read，但桌面 .NET 测试会正常运行。
            using var assembly = File.OpenRead(typeof(StartupGate).Assembly.Location);
            using var reader = new PEReader(assembly);
            var metadata = reader.GetMetadataReader();

            Assert.DoesNotContain(metadata.MemberReferences, handle =>
            {
                var member = metadata.GetMemberReference(handle);
                if (!metadata.StringComparer.Equals(member.Name, "Read") ||
                    member.Parent.Kind != HandleKind.TypeReference) return false;

                var type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
                return metadata.StringComparer.Equals(type.Namespace, "System.Threading") &&
                    metadata.StringComparer.Equals(type.Name, "Volatile");
            });
        }

        [Fact]
        public void Wait_UsesRealTimeWhenTheGameClockSpeedsUp()
        {
            var loop = new StartupLoop
            {
                ReadStatus = now => now < 21000 ? GameBootStatus.Login : GameBootStatus.Ready
            };
            var waiting = loop.Wait(30000);

            // 重放类似本地日志的 1x → 4x: 13.5 秒后切换倍率, 17.7 秒时游戏计时已超过 30 秒。
            const int wallMs = 17700;
            int gameMs = 13500 + (wallMs - 13500) * 4;
            Assert.Equal(StartupOutcome.Timeout, StartupGate.Decide(false, gameMs, 30000));
            loop.AdvanceTo(wallMs);
            Assert.Equal(UniTaskStatus.Pending, waiting.Status);
            Assert.False(StartupGate.IsGameReady);

            loop.AdvanceTo(21200);
            Assert.Equal(UniTaskStatus.Succeeded, waiting.Status);
            Assert.Equal(21200, StartupGate.ReadyAtMs);
        }

        [Fact]
        public void Wait_ConfirmsContinuousReadinessBeforeOpeningTheGate()
        {
            var loop = new StartupLoop
            {
                ReadStatus = now => now == 100 || now >= 300 ? GameBootStatus.Ready : GameBootStatus.NoPanel
            };
            var waiting = loop.Wait(30000);

            loop.AdvanceTo(400);
            Assert.Equal(UniTaskStatus.Pending, waiting.Status);
            Assert.False(StartupGate.IsGameReady);

            loop.AdvanceTo(500);
            Assert.Equal(UniTaskStatus.Succeeded, waiting.Status);
        }

        [Fact]
        public void Wait_EachModKeepsItsOwnDeadlineAndSharesReadinessSamples()
        {
            int samples = 0;
            var loop = new StartupLoop
            {
                ReadStatus = now =>
                {
                    samples++;
                    return now < 300 ? GameBootStatus.Login : GameBootStatus.Ready;
                }
            };
            var shortWait = loop.Wait(200);
            var longWait = loop.Wait(30000);

            loop.AdvanceTo(200);
            Assert.Equal(UniTaskStatus.Succeeded, shortWait.Status);
            Assert.Equal(UniTaskStatus.Pending, longWait.Status);
            Assert.False(StartupGate.IsGameReady);
            Assert.Equal(2, samples);

            var laterWait = loop.Wait(30000);
            loop.AdvanceTo(500);
            Assert.Equal(UniTaskStatus.Succeeded, longWait.Status);
            Assert.Equal(UniTaskStatus.Pending, laterWait.Status);
            Assert.Equal(5, samples);

            loop.AdvanceTo(535);
            Assert.Equal(UniTaskStatus.Succeeded, laterWait.Status);
            Assert.Equal(UniTaskStatus.Succeeded, loop.Wait(30000).Status);
        }

        [Fact]
        public void Wait_FallsBackAtTheRealDeadlineWithoutLatchingReadiness()
        {
            var loop = new StartupLoop { ReadStatus = _ => GameBootStatus.NoPanel };
            var waiting = loop.Wait(30000);

            loop.AdvanceTo(29999);
            Assert.Equal(UniTaskStatus.Pending, waiting.Status);

            loop.AdvanceTo(30000);
            Assert.Equal(UniTaskStatus.Succeeded, waiting.Status);
            Assert.False(StartupGate.IsGameReady);
            Assert.Equal(-1, StartupGate.ReadyAtMs);
        }

        private sealed class StartupLoop
        {
            private readonly List<(long Due, UniTaskCompletionSource<bool> Completion)> _pending = new();
            private long _now;

            public Func<long, GameBootStatus> ReadStatus { get; set; }

            public UniTask<int> Wait(int capMs)
                => StartupGate.WaitForReadinessAsync(capMs, () => _now, () => ReadStatus(_now), Delay);

            public void AdvanceTo(long target)
            {
                while (_pending.Count > 0)
                {
                    int next = 0;
                    for (int i = 1; i < _pending.Count; i++)
                    {
                        if (_pending[i].Due < _pending[next].Due) next = i;
                    }

                    var item = _pending[next];
                    if (item.Due > target) break;
                    _pending.RemoveAt(next);
                    _now = item.Due;
                    item.Completion.TrySetResult(true);
                }

                _now = target;
            }

            private UniTask<bool> Delay(int ms)
            {
                Assert.True(ms > 0);
                var completion = new UniTaskCompletionSource<bool>();
                _pending.Add((_now + ms, completion));
                return completion.Task;
            }
        }
    }
}
