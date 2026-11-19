using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class DramTests
    {
        static GameData D => TestData.Load();

        static ProcessNodeDef NewestBy(int year) => D.Nodes.Where(n => n.Year <= year).OrderBy(n => n.FeatureNm).First();

        static ChipDesign Plan(GameState s, SegmentDef seg, string nodeId)
        {
            var c = DesignLab.PlanForSpec(D, s, nodeId, ChipSpec.ForSegment(seg, s.YearF), "M-1", out string why, ignoreNodeReady: true);
            Assert.True(c != null, $"{seg.Name} on {D.Node(nodeId).Name} in {s.Year}: {why}");
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            return c;
        }

        [Fact]
        public void EveryDensityCanBeMadeOnItsDaysProcess()
        {
            foreach (var seg in D.Segments.Where(x => x.Metric == Metric.Memory))
            {
                int year = seg.From + 1;
                var s = TestData.NewGame(year: year);
                var c = Plan(s, seg, NewestBy(year).Id);
                Assert.Equal(seg.NeedAt(year), c.Stats.DramKbits, 6);
                Assert.True(c.Stats.Valid, c.Stats.FirstError);
                Assert.Contains(c.Blocks, p => D.Block(p.BlockId).Kind == BlockKind.Dram);
            }
        }

        [Fact]
        public void DramArraysScaleTheirBitsAndRepair()
        {
            var b = D.Block("dram_1t_r");
            var e = DesignLab.Eff(b, new PlacedBlock { Scale = 4 });
            Assert.Equal(b.Bits * 4, e.Bits);
            Assert.Equal(b.RepairCapacity * 4, e.Repair);
            Assert.True(e.Depth < b.LogicDepth + 0.2);   // bit lines get longer slowly
        }

        [Fact]
        public void APartFitsOnlyItsOwnDensity()
        {
            var s = TestData.NewGame(year: 1978);
            var c = Plan(s, D.Segment("dram16k"), "n5um");
            c.Stage = DesignStage.Released;
            Assert.True(Market.Qualifies(D, D.Segment("dram16k"), c, "Standard", s.YearF));
            Assert.False(Market.Qualifies(D, D.Segment("dram4k"), c, "Standard", s.YearF));
            Assert.Equal(16, Market.Perf(c, "Standard", Metric.Memory), 6);
            var spec = ChipSpec.ForSegment(D.Segment("dram4k"), s.YearF);
            Assert.Contains(Specs.Check(D, spec, c, "Standard"), g => g.Contains("4K"));
        }

        [Fact]
        public void MemorySellsOnPriceAlone()
        {
            var s = TestData.NewGame(year: 1978);
            var seg = D.Segment("dram16k");
            double Sold(double priceFactor)
            {
                var g = TestData.NewGame(year: 1978);
                var c = Plan(g, seg, "n5um");
                c.Stage = DesignStage.Released;
                g.Designs.Add(c);
                Market.AddStock(g, c.Id, "Standard", 5e6);
                Market.SetListing(g, c.Id, "Standard", Market.ExpectedPrice(seg, g.YearF) * priceFactor);
                Simulation.AdvanceMonths(D, g, 1);
                return g.MarketHistory.Where(r => r.SegmentId == "dram16k").Sum(r => r.PlayerUnits);
            }
            double cheap = Sold(0.8), dear = Sold(1.3);
            Assert.True(cheap > 0);
            Assert.True(cheap > dear * 2, $"cheap {cheap}, dear {dear}");
        }

        [Fact]
        public void MemoryRivalsMakeDram()
        {
            var s = TestData.NewGame(year: 1975);
            Simulation.AdvanceMonths(D, s, 36);
            var rivals = s.Rivals.Where(r => D.Rival(r.Id).Segments.Any(x => x.StartsWith("dram"))).ToList();
            Assert.NotEmpty(rivals);
            Assert.Contains(rivals.SelectMany(r => r.Products), p => p.Design.Stats.DramKbits > 0);
        }

        [Fact]
        public void TheMemoryCrashCutsPrices()
        {
            var s = TestData.NewGame(year: 1985);
            var seg = D.Segment("dram64k");
            double before = Market.MarketPrice(s, seg, s.YearF);
            Assert.True(Events.Fire(D, s, D.Events.First(e => e.Id == "memory_crash_1985"), null));
            Assert.Equal(before * 0.45, Market.MarketPrice(s, seg, s.YearF), 6);
            Assert.Equal(1, Events.PriceFactor(s, "home"), 9);
        }

        [Fact]
        public void OldDensitiesFadeAway()
        {
            Assert.True(D.Segment("dram1k").Active(1975));
            Assert.False(D.Segment("dram1k").Active(1981));
        }
    }
}
