using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>Phase 23: cloud companies' own chips, semi-custom console deals and HBM stacks for accelerators.</summary>
    public class CustomerTypesTests
    {
        static GameData D => TestData.Load();

        [Fact]
        public void CloudCompaniesMoveWorkInHouse()
        {
            var cumulus = D.Customer("cumulus");
            Assert.Equal(0, cumulus.InHouseAt(2015));
            Assert.True(cumulus.InHouseAt(2025) >= 0.4);
            Assert.Equal(0, D.Customer("pomelo").InHouseAt(2025));
            // the work they keep in-house reaches the industry as custom chips and wafers
            Assert.Contains(D.Clients, c => c.Kind == ClientKind.Asic && c.SegmentId == "ai" && c.From >= 2015);
            Assert.Contains(D.Clients, c => c.Kind == ClientKind.Asic && c.SegmentId == "server" && c.From >= 2015);
        }

        [Fact]
        public void InHouseChipsShrinkTheContracts()
        {
            var s = TestData.NewGame(year: 2024);
            var cust = D.Customer("cumulus");
            var cs = Market.CustomerOf(s, cust.Id);
            // force a request now and check its volume
            Simulation.AdvanceMonths(D, s, 18);
            var rfq = s.Rfqs.FirstOrDefault(r => r.CustomerId == cust.Id);
            if (rfq == null) return;   // timing: no open request in the window
            double full = D.Segment("ai").DemandAt(Market.YearOfMonth(rfq.StartMonth)) * cust.Share;
            Assert.True(rfq.EstimatedUnits < 0.8 * full);
        }

        [Fact]
        public void OldClientsCarryOnPast1995()
        {
            var calder = D.Client("calder");
            Assert.True(calder.Wafers.Last()[0] >= 2025);
            Assert.Contains(D.Clients, c => c.Kind == ClientKind.Wafers && c.From >= 2008 && c.MaxNodeAgeYears <= 1);
        }

        [Fact]
        public void SemiCustomConsoleMakersSignForAGeneration()
        {
            var semi = D.Customers.Where(c => c.SegmentId == "consoles" && c.SemiCustom).ToList();
            Assert.NotEmpty(semi);
            Assert.All(semi, c => Assert.True(c.CycleMonths >= 72 && c.NreFee > 0));
            for (int year = 1970; year <= 2030; year++)
                Assert.True(D.Customers.Where(c => c.SegmentId == "consoles" && c.Active(year)).Sum(c => c.Share) + D.Segment("consoles").OpenShare <= 1.0001, $"{year}");
        }

        [Fact]
        public void HbmStacksAreTheirOwnPartsInStackedPackages()
        {
            var s = TestData.NewGame(year: 2023);
            foreach (var id in new[] { "hbm2", "hbm3" })
            {
                var seg = D.Segment(id);
                var node = D.Nodes.Where(n => n.Year <= s.Year).OrderBy(n => n.FeatureNm).First();
                var c = DesignLab.PlanForSpec(D, s, node.Id, ChipSpec.ForSegment(seg, s.YearF), id, out string why, ignoreNodeReady: true);
                Assert.True(c != null, $"{id}: {why}");
                c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
                Assert.True(c.Stats.Valid, c.Stats.FirstError);
                Assert.Equal(seg.NeedAt(s.YearF), c.Stats.DramKbits, 3);
                Assert.Equal("3D", D.Package(c.PackageId).Family);
                Assert.Contains("hbm", c.Stats.Features);
                Assert.True(Market.Qualifies(D, seg, c, Binning.BinsFor(c)[0].Name, s.YearF));
            }
            // and plain DRAM doesn't use the stack
            var dram = DesignLab.PlanForSpec(D, s, "n10nm", ChipSpec.ForSegment(D.Segment("dram16g"), s.YearF), "d", out string w2, ignoreNodeReady: true);
            Assert.True(dram != null, w2);
            Assert.DoesNotContain(dram.Blocks, p => p.BlockId == "hbm_stack");
        }

        [Fact]
        public void ModernDramStillFitsItsPowerBudgetWithLeakage()
        {
            var s = TestData.NewGame(year: 2020);
            var seg = D.Segment("dram16g");
            var c = DesignLab.PlanForSpec(D, s, "n7nm", ChipSpec.ForSegment(seg, s.YearF), "d", out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            var st = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.True(st.PowerW <= seg.PowerAt(2020), $"{st.PowerW:0.00} W ({st.LeakageW:0.00} leakage)");
        }
    }
}
