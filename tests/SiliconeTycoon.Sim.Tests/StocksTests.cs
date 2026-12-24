using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class StocksTests
    {
        static GameData D => TestData.Load();

        static void Near(double expected, double actual, string what = null) =>
            Assert.True(Math.Abs(expected - actual) <= 1e-6 * Math.Max(1, Math.Abs(expected)), $"{what}: expected {expected}, got {actual}");

        /// <summary>A 1980 company with a year of accounts behind it: $2M a month in sales and $300k profit (1970 dollars).</summary>
        static GameState Trading(int year = 1980)
        {
            var s = TestData.NewGame(year: year, cash: 20_000_000);
            for (int i = 0; i < 12; i++)
                s.Ledger.Months.Add(new MonthReport { Month = s.MonthIndex - 12 + i, Revenue = 2e6 * s.Inflation, Profit = 3e5 * s.Inflation, Costs = 1.7e6 * s.Inflation });
            return s;
        }

        [Fact]
        public void ACompanyStartsPrivateAndNeedsAHistoryToFloat()
        {
            var s = TestData.NewGame(year: 1980);
            Assert.False(s.Equity.Public);
            Assert.Equal(1, s.Equity.Stake, 9);
            Assert.Contains("months", Stocks.QuoteIpo(D, s, 0.3).Problem);
        }

        [Fact]
        public void FloatingRaisesCashAndDilutesYou()
        {
            var s = Trading();
            var q = Stocks.QuoteIpo(D, s, 0.3);
            Assert.Null(q.Problem);
            Assert.True(q.Proceeds > 0);
            double cash = s.Cash;
            Assert.Null(Stocks.Ipo(D, s, 0.3));
            Assert.True(s.Equity.Public);
            Near(cash + q.Proceeds, s.Cash, "cash");
            Assert.Equal(0.7, s.Equity.Stake, 9);
            Assert.NotNull(Stocks.Ipo(D, s, 0.3));   // once only
        }

        [Fact]
        public void TheMarketPricesYouEveryMonth()
        {
            var s = Trading();
            Assert.Null(Stocks.Ipo(D, s, 0.3));
            Simulation.AdvanceMonths(D, s, 3);
            Assert.True(s.Equity.History.Count >= 3);
            Assert.True(s.Equity.Price > 0);
            Assert.All(s.Rivals, r => Assert.True(r.SharePrice > 0, r.Name));
        }

        [Fact]
        public void BuybacksOfferingsAndYourOwnSharesMoveYourStake()
        {
            var s = Trading();
            Assert.Null(Stocks.Ipo(D, s, 0.3));
            double stake = s.Equity.Stake;
            Assert.Null(Stocks.Buyback(D, s, 0.05));
            Assert.True(s.Equity.Stake > stake);
            stake = s.Equity.Stake;
            Assert.Null(Stocks.IssueShares(D, s, 0.1));
            Assert.True(s.Equity.Stake < stake);
            stake = s.Equity.Stake;
            Assert.Null(Stocks.SellYourShares(D, s, 0.1));
            Assert.True(s.Equity.Stake < stake);
            Assert.True(s.Equity.YourWealth > 0);
            double wealth = s.Equity.YourWealth;
            Assert.Null(Stocks.BuyYourShares(D, s, 0.001));
            Assert.True(s.Equity.YourWealth < wealth);
        }

        [Fact]
        public void DividendsGoToShareholders()
        {
            var s = Trading();
            Assert.NotNull(Stocks.SetPayout(s, 0.3));   // private
            Assert.Null(Stocks.Ipo(D, s, 0.3));
            Assert.Null(Stocks.SetPayout(s, 0.3));
            double cash = s.Cash, profit = s.Ledger.LastMonth.Profit;
            Stocks.MonthEnd(D, s);
            Near(profit * 0.3, s.Equity.DividendsPaid, "dividend");
            Near(cash - profit * 0.3, s.Cash, "cash");
            Near(profit * 0.3 * s.Equity.Stake, s.Equity.YourWealth, "your share");
        }

        [Fact]
        public void YouCanBuyIntoARivalAndThenBuyIt()
        {
            var s = Simulation.NewGame(D, new NewGameOptions { Seed = 4, EventRate = 0, StartYear = 1985, SeedWorld = true, StartingCash = 2_000_000_000 });
            Simulation.AdvanceMonths(D, s, 2);
            var r = s.Rivals.OrderBy(x => Stocks.MarketCap(s, x)).First(x => x.Products.Count > 0);
            string id = r.Id;
            int chips = r.Products.Count, mine = s.Designs.Count;
            double cash = s.Cash;
            Assert.Null(Stocks.BuyRival(D, s, id, 0.1));
            Assert.True(s.Cash < cash);
            Assert.Equal(0.1, Stocks.HoldingIn(s, id).Stake, 9);
            Assert.NotNull(Stocks.BuyRival(D, s, id, 0.45));   // past 49% needs a tender
            Assert.Null(Stocks.Tender(D, s, id));
            Assert.Null(Rivals.Get(s, id));
            Assert.Contains(id, s.RemovedRivals);
            Assert.Equal(mine + chips, s.Designs.Count);
            Assert.Null(Stocks.HoldingIn(s, id));
            Assert.Contains(s.DesignTeams, t => t.Name.Contains(r.Name));
            Simulation.AdvanceMonths(D, s, 2);
            Assert.Null(Rivals.Get(s, id));
        }

        [Fact]
        public void ACheapCompanyNobodyControlsDrawsBids()
        {
            var s = Trading();
            Assert.Null(Stocks.Ipo(D, s, 0.6));
            Assert.True(s.Equity.Stake < 0.5);
            Stocks.RaiseBid(D, s);
            var x = s.Decisions.Single(q => q.Kind == EventKind.TakeoverBid);
            double cash = s.Cash;
            Assert.Null(Events.Choose(D, s, x.Id, 1));   // fight
            Assert.False(s.GameOver);
            Assert.Equal(cash - x.Cost, s.Cash, 2);

            var t = Trading();
            Assert.Null(Stocks.Ipo(D, t, 0.6));
            Stocks.RaiseBid(D, t);
            var y = t.Decisions.Single(q => q.Kind == EventKind.TakeoverBid);
            Assert.Null(Events.Choose(D, t, y.Id, 0));   // sell
            Assert.True(t.GameOver);
            Near(t.Equity.YourShares * y.Value, t.Equity.YourWealth, "proceeds");
        }

        [Fact]
        public void BlackMondayHitsSharePrices()
        {
            var s = Trading(1987);
            double mood = s.MarketMood;
            Assert.True(Events.Fire(D, s, D.Events.Single(e => e.Id == "stocks_1987"), null));
            Assert.Equal(mood * 0.72, s.MarketMood, 9);
        }

        [Fact]
        public void SharesSurviveSaveAndLoad()
        {
            var s = Trading();
            Assert.Null(Stocks.Ipo(D, s, 0.3));
            Simulation.AdvanceMonths(D, s, 1);
            var loaded = SaveGame.Deserialize(SaveGame.Serialize(s));
            Assert.True(loaded.Equity.Public);
            Assert.Equal(s.Equity.Shares, loaded.Equity.Shares, 3);
            Assert.Equal(s.Equity.History.Count, loaded.Equity.History.Count);
            Simulation.AdvanceMonths(D, loaded, 1);
        }
    }
}
