using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    public enum Difficulty { Easy, Normal, Hard, Brutal }

    /// <summary>What each difficulty changes. Normal is the game as calibrated.</summary>
    public static class Difficulties
    {
        public static double CashFactor(Difficulty d) => d switch { Difficulty.Easy => 1.6, Difficulty.Hard => 0.75, Difficulty.Brutal => 0.5, _ => 1 };
        /// <summary>Years added to how far rivals trail history on new processes (negative: they get there sooner).</summary>
        public static double RivalLagYears(Difficulty d) => d switch { Difficulty.Easy => 0.75, Difficulty.Hard => -0.5, Difficulty.Brutal => -1, _ => 0 };
        /// <summary>Rivals' prices against their usual (lower: they fight harder on price).</summary>
        public static double RivalPriceFactor(Difficulty d) => d switch { Difficulty.Easy => 1.06, Difficulty.Hard => 0.96, Difficulty.Brutal => 0.92, _ => 1 };
        /// <summary>Added to the interest rate on your loans.</summary>
        public static double InterestExtra(Difficulty d) => d switch { Difficulty.Easy => -0.01, Difficulty.Hard => 0.01, Difficulty.Brutal => 0.025, _ => 0 };
        public static double ScoreFactor(Difficulty d) => d switch { Difficulty.Easy => 0.7, Difficulty.Hard => 1.35, Difficulty.Brutal => 1.8, _ => 1 };
        public static string Describe(Difficulty d) => d switch
        {
            Difficulty.Easy => "More money, cheaper loans; rivals reach new processes later and price a little higher. Scores ×0.7.",
            Difficulty.Hard => "Less money, dearer loans; rivals reach new processes half a year sooner and price lower. Scores ×1.35.",
            Difficulty.Brutal => "Half the money, much dearer loans; rivals a year ahead of history and pricing hard. Scores ×1.8.",
            _ => "The industry as it was.",
        };
    }

    /// <summary>What your company has achieved, kept as the game runs and judged at the end.</summary>
    public class LegacyStats
    {
        /// <summary>Best share of each market over a calendar year.</summary>
        public Dictionary<string, double> PeakShare = new Dictionary<string, double>();
        /// <summary>Processes you had working before any rival did.</summary>
        public List<string> FirstToNode = new List<string>();
        public List<string> NodesSeen = new List<string>();
        /// <summary>1970 dollars.</summary>
        public double PeakYearRevenueReal, PeakNetWorthReal;
        public double UnitsSold;
        public LegacyScore Final;
        /// <summary>The final year has been judged; play on doesn't judge it again.</summary>
        public bool Judged;
    }

    public class ScorePart
    {
        public string Part;
        public double Points;
        public string Detail;
    }

    public class LegacyScore
    {
        public List<ScorePart> Parts = new List<ScorePart>();
        public double Subtotal, Factor = 1, Total;
        public string Title;
        public int Year;
        public bool WentUnder;
    }

    /// <summary>
    /// The end of the game and its score: net worth, market leadership, processes reached first, patents, reputation,
    /// peak revenue and years in business, scaled by difficulty (a sandbox game has no score).
    /// </summary>
    public static class Legacy
    {
        public const int DefaultEndYear = 2026;
        static readonly (double min, string title)[] Titles =
        {
            (1100, "Silicon legend"), (800, "Market leader"), (600, "Industry heavyweight"), (400, "Respected chipmaker"), (200, "Contract fab"), (0, "Garage start-up"),
        };
        public static string TitleFor(double score) => Titles.First(t => score >= t.min).title;

        public static void Init(GameData d, GameState s) => s.Legacy.NodesSeen = new List<string>(s.NodesReady);

        public static void MonthEnd(GameData d, GameState s)
        {
            var L = s.Legacy;
            int month = s.MonthIndex;
            L.UnitsSold += s.MarketHistory.Where(r => r.Month == month).Sum(r => r.PlayerUnits);
            var year = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12)).ToList();
            if (year.Count == 12) L.PeakYearRevenueReal = Math.Max(L.PeakYearRevenueReal, year.Sum(m => m.Revenue) / s.Inflation);
            double worth = 0;
            try { worth = Stocks.NetWorth(d, s); } catch { /* an incomplete state: skip this month */ }
            if (worth > 0) L.PeakNetWorthReal = Math.Max(L.PeakNetWorthReal, worth / s.Inflation);

            // a calendar year's share of each market
            if (Calendar.MonthInYear(s.Tick) == 11)
                foreach (var g in s.MarketHistory.Where(r => r.Month > month - 12).GroupBy(r => r.SegmentId))
                {
                    double demand = g.Sum(r => r.Demand);
                    if (demand <= 0) continue;
                    double share = g.Sum(r => r.PlayerUnits) / demand;
                    if (share > L.PeakShare.GetValueOrDefault(g.Key)) L.PeakShare[g.Key] = share;
                }

            // processes you got working before any rival (a save from before legacy scoring starts counting now)
            if (L.NodesSeen.Count == 0) L.NodesSeen.AddRange(s.NodesReady);
            foreach (var id in s.NodesReady.Where(id => !L.NodesSeen.Contains(id)).ToList())
            {
                L.NodesSeen.Add(id);
                if (!s.Rivals.Any(r => r.NodesReady.Contains(id)))
                {
                    L.FirstToNode.Add(id);
                    s.Log($"You're first in the industry with {d.Node(id)?.Name}.", 1);
                }
            }

            if (s.EndYear > 0 && !L.Judged && s.Year > s.EndYear)
            {
                Judge(d, s, wentUnder: false);
                s.Finished = true;
                s.Log(s.Sandbox ? $"{s.EndYear} is over. A sandbox game has no score: play on as long as you like."
                                : $"{s.EndYear} is over: {s.CompanyName} is judged a {L.Final.Title.ToLowerInvariant()}, with a legacy of {L.Final.Total:N0} points. You can play on.", 1, NewsKinds.Scenario);
            }
        }

        /// <summary>Works out the score now (at the final year, or when the company goes under).</summary>
        public static LegacyScore Judge(GameData d, GameState s, bool wentUnder)
        {
            var sc = Score(d, s, wentUnder);
            s.Legacy.Final = sc;
            s.Legacy.Judged = true;
            return sc;
        }

        public static LegacyScore Score(GameData d, GameState s, bool wentUnder = false)
        {
            var L = s.Legacy;
            var sc = new LegacyScore { Year = s.Year, WentUnder = wentUnder };
            double worth = Math.Max(L.PeakNetWorthReal, 0);
            try { worth = Math.Max(worth, Stocks.NetWorth(d, s) / s.Inflation); } catch { }
            void Add(string part, double points, string detail) { if (points > 0) sc.Parts.Add(new ScorePart { Part = part, Points = Math.Round(points), Detail = detail }); }
            Add("Net worth", 100 * Math.Log10(1 + worth / 1e6), $"peak {Format.Big(worth)} in 1970 dollars");
            var led = L.PeakShare.Where(kv => kv.Value >= 0.05).ToList();
            Add("Market leadership", Math.Min(1000, led.Sum(kv => 100 * kv.Value)),
                led.Count == 0 ? "no market above 5%" : string.Join(", ", led.OrderByDescending(kv => kv.Value).Take(4).Select(kv => $"{d.Segment(kv.Key)?.Name ?? kv.Key} {kv.Value:P0}")));
            Add("First to a process", 40 * L.FirstToNode.Count, string.Join(", ", L.FirstToNode.Select(id => d.Node(id)?.Name ?? id)));
            int patents = s.Patents.Count(p => p.HolderId == Market.Player);
            Add("Patents", Math.Min(300, 5 * patents), $"{patents} held");
            Add("Reputation", 200 * Math.Max(0, s.Rep), GameState.RepWord(s.Rep));
            Add("Peak revenue", 50 * Math.Log10(1 + L.PeakYearRevenueReal / 1e6), $"{Format.Big(L.PeakYearRevenueReal)} a year in 1970 dollars");
            double years = (s.Tick - s.StartTick) / (double)Calendar.WeeksPerYear;
            Add("Years in business", 5 * years, $"{years:0} years");
            sc.Subtotal = sc.Parts.Sum(p => p.Points);
            sc.Factor = s.Sandbox ? 0 : Difficulties.ScoreFactor(s.Difficulty) * (wentUnder ? 0.5 : 1);
            sc.Total = Math.Round(sc.Subtotal * sc.Factor);
            sc.Title = s.Sandbox ? "Sandbox" : wentUnder ? "Gone but not forgotten" : TitleFor(sc.Total);
            return sc;
        }
    }

    /// <summary>A short guided start: each step is ticked off when you've done it, and the next hint appears.</summary>
    public static class Tutorial
    {
        public sealed class Step
        {
            public string Title, Hint;
            public Func<GameData, GameState, bool> Done;
        }

        public static readonly Step[] Steps =
        {
            new Step { Title = "Design a chip", Hint = "Open the Design tab, let the design house plan a chip for a market (embedded controllers are the easiest start), name it and start the design.",
                       Done = (d, s) => s.Designs.Any(c => c.Stage != DesignStage.Draft && c.Stage != DesignStage.Cancelled) },
            new Step { Title = "Get wafers", Hint = "On the Fabs tab, build a fab on your process (or, fabless, rent wafers from a foundry on the Foundry tab). It takes a year or so to build.",
                       Done = (d, s) => s.Fabs.Any(f => f.Stage != FabStage.Closed) },
            new Step { Title = "Release your chip", Hint = "When first silicon comes back, the Design tab shows its bugs. Step it until it's clean enough, then release it.",
                       Done = (d, s) => s.Designs.Any(c => c.Stage == DesignStage.Released) },
            new Step { Title = "Sell it", Hint = "List the chip with distributors on the Market tab at a price near the going rate, and give it wafer starts on the Fabs tab.",
                       Done = (d, s) => s.Listings.Any(l => l.Price > 0) },
            new Step { Title = "Win a customer", Hint = "Customers ask for bids on the Market tab. Bid with a chip that meets their need at a price they'll take.",
                       Done = (d, s) => s.Rfqs.Any(r => r.Bids.Any(b => b.BidderId == Market.Player)) || s.Contracts.Any(k => k.SupplierId == Market.Player) },
            new Step { Title = "Stay ahead", Hint = "Start research on the next process on the Research tab: every node makes chips smaller, faster and cheaper.",
                       Done = (d, s) => s.NodePrograms.Count > 0 },
            new Step { Title = "Make it through a year", Hint = "Watch cash on the Company tab: borrow before you run dry. You've learned the basics once a year has passed with chips selling.",
                       Done = (d, s) => s.Tick - s.StartTick >= Calendar.WeeksPerYear && s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 3)).Sum(m => m.Revenue) > 0 },
        };

        public static Step Current(GameState s) => s.Tutorial && s.TutorialStep < Steps.Length ? Steps[s.TutorialStep] : null;

        /// <summary>Ticks off finished steps (call every week).</summary>
        public static void Update(GameData d, GameState s)
        {
            if (!s.Tutorial) return;
            while (s.TutorialStep < Steps.Length && Steps[s.TutorialStep].Done(d, s))
            {
                var done = Steps[s.TutorialStep++];
                var next = Current(s);
                s.Log(next == null ? $"Tutorial done: {done.Title.ToLowerInvariant()}. You know the basics. Good luck." : $"Tutorial: {done.Title.ToLowerInvariant()}, done. Next: {next.Title.ToLowerInvariant()}. {next.Hint}", 1);
            }
            if (s.TutorialStep >= Steps.Length) s.Tutorial = false;
        }

        public static void Skip(GameState s) => s.Tutorial = false;
    }
}
