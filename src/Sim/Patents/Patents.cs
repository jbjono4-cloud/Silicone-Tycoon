using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    /// <summary>A patent on a block: whoever first released a chip with it (or its historical inventor) holds it.</summary>
    public class Patent
    {
        public string BlockId;
        /// <summary><see cref="Market.Player"/>, a rival id, or null for prior art nobody can claim.</summary>
        public string HolderId;
        public int FiledMonth;
        public int GrantedMonth;
        public int ExpiresMonth;
        /// <summary>Thrown out in court: anyone may use the block.</summary>
        public bool Invalidated;
        /// <summary>Your patents: what rivals pay, as a share of the revenue of chips using the block.</summary>
        public double Rate = Patents.DefaultRate;
        /// <summary>Your patents: you license nobody, so rivals design around it.</summary>
        public bool Exclusive;
        /// <summary>Royalties it brought you last month.</summary>
        public double LastMonthIncome;
        public double TotalIncome;
        /// <summary>You lost in court over it: a license now costs more.</summary>
        public bool AfterVerdict;
    }

    /// <summary>Your license to use another company's patented block, at a royalty on the revenue of your chips that use it.</summary>
    public class PatentLicense
    {
        public string HolderId;
        public string BlockId;
        public double Rate;
        public int SinceMonth;
        public double Paid;
        public double LastMonthPaid;
    }

    /// <summary>
    /// Patents and licensing. The first chip released with a new block files a patent on it (blocks of 1970 are prior art);
    /// historically important blocks are filed by their inventor in the year they appear. A patent is granted two years
    /// after filing and runs 17 years from grant. Your chips pay royalties on licensed blocks, or infringe and risk being
    /// sued; rivals pay you royalties on your patents unless you keep them exclusive, in which case they design around them.
    /// </summary>
    public static class Patents
    {
        public const int GrantMonths = 24;
        public const int LifeMonths = 17 * 12;
        public const double DefaultRate = 0.04;
        /// <summary>A rival charges this much more to a company competing in its own markets.</summary>
        public const double CompetitorMarkup = 1.5;
        /// <summary>Above this rate rivals design around your patent instead of paying.</summary>
        public const double MaxRateRivalsPay = 0.08;
        /// <summary>Monthly chance a holder notices an infringing chip that's selling.</summary>
        public const double SueChance = 0.06;
        /// <summary>Settling: back royalties at this multiple of the holder's rate, and a license at it from now on.</summary>
        public const double SettleMultiple = 1.5;
        public const double FightWinChance = 0.35;
        public const double DamagesMultiple = 3;
        /// <summary>A license taken after losing in court costs this multiple of the rate.</summary>
        public const double AfterVerdictMultiple = 2;
        /// <summary>Lawyers' fees to fight a case, 1970 dollars.</summary>
        public const double LegalFees = 300_000;

        public static Patent Get(GameState s, string blockId) => s.Patents.FirstOrDefault(p => p.BlockId == blockId);

        public static bool Active(GameState s, Patent p) =>
            p != null && p.HolderId != null && !p.Invalidated && s.MonthIndex >= p.GrantedMonth && s.MonthIndex < p.ExpiresMonth;

        /// <summary>Blocks that can be patented: anything newer than the 1970 basics.</summary>
        public static bool Patentable(BlockDef b) => b != null && b.Year > Calendar.StartYear;

        public static string HolderName(GameData d, GameState s, string holderId) =>
            holderId == null ? "nobody" : holderId == Market.Player ? s.CompanyName : Rivals.Get(s, holderId)?.Name ?? d.Rival(holderId)?.Name ?? holderId;

        static Patent File(GameState s, string blockId, string holderId, int month)
        {
            var p = new Patent { BlockId = blockId, HolderId = holderId, FiledMonth = month, GrantedMonth = month + GrantMonths, ExpiresMonth = month + GrantMonths + LifeMonths };
            s.Patents.Add(p);
            return p;
        }

        /// <summary>Who holds an inventor's patents now: the rival, or you if you took it over.</summary>
        static string InventorHolder(GameState s, string rivalId) =>
            s.RemovedRivals.Contains(rivalId) ? Market.Player : rivalId;

        /// <summary>At the start of a game: patents on blocks invented before it (by their inventors), so later starts begin with the IP landscape of the day.</summary>
        public static void Init(GameData d, GameState s)
        {
            int start = s.MonthIndex;
            foreach (var b in d.Blocks.Where(b => Patentable(b) && b.Year < s.Year && Get(s, b.Id) == null))
            {
                int filed = Calendar.MonthIndex(Calendar.TickOf(b.Year));
                File(s, b.Id, b.Inventor != null && d.Rival(b.Inventor) != null ? InventorHolder(s, b.Inventor) : null, filed);
            }
        }

        /// <summary>A chip was released: its owner files on every new block nobody has filed on.</summary>
        public static void OnRelease(GameData d, GameState s, string holderId, ChipDesign c)
        {
            foreach (var id in c.Blocks.Select(p => p.BlockId).Distinct())
            {
                var b = d.Block(id);
                if (!Patentable(b) || Get(s, id) != null) continue;
                if (b.Inventor != null && d.Rival(b.Inventor) != null && d.Rival(b.Inventor).From <= s.Year) continue;   // its inventor files in its year
                File(s, id, holderId, s.MonthIndex);
                if (holderId == Market.Player)
                    s.Log($"You file a patent on the {b.Name}: granted in two years, it then runs for 17. Set what rivals pay on the Patents tab.", 1);
            }
        }

        /// <summary>The rate a holder charges you for a block.</summary>
        public static double RateFor(GameData d, GameState s, Patent p)
        {
            var def = Rivals.Def(d, s, p.HolderId);
            double rate = def?.LicenseRate ?? DefaultRate;
            bool rivalsYou = def != null && def.Segments.Any(seg => s.Designs.Any(c => c.Stage == DesignStage.Released && UsesBlock(c, p.BlockId)
                                                                                    && Market.QualifiesIn(d, s, d.Segment(seg), c, Binning.BinsFor(c)[0].Name, s.YearF)));
            return rivalsYou ? rate * CompetitorMarkup : rate;
        }

        public static bool UsesBlock(ChipDesign c, string blockId) => c.Blocks.Any(p => p.BlockId == blockId);

        public static PatentLicense License(GameState s, string blockId) => s.Licenses.FirstOrDefault(l => l.BlockId == blockId);

        /// <summary>Blocks in a chip that are patented by someone else and that you have no license for (active patents only).</summary>
        public static List<Patent> Infringed(GameState s, ChipDesign c) =>
            c.Blocks.Select(p => p.BlockId).Distinct().Select(id => Get(s, id))
             .Where(p => Active(s, p) && p.HolderId != Market.Player && License(s, p.BlockId) == null).ToList();

        /// <summary>Takes a license on a block from its holder, at its rate, for the rest of the patent's life.</summary>
        public static string TakeLicense(GameData d, GameState s, string blockId, double multiple = 1)
        {
            var p = Get(s, blockId);
            if (p == null || p.HolderId == null || p.Invalidated) return "Nobody holds a patent on that.";
            if (p.HolderId == Market.Player) return "That's your own patent.";
            if (s.MonthIndex >= p.ExpiresMonth) return "That patent has expired: the block is free to use.";
            var existing = License(s, blockId);
            double rate = RateFor(d, s, p) * multiple;
            if (existing != null) { existing.Rate = Math.Max(existing.Rate, rate); return null; }
            s.Licenses.Add(new PatentLicense { HolderId = p.HolderId, BlockId = blockId, Rate = rate, SinceMonth = s.MonthIndex });
            foreach (var c in s.Designs.Where(c => c.EnjoinedBy == p.HolderId && Infringed(s, c).Count == 0)) c.EnjoinedBy = null;
            s.Log($"You license the {d.Block(blockId)?.Name} from {HolderName(d, s, p.HolderId)} at {rate:P1} of the revenue of chips that use it.", 0);
            return null;
        }

        /// <summary>Your patent: set the royalty rivals pay (0 to 20%), or keep it exclusive.</summary>
        public static string SetTerms(GameState s, string blockId, double rate, bool exclusive)
        {
            var p = Get(s, blockId);
            if (p == null || p.HolderId != Market.Player) return "That isn't your patent.";
            if (rate < 0 || rate > 0.2) return "Charge between 0% and 20%.";
            p.Rate = rate;
            p.Exclusive = exclusive;
            return null;
        }

        /// <summary>Blocks rivals avoid in new designs: your exclusive patents and ones priced above what they'll pay.</summary>
        public static List<string> RivalsAvoid(GameState s) =>
            s.Patents.Where(p => p.HolderId == Market.Player && Active(s, p) && (p.Exclusive || p.Rate > MaxRateRivalsPay)).Select(p => p.BlockId).ToList();

        // ------------------------------------------------------------------ the month

        /// <summary>
        /// After the market: inventors file on their year's blocks; you pay royalties on licensed blocks; infringing chips that
        /// sold risk a lawsuit; rivals pay you on your patents; patents expire.
        /// </summary>
        public static void MonthEnd(GameData d, GameState s)
        {
            int month = s.MonthIndex;
            foreach (var b in d.Blocks.Where(b => Patentable(b) && b.Inventor != null && b.Year <= s.Year && Get(s, b.Id) == null))
            {
                var inv = d.Rival(b.Inventor);
                if (inv == null || inv.From > s.Year) continue;
                File(s, b.Id, InventorHolder(s, b.Inventor), month);
            }

            // what you pay, and the risk you run
            foreach (var l in s.Licenses) l.LastMonthPaid = 0;
            foreach (var c in s.Designs.Where(c => c.Stage == DesignStage.Released))
            {
                double revenue = s.ChipRevenue.TryGetValue(c.Id, out var r) ? r : 0;
                if (revenue <= 0) continue;
                foreach (var id in c.Blocks.Select(p => p.BlockId).Distinct())
                {
                    var p = Get(s, id);
                    if (!Active(s, p) || p.HolderId == Market.Player) continue;
                    var l = License(s, id);
                    if (l != null)
                    {
                        double pay = revenue * l.Rate;
                        s.Ledger.Book(Accounts.Royalties, -pay, Divisions.Of(d, c));
                        l.Paid += pay;
                        l.LastMonthPaid += pay;
                    }
                    else if (!s.Decisions.Any(x => x.Kind == EventKind.Lawsuit && x.TargetId == $"{p.HolderId}|{id}") && s.EventRate > 0 && s.Rng.Chance(Math.Min(1, SueChance * s.EventRate)))
                        Sue(d, s, p, c);
                }
            }

            // what rivals pay you
            foreach (var p in s.Patents.Where(p => p.HolderId == Market.Player))
            {
                p.LastMonthIncome = 0;
                if (!Active(s, p) || p.Exclusive || p.Rate > MaxRateRivalsPay) continue;
                foreach (var r in s.Rivals)
                {
                    int using_ = r.Products.Count(x => UsesBlock(x.Design, p.BlockId));
                    if (using_ == 0 || r.Products.Count == 0) continue;
                    p.LastMonthIncome += r.LastMonthRevenue * using_ / r.Products.Count * p.Rate;
                }
                if (p.LastMonthIncome > 0.005)
                {
                    s.Ledger.Book(Accounts.Royalties, p.LastMonthIncome, Divisions.Corporate);
                    p.TotalIncome += p.LastMonthIncome;
                }
            }

            foreach (var p in s.Patents.Where(p => p.ExpiresMonth == month && p.HolderId != null && !p.Invalidated))
            {
                bool mine = p.HolderId == Market.Player, licensed = License(s, p.BlockId) != null;
                if (mine || licensed)
                    s.Log($"The patent on the {d.Block(p.BlockId)?.Name} ({HolderName(d, s, p.HolderId)}) expires: anyone may use it now{(licensed ? ", and your royalties on it stop" : "")}.", mine ? 2 : 1);
            }
            s.Licenses.RemoveAll(l => Get(s, l.BlockId) is Patent p && (month >= p.ExpiresMonth || p.Invalidated));

            foreach (var key in s.ChipRevenue.Keys.ToList())
            {
                s.ChipRevenueTotal.TryGetValue(key, out var t);
                s.ChipRevenueTotal[key] = t + s.ChipRevenue[key];
            }
            s.ChipRevenue.Clear();
        }

        /// <summary>Revenue to date from your chips that use a block.</summary>
        static double RevenueUsing(GameState s, string blockId) =>
            s.Designs.Where(c => UsesBlock(c, blockId)).Sum(c => (s.ChipRevenueTotal.TryGetValue(c.Id, out var t) ? t : 0) + (s.ChipRevenue.TryGetValue(c.Id, out var m) ? m : 0));

        internal static void Sue(GameData d, GameState s, Patent p, ChipDesign c)
        {
            var b = d.Block(p.BlockId);
            string holder = HolderName(d, s, p.HolderId);
            double rate = RateFor(d, s, p);
            double sold = RevenueUsing(s, p.BlockId);
            double settle = sold * rate * SettleMultiple;
            double fees = LegalFees * s.Inflation;
            var x = new Decision
            {
                Id = s.NewId("decision"),
                EventId = "lawsuit",
                Kind = EventKind.Lawsuit,
                Title = $"{holder} sues over the {b?.Name}",
                Text = $"{holder} says the {c.Name} uses its patented {b?.Name} without a license, and sues. " +
                       $"Your chips using it have sold {Format.Big(sold)} so far.",
                TargetId = $"{p.HolderId}|{p.BlockId}",
                Cost = settle,
                Value = fees,
                RaisedTick = s.Tick,
                DeadlineTick = s.Tick + Events.DecisionWeeks,
                Default = 0,
            };
            x.Options.Add(new DecisionOption { Label = "Settle", Detail = $"Pay {Format.Big(settle)} in back royalties and take a license at {rate * SettleMultiple:P1} of revenue." });
            x.Options.Add(new DecisionOption { Label = "Fight it in court", Detail = $"{Format.Big(fees)} in legal fees. About a one in three chance the patent is thrown out; " +
                                                                                     $"lose and you pay {Format.Big(sold * rate * DamagesMultiple)} in damages and can't sell chips using it until you license at {rate * AfterVerdictMultiple:P1}." });
            s.Decisions.Add(x);
            s.Log(x.Text, 3, NewsKinds.Decision);
        }

        /// <summary>Your answer to a lawsuit (see <see cref="Events.Choose"/>).</summary>
        public static void Resolve(GameData d, GameState s, Decision x, int option, string late)
        {
            var parts = (x.TargetId ?? "").Split('|');
            if (parts.Length != 2) return;
            var p = Get(s, parts[1]);
            if (p == null) return;
            string holder = HolderName(d, s, p.HolderId);
            string block = d.Block(p.BlockId)?.Name;
            if (option == 0)
            {
                s.Ledger.Book(Accounts.Legal, -x.Cost, Divisions.Corporate);
                TakeLicense(d, s, p.BlockId, SettleMultiple);
                s.Log($"{late}you settle with {holder} for {Format.Big(x.Cost)} and license the {block}.", 2);
                return;
            }
            s.Ledger.Book(Accounts.Legal, -x.Value, Divisions.Corporate);
            if (s.Rng.Chance(FightWinChance))
            {
                p.Invalidated = true;
                s.Log($"The court throws out {holder}'s patent on the {block}: it was obvious from earlier work. Anyone may use it now.", 1);
                return;
            }
            double damages = RevenueUsing(s, p.BlockId) * RateFor(d, s, p) * DamagesMultiple;
            s.Ledger.Book(Accounts.Legal, -damages, Divisions.Corporate);
            foreach (var c in s.Designs.Where(c => c.Stage == DesignStage.Released && UsesBlock(c, p.BlockId))) c.EnjoinedBy = p.HolderId;
            s.Log($"You lose to {holder} over the {block}: {Format.Big(damages)} in damages, and an injunction stops every chip using it until you take a license (at {AfterVerdictMultiple:0}× the rate).", 3);
            p.AfterVerdict = true;
        }

        /// <summary>Licenses taken after losing in court cost more.</summary>
        public static double LicenseMultiple(Patent p) => p.AfterVerdict ? AfterVerdictMultiple : 1;
    }
}
