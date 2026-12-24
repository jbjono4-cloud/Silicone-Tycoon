using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    public enum PolicyKind
    {
        /// <summary>A government pays a share of fab construction in its locations.</summary>
        Subsidy,
        /// <summary>Chips made in some places pay a duty when sold to customers in others (contract bids).</summary>
        Tariff,
        /// <summary>Advanced chips may not be sold to customers in some countries.</summary>
        ExportControl,
        /// <summary>Equipment for the newest processes may not be shipped to fabs in some places.</summary>
        ToolControl,
    }

    /// <summary>A government policy from policies.json, in force from Year/Month to EndYear.</summary>
    public class PolicyDef
    {
        public string Id;
        public string Name;
        public PolicyKind Kind;
        public int Year;
        public int Month = 1;
        public int EndYear = 9999;
        /// <summary>Fab sites it applies to: where grants are paid, where tariffed chips are made, where tools may not go.</summary>
        public List<string> Locations = new List<string>();
        /// <summary>Countries of companies it applies to as makers (tariffs: rivals based there; tool controls: rivals whose fabs are there).</summary>
        public List<string> SupplierCountries = new List<string>();
        /// <summary>Customer countries it applies to (tariffs: the importing country; export controls: where chips may not go).</summary>
        public List<string> Countries = new List<string>();
        /// <summary>Countries whose own companies are untouched by an export control.</summary>
        public List<string> ExemptCountries = new List<string>();
        /// <summary>Markets it covers (empty: all).</summary>
        public List<string> Segments = new List<string>();
        /// <summary>Export and tool controls: processes at or finer than this.</summary>
        public double MaxNm;
        /// <summary>Subsidy: share of capex. Tariff: duty on the price. Export control: share of open-market demand the controlled chips lose.</summary>
        public double Rate;
        public string Text;
    }

    /// <summary>A maker of process equipment from tools.json whose tools the finest nodes can't run without, in short supply.</summary>
    public class ToolMakerDef
    {
        public string Id;
        public string Name;
        public string ToolName;
        public string Country;
        public int Year;
        /// <summary>Nodes at or finer than this need the tool.</summary>
        public double MaxNm;
        /// <summary>[[year, tools shipped a year]] to the whole industry.</summary>
        public double[][] Supply;
        /// <summary>Wafer starts a month one tool supports on such a node.</summary>
        public double WafersPerTool = 150;
        /// <summary>Share of each year's tools the rest of the industry has on order ahead of you.</summary>
        public double OthersShare = 0.85;
        public string Description;
    }

    /// <summary>
    /// Governments and equipment: fab subsidies, tariffs, export controls on chips and on tools, and the rationing of
    /// the scarce tools the newest processes need (a fab waits for its tools before it can start).
    /// </summary>
    public static class Policies
    {
        public static bool InForce(GameState s, PolicyDef p) =>
            p.Year > 0 && s.MonthIndex >= Calendar.MonthIndex(Calendar.TickOf(p.Year, p.Month)) && s.Year <= p.EndYear;

        static IEnumerable<PolicyDef> Active(GameData d, GameState s, PolicyKind k) => d.Policies.Where(p => p.Kind == k && InForce(s, p));

        static bool Covers(PolicyDef p, SegmentDef seg) => p.Segments.Count == 0 || (seg != null && p.Segments.Contains(seg.Id));

        /// <summary>Extra share of a new fab's cost that governments pay in a location.</summary>
        public static double FabSubsidy(GameData d, GameState s, string locationId) =>
            Active(d, s, PolicyKind.Subsidy).Where(p => p.Locations.Contains(locationId)).Sum(p => p.Rate);

        /// <summary>The tool control that stops a node being built in a location, if any.</summary>
        public static PolicyDef ToolBan(GameData d, GameState s, string locationId, ProcessNodeDef n) =>
            n == null ? null : Active(d, s, PolicyKind.ToolControl).FirstOrDefault(p => p.Locations.Contains(locationId) && n.FeatureNm <= p.MaxNm + 1e-9);

        /// <summary>The tool control that stops a rival based in this country moving to a node, if any.</summary>
        public static PolicyDef ToolBanFor(GameData d, GameState s, string country, ProcessNodeDef n) =>
            n == null || country == null ? null : Active(d, s, PolicyKind.ToolControl).FirstOrDefault(p => p.SupplierCountries.Contains(country) && n.FeatureNm <= p.MaxNm + 1e-9);

        /// <summary>Where a supplier's chip is made: your fabs (or foundry lines) producing it, else every fab you run; a rival: its home country.</summary>
        public static List<string> MadeIn(GameData d, GameState s, string supplierId, ChipDesign c)
        {
            if (supplierId != Market.Player) return new List<string>();
            var fabs = s.Fabs.Where(f => f.Stage != FabStage.Closed && c != null && f.NodeId == c.NodeId && f.Allocations.Any(a => a.DesignId == c.Id)).ToList();
            if (fabs.Count == 0) fabs = s.Fabs.Where(f => f.Stage != FabStage.Closed && (c == null || f.NodeId == c.NodeId)).ToList();
            return fabs.Select(f => f.LocationId).Distinct().ToList();
        }

        static string CountryOf(GameData d, GameState s, string supplierId) => supplierId == Market.Player ? null : Rivals.Def(d, s, supplierId)?.Country;

        /// <summary>Duty a customer pays on a supplier's chips (0 when none applies).</summary>
        public static double Tariff(GameData d, GameState s, CustomerDef cust, string supplierId, ChipDesign c)
        {
            if (cust == null) return 0;
            var made = MadeIn(d, s, supplierId, c);
            string home = CountryOf(d, s, supplierId);
            double rate = 0;
            foreach (var p in Active(d, s, PolicyKind.Tariff).Where(p => p.Countries.Contains(cust.Country) && Covers(p, d.Segment(cust.SegmentId))))
            {
                bool hit = home != null ? p.SupplierCountries.Contains(home) : made.Count > 0 && made.All(p.Locations.Contains);
                if (hit) rate = Math.Max(rate, p.Rate);
            }
            return rate;
        }

        /// <summary>The export control a chip falls under in a market, for a supplier (exempt companies are skipped), if any.</summary>
        public static PolicyDef ExportControl(GameData d, GameState s, SegmentDef seg, string supplierId, ChipDesign c)
        {
            if (c == null || seg == null) return null;
            var n = d.Node(c.NodeId);
            if (n == null) return null;
            string home = CountryOf(d, s, supplierId);
            return Active(d, s, PolicyKind.ExportControl).FirstOrDefault(p => Covers(p, seg) && n.FeatureNm <= p.MaxNm + 1e-9 && (home == null || !p.ExemptCountries.Contains(home)));
        }

        /// <summary>Why a supplier may not sell this chip to this customer, or null.</summary>
        public static string Blocked(GameData d, GameState s, CustomerDef cust, string supplierId, ChipDesign c)
        {
            if (cust == null) return null;
            var p = ExportControl(d, s, d.Segment(cust.SegmentId), supplierId, c);
            return p != null && p.Countries.Contains(cust.Country) ? $"{p.Name}: chips on {d.Node(c.NodeId).Name} or finer can't be sold to customers in {cust.Country}." : null;
        }

        /// <summary>Share of open-market demand a chip can still reach under export controls.</summary>
        public static double OpenMarketReach(GameData d, GameState s, SegmentDef seg, string supplierId, ChipDesign c)
        {
            var p = ExportControl(d, s, seg, supplierId, c);
            return p == null ? 1 : Math.Max(0, 1 - p.Rate);
        }

        // ------------------------------------------------------------------ scarce tools

        /// <summary>Tools of a maker a fab on this node needs (0 when the node doesn't need them).</summary>
        public static int ToolsNeeded(GameData d, ToolMakerDef t, ProcessNodeDef n, int capacity) =>
            n != null && n.FeatureNm <= t.MaxNm + 1e-9 ? (int)Math.Ceiling(capacity / Math.Max(1, t.WafersPerTool)) : 0;

        public static ToolMakerDef ToolFor(GameData d, ProcessNodeDef n) => d.Tools.Where(t => n != null && n.FeatureNm <= t.MaxNm + 1e-9).OrderBy(t => t.MaxNm).FirstOrDefault();

        /// <summary>Tools you can expect a month: what's left after the rest of the industry's orders.</summary>
        public static double MonthlyAllocation(GameState s, ToolMakerDef t) =>
            s.Year < t.Year ? 0 : Curves.At(t.Supply, s.YearF) * (1 - t.OthersShare) / 12.0;

        /// <summary>Months until a new fab's tools are all in, given the fabs already waiting.</summary>
        public static double MonthsForTools(GameData d, GameState s, string nodeId, int capacity)
        {
            var n = d.Node(nodeId);
            var t = ToolFor(d, n);
            if (t == null) return 0;
            int need = ToolsNeeded(d, t, n, capacity);
            double queued = s.Fabs.Where(f => f.Stage == FabStage.Construction && f.ToolId == t.Id).Sum(f => Math.Max(0, f.ToolsNeeded - f.ToolsReceived));
            double per = MonthlyAllocation(s, t);
            return per <= 0 ? double.PositiveInfinity : Math.Max(0, (need + queued - s.ToolCredit.GetValueOrDefault(t.Id)) / per);
        }

        /// <summary>Called when a fab is ordered or retooled: notes the tools it has to wait for.</summary>
        public static void OrderTools(GameData d, GameState s, Fab f)
        {
            var n = d.Node(f.NodeId);
            var t = ToolFor(d, n);
            f.ToolId = t?.Id;
            f.ToolsNeeded = t == null ? 0 : ToolsNeeded(d, t, n, f.Capacity);
            f.ToolsReceived = 0;
        }

        public static void MonthEnd(GameData d, GameState s)
        {
            foreach (var p in d.Policies.Where(p => InForce(s, p) && !s.PoliciesAnnounced.Contains(p.Id)))
            {
                s.PoliciesAnnounced.Add(p.Id);
                if (p.Text != null) s.Log($"{p.Name}: {p.Text}", p.Kind == PolicyKind.Subsidy ? 1 : 2);
            }
            foreach (var t in d.Tools)
            {
                double credit = s.ToolCredit.GetValueOrDefault(t.Id) + MonthlyAllocation(s, t);
                foreach (var f in s.Fabs.Where(f => f.Stage == FabStage.Construction && f.ToolId == t.Id && f.ToolsReceived < f.ToolsNeeded).OrderBy(f => f.OrderedTick))
                {
                    int give = Math.Min(f.ToolsNeeded - f.ToolsReceived, (int)Math.Floor(credit));
                    if (give <= 0) break;
                    f.ToolsReceived += give;
                    credit -= give;
                    if (f.ToolsReceived >= f.ToolsNeeded) s.Log($"{f.Name} has all {f.ToolsNeeded} of its {t.ToolName}.", 1);
                }
                // nobody waiting: what you don't take goes to others
                if (!s.Fabs.Any(f => f.Stage == FabStage.Construction && f.ToolId == t.Id && f.ToolsReceived < f.ToolsNeeded)) credit = Math.Min(credit, 1);
                s.ToolCredit[t.Id] = credit;
            }
        }
    }
}
