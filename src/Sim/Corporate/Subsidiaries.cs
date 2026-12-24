using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SiliconeTycoon.Sim
{
    /// <summary>One month of a subsidiary's books.</summary>
    public class SubsidiaryMonth
    {
        public int Month;
        public double Revenue;
        public double CostOfSales;
        public double Running;
        public double Staff;
        public double Overhead;
        public double Research;
        public double Interest;
        public double Profit;
        public double Capex;
        public double Dividend;
        public double Cash;
        public double Value;
        public double Capacity;
        public double Used;
    }

    /// <summary>
    /// A division spun off as a company of its own. It runs on the same simulation as the rivals (it designs its own
    /// chips, moves to new nodes, bids for contracts and sells to distributors) but keeps real books: it pays for its
    /// fabs' running costs, its engineers, research and new capacity out of its own cash, borrows against its fabs, and
    /// pays part of its profit out as dividends. You own <see cref="Stake"/> of it.
    /// </summary>
    public class Subsidiary
    {
        /// <summary>Also its id among the rivals.</summary>
        public string Id;
        public string Name;
        public string Division = Divisions.Memory;
        /// <summary>Its profile as a market player (segments, engineers...), like a rival's entry in rivals.json.</summary>
        public RivalDef Def;
        /// <summary>Your share of it, 0-1.</summary>
        public double Stake;
        /// <summary>What your stake is on your books for (gains and losses when you sell are measured from this).</summary>
        public double Basis;
        public int SpunOffTick;
        /// <summary>Until this month you may not sell into its markets.</summary>
        public int NonCompeteUntilMonth;
        public double Cash;
        /// <summary>Capital cost of a chip a month of capacity, and its monthly running cost, in 1970 dollars.</summary>
        public double CapexPerChipReal;
        public double RunningPerChipReal;
        public double LastCapacity;
        public string LastConverting;
        /// <summary>Share of profit paid out as dividends.</summary>
        public double PayoutRatio = Subsidiaries.DefaultPayout;
        public double DividendsToYou;
        public bool Failed;
        /// <summary>Bought out and folded back into your company.</summary>
        public bool Merged;
        public int DistressMonths;
        public List<string> FabNames = new List<string>();
        public List<SubsidiaryMonth> History = new List<SubsidiaryMonth>();

        [JsonIgnore] public SubsidiaryMonth Last => History.Count > 0 ? History[History.Count - 1] : null;
    }

    public class SpinOffQuote
    {
        public string Problem;
        public double Keep;
        public List<Fab> Fabs = new List<Fab>();
        public List<ChipDesign> Chips = new List<ChipDesign>();
        public List<ChipDesign> InProgress = new List<ChipDesign>();
        public List<DesignTeam> Teams = new List<DesignTeam>();
        public List<Contract> Contracts = new List<Contract>();
        /// <summary>Chips a month the fabs that go with it can make.</summary>
        public double Capacity;
        public double BookValue;
        public double AssetValue;
        public double Inventory;
        public double AnnualProfit;
        public double AnnualRevenue;
        /// <summary>What investors value the whole company at.</summary>
        public double Value;
        /// <summary>Cash you get for the shares you sell.</summary>
        public double Proceeds;
        /// <summary>Gain (or loss) on your books from the sale.</summary>
        public double Gain;
        public double StartingCash;
        public int Engineers;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>Spinning a division off, the subsidiary's monthly books, and buying and selling your stake.</summary>
    public static class Subsidiaries
    {
        /// <summary>Most of a spun-off company you can keep (the rest is sold to investors to make it a company of its own).</summary>
        public const double MaxKeep = 0.9;
        /// <summary>What investors pay for each dollar of yearly profit.</summary>
        public const double EarningsMultiple = 10;
        /// <summary>Bankers' and lawyers' fees on a share sale.</summary>
        public const double Fees = 0.04;
        /// <summary>Months of results investors want to see before they'll value a division.</summary>
        public const int MinMonthsOfSales = 3;
        public const int NonCompeteMonths = 60;
        public const double DefaultPayout = 0.4;
        /// <summary>Discount for selling a block of shares, and premium for buying one.</summary>
        public const double SellDiscount = 0.05;
        public const double BuyPremium = 0.15;
        /// <summary>Selling, admin and head office as a share of revenue, and research to keep up with the node race.</summary>
        public const double OverheadShare = 0.08;
        public const double ResearchShare = 0.06;
        /// <summary>A subsidiary can borrow up to this share of its equipment's value.</summary>
        public const double CreditShare = 0.5;
        /// <summary>Months over its credit line before it goes under.</summary>
        public const int DistressLimit = 6;
        public const double InterestSpread = 0.01;

        public static Subsidiary Get(GameState s, string id) => s.Subsidiaries.FirstOrDefault(x => x.Id == id);

        /// <summary>The live subsidiary running a division's business, or null.</summary>
        public static Subsidiary For(GameState s, string division) => s.Subsidiaries.FirstOrDefault(x => x.Division == division && !x.Failed && !x.Merged);

        // ------------------------------------------------------------------ value

        /// <summary>What its equipment is worth: half the cost of building its capacity again (it's part worn).</summary>
        public static double AssetValue(GameState s, Subsidiary sub)
        {
            var r = Rivals.Get(s, sub.Id);
            return (r?.Capacity ?? 0) * sub.CapexPerChipReal * s.Inflation * 0.5;
        }

        public static double CreditLine(GameState s, Subsidiary sub) => AssetValue(s, sub) * CreditShare;

        /// <summary>Yearly profit over its last 12 months (scaled up while it has fewer).</summary>
        public static double AnnualProfit(Subsidiary sub)
        {
            var h = sub.History.Skip(Math.Max(0, sub.History.Count - 12)).ToList();
            return h.Count == 0 ? 0 : h.Average(m => m.Profit) * 12;
        }

        /// <summary>What investors value the whole company at: its cash (less debt) plus its equipment or ten years' profit, whichever is more.</summary>
        public static double Value(GameState s, Subsidiary sub)
        {
            if (sub.Failed || sub.Merged) return 0;
            return Math.Max(0, sub.Cash + Math.Max(AssetValue(s, sub), EarningsMultiple * Math.Max(0, AnnualProfit(sub))));
        }

        public static double StakeValue(GameState s, Subsidiary sub) => Value(s, sub) * sub.Stake;

        // ------------------------------------------------------------------ spinning off

        /// <summary>Chips a month a fab could make of the chip that suits it best (most good dies), and that chip.</summary>
        static (double chips, ChipDesign chip) FabOutput(GameData d, Fab f, IEnumerable<ChipDesign> chips)
        {
            var n = d.Node(f.NodeId);
            if (n == null) return (0, null);
            double d0 = FabOps.D0(d, f);
            double best = 0;
            ChipDesign pick = null;
            foreach (var c in chips.Where(c => c.NodeId == f.NodeId && c.Stats != null))
            {
                int dpw = YieldModel.DiesPerWafer(n.WaferMm, YieldModel.WithScribe(c.DieAreaMm2));
                double out_ = f.Capacity * dpw * YieldModel.Yield(d0, c.DieAreaMm2) * (d.Package(c.PackageId)?.Yield ?? 1);
                if (out_ > best) { best = out_; pick = c; }
            }
            return (best, pick);
        }

        /// <summary>Fabs that mostly make memory: the default choice of what goes with a memory spin-off.</summary>
        public static List<Fab> MemoryFabs(GameData d, GameState s) =>
            s.Fabs.Where(f => !f.External && f.Stage != FabStage.Closed && Divisions.Home(d, s, f) == Divisions.Memory).ToList();

        /// <summary>What spinning the memory division off would look like, with the fabs you name going with it and <paramref name="keep"/> of the shares kept.</summary>
        public static SpinOffQuote QuoteSpinOff(GameData d, GameState s, IEnumerable<string> fabIds, double keep)
        {
            var q = new SpinOffQuote { Keep = keep };
            if (For(s, Divisions.Memory) != null) { q.Problem = "Your memory business is already a company of its own."; return q; }
            if (keep < -1e-9 || keep > MaxKeep + 1e-9) { q.Problem = $"You can keep between 0% and {MaxKeep:P0} of it."; return q; }

            q.Chips = s.Designs.Where(c => c.Stage == DesignStage.Released && c.CustomFor == null && Divisions.Of(d, c) == Divisions.Memory).ToList();
            if (q.Chips.Count == 0) { q.Problem = "You have no memory chip on sale to build a company around."; return q; }
            var ids = new HashSet<string>(fabIds ?? Enumerable.Empty<string>());
            q.Fabs = s.Fabs.Where(f => ids.Contains(f.Id)).ToList();
            if (q.Fabs.Count == 0) { q.Problem = "Choose at least one fab to go with it: a memory company needs somewhere to make its chips."; return q; }
            foreach (var f in q.Fabs)
            {
                if (f.External || f.Stage == FabStage.Closed) { q.Problem = $"{f.Name} isn't a fab you own."; return q; }
                if (!f.Producing || f.Expanding) { q.Problem = $"{f.Name} must be up and running (not being built, retooled or expanded)."; return q; }
                var (chips, chip) = FabOutput(d, f, q.Chips);
                if (chip == null) { q.Problem = $"{f.Name} runs {d.Node(f.NodeId).Name}, and none of your memory chips is made on it."; return q; }
                q.Capacity += chips;
                int logic = f.Allocations.Where(a => a.ContractId == null && a.DesignId != null && Divisions.OfDesign(d, s, a.DesignId) != Divisions.Memory).Sum(a => a.Starts);
                if (logic > 0) q.Warnings.Add($"{f.Name} also makes {logic:N0} wafers a month of logic chips: they stop.");
                if (f.ContractStarts > 0) q.Warnings.Add($"{f.Name}'s foundry clients ({f.ContractStarts:N0} wafers a month) move with the fab.");
            }

            var results = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12)).ToList();
            int selling = results.Count(m => m.Divisions != null && m.Divisions.TryGetValue(Divisions.Memory, out var l) && l.TryGetValue(Accounts.Sales, out var v) && v > 0);
            if (selling < MinMonthsOfSales) { q.Problem = $"Investors want to see at least {MinMonthsOfSales} months of memory sales first ({selling} so far)."; return q; }

            q.InProgress = s.Designs.Where(c => (c.Stage == DesignStage.Designing || c.Stage == DesignStage.Silicon) && Divisions.Of(d, c) == Divisions.Memory).ToList();
            q.Teams = s.DesignTeams.Where(t => q.InProgress.Any(c => c.Id == t.ProjectId)).ToList();
            if (q.Teams.Count == s.DesignTeams.Count && q.Teams.Count > 0)
            {
                q.Teams.RemoveAt(0);
                q.Warnings.Add("Your only design team stays with you; the new company hires its own engineers for the chips it takes.");
            }
            q.Engineers = Math.Max(4, q.Teams.Sum(t => t.Engineers));
            var chipIds = new HashSet<string>(q.Chips.Select(c => c.Id));
            q.Contracts = s.Contracts.Where(k => k.SupplierId == Market.Player && k.Status == ContractStatus.Active && chipIds.Contains(k.DesignId)).ToList();
            foreach (var c in q.Chips.Where(c => !q.Fabs.Any(f => f.NodeId == c.NodeId)))
                q.Warnings.Add($"The {c.Name} goes too, though none of the fabs that go makes it on {d.Node(c.NodeId).Name}.");
            foreach (var f in s.Fabs.Where(f => !ids.Contains(f.Id) && f.Allocations.Any(a => a.DesignId != null && chipIds.Contains(a.DesignId))))
                q.Warnings.Add($"{f.Name} stays with you and stops making memory.");

            q.BookValue = q.Fabs.Sum(f => f.BookValue);
            q.AssetValue = q.Fabs.Sum(f => f.BookValue + 0.25 * f.CapexReal * s.Inflation);
            q.Inventory = s.Inventory.Where(it => chipIds.Contains(it.DesignId)).Sum(it => it.Units * StockCost(s, it.DesignId));
            var div = Divisions.Results(s, Divisions.Memory, 12);
            q.AnnualRevenue = div.Months > 0 ? div.Revenue * 12.0 / div.Months : 0;
            q.AnnualProfit = div.Months > 0 ? div.Profit * 12.0 / div.Months : 0;
            q.StartingCash = q.Inventory * 0.8;
            q.Value = Math.Max(q.AssetValue, EarningsMultiple * Math.Max(0, q.AnnualProfit)) + q.StartingCash;
            q.Proceeds = q.Value * (1 - keep) * (1 - Fees);
            q.Gain = q.Proceeds - (1 - keep) * (q.BookValue + q.Inventory);
            return q;
        }

        static double StockCost(GameState s, string designId)
        {
            double c = s.Design(designId)?.Stats?.CostPerGoodDie ?? 0;
            return double.IsInfinity(c) || double.IsNaN(c) ? 0 : c;
        }

        /// <summary>
        /// Spins the memory division off as a company called <paramref name="name"/>: your released memory chips, the memory
        /// chips in design and the teams on them, the memory contracts and stock, and the fabs you choose go to it. You keep
        /// <paramref name="keep"/> of its shares and sell the rest to investors for cash. It may not be undercut by you in
        /// memory for five years.
        /// </summary>
        public static string SpinOff(GameData d, GameState s, IEnumerable<string> fabIds, double keep, string name)
        {
            var q = QuoteSpinOff(d, s, fabIds, keep);
            if (q.Problem != null) return q.Problem;
            name = name?.Trim();
            if (string.IsNullOrEmpty(name)) return "The new company needs a name.";
            if (name == s.CompanyName || s.Rivals.Any(x => x.Name == name) || d.Rivals.Any(x => x.Name == name)) return $"{name} is already taken.";

            string id = s.NewId("sub");
            var def = new RivalDef
            {
                Id = id,
                Name = name,
                Country = d.Location(q.Fabs[0].LocationId)?.Region,
                NodeLagYears = 0,
                PriceFactor = 1,
                Rep = s.Rep,
                StartShare = 0,
                MaxShare = 0.45,
                Engineers = q.Engineers,
                Segments = d.Segments.Where(x => x.Metric == Metric.Memory).Select(x => x.Id).ToList(),
            };
            var r = new RivalState
            {
                Id = id,
                Name = name,
                Rep = s.Rep,
                PriceFactor = 1,
                BasePriceFactor = 1,
                Capacity = Math.Max(Rivals.MinCapacity, q.Capacity),
                NodesReady = new List<string>(s.NodesReady),
                ProductionNodes = q.Fabs.Select(f => f.NodeId).Distinct().ToList(),
            };
            double year = s.YearF;
            string SegmentFor(ChipDesign c) =>
                d.Segments.Where(x => x.Metric == Metric.Memory && Math.Abs(x.NeedAt(year) - (c.Stats?.DramKbits ?? 0)) < 1e-6)
                          .OrderByDescending(x => x.Active(year)).Select(x => x.Id).FirstOrDefault() ?? def.Segments.FirstOrDefault();
            foreach (var c in q.Chips)
                r.Products.Add(new RivalProduct { Design = c, SegmentId = SegmentFor(c), ReleasedTick = c.ReleasedTick, CostReal = StockCost(s, c.Id) / s.Inflation });
            // the chip nearest to release carries on as its first project; the rest are folded into it
            var next = q.InProgress.OrderByDescending(c => c.Stage == DesignStage.Silicon).ThenBy(c => c.WeeksLeft).FirstOrDefault();
            if (next != null)
                r.Project = new RivalProject
                {
                    SegmentId = SegmentFor(next),
                    Design = next,
                    WeeksLeft = Math.Max(1, next.WeeksLeft) + (next.Stage == DesignStage.Silicon ? Rivals.LaunchWeeks / 2 : Rivals.LaunchWeeks),
                };

            var moved = new HashSet<string>(q.Chips.Concat(q.InProgress).Select(c => c.Id));
            var fabSet = new HashSet<string>(q.Fabs.Select(f => f.Id));

            // contracts and customers follow the chips; your open bids with them are withdrawn
            foreach (var k in q.Contracts)
            {
                var cs = Market.CustomerOf(s, k.CustomerId);
                if (cs != null && cs.SupplierId == Market.Player && cs.ContractId == k.Id) cs.SupplierId = id;
                k.SupplierId = id;
            }
            foreach (var rfq in s.Rfqs) rfq.Bids.RemoveAll(b => b.BidderId == Market.Player && b.DesignId != null && moved.Contains(b.DesignId));
            s.Listings.RemoveAll(l => moved.Contains(l.DesignId));
            s.Inventory.RemoveAll(it => moved.Contains(it.DesignId));

            // teams on memory chips go, and with them their engineers
            foreach (var t in q.Teams) s.DesignTeams.Remove(t);
            foreach (var c in q.InProgress)
            {
                var team = DesignOps.Team(s, c.TeamId);
                if (team != null && team.ProjectId == c.Id) team.ProjectId = null;
            }
            s.Designs.RemoveAll(c => moved.Contains(c.Id));

            // fabs that stay stop making the chips that left; fabs that go leave the books
            double running = 0, capexReal = 0;
            foreach (var f in s.Fabs)
            {
                if (fabSet.Contains(f.Id)) continue;
                f.Allocations.RemoveAll(a => a.ContractId == null && a.DesignId != null && moved.Contains(a.DesignId));
                f.Lots.RemoveAll(l => !l.Done && l.DesignId != null && moved.Contains(l.DesignId));
            }
            foreach (var f in q.Fabs)
            {
                running += FabOps.RunningCost(d, s, f) / s.Inflation;
                capexReal += f.CapexReal;
                foreach (var k in s.WaferContracts.Where(k => k.FabId == f.Id && k.Status == WaferContractStatus.Active).ToList())
                {
                    Foundry.EndContract(s, k, WaferContractStatus.Completed);
                    s.Log($"{d.Client(k.ClientId)?.Name}'s wafers move to {name} with {f.Name}.", 0);
                }
                f.Sold = true;
                f.SpunOffTo = id;
                f.Stage = FabStage.Closed;
                f.BookValue = 0;
                f.MonthlyDepreciation = 0;
                f.Allocations.Clear();
                f.Lots.RemoveAll(l => !l.Done || !l.Delivered);
            }

            s.Ledger.Cash += q.Proceeds;   // a share sale: cash, with the gain on the books
            if (Math.Abs(q.Gain) > 0.005) s.Ledger.Accrue(Accounts.SpinOff, q.Gain, Divisions.Memory);

            var sub = new Subsidiary
            {
                Id = id,
                Name = name,
                Def = def,
                Stake = keep,
                Basis = keep * (q.BookValue + q.Inventory),
                SpunOffTick = s.Tick,
                NonCompeteUntilMonth = s.MonthIndex + NonCompeteMonths,
                Cash = q.StartingCash,
                CapexPerChipReal = capexReal / Math.Max(1, r.Capacity),
                RunningPerChipReal = running / Math.Max(1, r.Capacity),
                LastCapacity = r.Capacity,
                FabNames = q.Fabs.Select(f => f.Name).ToList(),
            };
            Rivals.ScheduleNextNode(d, s, r, def);
            s.Rivals.Add(r);
            s.Subsidiaries.Add(sub);
            string kept = keep > 0 ? $"You keep {keep:P0} of it" : "You keep none of it";
            s.Log($"Your memory business becomes {name}, valued at {Format.Big(q.Value)}, with {q.Fabs.Count} fab{(q.Fabs.Count == 1 ? "" : "s")}, " +
                  $"{q.Chips.Count} chip{(q.Chips.Count == 1 ? "" : "s")} and {q.Contracts.Count} contract{(q.Contracts.Count == 1 ? "" : "s")}. " +
                  $"{kept} and investors pay {Format.Big(q.Proceeds)} for the rest. You've agreed not to sell memory for {NonCompeteMonths / 12} years.", 1);
            return null;
        }

        // ------------------------------------------------------------------ the subsidiary's month

        /// <summary>
        /// After the market has run: the subsidiary pays for the capacity it added and any fab it converted, its fabs'
        /// running costs, its engineers, research, overheads and interest; pays dividends from profit; and goes under if it
        /// stays over its credit line.
        /// </summary>
        public static void MonthEnd(GameData d, GameState s)
        {
            foreach (var sub in s.Subsidiaries.Where(x => !x.Failed && !x.Merged).ToList())
            {
                var r = Rivals.Get(s, sub.Id);
                if (r == null) continue;
                double infl = s.Inflation;
                var m = new SubsidiaryMonth { Month = s.MonthIndex };

                // new capacity has to be paid for: it only grows as far as cash and credit allow
                double perChip = sub.CapexPerChipReal * infl;
                double grown = r.Capacity - sub.LastCapacity;
                if (grown > 0 && perChip > 0)
                {
                    double room = Math.Max(0, sub.Cash + CreditLine(s, sub));
                    if (grown * perChip > room)
                    {
                        grown = room / perChip;
                        r.Capacity = sub.LastCapacity + grown;
                    }
                    m.Capex += grown * perChip;
                }
                // a fab conversion to a new node: a retool of all its capacity
                if (r.ConvertingNodeId != null && r.ConvertingNodeId != sub.LastConverting)
                    m.Capex += r.Capacity * perChip * FabOps.RetoolShare;

                m.Revenue = r.LastMonthRevenue;
                m.CostOfSales = r.LastMonthCost;
                m.Running = r.Capacity * sub.RunningPerChipReal * infl;
                m.Staff = sub.Def.Engineers * DesignOps.Salary * infl;
                m.Overhead = OverheadShare * m.Revenue + Finance.HeadOffice * 0.5 * infl;
                m.Research = ResearchShare * m.Revenue;
                m.Interest = sub.Cash < 0 ? -sub.Cash * (Finance.InterestRate(s) + InterestSpread) / 12 : 0;
                m.Profit = m.Revenue - m.CostOfSales - m.Running - m.Staff - m.Overhead - m.Research - m.Interest;
                m.Dividend = m.Profit > 0 && sub.Cash > 0 ? m.Profit * Math.Clamp(sub.PayoutRatio, 0, 1) : 0;
                sub.Cash += m.Profit - m.Dividend - m.Capex;

                double yours = m.Dividend * sub.Stake;
                if (yours > 0.005)
                {
                    s.Ledger.Book(Accounts.Dividends, yours, Divisions.Corporate);
                    sub.DividendsToYou += yours;
                }
                sub.LastCapacity = r.Capacity;
                sub.LastConverting = r.ConvertingNodeId;
                m.Capacity = r.Capacity;
                m.Used = r.Capacity * r.LastUtilisation;
                m.Cash = sub.Cash;
                sub.History.Add(m);
                if (sub.History.Count > 240) sub.History.RemoveAt(0);
                m.Value = Value(s, sub);

                if (sub.Cash < -CreditLine(s, sub))
                {
                    sub.DistressMonths++;
                    if (sub.DistressMonths == 1) s.Log($"{sub.Name} has gone past its credit line. Its lenders give it {DistressLimit} months.", 3);
                    if (sub.DistressMonths >= DistressLimit) Fail(d, s, sub);
                }
                else sub.DistressMonths = 0;
            }
        }

        static void Fail(GameData d, GameState s, Subsidiary sub)
        {
            sub.Failed = true;
            var r = Rivals.Get(s, sub.Id);
            if (r != null) s.Rivals.Remove(r);
            int month = s.MonthIndex;
            foreach (var k in s.Contracts.Where(k => k.SupplierId == sub.Id && k.Status == ContractStatus.Active).ToList())
            {
                k.Status = ContractStatus.Cancelled;
                var cs = Market.CustomerOf(s, k.CustomerId);
                var cust = d.Customer(k.CustomerId);
                if (cs != null && cust != null && cs.ContractId == k.Id) Market.Retender(s, cust, cs, month);
            }
            foreach (var cs in s.Customers.Where(c => c.SupplierId == sub.Id)) cs.SupplierId = Market.Others;
            foreach (var rfq in s.Rfqs) rfq.Bids.RemoveAll(b => b.BidderId == sub.Id);
            if (sub.Basis > 0.005) s.Ledger.Accrue(Accounts.SpinOff, -sub.Basis, Divisions.Memory);
            s.Log($"{sub.Name} goes bankrupt. Your {sub.Stake:P0} stake is worthless.", 3);
            sub.Basis = 0;
            sub.Stake = 0;
            sub.Cash = 0;
        }

        // ------------------------------------------------------------------ your stake

        public static double SellPrice(GameState s, Subsidiary sub, double share) => Value(s, sub) * share * (1 - SellDiscount);
        public static double BuyPrice(GameState s, Subsidiary sub, double share) => Value(s, sub) * share * (1 + BuyPremium);

        /// <summary>Sells <paramref name="share"/> of the whole company (0.1 = a tenth) from your stake to investors.</summary>
        public static string SellStake(GameState s, string id, double share)
        {
            var sub = Get(s, id);
            if (sub == null || sub.Failed) return "That company is gone.";
            if (share <= 0) return "Choose how much to sell.";
            if (share > sub.Stake + 1e-9) return $"You only own {sub.Stake:P0} of {sub.Name}.";
            share = Math.Min(share, sub.Stake);
            double price = SellPrice(s, sub, share);
            double basis = sub.Stake > 0 ? sub.Basis * share / sub.Stake : 0;
            s.Ledger.Cash += price;
            s.Ledger.Accrue(Accounts.SpinOff, price - basis, Divisions.Corporate);
            sub.Basis -= basis;
            sub.Stake -= share;
            if (sub.Stake < 1e-9) sub.Stake = 0;
            s.Log($"You sell {share:P0} of {sub.Name} for {Format.Big(price)}. You now own {sub.Stake:P0}.", 0);
            return null;
        }

        /// <summary>Buys <paramref name="share"/> of the whole company from other shareholders (they want a premium).</summary>
        public static string BuyStake(GameState s, string id, double share)
        {
            var sub = Get(s, id);
            if (sub == null || sub.Failed) return "That company is gone.";
            if (share <= 0) return "Choose how much to buy.";
            if (sub.Stake + share > 1 + 1e-9) return $"Only {1 - sub.Stake:P0} of {sub.Name} is in other hands.";
            double price = BuyPrice(s, sub, share);
            if (price > s.Cash) return $"That costs {Format.Big(price)}; you have {Format.Big(Math.Max(0, s.Cash))}.";
            s.Ledger.Cash -= price;   // an investment: cash out, no expense
            sub.Basis += price;
            sub.Stake = Math.Min(1, sub.Stake + share);
            s.Log($"You buy {share:P0} of {sub.Name} for {Format.Big(price)}. You now own {sub.Stake:P0}.", 0);
            return null;
        }

        /// <summary>What buying out the other shareholders costs (they want the buy premium).</summary>
        public static double MergeCost(GameState s, Subsidiary sub) => BuyPrice(s, sub, 1 - sub.Stake);

        /// <summary>
        /// With over half the shares, buys out the other shareholders and folds the company back into yours: its chips, fabs
        /// sized to its capacity, contracts, customers, patents and engineers. Your promise not to compete ends with it.
        /// </summary>
        public static string MergeBack(GameData d, GameState s, string id)
        {
            var sub = Get(s, id);
            if (sub == null || sub.Failed || sub.Merged) return "That company is gone.";
            if (sub.Stake <= 0.5) return $"You need more than half of {sub.Name} to merge it back; you own {sub.Stake:P0}.";
            double cost = MergeCost(s, sub);
            if (cost > s.Cash) return $"Buying out the other shareholders costs {Format.Big(cost)}; you have {Format.Big(Math.Max(0, s.Cash))}.";
            double cash = Math.Max(0, sub.Cash);
            string err = Scenarios.Absorb(d, s, id, becomeIt: false);
            if (err != null) return err;
            s.Ledger.Cash -= cost;
            s.Ledger.Cash += cash;   // its cash comes back with it (its debts are settled out of it)
            if (sub.Cash < 0) s.Ledger.Cash += sub.Cash;
            sub.Merged = true;
            sub.Stake = 0;
            sub.Basis = 0;
            s.Log($"{sub.Name} is part of {s.CompanyName} again. Buying out the other shareholders cost {Format.Big(cost)}.", 1);
            return null;
        }

        /// <summary>With control of the board (over half the shares) you set how much of its profit it pays out.</summary>
        public static string SetPayout(GameState s, string id, double ratio)
        {
            var sub = Get(s, id);
            if (sub == null || sub.Failed) return "That company is gone.";
            if (sub.Stake <= 0.5) return $"You need more than half of {sub.Name} to set its dividend.";
            if (ratio < 0 || ratio > 1) return "Pay out between 0% and 100% of profit.";
            sub.PayoutRatio = ratio;
            return null;
        }

        /// <summary>Why you can't sell a chip because a spun-off company has your promise not to compete, or null.</summary>
        public static string NonCompete(GameData d, GameState s, ChipDesign c)
        {
            if (c == null) return null;
            var sub = For(s, Divisions.Of(d, c));
            if (sub == null || s.MonthIndex > sub.NonCompeteUntilMonth) return null;
            return $"You agreed not to compete with {sub.Name} in memory until {Calendar.DateLabel(sub.NonCompeteUntilMonth * Calendar.WeeksPerMonth)}.";
        }
    }
}
