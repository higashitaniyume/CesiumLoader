using System.Linq;
using PinnedRelicsMod;
using Xunit;

namespace PinnedRelicsMod.Tests
{
    /// <summary>
    /// Thresholds follow the game's own relic descriptions (Relic + STRRelic tables).
    /// An unreadable value must never grey a relic.
    /// </summary>
    public sealed class RelicConditionsTests
    {
        private static RelicState Hp(int hp, int maxHp)
        {
            var s = RelicState.Unknown;
            s.Hp = hp;
            s.MaxHp = maxHp;
            return s;
        }

        [Fact]
        public void KnivesNeedFullHp()
        {
            Assert.True(RelicConditions.IsActive(RelicConditions.KnifeBasic, Hp(10, 10)));
            Assert.True(RelicConditions.IsActive(RelicConditions.KnifeSharp, Hp(10, 10)));
            Assert.False(RelicConditions.IsActive(RelicConditions.KnifeBasic, Hp(9, 10)));
            Assert.False(RelicConditions.IsActive(RelicConditions.KnifeSharp, Hp(0, 10)));   // knocked out
        }

        [Theory]
        [InlineData(5, 10, true)]   // exactly half counts as "不超过 50%"
        [InlineData(4, 10, true)]
        [InlineData(6, 10, false)]
        [InlineData(6, 11, false)]  // odd maximum: 6 > 5.5
        [InlineData(5, 11, true)]
        [InlineData(0, 10, false)]  // knocked out
        public void AdrenalineAndWhetstoneNeedHalfHpOrLess(int hp, int maxHp, bool active)
        {
            Assert.Equal(active, RelicConditions.IsActive(RelicConditions.Adrenaline, Hp(hp, maxHp)));
            Assert.Equal(active, RelicConditions.IsActive(RelicConditions.Whetstone, Hp(hp, maxHp)));
        }

        [Fact]
        public void CounterThresholdsMatchDescriptions()
        {
            var below = RelicState.Unknown;
            below.Gold = 20; below.Salary = 3; below.Energy = 3; below.Crime = 0;
            var at = RelicState.Unknown;
            at.Gold = 21; at.Salary = 4; at.Energy = 6; at.Crime = 1;

            Assert.False(RelicConditions.IsActive(RelicConditions.CoinHammer, below));
            Assert.True(RelicConditions.IsActive(RelicConditions.CoinHammer, at));
            Assert.False(RelicConditions.IsActive(RelicConditions.Flashlight, below));
            Assert.True(RelicConditions.IsActive(RelicConditions.Flashlight, at));
            Assert.False(RelicConditions.IsActive(RelicConditions.Magnifier, below));
            Assert.True(RelicConditions.IsActive(RelicConditions.Magnifier, at));

            Assert.False(RelicConditions.IsActive(RelicConditions.Railgun, below));        // needs 4
            Assert.False(RelicConditions.IsActive(RelicConditions.ElectricCore, below));   // needs 5
            Assert.True(RelicConditions.IsActive(RelicConditions.Airbag, at));             // needs 6
            Assert.True(RelicConditions.IsActive(RelicConditions.EnergyRecycle, at));      // > 5
            Assert.False(RelicConditions.IsActive(RelicConditions.ElectricSword, at));     // > 7
        }

        [Fact]
        public void UnknownStateNeverGreysExceptBrokenWatch()
        {
            string[] unknown;
            var all = RelicCatalog.Select(string.Join(",", RelicCatalogData.Create().Select(r => r.Name)), out unknown);
            Assert.Empty(unknown);
            foreach (var relic in all)
                Assert.Equal(relic.Id != RelicConditions.BrokenWatch, RelicConditions.IsActive(relic.Id, RelicState.Unknown));
        }

        [Fact]
        public void ConditionalRelicsExistInCatalogueAndOthersStayActive()
        {
            string[] unknown;
            var all = RelicCatalog.Select(string.Join(",", RelicCatalogData.Create().Select(r => r.Name)), out unknown);
            Assert.Equal(13, all.Count(r => RelicConditions.IsConditional(r.Id)));

            var worst = RelicState.Unknown;
            worst.Hp = 1; worst.MaxHp = 10; worst.Gold = 0; worst.Salary = 0; worst.Energy = 0; worst.Crime = 0;
            Assert.All(all.Where(r => !RelicConditions.IsConditional(r.Id)),
                r => Assert.True(RelicConditions.IsActive(r.Id, worst), r.Name + " has no condition but was greyed"));
        }
    }
}
