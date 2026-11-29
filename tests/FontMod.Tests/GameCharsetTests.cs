using System.Collections.Generic;
using FontMod;
using Xunit;

namespace FontMod.Tests
{
    /// <summary>
    /// 首屏同步预热与增量预热的划分不能破坏覆盖范围：
    /// 同步集 ∪ 增量集 必须等于 Text，否则会出现永远被漏掉的字形（即方块）。
    /// </summary>
    public class GameCharsetTests
    {
        [Fact]
        public void CoreWarmup_IsSubsetOfGameCharset()
        {
            var text = new HashSet<char>(GameCharset.Text);
            foreach (char c in GameCharset.CoreWarmup)
            {
                Assert.True(text.Contains(c), "同步预热集中的字符不在 Text 里: " + ((int)c).ToString("X4"));
            }
        }

        [Fact]
        public void CoreWarmupAndDeferredWarmup_CoverWholeGameCharset()
        {
            var covered = new HashSet<char>(GameCharset.CoreWarmup);
            covered.UnionWith(GameCharset.DeferredWarmup);

            var text = new HashSet<char>(GameCharset.Text);
            foreach (char c in text)
            {
                Assert.True(covered.Contains(c), "Text 中的字符未被任何预热集覆盖: " + ((int)c).ToString("X4"));
            }
        }

        [Fact]
        public void DeferredWarmup_HasNoDuplicatesAndExcludesSyncSet()
        {
            var sync = new HashSet<char>(GameCharset.CoreWarmup);
            var seen = new HashSet<char>();
            foreach (char c in GameCharset.DeferredWarmup)
            {
                Assert.False(sync.Contains(c), "增量预热集不应包含同步已预热的字符: " + ((int)c).ToString("X4"));
                Assert.True(seen.Add(c), "增量预热集不应有重复字符: " + ((int)c).ToString("X4"));
            }
        }

        [Fact]
        public void CoreWarmup_CoversAllAsciiAndStaysSmallEnoughForOneFrame()
        {
            var sync = new HashSet<char>(GameCharset.CoreWarmup);
            for (int code = 0x20; code <= 0x7E; code++)
            {
                Assert.True(sync.Contains((char)code), "ASCII 可打印字符必须在同步预热集中: " + code.ToString("X4"));
            }

            int distinct = sync.Count;
            Assert.True(distinct >= 200 && distinct <= 600, "同步预热集规模应保持在 200..600 个不重复字符，实际=" + distinct);
        }
    }
}
