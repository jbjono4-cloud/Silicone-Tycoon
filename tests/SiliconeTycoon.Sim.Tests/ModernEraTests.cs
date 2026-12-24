using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>1995 to today: 250 nm to 2 nm, multi-core and mobile processors, GPUs and AI accelerators, GDDR cards, the reticle limit.</summary>
    public class ModernEraTests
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
        public void TheNodesRunTo2nm()
        {
            var last = D.Nodes.OrderBy(n => n.FeatureNm).First();
            Assert.Equal("n2nm", last.Id);
            Assert.Equal(2025, last.Year);
            for (var n = last; n.Requires != null; n = D.Node(n.Requires))
            {
                var prev = D.Node(n.Requires);
                Assert.True(prev.Year < n.Year, $"{prev.Id} before {n.Id}");
                Assert.True(prev.LogicDensity < n.LogicDensity, $"{n.Id} is denser than {prev.Id}");
                Assert.True(prev.MaskSetCost <= n.MaskSetCost, $"{n.Id} masks cost at least {prev.Id}'s");
                Assert.True(prev.WaferCost <= n.WaferCost, $"{n.Id} wafers cost at least {prev.Id}'s");
            }
            Assert.All(D.Nodes.Where(n => n.Year >= 2001), n => Assert.Equal(300, n.WaferMm));
        }

        /// <summary>The design house can make a chip each market will stock on the newest process of the day.</summary>
        [Theory]
        [InlineData("pc", 1997)]
        [InlineData("pc", 2000)]
        [InlineData("pc", 2005)]
        [InlineData("pc", 2010)]
        [InlineData("pc", 2015)]
        [InlineData("pc", 2020)]
        [InlineData("pc", 2025)]
        [InlineData("server", 1997)]
        [InlineData("server", 2005)]
        [InlineData("server", 2015)]
        [InlineData("server", 2025)]
        [InlineData("workstation", 2000)]
        [InlineData("workstation", 2004)]
        [InlineData("mobile", 2007)]
        [InlineData("mobile", 2010)]
        [InlineData("mobile", 2015)]
        [InlineData("mobile", 2020)]
        [InlineData("mobile", 2025)]
        [InlineData("ai", 2017)]
        [InlineData("ai", 2020)]
        [InlineData("ai", 2023)]
        [InlineData("ai", 2025)]
        [InlineData("consoles", 1998)]
        [InlineData("consoles", 2001)]
        [InlineData("consoles", 2006)]
        [InlineData("consoles", 2013)]
        [InlineData("consoles", 2020)]
        [InlineData("cards", 1998)]
        [InlineData("cards", 2001)]
        [InlineData("cards", 2005)]
        [InlineData("cards", 2010)]
        [InlineData("cards", 2015)]
        [InlineData("cards", 2020)]
        [InlineData("cards", 2025)]
        [InlineData("embedded", 2005)]
        [InlineData("embedded", 2025)]
        public void EachMarketCanBeServedOnTheDaysProcess(string segId, int year)
        {
            var s = TestData.NewGame(year: year);
            var seg = D.Segment(segId);
            var c = Plan(s, segId);
            string bin = Binning.BinsFor(c)[0].Name;
            Assert.True(Market.QualifiesIn(D, s, seg, c, bin, s.YearF),
                $"{seg.Name} {year}: {Market.MetricOf(c.Stats, seg.Metric):0.##} {seg.Metric} against a need of {seg.NeedAt(s.YearF):0.##}; " +
                $"features {string.Join(",", c.Stats.Features)}; {c.Stats.PowerW:0.#} W of {seg.PowerAt(s.YearF):0.#}; {c.Stats.DieAreaMm2:0} mm²");
        }

        /// <summary>The market's need isn't simply the best a chip of the day can do: a good design beats it comfortably.</summary>
        [Theory]
        [InlineData("pc", 2010)]
        [InlineData("pc", 2025)]
        [InlineData("mobile", 2020)]
        [InlineData("ai", 2025)]
        public void TheDaysBestChipBeatsTheNeedWithRoomToSpare(string segId, int year)
        {
            var s = TestData.NewGame(year: year);
            var seg = D.Segment(segId);
            var c = Plan(s, segId);
            Assert.True(Market.MetricOf(c.Stats, seg.Metric) >= 1.5 * seg.NeedAt(year),
                $"{Market.MetricOf(c.Stats, seg.Metric):0} against {seg.NeedAt(year):0}");
        }

        [Theory]
        [InlineData("dram64m", 1997)]
        [InlineData("dram1g", 2006)]
        [InlineData("dram16g", 2018)]
        [InlineData("nand1g", 2005)]
        [InlineData("nand64g", 2016)]
        [InlineData("nand512g", 2022)]
        public void ModernMemoryGenerationsCanBeMade(string segId, int year)
        {
            var s = TestData.NewGame(year: year);
            var seg = D.Segment(segId);
            var c = Plan(s, segId);
            Assert.Equal(seg.NeedAt(year), c.Stats.DramKbits, 3);
            Assert.True(Market.Qualifies(D, seg, c, Binning.BinsFor(c)[0].Name, s.YearF), c.Stats.FirstError);
            Assert.Equal(segId.StartsWith("nand"), c.Stats.Features.Contains("flash"));
        }

        [Fact]
        public void ADieBiggerThanTheReticleCantBePrinted()
        {
            var s = TestData.NewGame(year: 2023);
            var c = new ChipDesign { Name = "Monster", NodeId = "n22nm", PackageId = "cowos" };
            c.Blocks.Add(new PlacedBlock { Id = "b1", BlockId = "gfx_rt2" });
            c.Blocks.Add(new PlacedBlock { Id = "b2", BlockId = "memif_hbm" });
            c.Blocks.Add(new PlacedBlock { Id = "b3", BlockId = "io4000" });
            DesignLab.AutoPlace(D, c);
            var st = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.False(st.Valid);
            Assert.Contains(st.Errors, e => e.Contains("exposure"));

            // the same blocks fit on 3 nm
            c.NodeId = "n3nm";
            DesignLab.AutoPlace(D, c);
            st = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.DoesNotContain(st.Errors, e => e.Contains("exposure"));
        }

        [Fact]
        public void APlannedDieAlwaysFitsTheReticle()
        {
            foreach (int year in new[] { 2010, 2020, 2025 })
            {
                var s = TestData.NewGame(year: year);
                foreach (var seg in new[] { "pc", "server", "cards", "ai" })
                {
                    var c = Plan(s, seg);
                    Assert.True(c.DieW <= DesignLab.ReticleWMm + 1e-6 && c.DieH <= DesignLab.ReticleHMm + 1e-6, $"{seg} {year}: {c.DieW} × {c.DieH} mm");
                }
            }
        }

        [Fact]
        public void ModernCardsUsePciExpressPowerPlugsAndBigCoolers()
        {
            var s = TestData.NewGame(year: 2020);
            var seg = D.Segment("cards");
            var chip = Plan(s, "cards");
            var card = Cards.Standard(D, s, chip, Binning.BinsFor(chip)[0].Name, seg);
            var st = Cards.Analyze(D, s, card, chip, seg);
            Assert.True(st.Valid, st.FirstError);
            Assert.Equal(HostBus.Pcie, card.Bus);
            Assert.True(card.Cooler > Cooler.Fan, card.Cooler.ToString());
            Assert.True(card.Power >= PowerStage.Multiphase, card.Power.ToString());
            Assert.Equal(32, Cards.DramWidth(card.VramDensityK));
            Assert.True(st.VramKB >= seg.VramAt(2020));
            Assert.True(Cards.Qualifies(seg, st, 2020));
            if (st.PowerW / Cards.StageEfficiency(card.Power) > Cards.SlotLimit(HostBus.Pcie) * 0.9) Assert.True(card.AuxConnectors > 0);

            // the same card without its power plugs draws too much from the slot
            if (card.AuxConnectors > 0)
            {
                var bare = card.Clone();
                bare.AuxConnectors = 0;
                Assert.Contains(Cards.Analyze(D, s, bare, chip, seg).Errors, e => e.Contains("slot"));
            }
        }

        [Fact]
        public void PowerPlugsOnlyFitAgpAndPciExpress()
        {
            var s = TestData.NewGame(year: 2010);
            var seg = D.Segment("cards");
            var chip = Plan(s, "cards");
            var card = Cards.Standard(D, s, chip, Binning.BinsFor(chip)[0].Name, seg);
            card.Bus = HostBus.Pci;
            card.AuxConnectors = 1;
            Assert.Contains(Cards.Analyze(D, s, card, chip, seg).Errors, e => e.Contains("auxiliary"));
        }

        [Fact]
        public void CoolersAndSlotsArriveInTheirYears()
        {
            Assert.Equal(HostBus.Pci, Cards.NewestSlot(1996));
            Assert.Equal(HostBus.Agp, Cards.NewestSlot(1999));
            Assert.Equal(HostBus.Pcie, Cards.NewestSlot(2010));
            Assert.Equal(Cooler.Fan, Cards.BestCooler(1995));
            Assert.Equal(Cooler.VapourChamber, Cards.BestCooler(2025));
            Assert.True(Cards.ChipPowerBudget(2025) > 10 * Cards.ChipPowerBudget(1995));
            var s = TestData.NewGame(year: 2001);
            var chip = Plan(s, "cards");
            var card = Cards.Standard(D, s, chip, Binning.BinsFor(chip)[0].Name, D.Segment("cards"));
            card.Cooler = Cooler.VapourChamber;
            Assert.Contains(Cards.Analyze(D, s, card, chip, D.Segment("cards")).Errors, e => e.Contains("arrives in 2018"));
        }

        [Fact]
        public void BandwidthNeedGrowsMoreSlowlyThanGraphics()
        {
            Assert.Equal(100, Cards.NeededBandwidth(400), 6);
            Assert.Equal(500, Cards.NeededBandwidth(2000), 6);
            Assert.True(Cards.NeededBandwidth(20000) < 10 * Cards.NeededBandwidth(2000));
            Assert.True(Cards.NeededBandwidth(20000) > Cards.NeededBandwidth(2000));
        }

        [Fact]
        public void SocketsAndPowerBudgetsGrowWithTheYears()
        {
            var pc = D.Segment("pc");
            Assert.Equal(pc.MaxPins, pc.PinsAt(1990));
            Assert.Equal(pc.MaxPowerW, pc.PowerAt(1990));
            Assert.True(pc.PinsAt(2022) >= 1700);
            Assert.True(pc.PowerAt(2010) > 100);
            var consoles = D.Segment("consoles");
            Assert.Equal(2.0, consoles.PowerAt(1985));
            var nimbus = D.Customers.First(c => c.Id == "nimbus");
            Assert.Equal(nimbus.MaxPins, nimbus.PinsAt(consoles, 1985));
            Assert.True(nimbus.PinsAt(consoles, 2015) > 1000);
        }

        [Fact]
        public void RivalsPlanForTheNewMarkets()
        {
            var s = TestData.NewGame(year: 2016);
            foreach (var id in new[] { "server", "mobile" })
            {
                var seg = D.Segment(id);
                Assert.Contains(D.Rivals, r => r.Segments.Contains(id) && r.From <= 2016);
                Assert.NotNull(DesignLab.PlanForSpec(D, s, NewestBy(2014).Id, ChipSpec.ForSegment(seg, s.YearF), id, out _, ignoreNodeReady: true));
            }
            Assert.Contains(D.Rivals, r => r.Segments.Contains("ai"));
        }

        [Fact]
        public void ModernEntrantsArriveInTheirYear()
        {
            var s = TestData.NewGame(year: 1996);
            Assert.NotNull(Rivals.Get(s, "quorum"));
            Assert.Null(Rivals.Get(s, "lianhua"));
            Simulation.AdvanceMonths(D, s, 13);
            Assert.NotNull(Rivals.Get(s, "lianhua"));
        }

        [Fact]
        public void TheModernEraRunsWithoutTrouble()
        {
            var s = TestData.NewGame(year: 2015, cash: 2_000_000_000);
            Simulation.AdvanceMonths(D, s, 3 * 12);
            Assert.False(s.GameOver, s.EndText);
            Assert.Contains(s.Rivals, r => r.Products.Any(p => p.SegmentId == "mobile"));
        }
    }
}
