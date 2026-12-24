using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class MarketTests
    {
        static GameData D => TestData.Load();

        /// <summary>A chip for a segment, marked released as if it had come through the design process.</summary>
        static ChipDesign ReleasedChip(GameState s, string nodeId, Metric metric, string name = "T")
        {
            double watts = D.Segments.First(x => x.Metric == metric).MaxPowerW;
            var c = DesignLab.PlanForSegment(D, s, nodeId, metric, name, maxPowerW: watts);
            Assert.NotNull(c);
            return Release(s, c);
        }

        static ChipDesign Release(GameState s, ChipDesign c)
        {
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c);
            Assert.True(c.Stats.Valid, c.Stats.FirstError);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            s.Designs.Add(c);
            return c;
        }

        [Fact]
        public void MarketDataLoads()
        {
            Assert.Equal(34, D.Segments.Count);   // embedded, home, consoles, display, cards, PCs, workstations, servers, phones, AI + 13 DRAM, 4 NOR, 5 NAND and 2 HBM
            Assert.True(D.Customers.Count >= 8);
            Assert.Equal(11, D.Rivals.Count);   // 2 logic, 3 memory, graphics, PC second source, RISC, mobile, Taiwanese fabless, Chinese
            Assert.Empty(D.Validate());
        }

        [Fact]
        public void NewGamesSetUpCustomersAndRivals()
        {
            var s = TestData.NewGame();
            Assert.Equal(D.Customers.Count, s.Customers.Count);
            Assert.Equal(D.Rivals.Count(r => r.From <= s.Year), s.Rivals.Count);   // later entrants arrive in their year
            Assert.All(s.Rivals, r => Assert.Contains("n10um", r.NodesReady));
        }

        [Fact]
        public void FinishedLotsGoToTheWarehouse()
        {
            var s = TestData.NewGame();
            var c = Release(s, DesignLab.Starter(D, "T", "n10um", "dip16p", "core4", "memif", "io16"));
            var lot = new WaferLot { Done = true, DesignId = c.Id, GrossDies = 120, Bins = new Dictionary<string, int> { { "Standard", 100 }, { Binning.Scrap, 20 } } };
            var f = new Fab { Id = "f1", Name = "F", NodeId = "n10um" };
            f.Lots.Add(lot);
            s.Fabs.Add(f);
            Market.ReceiveLots(s);
            Assert.Equal(100, Market.Stock(s, c.Id, "Standard"), 6);
            Assert.True(lot.Delivered);
        }

        static double SellOneMonth(double priceFactor)
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Market.AddStock(s, c.Id, "Standard", 1e8);
            double price = Market.ExpectedPrice(D.Segment("embedded"), s.YearF) * priceFactor;
            Assert.Null(Market.SetListing(s, c.Id, "Standard", price));
            Simulation.AdvanceMonths(D, s, 1);
            return s.MarketHistory.Where(r => r.SegmentId == "embedded").Sum(r => r.PlayerUnits);
        }

        [Fact]
        public void ListedChipsSellInTheOpenMarket()
        {
            Assert.True(SellOneMonth(1.0) > 0);
        }

        [Fact]
        public void HigherPricesSellLess()
        {
            Assert.True(SellOneMonth(3.0) < SellOneMonth(1.0) * 0.5);
        }

        [Fact]
        public void ScarceChipsFetchMore()
        {
            var s = TestData.NewGame(year: 1975);
            foreach (var r in s.Rivals) { r.Products.Clear(); r.Capacity = 0; }
            var seg = D.Segment("embedded");
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Market.AddStock(s, c.Id, "Standard", 1000);   // far less than distributors want
            Market.SetListing(s, c.Id, "Standard", Market.ExpectedPrice(seg, s.YearF) * 1.6);
            Simulation.AdvanceMonths(D, s, 1);
            Assert.True(Market.LastShortage(s, "embedded") > 0.9);
            Assert.True(Market.MarketPrice(s, seg, s.YearF) > Market.ExpectedPrice(seg, s.YearF) * 1.8);
            Assert.Equal(0, Market.Stock(s, c.Id, "Standard"), 6);   // sold out even at 1.6x

            var plenty = TestData.NewGame(year: 1975);
            var c2 = ReleasedChip(plenty, "n6um", Metric.Control);
            Market.AddStock(plenty, c2.Id, "Standard", 1e9);
            Market.SetListing(plenty, c2.Id, "Standard", 1);
            Simulation.AdvanceMonths(D, plenty, 1);
            Assert.Equal(0, Market.LastShortage(plenty, "embedded"), 6);
        }

        [Fact]
        public void DistributorsWontStockWeakChips()
        {
            var s = TestData.NewGame(year: 1984);
            var c = Release(s, DesignLab.Starter(D, "Old", "n10um", "dip16p", "core4", "memif", "io16"));
            Market.AddStock(s, c.Id, "Standard", 1e6);
            Market.SetListing(s, c.Id, "Standard", 1);
            Simulation.AdvanceMonths(D, s, 1);
            Assert.Equal(1e6, Market.Stock(s, c.Id, "Standard"), 6);
        }

        [Fact]
        public void BidsMustMeetTheRequest()
        {
            var s = TestData.NewGame(year: 1984);
            var weak = Release(s, DesignLab.Starter(D, "Old", "n10um", "dip16p", "core4", "memif", "io16"));
            var rfq = new Rfq { Id = "r1", CustomerId = "brightline", SegmentId = "embedded", MinMetric = 2, MaxPowerW = 1, MaxPrice = 10, ExpectedPrice = 7 };
            s.Rfqs.Add(rfq);
            Assert.Contains("needs", Market.SubmitBid(D, s, "r1", weak.Id, "Standard", 5));
            Assert.Contains("won't pay", Market.SubmitBid(D, s, "r1", weak.Id, "Standard", 50));
            Assert.Contains("closed", Market.SubmitBid(D, s, "nope", weak.Id, "Standard", 5));
        }

        [Fact]
        public void WinningABidCreatesAContract()
        {
            var s = TestData.NewGame(year: 1975);
            for (int i = 0; i < 40 && !s.Rfqs.Any(r => r.SegmentId == "embedded"); i++) Simulation.AdvanceMonths(D, s, 1);
            var rfq = s.Rfqs.First(r => r.SegmentId == "embedded");
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Assert.Null(Market.SubmitBid(D, s, rfq.Id, c.Id, "Standard", rfq.ExpectedPrice * 0.05));   // far below anyone's cost: wins regardless of rivals
            for (int i = 0; i < 6 && s.Rfqs.Contains(rfq); i++) Simulation.AdvanceMonths(D, s, 1);
            Assert.DoesNotContain(rfq, s.Rfqs);
            var k = Assert.Single(s.Contracts, x => x.CustomerId == rfq.CustomerId && x.SupplierId == Market.Player);
            Assert.Equal(rfq.StartMonth, k.StartMonth);
            Assert.Equal(Market.Player, Market.CustomerOf(s, rfq.CustomerId).SupplierId);
            Assert.True(s.Rep > 0);
        }

        static Contract AddContract(GameState s, ChipDesign c, string bin)
        {
            var k = new Contract
            {
                Id = "k1", CustomerId = "brightline", SupplierId = Market.Player, DesignId = c.Id, Bin = bin,
                BasePrice = 5, StartMonth = s.MonthIndex, EndMonth = s.MonthIndex + 12,
            };
            s.Contracts.Add(k);
            return k;
        }

        [Fact]
        public void ContractsDeliverAndPenaliseShortfalls()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            var k = AddContract(s, c, "Standard");
            Market.AddStock(s, c.Id, "Standard", 1e8);

            Simulation.AdvanceMonths(D, s, 1);
            Assert.True(k.LastMonthOrdered > 0);
            Assert.Equal(k.LastMonthOrdered, k.LastMonthDelivered, 6);
            Assert.False(s.Ledger.LastMonth.Lines.ContainsKey(Accounts.Penalties));
            Assert.True(s.Ledger.LastMonth.Lines[Accounts.Sales] > 0);

            s.Inventory.Clear();
            double rep = s.Rep;
            Simulation.AdvanceMonths(D, s, 1);
            Assert.True(s.Ledger.LastMonth.Lines[Accounts.Penalties] < 0);
            Assert.True(s.Rep < rep);
            Assert.Equal(1, k.ShortMonths);

            Simulation.AdvanceMonths(D, s, 2);
            Assert.Equal(ContractStatus.Cancelled, k.Status);
        }

        static Rfq TestRfq(GameState s, double units) => new Rfq
        {
            Id = "rq", CustomerId = "brightline", SegmentId = "embedded", OpenMonth = s.MonthIndex, CloseMonth = s.MonthIndex,
            StartMonth = s.MonthIndex + 1, LengthMonths = 12, MinMetric = 0.01, MaxPowerW = 5, MaxPrice = 100, ExpectedPrice = 10,
            EstimatedUnits = units,
        };

        [Fact]
        public void PartialBidsWinPartOfTheOrder()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            var rfq = TestRfq(s, 10000);
            s.Rfqs.Add(rfq);
            Assert.Contains("split", Market.SubmitBid(D, s, "rq", c.Id, "Standard", 1, 100));
            Assert.Null(Market.SubmitBid(D, s, "rq", c.Id, "Standard", 1, 3000));
            Simulation.AdvanceMonths(D, s, 1);
            var k = Assert.Single(s.Contracts, x => x.SupplierId == Market.Player);
            Assert.Equal(3000, k.MaxMonthly, 6);
            Assert.Equal(3000 / (10000 * Market.ContractUpside), k.VolumeShare, 6);
        }

        [Fact]
        public void SplitOrdersGoToTheNextBestBidder()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            var rfq = TestRfq(s, 10000);
            s.Rfqs.Add(rfq);
            Assert.Null(Market.SubmitBid(D, s, "rq", c.Id, "Standard", 1, 4000));
            rfq.Bids.Add(new Bid { BidderId = "meridian", DesignId = c.Id, Bin = "Standard", Price = 2 });   // a weaker bid with the same chip
            var product = new RivalProduct { Design = c, SegmentId = "embedded", ReleasedTick = s.Tick, CostReal = 0.1 };
            Rivals.Get(s, "meridian").Products.Add(product);
            Simulation.AdvanceMonths(D, s, 1);
            var mine = Assert.Single(s.Contracts, x => x.SupplierId == Market.Player);
            var theirs = Assert.Single(s.Contracts, x => x.SupplierId == "meridian" && x.CustomerId == "brightline");
            Assert.Equal(4000, mine.MaxMonthly, 6);
            Assert.Equal(10000 * Market.ContractUpside - 4000, theirs.MaxMonthly, 6);
            Assert.Equal(Market.Player, Market.CustomerOf(s, "brightline").SupplierId);
        }

        [Fact]
        public void SellingThroughDistributorsBuildsReputation()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Market.AddStock(s, c.Id, "Standard", 1e7);   // a year's worth; a huge pile would cost more to keep than the company has
            Market.SetListing(s, c.Id, "Standard", Market.ExpectedPrice(D.Segment("embedded"), s.YearF));
            Simulation.AdvanceMonths(D, s, 12);
            Assert.True(s.Rep >= Market.RepPerSellingMonth * 11);
        }

        [Fact]
        public void ContractsCapMonthlyOrders()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            var k = AddContract(s, c, "Standard");
            k.MaxMonthly = 1000;
            Market.AddStock(s, c.Id, "Standard", 1e8);
            Simulation.AdvanceMonths(D, s, 1);
            Assert.Equal(1000, k.LastMonthOrdered, 6);
            Assert.Equal(1000, k.LastMonthDelivered, 6);
        }

        [Fact]
        public void RivalsPriceAgainstTheGoingRateNotBareCost()
        {
            var s = TestData.NewGame();
            Simulation.AdvanceMonths(D, s, 4 * 12);
            var seg = D.Segment("embedded");
            var r = Rivals.Get(s, "meridian");
            var p = Rivals.OpenMarketOffer(D, s, r, seg);
            Assert.NotNull(p);
            double price = Rivals.Price(s, r, p, seg);
            Assert.True(price >= Rivals.Cost(s, p) * Rivals.MinMarkup - 1e-9);
            Assert.True(price >= Market.ExpectedPrice(seg, s.YearF) * r.BasePriceFactor * Rivals.PriceWarFloor - 1e-9);
        }

        [Fact]
        public void RivalCapacityStartsInProportionToDemand()
        {
            var s = TestData.NewGame();
            double embedded = D.Segment("embedded").DemandAt(s.YearF);
            var m = Rivals.Get(s, "meridian");
            Assert.InRange(m.Capacity, Rivals.MinCapacity, System.Math.Max(Rivals.MinCapacity, embedded));
        }

        [Fact]
        public void RivalsDontOutgrowTheirShareOfDemand()
        {
            var s = TestData.NewGame();
            Simulation.AdvanceMonths(D, s, 12 * 12);
            foreach (var r in s.Rivals)
            {
                var def = D.Rival(r.Id);
                double demand = def.Segments.Sum(id => D.Segment(id).DemandAt(s.YearF));
                Assert.True(r.Capacity <= def.MaxShare * demand * 1.25, $"{r.Name}: {r.Capacity:N0} vs demand {demand:N0}");
            }
        }

        [Fact]
        public void DownBinningFillsOrdersFromBetterBins()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            c.Bins = new List<BinDef>
            {
                new BinDef { Name = "Fast", MinCores = 1, MinClockMHz = c.Stats.ClockMHz },
                new BinDef { Name = "Slow", MinCores = 1, MinClockMHz = c.Stats.ClockMHz * 0.8 },
            };
            var k = AddContract(s, c, "Slow");
            Market.AddStock(s, c.Id, "Fast", 1e8);
            Simulation.AdvanceMonths(D, s, 1);
            Assert.True(k.LastMonthDelivered > 0);
            Assert.Equal(k.LastMonthOrdered, k.LastMonthDelivered, 6);
            Assert.True(Market.Stock(s, c.Id, "Fast") < 1e8);
        }

        [Fact]
        public void RivalsClimbTheNodeLadderAndLaunchChips()
        {
            var s = TestData.NewGame();
            Simulation.AdvanceMonths(D, s, 8 * 12);
            Assert.All(s.Rivals, r => Assert.NotEmpty(r.Products));
            Assert.True(Rivals.Get(s, "meridian").NodesReady.Count >= 4);
            Assert.All(s.Rivals, r => Assert.True(r.TotalRevenue > 0, $"{r.Name} sold nothing"));
            Assert.Contains(s.News, n => n.Text.Contains("launches the"));
        }

        [Fact]
        public void RivalsMustConvertAFabBeforeMakingChipsOnANewNode()
        {
            var s = TestData.NewGame(seed: 2);
            var m = Rivals.Get(s, "meridian");
            for (int i = 0; i < 60 && m.ConvertingNodeId == null; i++) Simulation.AdvanceMonths(D, s, 1);
            Assert.Equal("n8um", m.ConvertingNodeId);
            Assert.Contains("n8um", m.NodesReady);
            Assert.DoesNotContain("n8um", m.ProductionNodes);
            Assert.True(m.ConvertedYear - s.YearF > 0.5);
            Assert.Equal("n10um", Rivals.BestNode(D, m).Id);

            double due = m.ConvertedYear;
            while (s.YearF < due - 1.0 / 12) Simulation.AdvanceMonths(D, s, 1);
            Assert.DoesNotContain(m.Products, p => p.Design.NodeId == "n8um");
            Assert.True(m.Project == null || m.Project.Design.NodeId != "n8um");
            Simulation.AdvanceMonths(D, s, 2);
            Assert.Contains("n8um", m.ProductionNodes);
            Assert.Contains(s.News, n => n.Text.Contains("is converting a fab"));
        }

        [Fact]
        public void CustomersRunBidsEveryCycle()
        {
            var s = TestData.NewGame();
            Simulation.AdvanceMonths(D, s, 6 * 12);
            // every embedded customer active since the start has awarded at least one contract (to someone)
            foreach (var cust in D.Customers.Where(x => x.SegmentId == "embedded" && x.From <= 1972))
                Assert.True(Market.CustomerOf(s, cust.Id).ContractEndMonth > Calendar.MonthIndex(Calendar.TickOf(1971)), cust.Id);
            Assert.True(s.MarketHistory.Count > 0);
        }

        [Fact]
        public void SavesKeepTheMarketDeterministic()
        {
            var a = TestData.NewGame(seed: 5);
            Simulation.AdvanceMonths(D, a, 36);
            var b = SaveGame.Deserialize(SaveGame.Serialize(a));
            Simulation.AdvanceMonths(D, a, 36);
            Simulation.AdvanceMonths(D, b, 36);
            Assert.Equal(SaveGame.Serialize(a), SaveGame.Serialize(b));
        }

        [Fact]
        public void ListingsCanTrackTheMarketPrice()
        {
            var s = TestData.NewGame(year: 1975);
            foreach (var r in s.Rivals) { r.Products.Clear(); r.Capacity = 0; }
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Market.AddStock(s, c.Id, "Standard", 1000);
            Assert.NotNull(Market.TrackMarket(D, s, c.Id, "Standard", 1));   // not listed yet
            Assert.Null(Market.SetListing(s, c.Id, "Standard", 1));
            Assert.Null(Market.TrackMarket(D, s, c.Id, "Standard", 1));
            var l = s.Listings.Single();
            Assert.Equal(Math.Round(Market.GoingPrice(D, s, c, "Standard"), 2), l.Price, 6);
            Simulation.AdvanceMonths(D, s, 1);                               // sells out: chips are scarce
            Assert.True(Market.LastShortage(s, "embedded") > 0.5);
            Market.AddStock(s, c.Id, "Standard", 1000);
            Simulation.AdvanceMonths(D, s, 1);
            Assert.True(l.Price > Market.ExpectedPrice(D.Segment("embedded"), s.YearF) * 1.3, "the tracked price rises with the shortage");
            Assert.Null(Market.SetListing(s, c.Id, "Standard", 5));
            Assert.Equal(1, s.Listings.Single().Track);                      // repricing keeps tracking on
        }

        [Fact]
        public void TheAdvisorSpotsUnderpricedChipsThatSellOut()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Market.AddStock(s, c.Id, "Standard", 100);
            var item = Market.StockOf(s, c.Id, "Standard");
            item.SoldLastMonth = 20_000;
            item.MadeLastMonth = 20_000;
            double going = Market.GoingPrice(D, s, c, "Standard");
            Market.SetListing(s, c.Id, "Standard", going * 0.5);
            Assert.Contains(Advisor.Alerts(D, s), a => a.Text.Contains("sells out"));
            Market.SetListing(s, c.Id, "Standard", going);
            Assert.DoesNotContain(Advisor.Alerts(D, s), a => a.Text.Contains("sells out"));
        }

        [Fact]
        public void RivalsThatCantDeliverLoseTheContract()
        {
            var s = TestData.NewGame(year: 1975);
            var r = s.Rivals[0];
            var k = new Contract
            {
                Id = "k9", CustomerId = "brightline", SupplierId = r.Id, DesignId = "x", Bin = "Standard",
                BasePrice = 5, StartMonth = s.MonthIndex, EndMonth = s.MonthIndex + 24,
            };
            s.Contracts.Add(k);
            var cs = Market.CustomerOf(s, "brightline");
            cs.SupplierId = r.Id;
            cs.ContractId = k.Id;
            cs.NextRfqMonth = s.MonthIndex + 30;
            r.Capacity = 0;   // a fab problem: nothing to ship
            for (int i = 0; i < 4; i++)
            {
                r.Capacity = 0;
                Simulation.AdvanceMonths(D, s, 1);
            }
            Assert.Equal(ContractStatus.Cancelled, k.Status);
            Assert.NotEqual(r.Id, cs.SupplierId);
            Assert.True(cs.NextRfqMonth <= s.MonthIndex + 2 || s.Rfqs.Any(x => x.CustomerId == "brightline"));
        }

        [Fact]
        public void RivalsOnlyBidForWhatTheyCanMake()
        {
            var s = TestData.NewGame(year: 1975);
            var rfq = new Rfq
            {
                Id = "r1", CustomerId = "brightline", SegmentId = "embedded", OpenMonth = s.MonthIndex, CloseMonth = s.MonthIndex + 2,
                StartMonth = s.MonthIndex + 8, LengthMonths = 24, MinMetric = 0.01, MaxPowerW = 5, MaxPrice = 1000, ExpectedPrice = 10, EstimatedUnits = 1_000_000,
            };
            s.Rfqs.Add(rfq);
            Rivals.BidOnOpenRfqs(D, s);
            foreach (var b in rfq.Bids)
            {
                var r = Rivals.Get(s, b.BidderId);
                Assert.True(b.MaxUnits > 0 && b.MaxUnits <= r.Capacity * Rivals.BidHeadroom + 1);
            }
        }

        [Fact]
        public void OutputEstimatesFollowYourFabs()
        {
            var s = TestData.NewGame(year: 1975);
            var c = ReleasedChip(s, "n6um", Metric.Control);
            Assert.Equal(0, Market.EstimatedOutput(D, s, c));
            Assert.Null(FabOps.Build(D, s, null, "n6um", "us_ca", 1000));
            double planned = Market.EstimatedOutput(D, s, c);
            Assert.True(planned > 1000);
            var k = AddContract(s, c, "Standard");
            k.MaxMonthly = 1234;
            Assert.Equal(1234, Market.Committed(s, c.Id, s.MonthIndex), 6);
        }
    }
}
