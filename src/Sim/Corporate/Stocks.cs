using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    public class PricePoint
    {
        public int Month;
        public double Price;
        public double Fair;
    }

    /// <summary>Your company's shares: private until you float it, then priced by the market every month.</summary>
    public class CompanyEquity
    {
        public bool Public;
        public double Shares = Stocks.StartShares;
        /// <summary>Shares you (the founder) own.</summary>
        public double YourShares = Stocks.StartShares;
        public double Price;
        /// <summary>How the market feels about you, around 1.</summary>
        public double Sentiment = 1;
        public int IpoMonth = -1;
        /// <summary>Share of each month's profit paid out as dividends.</summary>
        public double PayoutRatio;
        public double DividendsPaid;
        /// <summary>Your own money: dividends on your shares and what you've sold shares for.</summary>
        public double YourWealth;
        public int LastBidMonth = -999;
        public List<PricePoint> History = new List<PricePoint>();

        public double Stake => Shares > 0 ? YourShares / Shares : 0;
    }

    /// <summary>Shares you hold in a rival.</summary>
    public class Holding
    {
        public string RivalId;
        /// <summary>Share of the company, 0-1.</summary>
        public double Stake;
        public double Cost;
    }

    public class IpoQuote
    {
        public string Problem;
        public double Fraction;
        public double PricePerShare;
        public double NewShares;
        public double Proceeds;
        public double CompanyValue;
    }

    /// <summary>
    /// The stock market. Every company has a fair value (yours: cash less debt, fabs, stakes and twelve years' profit, lifted
    /// by growth; a rival's: its yearly revenue at 1.5×, or its capacity if more), and the market prices it at that times the
    /// mood of the market and its own sentiment. Float your company, issue or buy back shares, pay dividends, sell or buy your
    /// own stake; buy into rivals and take them over; a cheap public company with no controlling owner draws hostile bids.
    /// </summary>
    public static class Stocks
    {
        public const double StartShares = 10_000_000;
        public const double RivalShares = 10_000_000;
        public const double EarningsMultiple = 12;
        public const double RevenueMultiple = 1.5;
        public const int MinIpoMonths = 12;
        /// <summary>Yearly revenue you need before bankers will float you, 1970 dollars.</summary>
        public const double MinIpoRevenue = 5_000_000;
        public const double IpoDiscount = 0.1;
        public const double IpoFees = 0.07;
        public const double OfferingFees = 0.04;
        public const double TradeCost = 0.03;
        /// <summary>Most of a rival you can buy on the market; more needs a tender offer.</summary>
        public const double MaxOpenStake = 0.49;
        public const double TenderPremium = 0.35;
        public const double ControlPremium = 0.15;
        public const double BidPremium = 0.4;
        public const double BidChance = 0.12;
        /// <summary>Fighting off a bid costs this share of your market value.</summary>
        public const double DefenceCost = 0.03;

        static Rng MonthRng(GameState s, string what) => new Rng(WaferMap.Hash($"{s.Seed}|stocks|{what}|{s.MonthIndex}"));

        // ------------------------------------------------------------------ values

        static double AnnualProfit(GameState s)
        {
            var m = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12)).ToList();
            return m.Count == 0 ? 0 : m.Average(x => x.Profit) * 12;
        }

        /// <summary>Revenue growth over the last year against the year before (−50% to +100%).</summary>
        public static double Growth(GameState s)
        {
            var m = s.Ledger.Months;
            if (m.Count < 24) return 0;
            double now = m.Skip(m.Count - 12).Sum(x => x.Revenue), before = m.Skip(m.Count - 24).Take(12).Sum(x => x.Revenue);
            return before > 0 ? Math.Clamp(now / before - 1, -0.5, 1) : 0;
        }

        public static double HoldingsValue(GameState s) => s.Holdings.Sum(h => Rivals.Get(s, h.RivalId) is RivalState r ? h.Stake * MarketCap(s, r) : 0);

        /// <summary>What your company is fundamentally worth.</summary>
        public static double FairValue(GameData d, GameState s)
        {
            double assets = s.Cash - s.Debt + s.Fabs.Where(f => !f.External && f.Stage != FabStage.Closed).Sum(f => f.BookValue + f.CapexPaid + f.ExpandPaid)
                            + HoldingsValue(s) + s.Subsidiaries.Sum(x => Subsidiaries.StakeValue(s, x));
            double earnings = Math.Max(0, AnnualProfit(s)) * EarningsMultiple * (1 + 0.5 * Growth(s));
            return Math.Max(0, assets + earnings);
        }

        public static double MarketValue(GameData d, GameState s) => FairValue(d, s) * s.MarketMood * s.Equity.Sentiment;

        public static double SharePrice(GameData d, GameState s) => s.Equity.Shares > 0 ? MarketValue(d, s) / s.Equity.Shares : 0;

        /// <summary>A rival's fair value: a year's revenue at 1.5×, or what its capacity would cost to build, whichever is more.</summary>
        public static double RivalFair(GameState s, RivalState r)
        {
            double revenue = r.RevenueHistory.Count > 0 ? r.RevenueHistory.Average() * 12 : r.LastMonthRevenue * 12;
            double cost = r.Products.Count > 0 ? r.Products.Average(p => Rivals.Cost(s, p)) : 1;
            return Math.Max(r.Capacity * cost * 6, revenue * RevenueMultiple);
        }

        public static double MarketCap(GameState s, RivalState r) => RivalFair(s, r) * s.MarketMood * r.Sentiment;
        public static double RivalPrice(GameState s, RivalState r) => MarketCap(s, r) / RivalShares;
        public static Holding HoldingIn(GameState s, string rivalId) => s.Holdings.FirstOrDefault(h => h.RivalId == rivalId);

        /// <summary>Your net worth: your shares at the market price plus your own money.</summary>
        public static double NetWorth(GameData d, GameState s) => s.Equity.YourShares * SharePrice(d, s) + s.Equity.YourWealth;

        // ------------------------------------------------------------------ the month

        /// <summary>After the books close: the market's mood, every company's sentiment and price, your dividends, and hostile bids.</summary>
        public static void MonthEnd(GameData d, GameState s)
        {
            var rng = MonthRng(s, "mood");
            s.MarketMood = Math.Clamp(s.MarketMood + 0.15 * (1 - s.MarketMood) + rng.Normal(0, 0.03), 0.4, 1.8);
            var e = s.Equity;
            var last = s.Ledger.LastMonth;
            double surprise = last == null ? 0 : Math.Clamp(last.Profit / Math.Max(1, Math.Abs(AnnualProfit(s) / 12)) - 1, -1, 1);
            e.Sentiment = Math.Clamp(e.Sentiment + 0.2 * (1 - e.Sentiment) + 0.03 * surprise + rng.Normal(0, e.Public ? 0.05 : 0.02), 0.4, 2.0);
            e.Price = SharePrice(d, s);
            e.History.Add(new PricePoint { Month = s.MonthIndex, Price = e.Price, Fair = FairValue(d, s) / Math.Max(1, e.Shares) });
            if (e.History.Count > 360) e.History.RemoveAt(0);

            foreach (var r in s.Rivals)
            {
                r.RevenueHistory.Add(r.LastMonthRevenue);
                if (r.RevenueHistory.Count > 12) r.RevenueHistory.RemoveAt(0);
                var rr = MonthRng(s, r.Id);
                r.Sentiment = Math.Clamp(r.Sentiment + 0.2 * (1 - r.Sentiment) + rr.Normal(0, 0.05), 0.4, 2.0);
                r.SharePrice = RivalPrice(s, r);
            }
            s.Holdings.RemoveAll(h => Rivals.Get(s, h.RivalId) == null || h.Stake <= 1e-9);

            // dividends
            if (e.Public && e.PayoutRatio > 0 && last != null && last.Profit > 0)
            {
                double div = last.Profit * e.PayoutRatio;
                if (s.Cash > div * 2)
                {
                    s.Ledger.Cash -= div;   // a distribution to shareholders, not an expense
                    e.DividendsPaid += div;
                    e.YourWealth += div * e.Stake;
                }
            }

            // a cheap company nobody controls draws bids
            if (e.Public && e.Stake < 0.5 && s.EventRate > 0 && s.MonthIndex - e.LastBidMonth > 24
                && s.MarketMood * e.Sentiment < 0.85 && !s.Decisions.Any(x => x.Kind == EventKind.TakeoverBid)
                && MonthRng(s, "bid").Chance(Math.Min(1, BidChance * s.EventRate)))
                RaiseBid(d, s);
        }

        internal static void RaiseBid(GameData d, GameState s)
        {
            var bidder = s.Rivals.Where(r => !s.Subsidiaries.Any(x => x.Id == r.Id)).OrderByDescending(r => MarketCap(s, r)).FirstOrDefault();
            if (bidder == null) return;
            var e = s.Equity;
            double offer = MarketValue(d, s) * (1 + BidPremium);
            double perShare = offer / e.Shares;
            e.LastBidMonth = s.MonthIndex;
            var x = new Decision
            {
                Id = s.NewId("decision"),
                EventId = "takeover_bid",
                Kind = EventKind.TakeoverBid,
                Title = $"{bidder.Name} bids for {s.CompanyName}",
                Text = $"{bidder.Name} offers {Format.Money(perShare)} a share, {BidPremium:P0} over the market price, for the whole of {s.CompanyName}: {Format.Big(offer)}. " +
                       $"You own {e.Stake:P0}; the other shareholders like the price.",
                TargetId = bidder.Id,
                Cost = MarketValue(d, s) * DefenceCost,
                Value = perShare,
                RaisedTick = s.Tick,
                DeadlineTick = s.Tick + Events.DecisionWeeks,
                Default = 1,
            };
            x.Options.Add(new DecisionOption { Label = "Sell the company", Detail = $"Your {Format.Units(e.YourShares)} shares bring you {Format.Big(e.YourShares * perShare)}. The game ends." });
            x.Options.Add(new DecisionOption { Label = "Fight the bid", Detail = $"Bankers and lawyers cost {Format.Big(x.Cost)}; the board rejects the offer and the fight lifts the share price." });
            s.Decisions.Add(x);
            s.Log(x.Text, 3, NewsKinds.Decision);
        }

        /// <summary>Your answer to a takeover bid (see <see cref="Events.Choose"/>).</summary>
        public static void ResolveBid(GameData d, GameState s, Decision x, int option, string late)
        {
            string bidder = Rivals.Get(s, x.TargetId)?.Name ?? "The bidder";
            var e = s.Equity;
            if (option == 0)
            {
                double yours = e.YourShares * x.Value;
                e.YourWealth += yours;
                Legacy.Judge(d, s, wentUnder: false);   // sold, not failed: your fortune counts
                s.GameOver = true;
                s.EndText = $"You sold {s.CompanyName} to {bidder} in {Calendar.DateLabel(s.Tick)}. Your shares brought you {Format.Big(yours)}; your net worth is {Format.Big(e.YourWealth)}.";
                s.Log(s.EndText, 1);
                return;
            }
            s.Ledger.Book(Accounts.Legal, -x.Cost, Divisions.Corporate);
            e.Sentiment = Math.Min(2, e.Sentiment + 0.15);
            s.Log($"{late}{s.CompanyName}'s board rejects {bidder}'s bid. The fight costs {Format.Big(x.Cost)} and wakes the market up to what the company is worth.", 2);
        }

        // ------------------------------------------------------------------ your shares

        public static IpoQuote QuoteIpo(GameData d, GameState s, double fraction)
        {
            var e = s.Equity;
            var q = new IpoQuote { Fraction = fraction };
            if (e.Public) { q.Problem = $"{s.CompanyName} is already listed."; return q; }
            if (fraction < 0.1 - 1e-9 || fraction > 0.6 + 1e-9) { q.Problem = "Float between 10% and 60% of the company."; return q; }
            if (s.Ledger.Months.Count < MinIpoMonths) { q.Problem = $"Bankers want at least {MinIpoMonths} months of accounts ({s.Ledger.Months.Count} so far)."; return q; }
            double revenue = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12)).Sum(m => m.Revenue);
            if (revenue < MinIpoRevenue * s.Inflation) { q.Problem = $"Bankers want revenue of {Format.Big(MinIpoRevenue * s.Inflation)} a year first ({Format.Big(revenue)} over the last year)."; return q; }
            q.CompanyValue = MarketValue(d, s);
            q.PricePerShare = q.CompanyValue / e.Shares * (1 - IpoDiscount);
            q.NewShares = e.Shares * fraction / (1 - fraction);
            q.Proceeds = q.NewShares * q.PricePerShare * (1 - IpoFees);
            if (q.Proceeds <= 0) q.Problem = "Investors see no value in the company yet.";
            return q;
        }

        /// <summary>Floats the company: new shares (<paramref name="fraction"/> of it afterwards) sold to the public for cash.</summary>
        public static string Ipo(GameData d, GameState s, double fraction)
        {
            var q = QuoteIpo(d, s, fraction);
            if (q.Problem != null) return q.Problem;
            var e = s.Equity;
            s.Ledger.Cash += q.Proceeds;
            e.Shares += q.NewShares;
            e.Public = true;
            e.IpoMonth = s.MonthIndex;
            e.Price = SharePrice(d, s);
            s.Log($"{s.CompanyName} floats on the stock market: {Format.Units(q.NewShares)} new shares at {Format.Money(q.PricePerShare)} raise {Format.Big(q.Proceeds)}. You keep {e.Stake:P0}.", 1);
            return null;
        }

        /// <summary>Sells new shares (a share of those outstanding) to raise cash, at a small discount.</summary>
        public static string IssueShares(GameData d, GameState s, double fraction)
        {
            var e = s.Equity;
            if (!e.Public) return "Float the company first.";
            if (fraction <= 0 || fraction > 0.25) return "Issue up to a quarter more shares at a time.";
            double n = e.Shares * fraction, price = SharePrice(d, s) * 0.95;
            double cash = n * price * (1 - OfferingFees);
            s.Ledger.Cash += cash;
            e.Shares += n;
            e.Sentiment = Math.Max(0.4, e.Sentiment - 0.03);   // dilution
            s.Log($"You sell {Format.Units(n)} new shares for {Format.Big(cash)}. You now own {e.Stake:P0}.", 0);
            return null;
        }

        /// <summary>Buys back shares from the public (a share of those outstanding), at a small premium.</summary>
        public static string Buyback(GameData d, GameState s, double fraction)
        {
            var e = s.Equity;
            if (!e.Public) return "There are no public shares to buy back.";
            double n = Math.Min(e.Shares * fraction, e.Shares - e.YourShares);
            if (n <= 0) return "There are no shares left in public hands.";
            double cost = n * SharePrice(d, s) * (1 + TradeCost);
            if (cost > s.Cash) return $"That costs {Format.Big(cost)}; you have {Format.Big(Math.Max(0, s.Cash))}.";
            s.Ledger.Cash -= cost;
            e.Shares -= n;
            if (e.Shares - e.YourShares < 1) { e.Shares = e.YourShares; e.Public = false; s.Log($"{s.CompanyName} buys in its last public shares and is private again.", 0); }
            else s.Log($"{s.CompanyName} buys back {Format.Units(n)} shares for {Format.Big(cost)}. You now own {e.Stake:P0}.", 0);
            return null;
        }

        public static string SetPayout(GameState s, double ratio)
        {
            if (!s.Equity.Public) return "A private company pays you nothing extra: float it first.";
            if (ratio < 0 || ratio > 0.8) return "Pay out between 0% and 80% of profit.";
            s.Equity.PayoutRatio = ratio;
            return null;
        }

        /// <summary>Sells some of your own shares on the market (the money is yours, not the company's).</summary>
        public static string SellYourShares(GameData d, GameState s, double fraction)
        {
            var e = s.Equity;
            if (!e.Public) return "Float the company first: there's no market for your shares.";
            double n = e.YourShares * fraction;
            if (n <= 0) return "You have no shares to sell.";
            double cash = n * SharePrice(d, s) * (1 - TradeCost);
            e.YourShares -= n;
            e.YourWealth += cash;
            e.Sentiment = Math.Max(0.4, e.Sentiment - 0.02);   // the founder selling worries people
            s.Log($"You sell {Format.Units(n)} of your shares for {Format.Big(cash)}. You now own {e.Stake:P0}.", e.Stake < 0.5 ? 2 : 0);
            return null;
        }

        /// <summary>Buys shares back for yourself with your own money.</summary>
        public static string BuyYourShares(GameData d, GameState s, double fraction)
        {
            var e = s.Equity;
            if (!e.Public) return "There are no public shares.";
            double n = Math.Min(e.Shares * fraction, e.Shares - e.YourShares);
            if (n <= 0) return "You already own every share.";
            double cost = n * SharePrice(d, s) * (1 + TradeCost);
            if (cost > e.YourWealth) return $"That costs {Format.Big(cost)}; you have {Format.Big(e.YourWealth)} of your own.";
            e.YourWealth -= cost;
            e.YourShares += n;
            s.Log($"You buy {Format.Units(n)} shares for {Format.Big(cost)}. You now own {e.Stake:P0}.", 0);
            return null;
        }

        // ------------------------------------------------------------------ rivals

        static bool Buyable(GameState s, string rivalId, out RivalState r, out string problem)
        {
            r = Rivals.Get(s, rivalId);
            problem = null;
            if (r == null) problem = "That company isn't in business.";
            else if (s.Subsidiaries.Any(x => x.Id == rivalId)) problem = "That's your own subsidiary: deal in it on the Company tab.";
            return problem == null;
        }

        /// <summary>Buys <paramref name="share"/> of a rival on the market (up to 49% in all).</summary>
        public static string BuyRival(GameData d, GameState s, string rivalId, double share)
        {
            if (!Buyable(s, rivalId, out var r, out var problem)) return problem;
            var h = HoldingIn(s, rivalId);
            double have = h?.Stake ?? 0;
            if (share <= 0 || have + share > MaxOpenStake + 1e-9) return $"You can build up to {MaxOpenStake:P0} on the market; beyond that, make a tender offer.";
            double cost = share * MarketCap(s, r) * (1 + TradeCost + have);   // the more you hold, the dearer the rest
            if (cost > s.Cash) return $"That costs {Format.Big(cost)}; you have {Format.Big(Math.Max(0, s.Cash))}.";
            s.Ledger.Cash -= cost;
            if (h == null) s.Holdings.Add(h = new Holding { RivalId = rivalId });
            h.Stake += share;
            h.Cost += cost;
            r.Sentiment = Math.Min(2, r.Sentiment + share);   // a buyer in the market
            s.Log($"You buy {share:P0} of {r.Name} for {Format.Big(cost)}. You hold {h.Stake:P0}.", 0);
            return null;
        }

        public static string SellRival(GameData d, GameState s, string rivalId, double share)
        {
            var h = HoldingIn(s, rivalId);
            var r = Rivals.Get(s, rivalId);
            if (h == null || r == null) return "You hold no shares in it.";
            share = Math.Min(share, h.Stake);
            if (share <= 0) return "Choose how much to sell.";
            double cash = share * MarketCap(s, r) * (1 - TradeCost);
            double basis = h.Cost * share / h.Stake;
            s.Ledger.Cash += cash;
            s.Ledger.Accrue(Accounts.Investments, cash - basis, Divisions.Corporate);
            h.Cost -= basis;
            h.Stake -= share;
            if (h.Stake < 1e-9) s.Holdings.Remove(h);
            s.Log($"You sell {share:P0} of {r.Name} for {Format.Big(cash)}.", 0);
            return null;
        }

        /// <summary>What buying the rest of a rival costs: its market value plus a premium (smaller once you control it).</summary>
        public static double TenderCost(GameState s, RivalState r)
        {
            double have = HoldingIn(s, r.Id)?.Stake ?? 0;
            return (1 - have) * MarketCap(s, r) * (1 + (have >= 0.5 ? ControlPremium : TenderPremium));
        }

        /// <summary>Buys every share you don't own and folds the company into yours: its chips, fabs, contracts, customers, patents and engineers.</summary>
        public static string Tender(GameData d, GameState s, string rivalId)
        {
            if (!Buyable(s, rivalId, out var r, out var problem)) return problem;
            double cost = TenderCost(s, r);
            if (cost > s.Cash) return $"Buying {r.Name} costs {Format.Big(cost)}; you have {Format.Big(Math.Max(0, s.Cash))}. Borrow, issue shares or build a stake first.";
            var h = HoldingIn(s, rivalId);
            s.Ledger.Cash -= cost;
            string name = r.Name;
            string err = Scenarios.Absorb(d, s, rivalId, becomeIt: false);
            if (err != null) { s.Ledger.Cash += cost; return err; }
            s.Holdings.RemoveAll(x => x.RivalId == rivalId);
            s.Log($"You buy {name} for {Format.Big(cost + (h?.Cost ?? 0))} in all. It's part of {s.CompanyName} now.", 1);
            return null;
        }
    }
}
