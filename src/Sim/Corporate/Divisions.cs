using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    /// <summary>
    /// The company's business lines, each with its own profit and loss. A chip belongs to the memory division if it has a
    /// DRAM array, to graphics if it has a graphics unit (and so do graphics cards), otherwise to logic; foundry work (other companies' wafers and custom chips) is its own division; what
    /// belongs to no line (head office, interest, process research) is corporate.
    /// </summary>
    public static class Divisions
    {
        public const string Logic = "logic";
        public const string Memory = "memory";
        public const string Graphics = "graphics";
        public const string FoundryWork = "foundry";
        public const string Corporate = "corporate";

        public static readonly string[] All = { Logic, Memory, Graphics, FoundryWork, Corporate };

        public static string Name(string div) => div switch
        {
            Logic => "Logic chips",
            Memory => "Memory",
            Graphics => "Graphics",
            FoundryWork => "Foundry services",
            _ => "Corporate",
        };

        /// <summary>The division a chip belongs to: memory if it holds DRAM, graphics if it has a graphics unit, else logic.</summary>
        public static string Of(GameData d, ChipDesign c)
        {
            if (c == null) return Corporate;
            if (c.Stats != null) return c.Stats.DramKbits > 0 ? Memory : c.Stats.GraphicsUnits > 0 ? Graphics : Logic;
            if (d != null && c.Blocks.Any(p => d.Block(p.BlockId)?.Kind == BlockKind.Dram)) return Memory;
            if (d != null && c.Blocks.Any(p => d.Block(p.BlockId)?.Kind == BlockKind.Graphics)) return Graphics;
            return Logic;
        }

        public static string OfDesign(GameData d, GameState s, string designId) => designId == null ? Corporate : Of(d, s.Design(designId));

        public static string OfSegment(SegmentDef seg) => seg?.Metric == Metric.Memory ? Memory : seg?.Metric == Metric.Graphics ? Graphics : Logic;

        /// <summary>A design team's division: that of the chip it's working on, or logic when it's free.</summary>
        public static string OfTeam(GameData d, GameState s, DesignTeam t) =>
            t?.ProjectId != null && s.Design(t.ProjectId) is ChipDesign c ? Of(d, c) : Logic;

        /// <summary>
        /// How a fab's costs split between divisions: each product's share of the fab's capacity goes to that product's
        /// division, foundry clients' wafers to foundry services, and idle capacity to the fab's main division.
        /// </summary>
        public static List<(string div, double share)> FabShares(GameData d, GameState s, Fab f)
        {
            var parts = new Dictionary<string, double>();
            double cap = Math.Max(1, Math.Max(f.Capacity, f.PlannedStarts));
            foreach (var a in f.Allocations.Where(a => a.Starts > 0))
            {
                string div = a.ContractId != null ? FoundryWork : a.DesignId != null ? OfDesign(d, s, a.DesignId) : Home(d, s, f);
                parts.TryGetValue(div, out var v);
                parts[div] = v + a.Starts / cap;
            }
            double used = parts.Values.Sum();
            if (used < 1)
            {
                string home = Home(d, s, f);
                parts.TryGetValue(home, out var v);
                parts[home] = v + (1 - used);
            }
            return parts.Select(kv => (kv.Key, kv.Value)).ToList();
        }

        /// <summary>A fab's main division: the one with most of its wafer starts (logic for an idle fab).</summary>
        public static string Home(GameData d, GameState s, Fab f)
        {
            var best = f.Allocations.Where(a => a.Starts > 0 && (a.ContractId != null || a.DesignId != null))
                        .GroupBy(a => a.ContractId != null ? FoundryWork : OfDesign(d, s, a.DesignId))
                        .Select(g => (div: g.Key, starts: g.Sum(a => a.Starts)))
                        .OrderByDescending(x => x.starts).FirstOrDefault();
            return best.div ?? Logic;
        }

        /// <summary>Books a fab's cost (or income) split between the divisions it serves.</summary>
        public static void BookFab(GameData d, GameState s, Fab f, string account, double amount, bool accrue = false)
        {
            foreach (var (div, share) in FabShares(d, s, f))
            {
                if (accrue) s.Ledger.Accrue(account, amount * share, div);
                else s.Ledger.Book(account, amount * share, div);
            }
        }

        public class Summary
        {
            public string Division;
            public double Revenue;
            public double Costs;
            public double Profit;
            public double LastMonthProfit;
            public int Months;
        }

        /// <summary>A division's revenue, costs and profit over the last <paramref name="months"/> closed months.</summary>
        public static Summary Results(GameState s, string div, int months = 12)
        {
            var list = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - months)).ToList();
            var r = new Summary { Division = div };
            foreach (var m in list)
            {
                if (m.Divisions == null || !m.Divisions.TryGetValue(div, out var lines)) continue;
                r.Months++;
                r.Revenue += lines.Values.Where(v => v > 0).Sum();
                r.Costs -= lines.Values.Where(v => v < 0).Sum();
            }
            r.Profit = r.Revenue - r.Costs;
            var last = s.Ledger.LastMonth;
            if (last?.Divisions != null && last.Divisions.TryGetValue(div, out var ll)) r.LastMonthProfit = ll.Values.Sum();
            return r;
        }

        /// <summary>Divisions that have had any business in the last year, in display order.</summary>
        public static List<string> Active(GameState s) =>
            All.Where(div => s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12))
                              .Any(m => m.Divisions != null && m.Divisions.TryGetValue(div, out var l) && l.Values.Any(v => Math.Abs(v) > 0.005))).ToList();
    }
}
