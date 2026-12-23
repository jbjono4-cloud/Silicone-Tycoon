using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class PatentTests
    {
        static GameData D => TestData.Load();

        static void Near(double expected, double actual, string what = null) =>
            Assert.True(Math.Abs(expected - actual) <= 1e-6 * Math.Max(1, Math.Abs(expected)), $"{what}: expected {expected}, got {actual}");

        /// <summary>1990: a home computer chip on Meridian's pipelined 32-bit core (patent granted 1987), in stock and listed.</summary>
        static (GameState s, ChipDesign chip) OnMeridiansCore()
        {
            var s = TestData.NewGame(year: 1990, cash: 100_000_000);
            var c = DesignLab.Starter(D, "X-1", "n1um", "pga132", "core32p", "memif_32", "io132");
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c);
            Assert.True(c.Stats.Valid, c.Stats.FirstError);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            s.Designs.Add(c);
            string bin = Binning.BinsFor(c)[0].Name;
            Market.AddStock(s, c.Id, bin, 1e6);
            double going = Market.GoingPrice(D, s, c, bin);
            Assert.True(going > 0, "the chip sells somewhere");
            Assert.Null(Market.SetListing(s, c.Id, bin, going));
            return (s, c);
        }

        [Fact]
        public void InventorsFileInTheBlocksYear()
        {
            var s = TestData.NewGame(year: 1972);
            Assert.Null(Patents.Get(s, "core8"));
            Simulation.AdvanceMonths(D, s, 1);
            var p = Patents.Get(s, "core8");
            Assert.Equal("meridian", p.HolderId);
            Assert.Equal(p.FiledMonth + Patents.GrantMonths, p.GrantedMonth);
            Assert.Equal(p.GrantedMonth + Patents.LifeMonths, p.ExpiresMonth);
            Assert.False(Patents.Active(s, p));   // pending
        }

        [Fact]
        public void LaterStartsBeginWithTheirDaysPatents()
        {
            var s = TestData.NewGame(year: 1985);
            Assert.True(Patents.Active(s, Patents.Get(s, "core32")));            // Meridian, 1983
            Assert.True(Patents.Active(s, Patents.Get(s, "core8")));             // 1972 + 2 + 17 = 1991
            Assert.Null(Patents.Get(s, "core4"));                                 // 1970: prior art
            Assert.Null(Patents.Get(s, "uart").HolderId);                         // nobody claimed it before the game
        }

        [Fact]
        public void TheFirstToReleaseANewBlockFilesOnIt()
        {
            var s = TestData.NewGame(year: 1975);
            Patents.Init(D, s);
            var c = DesignLab.Starter(D, "U", "n6um", "dip40c", "core4", "rom512", "uart", "memif", "io40");
            Assert.Null(Patents.Get(s, "uart"));
            Patents.OnRelease(D, s, Market.Player, c);
            Assert.Equal(Market.Player, Patents.Get(s, "uart").HolderId);
            Patents.OnRelease(D, s, "meridian", c);
            Assert.Equal(Market.Player, Patents.Get(s, "uart").HolderId);
            Assert.Null(Patents.Get(s, "core4"));
        }

        [Fact]
        public void LicensedChipsPayRoyaltiesOnTheirRevenue()
        {
            var (s, chip) = OnMeridiansCore();
            Assert.Contains(DesignLab.Analyze(D, s, chip).Notes, n => n.Text.Contains("patented by"));
            Assert.Null(Patents.TakeLicense(D, s, "core32p"));
            var l = Patents.License(s, "core32p");
            Assert.NotNull(l);
            Assert.DoesNotContain(DesignLab.Analyze(D, s, chip).Notes, n => n.Text.Contains("core") && n.Text.Contains("patented by"));
            Simulation.AdvanceMonths(D, s, 1);
            double revenue = s.ChipRevenueTotal[chip.Id];
            Assert.True(revenue > 0);
            Near(-revenue * l.Rate, s.Ledger.LastMonth.Lines[Accounts.Royalties], "royalties");
            Near(revenue * l.Rate, l.Paid, "paid");
        }

        [Fact]
        public void AnInfringerCanSettleOrFight()
        {
            var (s, chip) = OnMeridiansCore();
            Simulation.AdvanceMonths(D, s, 1);
            var p = Patents.Get(s, "core32p");
            if (!s.Decisions.Any(q => q.Kind == EventKind.Lawsuit)) Patents.Sue(D, s, p, chip);
            var x = s.Decisions.First(q => q.Kind == EventKind.Lawsuit);
            double cash = s.Cash;
            Assert.Null(Events.Choose(D, s, x.Id, 0));
            Assert.Equal(cash - x.Cost, s.Cash, 2);
            Assert.True(Patents.License(s, "core32p").Rate > Patents.RateFor(D, s, p));

            var (s2, chip2) = OnMeridiansCore();
            Simulation.AdvanceMonths(D, s2, 1);
            var p2 = Patents.Get(s2, "core32p");
            if (!s2.Decisions.Any(q => q.Kind == EventKind.Lawsuit)) Patents.Sue(D, s2, p2, chip2);
            Assert.Null(Events.Choose(D, s2, s2.Decisions.First(q => q.Kind == EventKind.Lawsuit).Id, 1));
            if (p2.Invalidated) Assert.Null(chip2.EnjoinedBy);
            else
            {
                Assert.Equal("meridian", chip2.EnjoinedBy);
                double stock = Market.Stock(s2, chip2.Id, Binning.BinsFor(chip2)[0].Name);
                Simulation.AdvanceMonths(D, s2, 1);
                Assert.Equal(stock, Market.Stock(s2, chip2.Id, Binning.BinsFor(chip2)[0].Name), 6);   // barred from sale
                Assert.Null(Patents.TakeLicense(D, s2, "core32p", Patents.LicenseMultiple(p2)));
                Assert.Null(chip2.EnjoinedBy);
            }
        }

        [Fact]
        public void RivalsDesignAroundYourExclusivePatents()
        {
            var s = TestData.NewGame(year: 1990);
            var p = Patents.Get(s, "core32p");
            p.HolderId = Market.Player;
            Assert.Null(Patents.SetTerms(s, "core32p", 0.05, exclusive: true));
            Assert.Contains("core32p", Patents.RivalsAvoid(s));
            var spec = ChipSpec.ForSegment(D.Segment("home"), s.YearF);
            spec.ExcludeBlocks = Patents.RivalsAvoid(s);
            var c = DesignLab.PlanForSpec(D, s, "n1um", spec, "R", out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            Assert.DoesNotContain(c.Blocks, b => b.BlockId == "core32p");
        }

        [Fact]
        public void RivalsPayRoyaltiesOnYourPatents()
        {
            var s = Simulation.NewGame(D, new NewGameOptions { Seed = 2, EventRate = 0, StartYear = 1985, SeedWorld = true, StartingCash = 50_000_000 });
            var rival = s.Rivals.First(r => r.Products.Count > 0);
            var block = rival.Products[0].Design.Blocks.Select(b => D.Block(b.BlockId)).First(b => Patents.Patentable(b));
            var p = Patents.Get(s, block.Id) ?? new Patent { BlockId = block.Id };
            if (!s.Patents.Contains(p)) s.Patents.Add(p);
            p.HolderId = Market.Player;
            p.Invalidated = false;
            p.GrantedMonth = s.MonthIndex - 1;
            p.ExpiresMonth = s.MonthIndex + 100;
            p.Rate = 0.05;
            Simulation.AdvanceMonths(D, s, 1);
            double expected = s.Rivals.Where(r => r.Products.Count > 0)
                               .Sum(r => r.LastMonthRevenue * r.Products.Count(x => Patents.UsesBlock(x.Design, block.Id)) / (double)r.Products.Count * 0.05);
            Near(expected, p.LastMonthIncome, "royalty income");
            Near(expected, s.Ledger.LastMonth.Lines.TryGetValue(Accounts.Royalties, out var v) ? v : 0, "booked");
        }

        [Fact]
        public void TakingOverARivalTakesItsPatents()
        {
            var s = Simulation.NewGame(D, new NewGameOptions { Seed = 1, EventRate = 0, StartYear = 1985, SeedWorld = true, StartAdjustments = false, TakeOverRivalId = "meridian" });
            Assert.Equal(Market.Player, Patents.Get(s, "core32").HolderId);
        }

        [Fact]
        public void PatentsSurviveSaveAndLoad()
        {
            var (s, _) = OnMeridiansCore();
            Assert.Null(Patents.TakeLicense(D, s, "core32p"));
            Simulation.AdvanceMonths(D, s, 1);
            var loaded = SaveGame.Deserialize(SaveGame.Serialize(s));
            Assert.Equal(s.Patents.Count, loaded.Patents.Count);
            Assert.NotNull(Patents.License(loaded, "core32p"));
            Assert.Equal(s.ChipRevenueTotal.Count, loaded.ChipRevenueTotal.Count);
        }
    }
}
