using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    public class ScenarioFab
    {
        public string NodeId;
        public string LocationId;
        public int Capacity = 1000;
        public double LearningMonths = 12;
        public int AgeMonths = 12;
    }

    /// <summary>A chip the company already sells at the start: the design house's plan for the segment on the newest process it has.</summary>
    public class ScenarioChip
    {
        public string SegmentId;
        public string NodeId;
    }

    public enum GoalKind { Revenue, Share, FoundryRevenue, Cash, Survive }

    public class ScenarioGoal
    {
        public GoalKind Kind;
        /// <summary>Revenue, foundry revenue and cash: 1970 dollars (a year's worth for revenue). Share: 0-1 of the segment's demand over a year.</summary>
        public double Value;
        public string SegmentId;
    }

    /// <summary>An era start from scenarios.json: when, as what, with what, and what counts as winning by when.</summary>
    public class ScenarioDef
    {
        public string Id;
        public string Name;
        public string Text;
        public int Year = 1970;
        public int Month = 1;
        public StartType StartType = StartType.Integrated;
        /// <summary>A rival to take over instead of founding a company.</summary>
        public string TakeOver;
        /// <summary>1970 dollars.</summary>
        public double Cash = 6_000_000;
        public int Engineers = 6;
        public double Rep;
        public List<ScenarioFab> Fabs = new List<ScenarioFab>();
        public List<ScenarioChip> Chips = new List<ScenarioChip>();
        /// <summary>Instruction sets (or platforms) the company already licenses (no fee: it signed long ago). Its chips use the first.</summary>
        public List<string> Licenses = new List<string>();
        /// <summary>Goals are judged at the end of this year.</summary>
        public int EndYear;
        public List<ScenarioGoal> Goals = new List<ScenarioGoal>();
    }

    public class GoalProgress
    {
        public ScenarioGoal Goal;
        public string Text;
        public double Current;
        public double Target;
        public bool Met;
    }

    /// <summary>Era scenarios, taking over an existing company, and judging scenario goals.</summary>
    public static class Scenarios
    {
        /// <summary>Starts a scenario.</summary>
        public static GameState Start(GameData d, ScenarioDef sc, string companyName, ulong seed, double eventRate, Difficulty difficulty = Difficulty.Normal)
        {
            var o = new NewGameOptions
            {
                CompanyName = companyName,
                ScenarioId = sc.Id,
                Seed = seed,
                EventRate = eventRate,
                StartYear = sc.Year,
                StartMonth = sc.Month,
                Difficulty = difficulty,
                StartingCash = sc.Cash,
                StartingEngineers = Math.Max(1, sc.Engineers),
                StartType = sc.StartType,
                SeedWorld = true,
                StartAdjustments = false,
                TakeOverRivalId = sc.TakeOver,
            };
            var s = Simulation.NewGame(d, o);
            s.Scenario = sc;
            foreach (var id in sc.Licenses.Where(id => d.Isa(id) != null && Isas.License(s, id) == null))
                s.IsaLicenses.Add(new IsaLicense { IsaId = id, Month = s.MonthIndex, Royalty = d.Isa(id).Royalty });
            if (sc.TakeOver == null)
            {
                s.Rep = sc.Rep;
                foreach (var f in sc.Fabs)
                {
                    if (d.Node(f.NodeId) == null || d.Location(f.LocationId) == null) continue;
                    var fab = FabOps.Existing(d, s, f.NodeId, f.LocationId, f.Capacity, f.LearningMonths, f.AgeMonths);
                    fab.Allocations.Clear();
                }
                foreach (var ch in sc.Chips) GiveChip(d, s, ch);
            }
            s.Log($"{sc.Name}: {sc.Text}", 0, NewsKinds.Scenario);
            if (sc.Goals.Count > 0)
                s.Log($"Goals by the end of {sc.EndYear}: {string.Join("; ", sc.Goals.Select(g => Describe(d, g)))}.", 0, NewsKinds.Scenario);
            return s;
        }

        /// <summary>A released chip for a segment on the newest process the company has, made in its fab on that node if it has one, and listed at the market price.</summary>
        static void GiveChip(GameData d, GameState s, ScenarioChip ch)
        {
            var seg = d.Segment(ch.SegmentId);
            if (seg == null) return;
            string nodeId = ch.NodeId ?? s.Fabs.Where(f => !f.External).Select(f => d.Node(f.NodeId)).OrderBy(n => n.FeatureNm).FirstOrDefault()?.Id
                            ?? d.Nodes.Where(n => s.NodeReady(n.Id)).OrderBy(n => n.FeatureNm).FirstOrDefault()?.Id;
            if (nodeId == null) return;
            var c = DesignLab.PlanForSpec(d, s, nodeId, ChipSpec.ForSegment(seg, s.YearF), $"{Initials(s.CompanyName)}-{100 + s.Designs.Count + 1}", out _, ignoreNodeReady: true);
            if (c == null) return;
            c.Isa = s.IsaLicenses.Select(l => d.Isa(l.IsaId)).FirstOrDefault(x => x != null && !x.Platform)?.Id;
            c.Platform = s.IsaLicenses.Select(l => d.Isa(l.IsaId)).FirstOrDefault(x => x != null && x.Platform)?.Id;
            Release(d, s, c, s.Tick - Calendar.WeeksPerYear / 2);
            var fab = s.Fabs.FirstOrDefault(f => !f.External && f.NodeId == nodeId && f.Producing);
            if (fab != null)
            {
                int free = fab.Capacity - fab.PlannedStarts;
                int others = s.Designs.Count(x => x.Stage == DesignStage.Released && x.NodeId == nodeId) - 1;
                FabOps.SetAllocation(d, s, fab, c.Id, Math.Max(0, others == 0 ? free / 2 : free));
            }
        }

        static string Initials(string name) => new string(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpper(w[0])).Take(2).ToArray());

        static void Release(GameData d, GameState s, ChipDesign c, int releasedTick)
        {
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(d, s, c, ignoreNodeReady: true);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = releasedTick;
            s.Designs.Add(c);
            string bin = Binning.BinsFor(c)[0].Name;
            double going = Market.GoingPrice(d, s, c, bin);
            if (going > 0 && Foundry.FoundryBlock(s) == null)
            {
                Market.SetListing(s, c.Id, bin, Math.Round(going, 2));
                Market.TrackMarket(d, s, c.Id, bin, 1);
            }
        }

        // ------------------------------------------------------------------ taking over a rival

        static string LocationFor(GameData d, GameState s, string country)
        {
            string id = country switch { "Japan" => "jp", "South Korea" => "kr", "Taiwan" => "tw", _ => "us_ca" };
            var l = d.Location(id);
            return l != null && l.From <= s.Year ? id : "us_ca";
        }

        /// <summary>
        /// You take over a rival: its name, reputation, processes, chips (released, listed at the market price), fabs sized to
        /// its capacity, a month's output in stock, its contracts and customers. It leaves the rivals, and any wafer service it
        /// ran closes.
        /// </summary>
        public static string TakeOver(GameData d, GameState s, string rivalId) => Absorb(d, s, rivalId, becomeIt: true);

        /// <summary>
        /// Folds a rival (or a subsidiary) into your company: its chips, fabs sized to its capacity, a month's stock, contracts,
        /// customers and patents. With <paramref name="becomeIt"/> you take its name, reputation, processes and team (a takeover
        /// start); otherwise you keep yours and gain its processes and engineers as a new team (a merger).
        /// </summary>
        public static string Absorb(GameData d, GameState s, string rivalId, bool becomeIt)
        {
            var r = Rivals.Get(s, rivalId);
            var def = Rivals.Def(d, s, rivalId);
            if (r == null || def == null) return "That company isn't in business.";
            int engineers = Math.Clamp((int)Math.Round(def.Engineers * Rivals.TeamGrowth(s.YearF)), 1, DesignOps.MaxEngineers);
            if (becomeIt)
            {
                s.CompanyName = r.Name;
                s.Rep = r.Rep;
                s.NodesReady = d.Nodes.Where(n => n.Requires == null || r.NodesReady.Contains(n.Id)).Select(n => n.Id).ToList();
                if (s.DesignTeams.Count > 0) s.DesignTeams[0].Engineers = engineers;
            }
            else
            {
                foreach (var id in r.NodesReady.Where(id => !s.NodesReady.Contains(id))) s.NodesReady.Add(id);
                s.DesignTeams.Add(new DesignTeam { Id = s.NewId("team"), Name = $"{r.Name} team", Engineers = engineers });
                s.Rep = Math.Max(s.Rep, r.Rep);
            }

            // chips
            var map = new Dictionary<string, string>();
            foreach (var p in r.Products)
            {
                var c = p.Design.Clone();
                c.Name = p.Design.Name;
                Release(d, s, c, p.ReleasedTick);
                map[p.Design.Id] = c.Id;
            }

            // fabs: its capacity, split by product across the nodes it makes them on
            string loc = LocationFor(d, s, def.Country);
            var mine = s.Designs.Where(c => map.ContainsValue(c.Id)).ToList();
            foreach (var g in mine.GroupBy(c => c.NodeId))
            {
                var n = d.Node(g.Key);
                if (n == null) continue;
                double chips = r.Capacity * g.Count() / Math.Max(1, mine.Count);
                double perWafer = g.Average(c => YieldModel.DiesPerWafer(n.WaferMm, YieldModel.WithScribe(c.DieAreaMm2)) * YieldModel.Yield(n.D0Mature * 1.5, c.DieAreaMm2));
                int wafers = (int)Math.Clamp(Math.Ceiling(chips / Math.Max(1, perWafer) / 100.0) * 100, FabOps.MinCapacity, FabOps.MaxCapacity);
                var fab = FabOps.Existing(d, s, n.Id, loc, wafers, learningMonths: 18, ageMonths: 24);
                fab.Allocations.Clear();
                int each = wafers / g.Count();
                foreach (var c in g) FabOps.SetAllocation(d, s, fab, c.Id, each);
                foreach (var c in g) Market.AddStock(s, c.Id, Binning.BinsFor(c)[0].Name, Math.Round(chips / g.Count()));
            }

            // contracts and customers
            foreach (var k in s.Contracts.Where(k => k.SupplierId == rivalId && k.Status == ContractStatus.Active))
            {
                if (map.TryGetValue(k.DesignId, out var id)) { k.SupplierId = Market.Player; k.DesignId = id; }
                else k.Status = ContractStatus.Cancelled;
            }
            foreach (var cs in s.Customers.Where(c => c.SupplierId == rivalId)) cs.SupplierId = Market.Player;
            foreach (var rfq in s.Rfqs) rfq.Bids.RemoveAll(b => b.BidderId == rivalId);

            s.Rivals.Remove(r);
            if (!s.RemovedRivals.Contains(rivalId)) s.RemovedRivals.Add(rivalId);
            foreach (var p in s.Patents.Where(p => p.HolderId == rivalId)) p.HolderId = Market.Player;   // its patents are yours now
            s.Licenses.RemoveAll(l => l.HolderId == rivalId);
            Isas.OnTakeOver(d, s, rivalId);
            s.Holdings.RemoveAll(h => h.RivalId == rivalId);
            s.Log($"{(becomeIt ? "You take over" : "You fold in")} {r.Name}: {mine.Count} chip{(mine.Count == 1 ? "" : "s")} on sale, {s.Fabs.Count(f => !f.External && f.Stage != FabStage.Closed)} fab{(s.Fabs.Count(f => !f.External && f.Stage != FabStage.Closed) == 1 ? "" : "s")}, {s.DesignTeams.Sum(t => t.Engineers)} engineers.", 1);
            return null;
        }

        /// <summary>Rivals that could be taken over in a year (in business by then).</summary>
        public static List<RivalDef> TakeOverCandidates(GameData d, int year) => d.Rivals.Where(r => r.From <= year).ToList();

        // ------------------------------------------------------------------ goals

        public static string Describe(GameData d, ScenarioGoal g) => g.Kind switch
        {
            GoalKind.Revenue => $"revenue of {Format.Big(g.Value)} a year (in 1970 dollars)",
            GoalKind.FoundryRevenue => $"foundry revenue of {Format.Big(g.Value)} a year (in 1970 dollars)",
            GoalKind.Cash => $"{Format.Big(g.Value)} in the bank (in 1970 dollars)",
            GoalKind.Share => $"{g.Value:P0} of {d.Segment(g.SegmentId)?.Name.ToLower() ?? g.SegmentId}",
            _ => "still in business",
        };

        /// <summary>Where a goal stands now, over the last 12 months (in today's dollars for money goals).</summary>
        public static GoalProgress Progress(GameData d, GameState s, ScenarioGoal g)
        {
            var p = new GoalProgress { Goal = g };
            var months = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12)).ToList();
            double scale = months.Count == 0 ? 0 : 12.0 / months.Count;
            switch (g.Kind)
            {
                case GoalKind.Revenue:
                    p.Current = months.Sum(m => m.Revenue) * scale;
                    p.Target = g.Value * s.Inflation;
                    p.Text = $"Revenue, a year: {Format.Big(p.Current)} of {Format.Big(p.Target)}";
                    break;
                case GoalKind.FoundryRevenue:
                    p.Current = months.Sum(m => (m.Lines.TryGetValue(Accounts.FoundryRevenue, out var a) ? a : 0) + (m.Lines.TryGetValue(Accounts.Nre, out var b) ? b : 0)) * scale;
                    p.Target = g.Value * s.Inflation;
                    p.Text = $"Foundry revenue, a year: {Format.Big(p.Current)} of {Format.Big(p.Target)}";
                    break;
                case GoalKind.Cash:
                    p.Current = s.Cash;
                    p.Target = g.Value * s.Inflation;
                    p.Text = $"Cash: {Format.Big(p.Current)} of {Format.Big(p.Target)}";
                    break;
                case GoalKind.Share:
                {
                    var recs = s.MarketHistory.Where(x => x.SegmentId == g.SegmentId && x.Month > s.MonthIndex - 12).ToList();
                    double demand = recs.Sum(x => x.Demand);
                    p.Current = demand > 0 ? recs.Sum(x => x.PlayerUnits) / demand : 0;
                    p.Target = g.Value;
                    p.Text = $"Share of {d.Segment(g.SegmentId)?.Name.ToLower() ?? g.SegmentId}: {p.Current:P1} of {p.Target:P0}";
                    break;
                }
                default:
                    p.Current = s.GameOver ? 0 : 1;
                    p.Target = 1;
                    p.Text = s.GameOver ? "Out of business" : "Still in business";
                    break;
            }
            p.Met = p.Current >= p.Target - 1e-9;
            return p;
        }

        /// <summary>At the end of the scenario's last year: judge the goals and say how it went. The game carries on either way.</summary>
        public static void MonthEnd(GameData d, GameState s)
        {
            var sc = s.Scenario;
            if (sc == null || s.ScenarioResult != null || sc.Goals.Count == 0) return;
            if (s.Year < sc.EndYear || !Calendar.IsYearEnd(s.Tick)) return;
            var results = sc.Goals.Select(g => Progress(d, s, g)).ToList();
            bool won = results.All(x => x.Met);
            s.ScenarioResult = won ? "won" : "lost";
            s.Log(won
                ? $"{sc.Name}: you did it. {string.Join("; ", results.Select(x => x.Text))}. Play on as long as you like."
                : $"{sc.Name}: not this time. {string.Join("; ", results.Select(x => (x.Met ? "✓ " : "✗ ") + x.Text))}. You can play on.",
                won ? 1 : 3, NewsKinds.Scenario);
        }
    }
}
