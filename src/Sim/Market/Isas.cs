using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    /// <summary>
    /// An instruction set (or a GPU compute platform) from isas.json. Its owner decides who may use it and on what terms;
    /// one with no owner is open to all.
    /// </summary>
    public class IsaDef
    {
        public string Id;
        public string Name;
        public int Year = 1970;
        /// <summary>Rival that owns it (null: open, free to anyone).</summary>
        public string OwnerId;
        /// <summary>A GPU compute platform (software for accelerators) rather than a processor instruction set.</summary>
        public bool Platform;
        /// <summary>Whether the owner licenses it to other chip makers, and in which years.</summary>
        public bool Licensable;
        public int LicenseFrom = 1970;
        public int LicenseUntil = 9999;
        /// <summary>Up-front architecture license fee, 1970 dollars.</summary>
        public double Fee;
        /// <summary>Royalty on the revenue of every chip that uses it.</summary>
        public double Royalty;
        public string Description;
    }

    /// <summary>Your license to make chips with another company's instruction set or platform.</summary>
    public class IsaLicense
    {
        public string IsaId;
        public int Month;
        public double Royalty;
        public double PaidTotal;
    }

    /// <summary>
    /// Instruction sets and software ecosystems. Every chip runs an instruction set (and an accelerator a GPU compute
    /// platform). In markets where software matters, buyers favour chips whose software base is big: each market keeps an
    /// installed base per instruction set (chips sold, slowly retiring, plus what owners spend on compilers and developer
    /// programmes), and a chip's appeal is scaled by its base against the leader's. A newcomer's own instruction set starts
    /// with nothing; license the leader's (if its owner will), use an open one, or pay to build your own base. Owners of an
    /// instruction set can license it out: rivals with too little software of their own adopt it and pay royalties.
    /// </summary>
    public static class Isas
    {
        public const string OwnPrefix = "own:";
        /// <summary>A newcomer with no software base keeps this share of a leader's appeal (before the market's weight).</summary>
        public const double Floor = 0.3;
        /// <summary>Share of the installed base retired every month as machines are replaced.</summary>
        public const double MonthlyRetire = 0.015;
        /// <summary>Spending on software support: dollars per chip-equivalent of installed base, as a share of the going chip price.</summary>
        public const double InvestCostPerUnit = 0.6;
        /// <summary>The most you can charge others for your own instruction set.</summary>
        public const double MaxOwnRoyalty = 0.1;
        /// <summary>Rivals adopt your instruction set when it holds this share of a market's base and theirs holds under AdoptBelow.</summary>
        public const double AdoptAbove = 0.4, AdoptBelow = 0.1;
        /// <summary>Months of a rival's starting sales seeded into a market's base at the start of a game.</summary>
        public const double SeedMonths = 24;

        public static string Own(string companyId) => OwnPrefix + companyId;
        public static string PlayerOwn => Own(Market.Player);
        static string Key(string segId, string sw) => segId + "|" + sw;

        public static string Name(GameData d, GameState s, string id)
        {
            if (id == null) return "none";
            if (id == PlayerOwn) return $"{s.CompanyName}'s own";
            if (id.StartsWith(OwnPrefix)) return $"{Market.SupplierName(s, id.Substring(OwnPrefix.Length))}'s own";
            return d.Isa(id)?.Name ?? id;
        }

        /// <summary>Whether the player owns this instruction set (its own, or one that came with a company taken over).</summary>
        public static bool PlayerOwns(GameState s, string id) => id == PlayerOwn || s.OwnedIsas.Contains(id);

        /// <summary>The software a supplier's chip runs in a market: its platform in accelerator markets, else its instruction set.</summary>
        public static string SoftwareOf(GameData d, GameState s, SegmentDef seg, string supplierId, ChipDesign chip)
        {
            if (seg.SoftwarePlatform)
            {
                if (chip?.Platform != null) return chip.Platform;
                if (supplierId != Market.Player && Rivals.Def(d, s, supplierId)?.Platform is string p && Ready(d, s, p)) return p;
                return Own(supplierId);
            }
            if (chip?.Isa != null) return chip.Isa;
            if (supplierId != Market.Player)
            {
                if (s.RivalIsa.TryGetValue(supplierId, out var adopted)) return adopted;
                if (Rivals.Def(d, s, supplierId)?.Isa is string i && Ready(d, s, i)) return i;
            }
            return Own(supplierId);
        }

        static bool Ready(GameData d, GameState s, string id) => d.Isa(id) is IsaDef x ? s.Year >= x.Year : true;

        /// <summary>The installed base in a market for one software (chips, with investment counted as chips).</summary>
        public static double Base(GameState s, string segId, string sw) => s.Software.TryGetValue(Key(segId, sw), out var v) ? v : 0;

        /// <summary>Every software with a base in a market, biggest first, with its share of the total.</summary>
        public static List<(string sw, double share)> Shares(GameState s, string segId)
        {
            string prefix = segId + "|";
            var list = s.Software.Where(kv => kv.Key.StartsWith(prefix) && kv.Value > 0).Select(kv => (sw: kv.Key.Substring(prefix.Length), v: kv.Value)).ToList();
            double total = list.Sum(x => x.v);
            return list.OrderByDescending(x => x.v).Select(x => (x.sw, total > 0 ? x.v / total : 0)).ToList();
        }

        /// <summary>How buyers scale a chip's appeal for its software: 1 for the leader (or where software doesn't matter), down to Floor^weight with no base.</summary>
        public static double Factor(GameState s, SegmentDef seg, string sw)
        {
            if (seg == null || seg.SoftwareWeight <= 0 || sw == null) return 1;
            string prefix = seg.Id + "|";
            double max = 0;
            foreach (var kv in s.Software) if (kv.Key.StartsWith(prefix) && kv.Value > max) max = kv.Value;
            if (max <= 0) return 1;
            double rel = Math.Min(1, Base(s, seg.Id, sw) / max);
            return Math.Pow(Floor + (1 - Floor) * rel, seg.SoftwareWeight);
        }

        public static double FactorFor(GameData d, GameState s, SegmentDef seg, string supplierId, ChipDesign chip) =>
            seg == null || seg.SoftwareWeight <= 0 ? 1 : Factor(s, seg, SoftwareOf(d, s, seg, supplierId, chip));

        /// <summary>Chips sold: they join the market's base. A rival selling on your instruction set pays you its royalty.</summary>
        public static void Sold(GameData d, GameState s, SegmentDef seg, string supplierId, ChipDesign chip, double units, double revenue)
        {
            if (seg == null || seg.SoftwareWeight <= 0 || units <= 0) return;
            string sw = SoftwareOf(d, s, seg, supplierId, chip);
            s.Software[Key(seg.Id, sw)] = Base(s, seg.Id, sw) + units;
            if (supplierId != Market.Player && PlayerOwns(s, sw) && s.OwnIsaRoyalty > 0 && revenue > 0)
            {
                double fee = revenue * s.OwnIsaRoyalty;
                s.Ledger.Book(Accounts.IsaLicenses, fee, Divisions.Corporate);
                s.IsaIncomeThisMonth += fee;
                var r = Rivals.Get(s, supplierId);
                if (r != null) r.CostThisMonth += fee;
            }
        }

        // ------------------------------------------------------------------ licensing

        public static IsaLicense License(GameState s, string id) => s.IsaLicenses.FirstOrDefault(l => l.IsaId == id);

        /// <summary>Whether the player may design chips on this instruction set or platform now.</summary>
        public static bool CanUse(GameData d, GameState s, string id)
        {
            if (id == null || PlayerOwns(s, id)) return true;
            if (id.StartsWith(OwnPrefix)) return false;   // another company's own
            var x = d.Isa(id);
            if (x == null || s.Year < x.Year) return false;
            return x.OwnerId == null || License(s, id) != null || (x.OwnerId != null && s.RemovedRivals.Contains(x.OwnerId) && s.OwnedIsas.Contains(id));
        }

        /// <summary>Instruction sets (or platforms) the player can design with this year: its own first.</summary>
        public static List<string> Usable(GameData d, GameState s, bool platform) =>
            new[] { PlayerOwn }.Concat(s.OwnedIsas.Where(id => d.Isa(id)?.Platform == platform))
                .Concat(d.Isas.Where(x => x.Platform == platform && CanUse(d, s, x.Id)).Select(x => x.Id)).Distinct().ToList();

        public sealed class Quote
        {
            public string Problem;
            public double Fee;
            public double Royalty;
        }

        public static Quote QuoteLicense(GameData d, GameState s, string id)
        {
            var q = new Quote();
            var x = d.Isa(id);
            if (x == null) { q.Problem = "There's no such instruction set."; return q; }
            if (s.Year < x.Year) q.Problem = $"{x.Name} arrives in {x.Year}.";
            else if (x.OwnerId == null) q.Problem = $"{x.Name} is open: anyone can use it without a license.";
            else if (PlayerOwns(s, id)) q.Problem = $"You own {x.Name}.";
            else if (License(s, id) != null) q.Problem = $"You already license {x.Name}.";
            else if (!x.Licensable) q.Problem = $"{Market.SupplierName(s, x.OwnerId)} doesn't license {x.Name} to anyone.";
            else if (s.Year < x.LicenseFrom || s.Year > x.LicenseUntil)
                q.Problem = s.Year < x.LicenseFrom ? $"{Market.SupplierName(s, x.OwnerId)} starts licensing {x.Name} in {x.LicenseFrom}."
                                                   : $"{Market.SupplierName(s, x.OwnerId)} stopped licensing {x.Name} after {x.LicenseUntil}: it keeps the market to itself now.";
            q.Fee = x.Fee * s.Inflation;
            q.Royalty = x.Royalty;
            return q;
        }

        public static string TakeLicense(GameData d, GameState s, string id)
        {
            var q = QuoteLicense(d, s, id);
            if (q.Problem != null) return q.Problem;
            if (s.Cash < q.Fee) return $"The license fee is {Format.Big(q.Fee)}; you have {Format.Big(s.Cash)}.";
            s.Ledger.Book(Accounts.IsaLicenses, -q.Fee, Divisions.Corporate);
            s.IsaLicenses.Add(new IsaLicense { IsaId = id, Month = s.MonthIndex, Royalty = q.Royalty });
            s.Log($"You license {d.Isa(id).Name} for {Format.Big(q.Fee)} and {q.Royalty:P1} of the revenue of every chip that uses it.", 1);
            return null;
        }

        /// <summary>What you charge rivals for your own instruction set (0 keeps it to yourself).</summary>
        public static string SetOwnRoyalty(GameState s, double rate)
        {
            if (rate < 0 || rate > MaxOwnRoyalty + 1e-9) return $"Set a royalty between 0 and {MaxOwnRoyalty:P0}.";
            s.OwnIsaRoyalty = rate;
            if (rate <= 0)
                foreach (var k in s.RivalIsa.Where(kv => PlayerOwns(s, kv.Value)).Select(kv => kv.Key).ToList()) s.RivalIsa.Remove(k);
            return null;
        }

        /// <summary>Spend on compilers, operating system ports and developer programmes: it counts as installed base.</summary>
        public static string Invest(GameData d, GameState s, string segId, string sw, double amount)
        {
            var seg = d.Segment(segId);
            if (seg == null || seg.SoftwareWeight <= 0) return "Software doesn't decide sales in that market.";
            if (!PlayerOwns(s, sw) && License(s, sw) == null) return "You can only fund software for an instruction set you own or license.";
            if (amount <= 0) return "Choose an amount.";
            if (s.Cash < amount) return $"You have {Format.Big(s.Cash)}.";
            double perUnit = Market.ExpectedPrice(seg, s.YearF) * InvestCostPerUnit;
            if (perUnit <= 0) return "That market isn't open yet.";
            s.Ledger.Book(Accounts.Software, -amount, Divisions.Corporate);
            s.Software[Key(segId, sw)] = Base(s, segId, sw) + amount / perUnit;
            s.Log($"You fund {Format.Big(amount)} of {seg.Name.ToLowerInvariant()} software for {Name(d, s, sw)}: tools, ports and developer support.", 1);
            return null;
        }

        // ------------------------------------------------------------------ the month

        public static void Init(GameData d, GameState s)
        {
            double year = s.YearF;
            foreach (var seg in d.Segments.Where(x => x.SoftwareWeight > 0 && x.Active(year)))
                foreach (var r in d.Rivals.Where(r => r.From <= s.Year && r.Segments.Contains(seg.Id)))
                {
                    string sw = SoftwareOf(d, s, seg, r.Id, null);
                    s.Software[Key(seg.Id, sw)] = Base(s, seg.Id, sw) + r.StartShare * seg.DemandAt(year) * SeedMonths;
                }
        }

        /// <summary>Runs before patents close the month (it reads each chip's revenue this month).</summary>
        public static void MonthEnd(GameData d, GameState s)
        {
            foreach (var k in s.Software.Keys.ToList()) s.Software[k] *= 1 - MonthlyRetire;

            // royalties on your chips that use licensed instruction sets and platforms
            foreach (var c in s.Designs.Where(c => s.ChipRevenue.ContainsKey(c.Id)))
            {
                double revenue = s.ChipRevenue[c.Id];
                foreach (var id in new[] { c.Isa, c.Platform }.Where(x => x != null).Distinct())
                {
                    var lic = License(s, id);
                    if (lic == null || PlayerOwns(s, id) || revenue <= 0) continue;
                    double pay = revenue * lic.Royalty;
                    s.Ledger.Book(Accounts.IsaLicenses, -pay, Divisions.Of(d, c));
                    lic.PaidTotal += pay;
                }
            }

            // rivals short of software adopt yours when it leads and you license it
            if (s.OwnIsaRoyalty > 0)
                foreach (var r in s.Rivals.Where(r => !s.RivalIsa.ContainsKey(r.Id)))
                {
                    var def = Rivals.Def(d, s, r.Id);
                    if (def == null) continue;
                    foreach (var seg in d.Segments.Where(x => x.SoftwareWeight >= 0.5 && !x.SoftwarePlatform && x.Active(s.YearF) && def.Segments.Contains(x.Id)))
                    {
                        var shares = Shares(s, seg.Id);
                        double mine = shares.Where(x => PlayerOwns(s, x.sw)).Sum(x => x.share);
                        string theirsId = SoftwareOf(d, s, seg, r.Id, null);
                        double theirs = shares.Where(x => x.sw == theirsId).Sum(x => x.share);
                        if (mine < AdoptAbove || theirs >= AdoptBelow || PlayerOwns(s, theirsId)) continue;
                        s.RivalIsa[r.Id] = PlayerOwn;
                        s.Log($"{r.Name} licenses your instruction set for its {seg.Name.ToLowerInvariant()} chips: you'll earn {s.OwnIsaRoyalty:P1} of what they sell.", 1);
                        break;
                    }
                }
            s.IsaIncomeLastMonth = s.IsaIncomeThisMonth;
            s.IsaIncomeThisMonth = 0;
        }

        /// <summary>Taking over a company brings its instruction sets with it.</summary>
        public static void OnTakeOver(GameData d, GameState s, string rivalId)
        {
            foreach (var x in d.Isas.Where(x => x.OwnerId == rivalId))
                if (!s.OwnedIsas.Contains(x.Id)) s.OwnedIsas.Add(x.Id);
            s.IsaLicenses.RemoveAll(l => d.Isa(l.IsaId)?.OwnerId == rivalId);
            // the licenses it held to other owners' instruction sets carry over
            var def = d.Rival(rivalId);
            foreach (var id in new[] { def?.Isa, def?.Platform }.Where(x => x != null))
            {
                var x = d.Isa(id);
                if (x == null || x.OwnerId == null || PlayerOwns(s, id) || License(s, id) != null) continue;
                s.IsaLicenses.Add(new IsaLicense { IsaId = id, Month = s.MonthIndex, Royalty = x.Royalty });
            }
            if (s.RivalIsa.TryGetValue(rivalId, out var adopted) && !PlayerOwns(s, adopted) && d.Isa(adopted) != null && License(s, adopted) == null)
                s.IsaLicenses.Add(new IsaLicense { IsaId = adopted, Month = s.MonthIndex, Royalty = d.Isa(adopted).Royalty });
            s.RivalIsa.Remove(rivalId);
            // its own unnamed instruction set's software base becomes yours
            foreach (var key in s.Software.Keys.Where(k => k.EndsWith("|" + Own(rivalId))).ToList())
            {
                string seg = key.Substring(0, key.IndexOf('|'));
                s.Software[Key(seg, PlayerOwn)] = Base(s, seg, PlayerOwn) + s.Software[key];
                s.Software.Remove(key);
            }
        }
    }
}
