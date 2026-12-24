using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class DivisionsTests
    {
        static GameData D => TestData.Load();

        static void Near(double expected, double actual, string what = null) =>
            Assert.True(Math.Abs(expected - actual) <= 1e-6 * Math.Max(1, Math.Abs(expected)), $"{what}: expected {expected}, got {actual}");

        static ChipDesign Released(GameState s, ChipDesign c)
        {
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.True(c.Stats.Valid, c.Stats.FirstError);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            s.Designs.Add(c);
            return c;
        }

        static ChipDesign MemoryChip(GameState s, string seg = "dram16k", string node = "n5um")
        {
            var c = DesignLab.PlanForSpec(D, s, node, ChipSpec.ForSegment(D.Segment(seg), s.YearF), "M-" + s.NextId, out string why, ignoreNodeReady: true);
            Assert.True(c != null, why);
            return Released(s, c);
        }

        static ChipDesign LogicChip(GameState s, string node = "n5um")
        {
            var c = DesignLab.PlanForSegment(D, s, node, Metric.Control, "L-" + s.NextId, ignoreNodeReady: true, maxPowerW: D.Segment("embedded").MaxPowerW);
            Assert.NotNull(c);
            return Released(s, c);
        }

        /// <summary>A 1978 company with a 16K DRAM made in its own 5 µm fab, listed at the going price, with a contract and some stock.</summary>
        static (GameState s, ChipDesign chip, Fab fab, Contract k) MemoryBusiness(int months = 4)
        {
            var s = TestData.NewGame(year: 1978, cash: 50_000_000);
            var c = MemoryChip(s);
            var f = FabOps.Existing(D, s, "n5um", "us_ca", 2000, learningMonths: 24, ageMonths: 12);
            f.Allocations.Clear();
            Assert.Null(FabOps.SetAllocation(D, s, f, c.Id, 1500));
            string bin = Binning.BinsFor(c)[0].Name;
            Market.AddStock(s, c.Id, bin, 3e6);
            Assert.Null(Market.SetListing(s, c.Id, bin, Market.ExpectedPrice(D.Segment("dram16k"), s.YearF)));
            var k = new Contract
            {
                Id = "k-mem", CustomerId = D.Customers.First(x => x.SegmentId == "dram16k").Id, SupplierId = Market.Player, DesignId = c.Id, Bin = bin,
                BasePrice = Market.ExpectedPrice(D.Segment("dram16k"), s.YearF), StartMonth = s.MonthIndex, EndMonth = s.MonthIndex + 36, MaxMonthly = 50_000,
            };
            s.Contracts.Add(k);
            Simulation.AdvanceMonths(D, s, months);
            return (s, c, f, k);
        }

        [Fact]
        public void ChipsBelongToTheirDivision()
        {
            var s = TestData.NewGame(year: 1978);
            Assert.Equal(Divisions.Memory, Divisions.Of(D, MemoryChip(s)));
            Assert.Equal(Divisions.Logic, Divisions.Of(D, LogicChip(s)));
            Assert.Equal(Divisions.Memory, Divisions.OfSegment(D.Segment("dram4k")));
            Assert.Equal(Divisions.Logic, Divisions.OfSegment(D.Segment("home")));
        }

        [Fact]
        public void DivisionBooksAddUpToTheCompany()
        {
            var (s, _, _, _) = MemoryBusiness();
            Assert.NotEmpty(s.Ledger.Months);
            foreach (var m in s.Ledger.Months)
            {
                Assert.NotNull(m.Divisions);
                double sum = m.Divisions.Values.Sum(lines => lines.Values.Sum());
                Near(m.Profit, sum, "profit");
                foreach (var account in m.Lines.Keys)
                    Near(m.Lines[account], m.Divisions.Values.Sum(l => l.TryGetValue(account, out var v) ? v : 0), account);
            }
            var memory = Divisions.Results(s, Divisions.Memory);
            Assert.True(memory.Revenue > 0);
            Assert.Equal(0, Divisions.Results(s, Divisions.Logic).Revenue, 6);
            Assert.True(Divisions.Results(s, Divisions.Corporate).Costs > 0);   // head office at least
        }

        [Fact]
        public void FabCostsSplitByWhatTheFabMakes()
        {
            var s = TestData.NewGame(year: 1978);
            var mem = MemoryChip(s);
            var logic = LogicChip(s);
            var f = FabOps.Existing(D, s, "n5um", "us_ca", 2000, learningMonths: 24, ageMonths: 12);
            f.Allocations.Clear();
            Assert.Null(FabOps.SetAllocation(D, s, f, mem.Id, 1000));
            Assert.Null(FabOps.SetAllocation(D, s, f, logic.Id, 500));
            var shares = Divisions.FabShares(D, s, f).ToDictionary(x => x.div, x => x.share);
            Assert.Equal(1, shares.Values.Sum(), 9);
            Assert.Equal(0.75, shares[Divisions.Memory], 9);   // its half plus the idle quarter (memory is the main product)
            Assert.Equal(0.25, shares[Divisions.Logic], 9);
            Assert.Equal(Divisions.Memory, Divisions.Home(D, s, f));
        }

        [Fact]
        public void InvestorsWantSomeMonthsOfSalesFirst()
        {
            var (s, _, f, _) = MemoryBusiness(months: 1);
            var q = Subsidiaries.QuoteSpinOff(D, s, new[] { f.Id }, 0.51);
            Assert.NotNull(q.Problem);
            Assert.Contains("months", q.Problem);
        }

        [Fact]
        public void ASpinOffNeedsAFabThatMakesItsChips()
        {
            var (s, _, _, _) = MemoryBusiness();
            Assert.Contains("fab", Subsidiaries.QuoteSpinOff(D, s, new string[0], 0.51).Problem);
            var other = FabOps.Existing(D, s, "n10um", "us_ca", 500, learningMonths: 24, ageMonths: 12);
            Assert.Contains("none of your memory chips", Subsidiaries.QuoteSpinOff(D, s, new[] { other.Id }, 0.51).Problem);
        }

        [Fact]
        public void SpinningOffMovesTheMemoryBusiness()
        {
            var (s, chip, fab, k) = MemoryBusiness();
            var q = Subsidiaries.QuoteSpinOff(D, s, new[] { fab.Id }, 0.51);
            Assert.Null(q.Problem);
            Assert.True(q.Value > 0 && q.Capacity > 0);
            Near(q.Value * 0.49 * (1 - Subsidiaries.Fees), q.Proceeds);
            double cash = s.Cash;

            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.51, "Northgate Memory"));
            var sub = Assert.Single(s.Subsidiaries);
            Assert.Equal(0.51, sub.Stake, 9);
            Near(cash + q.Proceeds, s.Cash);
            var r = Rivals.Get(s, sub.Id);
            Assert.NotNull(r);
            Assert.Contains(r.Products, p => p.Design.Id == chip.Id);
            Assert.DoesNotContain(s.Designs, c => c.Id == chip.Id);
            Assert.Equal(sub.Id, k.SupplierId);
            Assert.Equal(FabStage.Closed, fab.Stage);
            Assert.Equal(sub.Id, fab.SpunOffTo);
            Assert.DoesNotContain(s.Listings, l => l.DesignId == chip.Id);
            Assert.DoesNotContain(s.Inventory, it => it.DesignId == chip.Id);
            Assert.Equal(Market.SupplierName(s, sub.Id), "Northgate Memory");
            Assert.Contains("already", Subsidiaries.QuoteSpinOff(D, s, new[] { fab.Id }, 0.51).Problem);
        }

        [Fact]
        public void TheSubsidiaryKeepsItsOwnBooks()
        {
            var (s, _, fab, k) = MemoryBusiness();
            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.6, "Northgate Memory"));
            var sub = s.Subsidiaries[0];
            double startCash = sub.Cash;
            double before = s.Ledger.Months.Count;
            Simulation.AdvanceMonths(D, s, 6);

            Assert.Equal(6, sub.History.Count);
            Assert.Contains(sub.History, m => m.Revenue > 0);
            Assert.True(k.Delivered > 0, "the subsidiary delivers the contract it took over");
            Near(startCash + sub.History.Sum(m => m.Profit - m.Dividend - m.Capex), sub.Cash, "cash");
            Near(sub.History.Sum(m => m.Dividend) * 0.6, sub.DividendsToYou, "dividends");
            double booked = s.Ledger.Months.Skip((int)before).Sum(m => m.Lines.TryGetValue(Accounts.Dividends, out var v) ? v : 0);
            Near(sub.DividendsToYou, booked, "booked dividends");
            foreach (var m in sub.History)
            {
                Assert.True(m.Running > 0 && m.Staff > 0);
                Near(m.Revenue - m.CostOfSales - m.Running - m.Staff - m.Overhead - m.Research - m.Interest, m.Profit, "profit");
                if (m.Profit <= 0) Assert.Equal(0, m.Dividend, 9);
            }
        }

        [Fact]
        public void YouPromiseNotToCompeteInMemory()
        {
            var (s, _, fab, _) = MemoryBusiness();
            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.51, "Northgate Memory"));
            var mem = MemoryChip(s, "dram4k");
            string err = Market.SetListing(s, mem.Id, Binning.BinsFor(mem)[0].Name, 3);
            Assert.NotNull(err);
            Assert.Contains("not to compete", err);
            var logic = LogicChip(s);
            Assert.Null(Market.SetListing(s, logic.Id, Binning.BinsFor(logic)[0].Name, 5));

            s.Subsidiaries[0].NonCompeteUntilMonth = s.MonthIndex - 1;   // five years on
            Assert.Null(Market.SetListing(s, mem.Id, Binning.BinsFor(mem)[0].Name, 3));
        }

        [Fact]
        public void YouCanSellAndBuyYourStake()
        {
            var (s, _, fab, _) = MemoryBusiness();
            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.51, "Northgate Memory"));
            var sub = s.Subsidiaries[0];
            Assert.Null(Subsidiaries.SetPayout(s, sub.Id, 0.8));

            double cash = s.Cash, price = Subsidiaries.SellPrice(s, sub, 0.1);
            Assert.Null(Subsidiaries.SellStake(s, sub.Id, 0.1));
            Assert.Equal(0.41, sub.Stake, 9);
            Near(cash + price, s.Cash);
            Assert.NotNull(Subsidiaries.SetPayout(s, sub.Id, 0.2));   // no longer in control
            Assert.NotNull(Subsidiaries.SellStake(s, sub.Id, 0.5));   // more than you own

            cash = s.Cash;
            price = Subsidiaries.BuyPrice(s, sub, 0.2);
            Assert.True(price > Subsidiaries.SellPrice(s, sub, 0.2));
            Assert.Null(Subsidiaries.BuyStake(s, sub.Id, 0.2));
            Assert.Equal(0.61, sub.Stake, 9);
            Near(cash - price, s.Cash);
            Assert.NotNull(Subsidiaries.BuyStake(s, sub.Id, 0.5));    // only 39% is out there
        }

        [Fact]
        public void AControlledSubsidiaryCanBeMergedBack()
        {
            var (s, chip, fab, _) = MemoryBusiness();
            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.6, "Northgate Memory"));
            var sub = s.Subsidiaries[0];
            Simulation.AdvanceMonths(D, s, 2);
            double cost = Subsidiaries.MergeCost(s, sub);
            Assert.True(cost > 0);
            Assert.Null(Subsidiaries.MergeBack(D, s, sub.Id));
            Assert.True(sub.Merged);
            Assert.Null(Rivals.Get(s, sub.Id));
            Assert.Null(Subsidiaries.For(s, Divisions.Memory));
            Assert.Contains(s.Designs, c => c.Name == chip.Name && c.Stage == DesignStage.Released);
            Assert.Contains(s.Fabs, f => f.Producing && f.Allocations.Any());
            var mem = MemoryChip(s, "dram4k");
            Assert.Null(Market.SetListing(s, mem.Id, Binning.BinsFor(mem)[0].Name, 3));   // the promise ended with it
            Simulation.AdvanceMonths(D, s, 1);
        }

        [Fact]
        public void ASubsidiaryOverItsCreditLineGoesUnder()
        {
            var (s, _, fab, k) = MemoryBusiness();
            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.51, "Northgate Memory"));
            var sub = s.Subsidiaries[0];
            sub.Cash = -1e12;
            Simulation.AdvanceMonths(D, s, Subsidiaries.DistressLimit);
            Assert.True(sub.Failed);
            Assert.Equal(0, sub.Stake, 9);
            Assert.Null(Rivals.Get(s, sub.Id));
            Assert.NotEqual(ContractStatus.Active, k.Status);
            Simulation.AdvanceMonths(D, s, 2);   // the world carries on without it
        }

        [Fact]
        public void SubsidiariesSurviveSaveAndLoad()
        {
            var (s, chip, fab, _) = MemoryBusiness();
            Assert.Null(Subsidiaries.SpinOff(D, s, new[] { fab.Id }, 0.51, "Northgate Memory"));
            Simulation.AdvanceMonths(D, s, 2);
            var loaded = SaveGame.Deserialize(SaveGame.Serialize(s));
            var sub = Assert.Single(loaded.Subsidiaries);
            Assert.Equal(0.51, sub.Stake, 9);
            Assert.Contains("dram16k", sub.Def.Segments);
            Assert.NotNull(Rivals.Get(loaded, sub.Id));
            Assert.NotNull(loaded.Ledger.LastMonth.Divisions);
            Simulation.AdvanceMonths(D, loaded, 2);
            Assert.Equal(4, sub.History.Count);
        }
    }
}
