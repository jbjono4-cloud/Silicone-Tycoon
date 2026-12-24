using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    /// <summary>Phase 20: instruction sets, compute platforms, licensing and software ecosystems.</summary>
    public class IsaTests
    {
        static GameData D => TestData.Load();

        static ChipDesign Released(GameState s, string segId, string isa = null, string platform = null)
        {
            var seg = D.Segment(segId);
            var node = D.Nodes.Where(n => n.Year <= s.Year).OrderBy(n => n.FeatureNm).First();
            var c = DesignLab.PlanForSpec(D, s, node.Id, ChipSpec.ForSegment(seg, s.YearF), segId + s.Designs.Count, out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            c.Isa = isa;
            c.Platform = platform;
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            c.Stage = DesignStage.Released;
            s.Designs.Add(c);
            return c;
        }

        [Fact]
        public void EveryRivalsSoftwareIsKnown()
        {
            Assert.Equal("meridian", D.Isa("m86").OwnerId);
            Assert.Null(D.Isa("rv").OwnerId);
            Assert.True(D.Isa("prism_compute").Platform);
            Assert.Equal("m86", D.Rival("ardent").Isa);
            Assert.True(D.Segment("pc").SoftwareWeight > 0.9);
            Assert.Equal(0, D.Segment("embedded").SoftwareWeight);
            Assert.True(D.Segment("ai").SoftwarePlatform);
        }

        [Fact]
        public void TheIncumbentsSoftwareLeadsAndANewcomersHasLittle()
        {
            var s = TestData.NewGame(year: 1990);
            var pc = D.Segment("pc");
            Assert.True(Isas.Base(s, "pc", "m86") > 0);
            Assert.Equal(1, Isas.Factor(s, pc, Isas.Shares(s, "pc")[0].sw), 6);
            double mine = Isas.Factor(s, pc, Isas.PlayerOwn);
            Assert.True(mine < 0.5, $"own instruction set rated ×{mine:0.00}");
            Assert.Equal(1, Isas.Factor(s, D.Segment("embedded"), Isas.PlayerOwn), 9);   // nobody cares there
        }

        [Fact]
        public void Meridian86IsLicensableOnlyInTheSecondSourceYears()
        {
            var early = TestData.NewGame(year: 1983, cash: 100_000_000);
            Assert.Null(Isas.QuoteLicense(D, early, "m86").Problem);
            double cash = early.Cash;
            Assert.Null(Isas.TakeLicense(D, early, "m86"));
            Assert.True(early.Cash < cash);
            Assert.True(Isas.CanUse(D, early, "m86"));

            var late = TestData.NewGame(year: 1990, cash: 100_000_000);
            Assert.Contains("stopped licensing", Isas.QuoteLicense(D, late, "m86").Problem);
            Assert.False(Isas.CanUse(D, late, "m86"));
            Assert.Contains("doesn't license", Isas.QuoteLicense(D, TestData.NewGame(year: 2010), "prism_compute").Problem);
        }

        [Fact]
        public void OpenInstructionSetsNeedNoLicense()
        {
            var s = TestData.NewGame(year: 2016);
            Assert.True(Isas.CanUse(D, s, "rv"));
            Assert.Contains("rv", Isas.Usable(D, s, false));
            Assert.Contains("open_compute", Isas.Usable(D, s, true));
            Assert.False(Isas.CanUse(D, TestData.NewGame(year: 2010), "rv"));
        }

        [Fact]
        public void YouCantStartAChipOnSoftwareYouHaveNoRightTo()
        {
            var s = TestData.NewGame(year: 1990, cash: 100_000_000);
            var seg = D.Segment("pc");
            var c = DesignLab.PlanForSpec(D, s, "n1um", ChipSpec.ForSegment(seg, s.YearF), "Clone", out string why);
            Assert.True(c != null, why);
            c.Isa = "m86";
            Assert.Contains("license", DesignOps.StartDesign(D, s, c, s.DesignTeams[0].Id));
        }

        [Fact]
        public void SalesAndFundingGrowTheBaseAndRetirementShrinksIt()
        {
            var s = TestData.NewGame(year: 1990, cash: 100_000_000);
            var pc = D.Segment("pc");
            double before = Isas.Factor(s, pc, Isas.PlayerOwn);
            Isas.Sold(D, s, pc, Market.Player, null, 1_000_000, 0);
            double sold = Isas.Factor(s, pc, Isas.PlayerOwn);
            Assert.True(sold > before);
            Assert.Null(Isas.Invest(D, s, "pc", Isas.PlayerOwn, 5_000_000 * s.Inflation));
            Assert.True(Isas.Factor(s, pc, Isas.PlayerOwn) > sold);
            Assert.NotNull(Isas.Invest(D, s, "pc", "m86", 1_000_000));   // not yours to fund
            double base1 = Isas.Base(s, "pc", Isas.PlayerOwn);
            Isas.MonthEnd(D, s);
            Assert.Equal(base1 * (1 - Isas.MonthlyRetire), Isas.Base(s, "pc", Isas.PlayerOwn), 6);
        }

        [Fact]
        public void LicensedChipsPayRoyaltiesOnTheirRevenue()
        {
            var s = TestData.NewGame(year: 1984, cash: 100_000_000);
            Assert.Null(Isas.TakeLicense(D, s, "m86"));
            var c = Released(s, "pc", isa: "m86");
            s.ChipRevenue[c.Id] = 1_000_000;
            double cash = s.Cash;
            Isas.MonthEnd(D, s);
            Assert.Equal(cash - 1_000_000 * D.Isa("m86").Royalty, s.Cash, 3);
            Assert.Equal(1_000_000 * D.Isa("m86").Royalty, Isas.License(s, "m86").PaidTotal, 3);
        }

        [Fact]
        public void TheSameChipSellsBetterOnTheLeadingInstructionSet()
        {
            var s = TestData.NewGame(year: 1984, cash: 100_000_000);
            Assert.Null(Isas.TakeLicense(D, s, "m86"));
            var pc = D.Segment("pc");
            var clone = Released(s, "pc", isa: "m86");
            var own = Released(s, "pc");
            Assert.True(Isas.FactorFor(D, s, pc, Market.Player, clone) > Isas.FactorFor(D, s, pc, Market.Player, own));
        }

        [Fact]
        public void RivalsAdoptYourInstructionSetWhenItLeadsAndYouLicenseIt()
        {
            var s = TestData.NewGame(year: 2012, cash: 100_000_000);
            var mobile = D.Segment("mobile");
            Isas.Sold(D, s, mobile, Market.Player, null, 50 * Isas.Shares(s, "mobile").Sum(x => 1e6), 0);   // a huge base of yours
            foreach (var k in s.Software.Keys.Where(k => k.StartsWith("mobile|") && k != "mobile|" + Isas.PlayerOwn).ToList()) s.Software[k] *= 0.01;
            Isas.MonthEnd(D, s);
            Assert.Empty(s.RivalIsa);   // you haven't offered it
            Assert.Null(Isas.SetOwnRoyalty(s, 0.02));
            Isas.MonthEnd(D, s);
            Assert.NotEmpty(s.RivalIsa);
            var r = Rivals.Get(s, s.RivalIsa.Keys.First());
            Assert.Equal(Isas.PlayerOwn, Isas.SoftwareOf(D, s, mobile, r.Id, null));
            double cash = s.Cash;
            Isas.Sold(D, s, mobile, r.Id, null, 1000, 100_000);
            Assert.Equal(cash + 2_000, s.Cash, 3);
        }

        [Fact]
        public void TakingOverAnOwnerBringsItsInstructionSet()
        {
            var s = TestData.NewGame(year: 1990, cash: 500_000_000);
            Assert.Null(Scenarios.Absorb(D, s, "meridian", becomeIt: false));
            Assert.True(Isas.PlayerOwns(s, "m86"));
            Assert.True(Isas.CanUse(D, s, "m86"));
        }

        [Fact]
        public void TheSecondSourceScenarioStartsWithTheLicense()
        {
            var sc = D.Scenarios.First(x => x.Id == "second_source");
            var s = Scenarios.Start(D, sc, "Test", 1, 0);
            Assert.NotNull(Isas.License(s, "m86"));
        }

        [Fact]
        public void AiAcceleratorsAreJudgedOnTheirPlatform()
        {
            var s = TestData.NewGame(year: 2022, cash: 100_000_000);
            var ai = D.Segment("ai");
            Assert.Equal("prism_compute", Isas.SoftwareOf(D, s, ai, "prism", null));
            Assert.True(Isas.Factor(s, ai, "prism_compute") > Isas.Factor(s, ai, Isas.PlayerOwn));
        }
    }
}
