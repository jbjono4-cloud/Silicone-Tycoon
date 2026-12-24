using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.SimRunner
{
    /// <summary>A balance finding: what, where and when, and how bad (0 note, 1 worth a look, 2 likely broken).</summary>
    sealed class Finding
    {
        public int Severity;
        public string Where;
        public string Text;
        public override string ToString() => $"[{(Severity >= 2 ? "BROKEN" : Severity == 1 ? "CHECK" : "note")}] {Where}: {Text}";
    }

    /// <summary>
    /// Writes one run's monthly records to CSV and watches them for signs of bad balance: markets nobody can supply,
    /// prices running away from the curve, needs too easy or too hard to meet, rivals stuck on old nodes or bleeding money.
    /// </summary>
    sealed class Recorder : IDisposable
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly GameData d;
        readonly GameState s;
        readonly Company company;
        readonly StreamWriter markets, companyCsv, rivals, news;
        int newsSeen;
        public readonly List<Finding> Findings = new List<Finding>();
        readonly HashSet<string> flagged = new HashSet<string>();

        // running counters for the checks
        readonly Dictionary<string, int> shortRun = new Dictionary<string, int>(), noOfferRun = new Dictionary<string, int>(),
                                          cheapRun = new Dictionary<string, int>(), dearRun = new Dictionary<string, int>(),
                                          idleRivalRun = new Dictionary<string, int>(), lossRun = new Dictionary<string, int>(),
                                          easyRun = new Dictionary<string, int>(), playerHeldRun = new Dictionary<string, int>();
        /// <summary>Per market: (year, best qualifying performance ÷ need, qualifying chips) at each quarter.</summary>
        public readonly Dictionary<string, List<(double year, double ratio, int offers)>> Headroom = new Dictionary<string, List<(double, double, int)>>();

        public Recorder(GameData d, GameState s, Company company, string folder)
        {
            this.d = d;
            this.s = s;
            this.company = company;
            Directory.CreateDirectory(folder);
            markets = new StreamWriter(Path.Combine(folder, "markets.csv"));
            companyCsv = new StreamWriter(Path.Combine(folder, "company.csv"));
            rivals = new StreamWriter(Path.Combine(folder, "rivals.csv"));
            news = new StreamWriter(Path.Combine(folder, "news.txt"));
            markets.WriteLine("month,segment,demand,open_demand,our_units,rival_units,shortage,price,curve_price,price_ratio,need,qualifying_chips,best_vs_need");
            companyCsv.WriteLine("month,cash,debt,revenue,costs,profit,reputation,net_worth,fabs,chips_released,newest_node,contracts");
            rivals.WriteLine("month,rival,revenue,costs,capacity,utilisation,best_node,node_year,products,share_price");
        }

        static string F(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "" : v.ToString("0.####", Inv);

        void Flag(int sev, string key, string where, string text)
        {
            if (!flagged.Add(key)) return;
            Findings.Add(new Finding { Severity = sev, Where = where, Text = $"{Calendar.DateLabel(s.Tick)}: {text}" });
        }

        static int Bump(Dictionary<string, int> run, string key, bool on) => run[key] = on ? run.GetValueOrDefault(key) + 1 : 0;

        /// <summary>Call at the first week of every month (the records for the month just ended are in).</summary>
        public void Month()
        {
            int month = s.MonthIndex - 1;
            string label = Calendar.DateLabel(s.Tick - 1);
            double year = s.YearF;
            bool quarter = month % 3 == 0;

            // ---- markets
            foreach (var rec in s.MarketHistory.Where(r => r.Month == month))
            {
                var seg = d.Segment(rec.SegmentId);
                if (seg == null) continue;
                double curve = Market.ExpectedPrice(seg, year);
                double ratio = curve > 0 ? rec.Price / curve : double.NaN;
                double need = seg.NeedAt(year);
                int offers = -1;
                double best = double.NaN;
                if (quarter)
                {
                    (offers, best) = Offers(seg, year);
                    if (!Headroom.TryGetValue(seg.Id, out var h)) Headroom[seg.Id] = h = new List<(double, double, int)>();
                    h.Add((year, seg.Metric == Metric.Memory || need <= 0 ? double.NaN : best / need, offers));
                }
                markets.WriteLine(string.Join(",", label, seg.Id, F(rec.Demand), F(rec.OpenDemand), F(rec.PlayerUnits), F(rec.RivalUnits), F(rec.Shortage),
                    F(rec.Price), F(curve), F(ratio), F(need), offers < 0 ? "" : offers.ToString(Inv), F(seg.Metric == Metric.Memory || need <= 0 ? double.NaN : best / need)));

                bool settled = year >= seg.From + 2;   // give every market two years to get going
                if (!settled) continue;
                if (Bump(shortRun, seg.Id, rec.Shortage > 0.5) == 12)
                    Flag(2, "short-" + seg.Id, seg.Name, "more than half of buyers have gone unserved for a year: no one makes enough qualifying chips.");
                if (quarter && Bump(noOfferRun, seg.Id, offers == 0) == 4)
                    Flag(2, "nooffer-" + seg.Id, seg.Name, "no chip on sale has qualified for a year (need too high, features too new, or power and pin limits too tight).");
                if (!double.IsNaN(ratio))
                {
                    if (Bump(cheapRun, seg.Id, ratio < 0.4) == 12) Flag(1, "cheap-" + seg.Id, seg.Name, $"prices have sat under 40% of the curve for a year ({ratio:P0} now).");
                    if (Bump(dearRun, seg.Id, ratio > 2.5) == 12) Flag(1, "dear-" + seg.Id, seg.Name, $"prices have sat above 2.5× the curve for a year ({ratio:P0} now).");
                }
                if (quarter && seg.Metric != Metric.Memory && need > 0 && !double.IsNaN(best)
                    && Bump(easyRun, seg.Id, best / need > 25) == 12)
                    Flag(1, "easy-" + seg.Id, seg.Name, $"the best chip on sale has beaten the need by over 25× for three years ({best / need:0}×): the need curve is low.");
                double total = rec.PlayerUnits + rec.RivalUnits;
                if (Bump(playerHeldRun, seg.Id, total > 0 && rec.PlayerUnits / total > 0.8) == 60)
                    Flag(1, "held-" + seg.Id, seg.Name, "the scripted company has held over 80% for five years: rivals aren't competing there.");
            }

            // ---- the company
            var last = s.Ledger.LastMonth;
            double worth = 0;
            try { worth = Stocks.NetWorth(d, s); } catch { worth = double.NaN; }
            var newest = d.Nodes.Where(n => s.NodeReady(n.Id)).OrderBy(n => n.FeatureNm).FirstOrDefault();
            companyCsv.WriteLine(string.Join(",", label, F(s.Cash), F(s.Ledger.Debt), F(last?.Revenue ?? 0), F(last?.Costs ?? 0), F(last?.Profit ?? 0), F(s.Rep), F(worth),
                s.Fabs.Count(f => f.Stage != FabStage.Closed).ToString(Inv), s.Designs.Count(c => c.Stage == DesignStage.Released).ToString(Inv), newest?.Id ?? "",
                s.Contracts.Count(k => k.SupplierId == Market.Player && k.Status == ContractStatus.Active).ToString(Inv)));

            // ---- rivals
            var dayNode = d.Nodes.Where(n => n.Year <= year).OrderBy(n => n.FeatureNm).First();
            foreach (var r in s.Rivals)
            {
                var node = Rivals.BestNode(d, r);
                rivals.WriteLine(string.Join(",", label, Csv(r.Name), F(r.LastMonthRevenue), F(r.LastMonthCost), F(r.Capacity), F(r.LastUtilisation), node?.Id ?? "",
                    node?.Year.ToString(Inv) ?? "", r.Products.Count.ToString(Inv), F(r.SharePrice)));
                var def = Rivals.Def(d, s, r.Id);
                bool started = def == null || year >= def.From + 3;
                if (!started) continue;
                if (Bump(idleRivalRun, r.Id, r.LastMonthRevenue <= 0) == 24)
                    Flag(1, "idle-" + r.Id, r.Name, "has sold nothing for two years.");
                if (Bump(lossRun, r.Id, r.LastMonthRevenue < r.LastMonthCost) == 36)
                    Flag(1, "loss-" + r.Id, r.Name, "has lost money every month for three years.");
                double lag = node == null ? 99 : dayNode.Year - node.Year;
                if (lag > (def?.NodeLagYears ?? 1) + 6)
                    Flag(1, "lag-" + r.Id, r.Name, $"is {lag:0} years behind the newest process ({node?.Name ?? "no fab"} against {dayNode.Name}).");
            }

            Flush();
        }

        static string Csv(string v) => v.Contains(',') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

        /// <summary>How many chips on sale (yours and the rivals') qualify in a market, and the best performance among them.</summary>
        (int count, double best) Offers(SegmentDef seg, double year)
        {
            int n = 0;
            double best = 0;
            IEnumerable<ChipDesign> chips = s.Rivals.SelectMany(r => r.Products.Where(p => p.SegmentId == seg.Id).Select(p => p.Design))
                .Concat(s.Designs.Where(c => c.Stage == DesignStage.Released && c.Stats != null && company.SegmentOf(c.Id) == seg.Id));
            foreach (var c in chips)
            {
                if (c?.Stats == null) continue;
                string bin = Binning.BinsFor(c)[0].Name;
                if (!Market.QualifiesIn(d, s, seg, c, bin, year)) continue;
                n++;
                best = Math.Max(best, Market.Perf(c, bin, seg.Metric));
            }
            return (n, best);
        }

        /// <summary>Call after every week: copies new headlines to news.txt.</summary>
        public void Week()
        {
            for (; newsSeen < s.News.Count; newsSeen++)
            {
                var n = s.News[newsSeen];
                if (n.Severity >= 1) news.WriteLine($"{Calendar.DateLabel(n.Tick)}  [{n.Severity}] {n.Text}");
            }
        }

        void Flush()
        {
            markets.Flush();
            companyCsv.Flush();
            rivals.Flush();
            news.Flush();
        }

        /// <summary>Checks over the whole run, once it ends.</summary>
        public void Finish(double secondsPerYear)
        {
            foreach (var (segId, h) in Headroom)
            {
                var seg = d.Segment(segId);
                var settled = h.Where(x => x.year >= seg.From + 2 && !double.IsNaN(x.ratio) && x.offers > 0).ToList();
                if (settled.Count == 0) continue;
                // the best chip only scrapes past the need: the curve is set too close to the frontier
                int tight = settled.Count(x => x.ratio < 1.15);
                if (tight > settled.Count / 2 && settled.Count >= 8)
                    Findings.Add(new Finding { Severity = 1, Where = seg.Name, Text = $"the best chip on sale beat the need by under 15% in {tight} of {settled.Count} quarters: the need curve sits close to the frontier." });
            }
            if (secondsPerYear > 60)
                Findings.Add(new Finding { Severity = 1, Where = "speed", Text = $"{secondsPerYear:0} s of real time per game year: the sim is slow (the design house planner is the usual cause)." });
            Flush();
        }

        public void Dispose()
        {
            markets.Dispose();
            companyCsv.Dispose();
            rivals.Dispose();
            news.Dispose();
        }
    }
}
