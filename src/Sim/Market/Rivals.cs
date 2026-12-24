using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    /// <summary>
    /// Rival companies. They reach each process node on the historical schedule plus their lag (and their own slips),
    /// design real chips for their segments with the same <see cref="DesignLab"/> maths as the player, price against the
    /// going rate (never below cost plus a small margin), grow capacity when busy, and start price wars when their fabs sit idle.
    /// </summary>
    public static class Rivals
    {
        /// <summary>A rival replaces a segment's chip after this many years even without a new node.</summary>
        public const int ProductAgeYears = 4;
        /// <summary>Silicon, validation and ramp time added to a rival's design time.</summary>
        public const int LaunchWeeks = 12;
        public const double PriceWarUtilisation = 0.6;
        /// <summary>Chips kept on sale per segment.</summary>
        public const int ProductsPerSegment = 2;
        /// <summary>Lowest price a rival will charge, as a multiple of its cost.</summary>
        public const double MinMarkup = 1.1;
        /// <summary>Smallest capacity a rival keeps, in chips a month.</summary>
        public const double MinCapacity = 2000;
        /// <summary>Rivals bid for up to this multiple of their capacity, counting on growing into it.</summary>
        public const double BidHeadroom = 1.3;
        /// <summary>How far a price war can push the price factor, as a share of normal.</summary>
        public const double PriceWarFloor = 0.5;

        public static RivalState Get(GameState s, string id) => s.Rivals.FirstOrDefault(r => r.Id == id);

        /// <summary>Rivals' design teams grow with the industry from 1980: 2.5 times the size by 1990, 3.25 by 1995.</summary>
        /// <summary>
        /// How much bigger a rival's design teams are than at the start: steady growth through the 1980s and early 1990s,
        /// then compounding as chips reach billions of transistors and companies hire by the thousand.
        /// </summary>
        public static double TeamGrowth(double year) =>
            year <= 1980 ? 1 : year <= 1995 ? 1 + 0.15 * (year - 1980) : (1 + 0.15 * 15) * Math.Pow(1.12, year - 1995);

        public static RivalProduct Product(GameState s, string rivalId, string designId) =>
            Get(s, rivalId)?.Products.FirstOrDefault(p => p.Design.Id == designId);

        /// <summary>The newest node the rival can make chips on (has a working fab for).</summary>
        public static ProcessNodeDef BestNode(GameData d, RivalState r) =>
            d.Nodes.Where(n => r.ProductionNodes.Contains(n.Id)).OrderBy(n => n.FeatureNm).FirstOrDefault();

        /// <summary>The newest node the rival has researched (it may still be converting a fab for it).</summary>
        public static ProcessNodeDef ResearchedNode(GameData d, RivalState r) =>
            d.Nodes.Where(n => r.NodesReady.Contains(n.Id)).OrderBy(n => n.FeatureNm).FirstOrDefault();

        /// <summary>Years from a rival having a node working to producing on it: a retool plus half a ramp, like the player's.</summary>
        public static double ConversionYears(ProcessNodeDef n) =>
            (Math.Ceiling(n.BuildMonths * FabOps.RetoolTimeShare) + n.RampMonths * 0.5) / 12.0;

        public static string BinOf(RivalProduct p) => Binning.BinsFor(p.Design)[0].Name;

        /// <summary>Cost per chip now: the launch cost, inflated, minus about 7% a year of manufacturing learning (to 60%).</summary>
        public static double Cost(GameState s, RivalProduct p) =>
            p.CostReal * s.Inflation * Math.Max(0.6, Math.Pow(0.93, (s.Tick - p.ReleasedTick) / (double)Calendar.WeeksPerYear));

        /// <summary>A rival's price for a chip in a segment: the going price times its price factor, but never below cost plus <see cref="MinMarkup"/>.</summary>
        public static double Price(GameState s, RivalState r, RivalProduct p, SegmentDef seg) =>
            Math.Max(Cost(s, p) * MinMarkup, Market.ExpectedPrice(seg, s.YearF) * Events.PriceFactor(s, seg.Id) * r.PriceFactor);

        public static void Init(GameData d, GameState s)
        {
            foreach (var def in d.Rivals.Where(x => x.From <= s.Year)) Add(d, s, def);
        }

        /// <summary>Brings a rival into the game (at the start, or later for one an older save doesn't have yet).</summary>
        static void Add(GameData d, GameState s, RivalDef def)
        {
            {
                var r = new RivalState
                {
                    Id = def.Id,
                    Name = def.Name,
                    Rep = def.Rep,
                    PriceFactor = def.PriceFactor * Difficulties.RivalPriceFactor(s.Difficulty),
                    BasePriceFactor = def.PriceFactor * Difficulties.RivalPriceFactor(s.Difficulty),
                    Capacity = Math.Max(MinCapacity, def.StartShare * def.Segments.Select(id => d.Segment(id)).Where(x => x != null).Sum(x => x.DemandAt(s.YearF))),
                    NodesReady = d.Nodes.Where(n => n.Requires == null || n.Year + Lag(s, def) <= s.YearF).Select(n => n.Id).ToList(),
                };
                r.ProductionNodes = new List<string>(r.NodesReady);
                s.Rivals.Add(r);
                ScheduleNextNode(d, s, r, def);
            }
        }

        internal static void ScheduleNextNode(GameData d, GameState s, RivalState r, RivalDef def)
        {
            var best = ResearchedNode(d, r);
            var next = best == null ? null : d.Nodes.FirstOrDefault(n => n.Requires == best.Id);
            if (next == null)
            {
                r.NextNodeId = null;
                return;
            }
            if (Policies.ToolBanFor(d, s, def.Country, next) != null)
            {
                r.NextNodeId = null;   // the tools for it can't be bought: stuck on this node (it tries again each year)
                r.NextNodeDue = s.YearF + 1;
                return;
            }
            double slip = s.Rng.Chance(next.SlipRisk) ? s.Rng.Range(0.25, 1.5) : 0;
            r.NextNodeId = next.Id;
            r.NextNodeDue = Math.Max(s.YearF, next.Year + Lag(s, def)) + slip;
        }

        /// <summary>How far a rival trails history on new processes, after difficulty (never more than a year ahead of it).</summary>
        static double Lag(GameState s, RivalDef def) => Math.Max(-1, def.NodeLagYears + Difficulties.RivalLagYears(s.Difficulty));

        static bool Serves(GameData d, GameState s, RivalState r, SegmentDef seg) => Def(d, s, r.Id)?.Segments.Contains(seg.Id) == true;

        /// <summary>A rival's profile: from rivals.json, or a spun-off subsidiary's own.</summary>
        public static RivalDef Def(GameData d, GameState s, string id) => d.Rival(id) ?? s.Subsidiaries.FirstOrDefault(x => x.Id == id)?.Def;

        /// <summary>The chip a rival puts into distribution for a segment: best performance per dollar that distributors will stock.</summary>
        public static RivalProduct OpenMarketOffer(GameData d, GameState s, RivalState r, SegmentDef seg)
        {
            if (!Serves(d, s, r, seg)) return null;
            return r.Products
                .Where(p => Market.QualifiesIn(d, s, seg, p.Design, BinOf(p), s.YearF))
                .OrderByDescending(p => Market.Perf(p.Design, BinOf(p), seg.Metric) / Price(s, r, p, seg))
                .FirstOrDefault();
        }

        /// <summary>Each rival bids once on each open request in its segments, with its best qualifying chip, priced at cost times markup.</summary>
        public static void BidOnOpenRfqs(GameData d, GameState s)
        {
            foreach (var rfq in s.Rfqs)
            {
                var seg = d.Segment(rfq.SegmentId);
                foreach (var r in s.Rivals)
                {
                    if (!Serves(d, s, r, seg) || rfq.Bids.Any(b => b.BidderId == r.Id)) continue;
                    var spec = ChipSpec.ForRfq(d, rfq);
                    var p = r.Products
                        .Where(x => Specs.Check(d, spec, x.Design, BinOf(x)).Count == 0
                                    && Cost(s, x) * MinMarkup <= rfq.MaxPrice)
                        .OrderByDescending(x => Market.Perf(x.Design, BinOf(x), seg.Metric) / Cost(s, x))
                        .FirstOrDefault();
                    if (p == null) continue;
                    // only promise what the fabs can make: capacity (plus some room to grow) less what's already promised
                    double committed = s.Contracts.Where(k => k.SupplierId == r.Id && k.Status == ContractStatus.Active && k.EndMonth >= rfq.StartMonth).Sum(k => k.MaxMonthly);
                    double spare = r.Capacity * BidHeadroom - committed;
                    double volume = rfq.EstimatedUnits * Market.ContractUpside;
                    if (spare < rfq.EstimatedUnits * Market.MinBidShare) continue;
                    rfq.Bids.Add(new Bid
                    {
                        BidderId = r.Id,
                        DesignId = p.Design.Id,
                        Bin = BinOf(p),
                        Price = Math.Min(rfq.MaxPrice, Math.Max(Cost(s, p) * MinMarkup, rfq.ExpectedPrice * r.PriceFactor)),
                        MaxUnits = spare >= volume ? 0 : Math.Floor(spare),
                        SubmittedTick = s.Tick,
                    });
                }
            }
        }

        public static void MonthEnd(GameData d, GameState s)
        {
            foreach (var def in d.Rivals.Where(x => x.From <= s.Year && !s.RemovedRivals.Contains(x.Id) && !s.Rivals.Any(r => r.Id == x.Id)).ToList())
            {
                Add(d, s, def);
                if (s.Year > Calendar.YearOf(s.StartTick)) s.Log($"{def.Name} ({def.Country}) enters the industry.", 2);
            }
            foreach (var r in s.Rivals)
            {
                var def = Def(d, s, r.Id);
                if (def == null) continue;

                r.LastMonthRevenue = r.RevenueThisMonth;
                r.LastMonthCost = r.CostThisMonth;
                r.TotalRevenue += r.RevenueThisMonth;
                r.LastUtilisation = r.Capacity > 0 ? r.UsedThisMonth / r.Capacity : 0;

                // capacity follows sales: fast growth when sold out, slow shrinking when idle
                double ceiling = Math.Max(MinCapacity, def.MaxShare * def.Segments.Select(id => d.Segment(id)).Where(x => x != null).Sum(x => x.DemandAt(s.YearF)));
                if (r.LastUtilisation > 0.85) r.Capacity = Math.Min(r.Capacity * 1.06, Math.Max(r.Capacity, ceiling));
                else if (r.LastUtilisation < 0.5 && r.Products.Count > 0) r.Capacity = Math.Max(MinCapacity, r.Capacity * 0.98);
                if (r.Capacity > ceiling * 1.2) r.Capacity = Math.Max(ceiling, r.Capacity * 0.97);   // demand fell away: shed capacity

                // idle fabs mean price cuts; full ones let prices recover
                if (r.Products.Count > 0 && r.LastUtilisation < PriceWarUtilisation)
                {
                    r.PriceFactor = Math.Max(r.BasePriceFactor * PriceWarFloor, r.PriceFactor * 0.97);
                    if (!r.PriceWar && r.PriceFactor < r.BasePriceFactor * 0.85)
                    {
                        r.PriceWar = true;
                        s.Log($"{r.Name} slashes its prices to fill its fabs.", 2);
                    }
                }
                else if (r.LastUtilisation > 0.9)
                {
                    r.PriceFactor = Math.Min(r.BasePriceFactor, r.PriceFactor * 1.02);
                    if (r.PriceWar && r.PriceFactor >= r.BasePriceFactor * 0.95)
                    {
                        r.PriceWar = false;
                        s.Log($"{r.Name}'s fabs are full again and its prices recover.", 0);
                    }
                }

                // the node race
                // the node race: research, then convert a fab, then produce
                if (r.ConvertingNodeId != null && s.YearF >= r.ConvertedYear)
                {
                    r.ProductionNodes.Add(r.ConvertingNodeId);
                    s.Log($"{r.Name} starts production on {d.Node(r.ConvertingNodeId).Name}.", 2);
                    r.ConvertingNodeId = null;
                }
                if (r.NextNodeId == null && r.ConvertingNodeId == null && r.NextNodeDue > 0 && s.YearF >= r.NextNodeDue) ScheduleNextNode(d, s, r, def);
                if (r.NextNodeId != null && r.ConvertingNodeId == null && s.YearF >= r.NextNodeDue
                    && Policies.ToolBanFor(d, s, def.Country, d.Node(r.NextNodeId)) is PolicyDef ban)
                {
                    s.Log($"{ban.Name} stops {r.Name} getting the tools for {d.Node(r.NextNodeId).Name}: it stays on {ResearchedNode(d, r)?.Name ?? "its process"}.", 2);
                    r.NextNodeId = null;
                    r.NextNodeDue = s.YearF + 1;
                }
                if (r.NextNodeId != null && r.ConvertingNodeId == null && s.YearF >= r.NextNodeDue)
                {
                    var n = d.Node(r.NextNodeId);
                    r.NodesReady.Add(n.Id);
                    r.ConvertingNodeId = n.Id;
                    r.ConvertedYear = s.YearF + ConversionYears(n);
                    int tick = (int)Math.Round((r.ConvertedYear - Calendar.StartYear) * Calendar.WeeksPerYear);
                    s.Log($"{r.Name} has its {n.Name} process working and is converting a fab: production expected around {Calendar.DateLabel(tick)}.", 2);
                    ScheduleNextNode(d, s, r, def);
                }

                // chip projects
                if (r.Project != null)
                {
                    r.Project.WeeksLeft -= Calendar.WeeksPerMonth;
                    if (r.Project.WeeksLeft <= 0) Launch(d, s, r);
                }
                else StartProject(d, s, r, def);
            }
        }

        /// <summary>
        /// For starts after 1970: every rival begins with a chip on sale in each of its markets, designed on its newest
        /// process half a year ago, so the world isn't empty while their first projects run.
        /// </summary>
        public static void SeedProducts(GameData d, GameState s)
        {
            foreach (var r in s.Rivals)
            {
                var def = Def(d, s, r.Id);
                var node = BestNode(d, r);
                if (def == null || node == null) continue;
                foreach (var segId in def.Segments)
                {
                    var seg = d.Segment(segId);
                    if (seg == null || !seg.Active(s.YearF) || r.Products.Any(p => p.SegmentId == segId)) continue;
                    var c = DesignLab.PlanForSpec(d, s, node.Id, ChipSpec.ForSegment(seg, s.YearF), $"{r.Name.Substring(0, 1)}-{100 + r.ProductsMade + 1}", out _, ignoreNodeReady: true);
                    if (c == null) continue;
                    c.Id = s.NewId("rchip");
                    c.Stats = DesignLab.Analyze(d, s, c, ignoreNodeReady: true);
                    if (!c.Stats.Valid) continue;
                    c.Stage = DesignStage.Released;
                    int released = s.Tick - Calendar.WeeksPerYear / 2;
                    c.ReleasedTick = released;
                    r.ProductsMade++;
                    r.Products.Add(new RivalProduct { Design = c, SegmentId = segId, ReleasedTick = released, CostReal = c.Stats.CostPerGoodDie / s.Inflation });
                    Patents.OnRelease(d, s, r.Id, c);
                }
            }
        }

        static void StartProject(GameData d, GameState s, RivalState r, RivalDef def)
        {
            var node = BestNode(d, r);
            if (node == null) return;
            foreach (var segId in def.Segments)
            {
                var seg = d.Segment(segId);
                if (seg == null || !seg.Active(s.YearF)) continue;
                var newest = r.Products.Where(p => p.SegmentId == segId).OrderByDescending(p => p.ReleasedTick).FirstOrDefault();
                bool sells = newest != null && Market.QualifiesIn(d, s, seg, newest.Design, BinOf(newest), s.YearF);
                bool stale = newest == null
                             || newest.Design.NodeId != node.Id
                             || s.Tick - newest.ReleasedTick > ProductAgeYears * Calendar.WeeksPerYear
                             || !sells;   // buyers now want a feature it lacks, or more speed
                if (!stale) continue;

                string name = $"{r.Name.Substring(0, 1)}-{100 + r.ProductsMade + 1}";
                var spec = ChipSpec.ForSegment(seg, s.YearF);
                spec.ExcludeBlocks = Patents.RivalsAvoid(s);   // your exclusive patents: they design around them
                var c = DesignLab.PlanForSpec(d, s, node.Id, spec, name, out _, ignoreNodeReady: true);
                if (c == null) continue;
                c.Stats = DesignLab.Analyze(d, s, c, ignoreNodeReady: true);
                // no point replacing a chip with one buyers wouldn't take either
                if (newest != null && !sells && !Market.QualifiesIn(d, s, seg, c, Binning.BinsFor(c)[0].Name, s.YearF)) continue;
                r.ProductsMade++;
                c.Id = s.NewId("rchip");
                int weeks = (int)Math.Ceiling(c.Stats.EngineerMonths / Math.Max(1, def.Engineers * TeamGrowth(s.YearF)) * Calendar.WeeksPerMonth) + LaunchWeeks;
                r.Project = new RivalProject { SegmentId = segId, Design = c, WeeksLeft = weeks };
                return;
            }
        }

        static void Launch(GameData d, GameState s, RivalState r)
        {
            var pj = r.Project;
            var c = pj.Design;
            c.Stats = DesignLab.Analyze(d, s, c, ignoreNodeReady: true);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            r.Products.Add(new RivalProduct { Design = c, SegmentId = pj.SegmentId, ReleasedTick = s.Tick, CostReal = c.Stats.CostPerGoodDie / s.Inflation });
            Patents.OnRelease(d, s, r.Id, c);
            r.Project = null;
            var seg = d.Segment(pj.SegmentId);
            s.Log($"{r.Name} launches the {c.Name} for {seg.Name.ToLower()}: {c.Stats.ClockMHz:0.##} MHz on {d.Node(c.NodeId).Name}.", 0);

            foreach (var g in r.Products.GroupBy(p => p.SegmentId).ToList())
                foreach (var old in g.OrderByDescending(p => p.ReleasedTick).Skip(ProductsPerSegment).ToList())
                    r.Products.Remove(old);
        }
    }
}
