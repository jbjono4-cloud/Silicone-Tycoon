using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.UI
{
    /// <summary>The stock market: your shares (float, offerings, buybacks, dividends, your own stake) and rivals' shares (stakes and tender offers).</summary>
    public partial class SharesTab : GameTab
    {
        VBoxContainer left, right;
        int ipoIdx = 2;
        static readonly double[] IpoFractions = { 0.1, 0.2, 0.3, 0.4, 0.5, 0.6 };
        static readonly double[] Payouts = { 0, 0.1, 0.2, 0.3, 0.5 };

        public SharesTab() { }
        public SharesTab(Main m) : base(m, "Shares") { }

        protected override void Build()
        {
            left = Ui.V(10);
            AddChild(Ui.Scroll(left));
            right = Ui.V(10);
            AddChild(Ui.Scroll(right));
        }

        static void Later(Action a) => Callable.From(a).CallDeferred();

        public override void Refresh()
        {
            if (S == null || left == null) return;
            Ui.Clear(left);
            Ui.Clear(right);
            left.AddChild(YoursCard());
            right.AddChild(RivalsCard());
        }

        Control YoursCard()
        {
            var e = S.Equity;
            var (card, b) = Ui.CardV(e.Public ? $"{S.CompanyName} shares" : $"{S.CompanyName} (private)");
            double price = Stocks.SharePrice(D, S), value = Stocks.MarketValue(D, S), fair = Stocks.FairValue(D, S);
            b.AddChild(Ui.Row(e.Public ? "Share price" : "Estimated share price", Format.Money(price), Ui.Accent, 15));
            b.AddChild(Ui.Row(e.Public ? "Market value" : "Estimated value", Format.Big(value), null, 13));
            b.AddChild(Ui.Row("Fundamental value", $"{Format.Big(fair)} (market mood {S.MarketMood:0.00}, sentiment {e.Sentiment:0.00})", null, 13));
            b.AddChild(Ui.Row("Revenue growth", $"{Stocks.Growth(S):+0%;-0%;0%} a year", null, 13));
            b.AddChild(Ui.Row("Your shares", $"{Format.Units(e.YourShares)} of {Format.Units(e.Shares)} ({e.Stake:P1})", e.Stake < 0.5 ? Ui.Warn : (Color?)null, 13));
            b.AddChild(Ui.Row("Your own money", Format.Big(e.YourWealth), null, 13));
            b.AddChild(Ui.Row("Your net worth", Format.Big(Stocks.NetWorth(D, S)), Ui.Ok, 14));
            if (e.History.Count >= 2)
            {
                var chart = new LineChart { ValueFormat = v => Format.Money(v) };
                chart.CustomMinimumSize = new Vector2(320, 170);
                var h = e.History.Skip(Math.Max(0, e.History.Count - 120)).ToList();
                chart.SetData(h.Select(x => Calendar.DateLabel(x.Month * Calendar.WeeksPerMonth)).ToList(),
                    ("Price", Ui.Accent, h.Select(x => x.Price).ToList()),
                    ("Fundamental", Ui.Muted, h.Select(x => x.Fair).ToList()));
                b.AddChild(chart);
            }

            if (!e.Public)
            {
                b.AddChild(Ui.Rule());
                b.AddChild(Ui.Title("Float the company", 14));
                b.AddChild(Ui.Wrap("Sell new shares to the public for cash. Once listed, the market prices you every month, you can raise more or buy shares back, pay dividends and sell your own shares — " +
                                   "but drop below half and a rival may bid for the whole company.", 12, Ui.Muted));
                var row = Ui.H(8);
                row.AddChild(Ui.L("Sell", 13, Ui.Muted));
                row.AddChild(Ui.Options(IpoFractions.Select(f => $"{f:P0} of the company").ToArray(), ipoIdx, i => { ipoIdx = i; Later(Refresh); }));
                b.AddChild(row);
                var q = Stocks.QuoteIpo(D, S, IpoFractions[ipoIdx]);
                if (q.Problem != null) b.AddChild(Ui.Wrap(q.Problem, 13, Ui.Warn));
                else
                {
                    b.AddChild(Ui.Row("Offer price", $"{Format.Money(q.PricePerShare)} a share ({Stocks.IpoDiscount:P0} below value, to sell them all)", null, 13));
                    b.AddChild(Ui.Row("New shares", Format.Units(q.NewShares), null, 13));
                    b.AddChild(Ui.Row("Cash raised, after fees", Format.Big(q.Proceeds), Ui.Ok, 14));
                    b.AddChild(Ui.Row("You keep", $"{1 - q.Fraction:P0}", null, 13));
                }
                var go = Ui.Primary("Float it", () => Act(Stocks.Ipo(D, S, IpoFractions[ipoIdx])));
                go.Disabled = q.Problem != null;
                b.AddChild(go);
                return card;
            }

            b.AddChild(Ui.Rule());
            var raise = Ui.H(8);
            raise.AddChild(Ui.Btn("Issue 10% more shares", () => Act(Stocks.IssueShares(D, S, 0.1)), "Raise cash at a small discount; dilutes everyone"));
            raise.AddChild(Ui.Btn("Buy back 5%", () => Act(Stocks.Buyback(D, S, 0.05)), "Company cash buys shares from the public"));
            b.AddChild(raise);
            var pay = Ui.H(8);
            pay.AddChild(Ui.L("Dividend", 13, Ui.Muted));
            int pi = Array.FindIndex(Payouts, p => Math.Abs(p - e.PayoutRatio) < 1e-6);
            pay.AddChild(Ui.Options(Payouts.Select(p => p == 0 ? "None" : $"{p:P0} of profit").ToArray(), pi < 0 ? 0 : pi, i => Later(() => Act(Stocks.SetPayout(S, Payouts[i])))));
            b.AddChild(pay);
            b.AddChild(Ui.L($"Dividends paid: {Format.Big(e.DividendsPaid)} in all, {Format.Big(e.DividendsPaid * e.Stake)} to you (at today's stake).", 12, Ui.Muted));
            var own = Ui.H(8);
            own.AddChild(Ui.Btn("Sell 10% of your shares", () => Act(Stocks.SellYourShares(D, S, 0.1)), "The money is yours, not the company's"));
            own.AddChild(Ui.Btn("Buy 1% of the company", () => Act(Stocks.BuyYourShares(D, S, 0.01)), "With your own money"));
            b.AddChild(own);
            if (e.Stake < 0.5)
                b.AddChild(Ui.Wrap("You own less than half: if the share price falls well below what the company is worth, a rival may bid for it.", 12, Ui.Warn));
            return card;
        }

        Control RivalsCard()
        {
            var (card, b) = Ui.CardV("Other companies");
            b.AddChild(Ui.Wrap($"Buy up to {Stocks.MaxOpenStake:P0} of a company on the market (each purchase dearer as your stake grows), or make a tender offer for the rest: " +
                               $"{Stocks.TenderPremium:P0} over market value, {Stocks.ControlPremium:P0} once you hold over half. A company you buy is folded into yours: chips, fabs, contracts, customers, patents and engineers.", 12, Ui.Muted));
            foreach (var r in S.Rivals.OrderByDescending(r => Stocks.MarketCap(S, r)))
            {
                if (S.Subsidiaries.Any(x => x.Id == r.Id)) continue;
                string id = r.Id;
                var h = Stocks.HoldingIn(S, id);
                double cap = Stocks.MarketCap(S, r);
                b.AddChild(Ui.Title(r.Name, 14));
                b.AddChild(Ui.L($"{Format.Money(Stocks.RivalPrice(S, r))} a share · worth {Format.Big(cap)} · revenue {Format.Big(r.RevenueHistory.Sum())} over the last {r.RevenueHistory.Count} months", 12, Ui.Muted));
                if (h != null)
                    b.AddChild(Ui.L($"You hold {h.Stake:P0}, worth {Format.Big(h.Stake * cap)} (cost {Format.Big(h.Cost)})", 12, Ui.Ok));
                var row = Ui.H(8);
                var buy = Ui.Btn("Buy 5%", () => Act(Stocks.BuyRival(D, S, id, 0.05)));
                buy.Disabled = (h?.Stake ?? 0) + 0.05 > Stocks.MaxOpenStake + 1e-9;
                row.AddChild(buy);
                if (h != null) row.AddChild(Ui.Btn("Sell 5%", () => Act(Stocks.SellRival(D, S, id, 0.05))));
                double tender = Stocks.TenderCost(S, r);
                var bid = Ui.Btn($"Buy the company ({Format.Big(tender)})", () => Act(Stocks.Tender(D, S, id)));
                bid.Disabled = tender > S.Cash;
                row.AddChild(bid);
                b.AddChild(row);
            }
            return card;
        }
    }
}
