using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>1985–1995: the later nodes, PCs and workstations, new memory generations and flash, late entrants.</summary>
    public class EraTests
    {
        static GameData D => TestData.Load();

        static ProcessNodeDef NewestBy(double year) => D.Nodes.Where(n => n.Year <= year).OrderBy(n => n.FeatureNm).First();

        static ChipDesign Plan(GameState s, string segId, string nodeId = null)
        {
            var seg = D.Segment(segId);
            nodeId ??= NewestBy(s.Year).Id;
            var c = DesignLab.PlanForSpec(D, s, nodeId, ChipSpec.ForSegment(seg, s.YearF), segId + "-" + s.NextId, out string why, ignoreNodeReady: true);
            Assert.True(c != null, $"{seg.Name} on {D.Node(nodeId).Name} in {s.Year}: {why}");
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.True(c.Stats.Valid, c.Stats.FirstError);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            return c;
        }

        [Fact]
        public void TheNodesRunTo350nmBy1995()
        {
            var last = D.Nodes.Where(n => n.Year <= 1995).OrderBy(n => n.FeatureNm).First();
            Assert.Equal("n0_35um", last.Id);
            Assert.Equal(1995, last.Year);
            for (var n = last; n.Requires != null; n = D.Node(n.Requires))
                Assert.True(D.Node(n.Requires).Year < n.Year);
        }

        /// <summary>The design house can make a chip each market will stock on the newest process of the day (the market needs are reachable).</summary>
        [Theory]
        [InlineData("pc", 1985)]
        [InlineData("pc", 1990)]
        [InlineData("pc", 1993)]
        [InlineData("pc", 1995)]
        [InlineData("workstation", 1987)]
        [InlineData("workstation", 1991)]
        [InlineData("workstation", 1995)]
        [InlineData("consoles", 1990)]
        [InlineData("consoles", 1995)]
        [InlineData("display", 1991)]
        [InlineData("display", 1994)]
        [InlineData("embedded", 1995)]
        [InlineData("cards", 1988)]
        [InlineData("cards", 1992)]
        [InlineData("cards", 1995)]
        public void EachMarketCanBeServedOnTheDaysProcess(string segId, int year)
        {
            var s = TestData.NewGame(year: year);
            var seg = D.Segment(segId);
            var c = Plan(s, segId);
            string bin = Binning.BinsFor(c)[0].Name;
            Assert.True(Market.QualifiesIn(D, s, seg, c, bin, s.YearF),
                $"{seg.Name} {year}: {Market.MetricOf(c.Stats, seg.Metric):0.##} {seg.Metric} against a need of {seg.NeedAt(s.YearF):0.##}; features {string.Join(",", c.Stats.Features)}; {c.Stats.PowerW:0.#} W");
        }

        [Fact]
        public void FlashAndDramAreDifferentParts()
        {
            var s = TestData.NewGame(year: 1994);
            var flash = Plan(s, "flash4m");
            var dram = Plan(s, "dram4m");
            Assert.Contains("flash", flash.Stats.Features);
            Assert.DoesNotContain("flash", dram.Stats.Features);
            Assert.True(Market.Qualifies(D, D.Segment("flash4m"), flash, "Standard", s.YearF));
            Assert.False(Market.Qualifies(D, D.Segment("dram4m"), flash, "Standard", s.YearF));
            Assert.True(Market.Qualifies(D, D.Segment("dram4m"), dram, "Standard", s.YearF));
            Assert.False(Market.Qualifies(D, D.Segment("flash4m"), dram, "Standard", s.YearF));
            Assert.Equal(Divisions.Memory, Divisions.Of(D, flash));
        }

        [Fact]
        public void LateEntrantsArriveInTheirYear()
        {
            var s = TestData.NewGame(year: 1983);
            Assert.Null(Rivals.Get(s, "hanseong"));
            Simulation.AdvanceMonths(D, s, 13);
            Assert.NotNull(Rivals.Get(s, "hanseong"));
            Assert.Contains(s.News, n => n.Text.Contains("Hanseong") && n.Text.Contains("enters"));
            Assert.Null(Rivals.Get(s, "vectra"));
        }

        [Fact]
        public void NinetiesCardsUseWideMemoryChips()
        {
            var s = TestData.NewGame(year: 1993);
            var chip = Plan(s, "cards");
            var seg = D.Segment("cards");
            var card = Cards.Standard(D, s, chip, Binning.BinsFor(chip)[0].Name, seg);
            var st = Cards.Analyze(D, s, card, chip, seg);
            Assert.True(st.Valid, st.FirstError);
            Assert.True(Cards.DramWidth(card.VramDensityK) > 1, $"{card.VramDensityK}K chips");
            Assert.True(st.BusBits >= 32, $"{st.BusBits}-bit bus");
            Assert.Equal(HostBus.Pci, card.Bus);
        }

        [Fact]
        public void TheNinetiesRunWithoutTrouble()
        {
            var s = TestData.NewGame(year: 1990, cash: 200_000_000);
            Simulation.AdvanceMonths(D, s, 6 * 12);
            Assert.False(s.GameOver, s.EndText);
            foreach (var id in new[] { "pc", "workstation", "dram4m", "dram16m", "flash1m", "cards" })
                Assert.Contains(s.MarketHistory, r => r.SegmentId == id && r.RivalUnits > 0);
        }
    }
}
