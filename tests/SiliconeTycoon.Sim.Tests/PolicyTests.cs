using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>Phase 21: subsidies, tariffs, export controls on chips and tools, and scarce EUV scanners.</summary>
    public class PolicyTests
    {
        static GameData D => TestData.Load();

        static ChipDesign Released(GameState s, string segId, string nodeId)
        {
            var c = DesignLab.PlanForSpec(D, s, nodeId, ChipSpec.ForSegment(D.Segment(segId), s.YearF), segId + s.Designs.Count, out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            c.Stage = DesignStage.Released;
            s.Designs.Add(c);
            return c;
        }

        [Fact]
        public void TheChipsActRaisesTheGrantForAmericanFabs()
        {
            var before = TestData.NewGame(year: 2021, cash: 2_000_000_000);
            var after = TestData.NewGame(year: 2023, cash: 2_000_000_000);
            var qb = FabOps.Quote(D, before, "n7nm", "us_tx", 1000);
            var qa = FabOps.Quote(D, after, "n7nm", "us_tx", 1000);
            Assert.True(qa.Subsidy / qa.Capex > qb.Subsidy / qb.Capex + 0.2);
            Assert.Equal(0, Policies.FabSubsidy(D, after, "sg"));
        }

        [Fact]
        public void TariffsHitChipsMadeInChinaSoldToAmericans()
        {
            var s = TestData.NewGame(year: 2019);
            var us = D.Customers.First(c => c.Country == "United States" && c.SegmentId == "mobile");
            Assert.Equal(0.25, Policies.Tariff(D, s, us, "zhonghe", null), 9);
            Assert.Equal(0, Policies.Tariff(D, s, us, "quorum", null));
            Assert.Equal(0, Policies.Tariff(D, TestData.NewGame(year: 2015), us, "zhonghe", null));
        }

        [Fact]
        public void ExportControlsBarAdvancedChipsFromChineseBuyers()
        {
            var s = TestData.NewGame(year: 2021);
            var chinese = D.Customer("zhenyu");
            var advanced = Released(s, "mobile", "n5nm");
            var older = Released(s, "mobile", "n14nm");
            Assert.NotNull(Policies.Blocked(D, s, chinese, Market.Player, advanced));
            Assert.Null(Policies.Blocked(D, s, chinese, Market.Player, older));
            Assert.Null(Policies.Blocked(D, s, chinese, "zhonghe", advanced));   // a Chinese maker is exempt
            Assert.Null(Policies.Blocked(D, s, D.Customer("pomelo"), Market.Player, advanced));
            var mobile = D.Segment("mobile");
            Assert.Equal(0.7, Policies.OpenMarketReach(D, s, mobile, Market.Player, advanced), 9);
            Assert.Equal(1, Policies.OpenMarketReach(D, s, mobile, Market.Player, older), 9);
        }

        [Fact]
        public void EuvCantBeShippedToChina()
        {
            var s = TestData.NewGame(year: 2021, cash: 5_000_000_000);
            Assert.Contains("can't be shipped", FabOps.Quote(D, s, "n5nm", "cn", 1000).Problem);
            Assert.Null(FabOps.Quote(D, s, "n7nm", "cn", 1000).Problem);
            Assert.Null(FabOps.Quote(D, s, "n5nm", "tw", 1000).Problem);
        }

        [Fact]
        public void AChineseRivalIsStuckWithoutEuv()
        {
            var s = TestData.NewGame(year: 2021);
            var r = Rivals.Get(s, "zhonghe");
            Assert.NotNull(r);
            if (!r.NodesReady.Contains("n7nm")) r.NodesReady.Add("n7nm");
            Rivals.ScheduleNextNode(D, s, r, D.Rival("zhonghe"));
            Assert.Null(r.NextNodeId);
        }

        [Fact]
        public void ALeadingEdgeFabWaitsForItsScanners()
        {
            var s = TestData.NewGame(year: 2021, cash: 10_000_000_000);
            var q = FabOps.Quote(D, s, "n5nm", "tw", 1000);
            Assert.True(q.ToolsNeeded > 0);
            Assert.True(q.ToolMonths > 0);
            Assert.Null(FabOps.Build(D, s, "Leading edge", "n5nm", "tw", 1000));
            var f = s.Fabs.Last();
            Assert.Equal(q.ToolsNeeded, f.ToolsNeeded);

            Simulation.AdvanceMonths(D, s, D.Node("n5nm").BuildMonths + 1);
            if (f.ToolsReceived < f.ToolsNeeded)
            {
                Assert.Equal(FabStage.Construction, f.Stage);
                Assert.True(f.WaitingForTools);
            }
            Simulation.AdvanceMonths(D, s, 48);
            Assert.True(f.ToolsReceived >= f.ToolsNeeded);
            Assert.NotEqual(FabStage.Construction, f.Stage);
        }

        [Fact]
        public void OlderNodesNeedNoScarceTools()
        {
            var s = TestData.NewGame(year: 2021, cash: 5_000_000_000);
            Assert.Equal(0, FabOps.Quote(D, s, "n7nm", "tw", 1000).ToolsNeeded);
            Assert.Null(FabOps.Build(D, s, "Mature", "n7nm", "tw", 1000));
            Assert.Equal(0, s.Fabs.Last().ToolsNeeded);
        }

        [Fact]
        public void PoliciesAreAnnouncedOnce()
        {
            var s = TestData.NewGame(year: 2022, cash: 100_000_000);
            Simulation.AdvanceMonths(D, s, 9);
            Assert.Single(s.News.Where(n => n.Text.StartsWith("The CHIPS Act")));
            Simulation.AdvanceMonths(D, s, 3);
            Assert.Single(s.News.Where(n => n.Text.StartsWith("The CHIPS Act")));
        }
    }
}
