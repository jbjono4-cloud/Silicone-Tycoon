using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.UI
{
    /// <summary>Patents and licensing: your patents and their terms, licenses you hold, patents on blocks your chips use, and who holds what.</summary>
    public partial class PatentsTab : GameTab
    {
        VBoxContainer left, right;
        readonly Dictionary<string, double> rates = new Dictionary<string, double>();

        public PatentsTab() { }
        public PatentsTab(Main m) : base(m, "Patents") { }

        protected override void Build()
        {
            left = Ui.V(10);
            var ls = Ui.Scroll(left);
            ls.SizeFlagsStretchRatio = 1.2f;
            AddChild(ls);
            right = Ui.V(10);
            AddChild(Ui.Scroll(right));
        }

        string Block(string id) => D.Block(id)?.Name ?? id;
        string Month(int m) => Calendar.DateLabel(m * Calendar.WeeksPerMonth);

        public override void Refresh()
        {
            if (S == null || left == null) return;
            Ui.Clear(left);
            Ui.Clear(right);
            left.AddChild(MineCard());
            left.AddChild(LicensesCard());
            right.AddChild(UsedCard());
            right.AddChild(LandscapeCard());
        }

        Control MineCard()
        {
            var (card, b) = Ui.CardV("Your patents");
            var mine = S.Patents.Where(p => p.HolderId == Market.Player && !p.Invalidated && S.MonthIndex < p.ExpiresMonth).ToList();
            b.AddChild(Ui.Wrap("Be first to release a chip with a new block and you file a patent on it: granted two years later, then 17 years of protection. " +
                               $"Rivals using it pay your rate on the revenue of their chips with it, up to {Patents.MaxRateRivalsPay:P0}; ask more, or keep it exclusive, and they design around it.", 12, Ui.Muted));
            if (mine.Count == 0) b.AddChild(Ui.L("None yet.", 13, Ui.Muted));
            foreach (var p in mine)
            {
                string id = p.BlockId;
                bool granted = S.MonthIndex >= p.GrantedMonth;
                b.AddChild(Ui.Title(Block(id), 14));
                b.AddChild(Ui.L(granted ? $"Granted {Month(p.GrantedMonth)}, runs to {Month(p.ExpiresMonth)}" : $"Pending: granted {Month(p.GrantedMonth)}", 12, granted ? Ui.Ok : Ui.Muted));
                var users = S.Rivals.Where(r => r.Products.Any(x => Patents.UsesBlock(x.Design, id))).Select(r => r.Name).ToList();
                b.AddChild(Ui.L(users.Count == 0 ? "No rival chip uses it." : $"Used by {string.Join(", ", users)}", 12, Ui.Muted));
                if (!rates.ContainsKey(id)) rates[id] = p.Rate * 100;
                var row = Ui.H(8);
                row.AddChild(Ui.Spin(0, 20, 0.5, rates[id], v => rates[id] = v, "", "% royalty"));
                row.AddChild(Ui.Btn("Set", () => Act(Patents.SetTerms(S, id, rates[id] / 100, p.Exclusive))));
                var excl = new CheckBox { Text = "Exclusive (license nobody)", ButtonPressed = p.Exclusive };
                excl.Toggled += on => Callable.From(() => Act(Patents.SetTerms(S, id, p.Rate, on))).CallDeferred();
                row.AddChild(excl);
                b.AddChild(row);
                b.AddChild(Ui.L($"Royalties: {Format.Money(p.LastMonthIncome)} last month, {Format.Big(p.TotalIncome)} in all", 12, p.LastMonthIncome > 0 ? Ui.Ok : Ui.Muted));
            }
            return card;
        }

        Control LicensesCard()
        {
            var (card, b) = Ui.CardV("Licenses you hold");
            if (S.Licenses.Count == 0) b.AddChild(Ui.L("None.", 13, Ui.Muted));
            foreach (var l in S.Licenses)
            {
                var p = Patents.Get(S, l.BlockId);
                b.AddChild(Ui.Row($"{Block(l.BlockId)} from {Patents.HolderName(D, S, l.HolderId)}",
                                  $"{l.Rate:P1} · {Format.Money(l.LastMonthPaid)} last month · {Format.Big(l.Paid)} in all" + (p != null ? $" · to {Month(p.ExpiresMonth)}" : ""), null, 13));
            }
            return card;
        }

        Control UsedCard()
        {
            var (card, b) = Ui.CardV("Patents on blocks you use");
            var chips = S.Designs.Where(c => c.Stage != DesignStage.Cancelled && c.Stage != DesignStage.Draft).ToList();
            var blocks = chips.SelectMany(c => c.Blocks.Select(p => p.BlockId)).Distinct().ToList();
            var held = blocks.Select(id => Patents.Get(S, id)).Where(p => Patents.Active(S, p) && p.HolderId != Market.Player).ToList();
            foreach (var c in S.Designs.Where(c => c.EnjoinedBy != null))
                b.AddChild(Ui.Wrap($"The {c.Name} is barred from sale by a court order won by {Patents.HolderName(D, S, c.EnjoinedBy)}. License the patent to sell it again.", 13, Ui.Bad));
            if (held.Count == 0) b.AddChild(Ui.L("None of your chips uses anyone else's patent.", 13, Ui.Muted));
            foreach (var p in held)
            {
                string id = p.BlockId;
                var users = chips.Where(c => Patents.UsesBlock(c, id)).Select(c => c.Name).ToList();
                var lic = Patents.License(S, id);
                b.AddChild(Ui.Title($"{Block(id)} — {Patents.HolderName(D, S, p.HolderId)}", 14));
                b.AddChild(Ui.L($"Used in {string.Join(", ", users)} · protected until {Month(p.ExpiresMonth)}", 12, Ui.Muted));
                if (lic != null) b.AddChild(Ui.L($"Licensed at {lic.Rate:P1} of revenue.", 13, Ui.Ok));
                else
                {
                    double rate = Patents.RateFor(D, S, p) * Patents.LicenseMultiple(p);
                    var row = Ui.H(8);
                    row.AddChild(Ui.L("Not licensed: if those chips sell, you risk being sued.", 13, Ui.Warn));
                    row.AddChild(Ui.Btn($"License at {rate:P1}", () => Act(Patents.TakeLicense(D, S, id, Patents.LicenseMultiple(p)))));
                    b.AddChild(row);
                }
            }
            b.AddChild(Ui.Wrap($"Holders charge {Patents.CompetitorMarkup:0.#}× their rate to a company selling into their own markets. A holder who finds an unlicensed chip selling may sue: settle (back royalties and a license at {Patents.SettleMultiple:0.#}× the rate) or fight (about a one in three chance of having the patent thrown out).", 12, Ui.Muted));
            return card;
        }

        Control LandscapeCard()
        {
            var (card, b) = Ui.CardV("Who holds what");
            var active = S.Patents.Where(p => Patents.Active(S, p) || (p.HolderId != null && !p.Invalidated && S.MonthIndex < p.GrantedMonth)).OrderBy(p => p.ExpiresMonth).ToList();
            if (active.Count == 0) b.AddChild(Ui.L("No patents in force.", 13, Ui.Muted));
            foreach (var g in active.GroupBy(p => p.HolderId))
            {
                b.AddChild(Ui.Title(Patents.HolderName(D, S, g.Key), 14));
                foreach (var p in g)
                    b.AddChild(Ui.L($"   {Block(p.BlockId)}: {(S.MonthIndex < p.GrantedMonth ? $"pending, granted {Month(p.GrantedMonth)}" : $"to {Month(p.ExpiresMonth)}")}", 12, Ui.Muted));
            }
            return card;
        }
    }
}
