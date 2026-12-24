using System;
using System.Collections.Generic;
using System.Linq;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.SimRunner
{
    /// <summary>
    /// A simple scripted company that plays the player's side so the markets have a competitor that behaves like one:
    /// a fab per new node; a chip for each market on its newest fab's node (planned to the market's spec, as rivals plan);
    /// steps chips until they can ship; lists every chip with distributors at the going price (never under cost plus
    /// 20%); bids on every request it can meet; borrows and repays to stay solvent. It is not a good player, only a steady one.
    /// </summary>
    sealed class Company
    {
        readonly GameData d;
        readonly GameState s;
        readonly Action<string> log;
        readonly Dictionary<string, string> segmentOf = new Dictionary<string, string>();   // our chip id -> its market
        DesignTeam Team => s.DesignTeams[0];

        public Company(GameData d, GameState s, Action<string> log)
        {
            this.d = d;
            this.s = s;
            this.log = log;
            if (!s.Fabs.Any(f => f.Stage != FabStage.Closed) && s.StartType != StartType.Fabless)
                Fail(FabOps.Build(d, s, "Fab 1", Best(), CheapestSite(), 1000));
        }

        public string SegmentOf(string chipId) => segmentOf.GetValueOrDefault(chipId);

        string Best() => d.Nodes.Where(n => s.NodeReady(n.Id)).OrderBy(n => n.FeatureNm).First().Id;
        // newest node the company has a fab for (built or building): new chips are designed for it
        string FabNode() => s.Fabs.Where(f => f.Stage != FabStage.Closed).Select(f => d.Node(f.NodeId)).OrderBy(n => n.FeatureNm).FirstOrDefault()?.Id ?? Best();
        // money the company can reach (cash plus what the bank will still lend), less six months of running costs
        double Spendable() => s.Cash + Finance.Headroom(s) - 6 * (s.Ledger.LastMonth?.Costs ?? 0);
        void EnsureCash(double amount) { if (s.Cash < amount) Finance.Borrow(s, Math.Min(Finance.Headroom(s), amount - s.Cash)); }
        string CheapestSite() => d.Locations
            .Where(l => s.Year >= l.From && s.Year <= l.To)
            .OrderBy(l => 0.55 + 0.3 * l.LabourIndex + 0.15 * l.PowerIndex - l.Subsidy)
            .First().Id;
        double CostOf(ChipDesign c) => c.Stats.CostPerGoodDie / Calendar.Inflation(Calendar.YearF(c.StartedTick)) * s.Inflation;
        static string Bin(ChipDesign c) => Binning.BinsFor(c)[0].Name;

        double CanMake(ChipDesign c) => 0.85 * s.Fabs
            .Where(f => f.NodeId == c.NodeId && f.Producing)
            .Sum(f => FabOps.AvailableCapacity(d, f) * c.Stats.DiesPerWafer * YieldModel.Yield(FabOps.D0(d, f), c.DieAreaMm2));
        double Committed(string nodeId) => s.Contracts
            .Where(k => k.SupplierId == Market.Player && k.Status == ContractStatus.Active && s.Design(k.DesignId)?.NodeId == nodeId)
            .Sum(k => k.MaxMonthly);

        void Fail(string err) { if (err != null) log($"  ! {Calendar.DateLabel(s.Tick)}: {err}"); }

        bool StartChip(SegmentDef seg)
        {
            var spec = ChipSpec.ForSegment(seg, s.YearF);
            var c = DesignLab.PlanForSpec(d, s, FabNode(), spec, $"RS-{s.Designs.Count + 1}", out _);
            if (c == null) return false;
            c.Verification = 0.45;   // fewer showstoppers, fewer steppings
            if (seg.SoftwareWeight > 0)
            {
                // license the market leader's software if its owner will and we can afford it, then use the biggest base we may
                var leader = Isas.Shares(s, seg.Id).Select(x => x.sw).FirstOrDefault(x => d.Isa(x) != null);
                if (leader != null && !Isas.CanUse(d, s, leader))
                {
                    var q = Isas.QuoteLicense(d, s, leader);
                    if (q.Problem == null && Spendable() > 3 * q.Fee) { EnsureCash(q.Fee); Fail(Isas.TakeLicense(d, s, leader)); }
                }
                string best = Isas.Usable(d, s, seg.SoftwarePlatform).OrderByDescending(x => Isas.Base(s, seg.Id, x)).First();
                if (seg.SoftwarePlatform) c.Platform = best == Isas.PlayerOwn ? null : best;
                else c.Isa = best == Isas.PlayerOwn ? null : best;
            }
            string err = DesignOps.StartDesign(d, s, c, Team.Id);
            Fail(err);
            if (err == null) segmentOf[c.Id] = seg.Id;
            return err == null;
        }

        /// <summary>Call after every simulated week.</summary>
        public void Week()
        {
            foreach (var v in s.Designs.Where(x => x.Stage == DesignStage.Validated).ToList())
            {
                if (v.Showstoppers > 0 || v.FoundBugs > 2) { Fail(DesignOps.Step(d, s, v)); continue; }
                Fail(DesignOps.Release(d, s, v));
            }
            if (Calendar.WeekInMonth(s.Tick) == 0) Month();
        }

        void Month()
        {
            var released = s.Designs.Where(x => x.Stage == DesignStage.Released).ToList();

            // list at the going price while stock is short, 15% under it when chips pile up; never below cost plus 20%
            double soldLastMonth = s.MarketHistory.Where(r => r.Month == s.MonthIndex - 1).Sum(r => r.PlayerUnits);
            foreach (var c in released)
            {
                var seg = d.Segment(segmentOf.GetValueOrDefault(c.Id, "embedded"));
                if (seg == null || seg.Cards) continue;
                double onHand = s.Inventory.Where(x => x.DesignId == c.Id).Sum(x => x.Units);
                double factor = onHand > Math.Max(1000, soldLastMonth) ? 0.85 : 1.0;
                double price = Math.Max(CostOf(c) * 1.2, Market.ExpectedPrice(seg, s.YearF) * factor);
                Market.SetListing(s, c.Id, Bin(c), Math.Round(price, 2));
            }

            // bid on every open request we can meet, with the strongest chip, at cost plus 30% (or 85% of the going price)
            foreach (var rfq in s.Rfqs.Where(r => !r.Bids.Any(b => b.BidderId == Market.Player)))
            {
                var seg = d.Segment(rfq.SegmentId);
                var options = s.Designs
                    .Where(c => c.Stats != null && c.Stage != DesignStage.Draft && c.Stage != DesignStage.Cancelled)
                    .Select(c => (chip: c, price: Math.Min(rfq.MaxPrice, Math.Max(CostOf(c) * 1.3, rfq.ExpectedPrice * 0.85))))
                    .Where(o => Market.CheckBid(d, rfq, o.chip, Bin(o.chip), o.price) == null && o.price >= CostOf(o.chip))
                    .Select(o => (o.chip, o.price, spare: CanMake(o.chip) - Committed(o.chip.NodeId)))
                    .Where(o => o.spare >= rfq.EstimatedUnits * Market.MinBidShare)
                    .OrderByDescending(o => Market.Perf(o.chip, Bin(o.chip), seg.Metric))
                    .ToList();
                if (options.Count == 0) continue;
                var best = options[0];
                double whole = rfq.EstimatedUnits * Market.ContractUpside;
                double offer = best.spare >= whole ? 0 : Math.Floor(best.spare);
                Fail(Market.SubmitBid(d, s, rfq.Id, best.chip.Id, Bin(best.chip), best.price, offer));
            }

            // each producing fab makes the chip on its node with the biggest contract orders, else the newest
            double monthlyOrders = s.Contracts.Where(k => k.SupplierId == Market.Player && k.Status == ContractStatus.Active).Sum(k => k.LastMonthOrdered);
            double stock = s.Inventory.Sum(x => x.Units);
            foreach (var f in s.Fabs.Where(f => f.Producing))
            {
                var chip = released.Where(c => c.NodeId == f.NodeId)
                    .OrderByDescending(c => s.Contracts.Where(k => k.DesignId == c.Id && k.Status == ContractStatus.Active).Sum(k => k.LastMonthOrdered))
                    .ThenByDescending(c => c.ReleasedTick)
                    .FirstOrDefault();
                if (chip != null && f.DesignId != chip.Id) Fail(FabOps.AssignDesign(d, s, f, chip.Id));
                bool overstocked = stock > 3 * Math.Max(1, Math.Max(monthlyOrders, soldLastMonth));
                FabOps.SetPlannedStarts(f, f.DesignId == null ? f.Capacity / 4 : overstocked ? f.Capacity / 3 : f.Capacity);
            }

            string bestNode = Best();
            bool building = s.Fabs.Any(f => f.Stage == FabStage.Construction);

            // a chip for each active market on the newest fab node whenever the team is free (biggest markets first)
            if (Team.ProjectId == null)
                foreach (var seg in d.Segments.Where(x => x.Active(s.YearF) && !x.Cards).OrderByDescending(x => x.DemandAt(s.YearF) * x.PriceAt(s.YearF)))
                {
                    bool have = s.Designs.Any(c => c.NodeId == FabNode() && c.Stage != DesignStage.Cancelled && segmentOf.GetValueOrDefault(c.Id) == seg.Id);
                    if (!have && StartChip(seg)) break;
                }

            // the node race, one programme at a time, only once the newest node has a fab
            var next = d.Nodes.FirstOrDefault(n => n.Requires == bestNode && !s.NodeReady(n.Id));
            if (next != null && FabNode() == bestNode && !s.NodePrograms.Any(p => !p.Done)
                && ProcessResearch.CanStart(d, s, next.Id, 1.0) == null
                && Spendable() > next.ResearchCost * s.Inflation + 0.5 * next.FabCostPer1000 * s.Inflation)
                Fail(ProcessResearch.Start(d, s, next.Id));

            // a fab on each new node: retool the oldest when two or more are producing, else build
            var producing = s.Fabs.Where(f => f.Producing).OrderByDescending(f => d.Node(f.NodeId).FeatureNm).ToList();
            if (!building && !s.Fabs.Any(f => f.NodeId == bestNode && f.Stage != FabStage.Closed) && producing.Count >= 2)
            {
                var oldest = producing[0];
                var q = FabOps.RetoolQuote(d, s, oldest, bestNode);
                if (q.Problem == null && Spendable() > q.NetCapex)
                {
                    EnsureCash(q.NetCapex / q.BuildMonths * 2);
                    Fail(FabOps.Retool(d, s, oldest, bestNode));
                    building = true;
                }
            }
            if (!building && !s.Fabs.Any(f => f.NodeId == bestNode && f.Stage != FabStage.Closed))
                foreach (int size in new[] { 1000, 700, 500 })
                {
                    var q = FabOps.Quote(d, s, bestNode, CheapestSite(), size);
                    if (q.Problem != null || Spendable() <= q.NetCapex) continue;
                    EnsureCash(q.NetCapex / q.BuildMonths * 2);
                    Fail(FabOps.Build(d, s, $"Fab {s.Fabs.Count + 1}", bestNode, CheapestSite(), size));
                    building = true;
                    break;
                }

            // sold out on the newest node: expand the fab there
            var bestFabs = s.Fabs.Where(f => f.NodeId == bestNode && f.Stage == FabStage.Running && !f.Expanding).ToList();
            if (bestFabs.Count > 0 && bestFabs.All(f => f.LastUtilisation > 0.9) && stock < Math.Max(monthlyOrders, soldLastMonth) * 0.5)
            {
                var target = bestFabs.OrderBy(f => f.Capacity).First();
                int extra = Math.Max(FabOps.MinExpansion, target.Capacity / 2 / 100 * 100);
                var q = FabOps.ExpandQuote(d, s, target, extra);
                if (q.Problem == null && Spendable() > q.NetCapex * 1.2)
                {
                    EnsureCash(q.NetCapex / q.BuildMonths * 2);
                    Fail(FabOps.Expand(d, s, target, extra));
                }
            }

            // old fabs whose chips no longer sell: close them once a newer fab is producing
            bool newerProducing = s.Fabs.Any(f => f.NodeId == FabNode() && f.Producing);
            foreach (var f in s.Fabs.Where(f => f.Producing && f.NodeId != FabNode()).ToList())
            {
                if (!newerProducing) break;
                var chip = s.Design(f.DesignId);
                double onHand = chip == null ? 0 : s.Inventory.Where(x => x.DesignId == chip.Id).Sum(x => x.Units);
                bool selling = chip != null && soldLastMonth > 0 && onHand < 6 * soldLastMonth;
                bool contracted = chip != null && s.Contracts.Any(k => k.DesignId == chip.Id && k.Status == ContractStatus.Active);
                if (!selling && !contracted) Fail(FabOps.Close(d, s, f));
            }

            // stay solvent: borrow when cash runs low, repay when flush
            if (s.Cash < 300_000 * s.Inflation && Finance.Headroom(s) > 0) Finance.Borrow(s, Math.Min(Finance.Headroom(s), 1_000_000 * s.Inflation));
            if (s.Cash > 8_000_000 * s.Inflation && s.Ledger.Debt > 0) Finance.Repay(s, Math.Min(s.Ledger.Debt, s.Cash - 6_000_000 * s.Inflation));
        }
    }
}
