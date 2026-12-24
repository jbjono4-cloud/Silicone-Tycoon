using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.UI
{
    /// <summary>The company at a glance: last month's books, the bank, history charts, auto-pause settings and news.</summary>
    public partial class CompanyTab : GameTab
    {
        VBoxContainer alerts, books, bank, standing, decisions, world, model, divisions, spin, goals;
        PanelContainer decisionCard, divisionCard, spinCard, goalCard;
        // the spin-off planner's choices, kept between refreshes
        HashSet<string> spinFabs;
        int spinKeep = 3;
        string spinName;
        static readonly double[] Keeps = { 0, 0.2, 0.35, 0.51, 0.65, 0.8, 0.9 };
        static readonly double[] Payouts = { 0, 0.25, 0.4, 0.6, 0.8 };
        LineChart moneyChart, cashChart;
        RichTextLabel news;

        public CompanyTab() { }
        public CompanyTab(Main m) : base(m, "Company") { }

        protected override void Build()
        {
            var left = Ui.V(10);
            var ls = Ui.Scroll(left);
            ls.SizeFlagsStretchRatio = 1.3f;
            AddChild(ls);

            var (gc, gb) = Ui.CardV("Scenario");
            goalCard = gc;
            goals = Ui.V(4);
            gb.AddChild(goals);
            left.AddChild(gc);

            var (dc, db) = Ui.CardV("Decisions waiting");
            decisionCard = dc;
            decisions = Ui.V(8);
            db.AddChild(decisions);
            left.AddChild(dc);

            var (alertCard, ab) = Ui.CardV("Things to look at");
            alerts = Ui.V(6);
            ab.AddChild(alerts);
            left.AddChild(alertCard);

            var (worldCard, wb) = Ui.CardV("The world right now");
            world = Ui.V(4);
            wb.AddChild(world);
            left.AddChild(worldCard);

            var (booksCard, bb) = Ui.CardV("Last month");
            books = Ui.V(3);
            bb.AddChild(books);
            left.AddChild(booksCard);

            var (bankCard, kb) = Ui.CardV("The bank");
            bank = Ui.V(6);
            kb.AddChild(bank);
            left.AddChild(bankCard);

            var (divCard, dvb) = Ui.CardV("Divisions (last 12 months)");
            divisionCard = divCard;
            divisions = Ui.V(4);
            dvb.AddChild(divisions);
            left.AddChild(divCard);

            var (sCard, sb) = Ui.CardV("Spin-offs");
            spinCard = sCard;
            spin = Ui.V(6);
            sb.AddChild(spin);
            left.AddChild(sCard);

            var (modelCard, mb) = Ui.CardV("Business model");
            model = Ui.V(4);
            mb.AddChild(model);
            left.AddChild(modelCard);

            var (repCard, rb) = Ui.CardV("Standing");
            standing = Ui.V(4);
            rb.AddChild(standing);
            left.AddChild(repCard);

            var (chartCard, cb) = Ui.CardV("Revenue and profit by month");
            moneyChart = new LineChart { ValueFormat = v => Format.Big(v) };
            moneyChart.CustomMinimumSize = new Vector2(300, 220);
            cb.AddChild(moneyChart);
            left.AddChild(chartCard);

            var (cashCard, ccb) = Ui.CardV("Cash and debt");
            cashChart = new LineChart { ValueFormat = v => Format.Big(v) };
            cashChart.CustomMinimumSize = new Vector2(300, 200);
            ccb.AddChild(cashChart);
            left.AddChild(cashCard);

            var (pauseCard, pb) = Ui.CardV("Pause automatically when");
            pb.AddChild(Check("a customer asks for bids", main.PauseOnRfq, v => main.PauseOnRfq = v));
            pb.AddChild(Check("a chip's silicon needs a decision", main.PauseOnChips, v => main.PauseOnChips = v));
            pb.AddChild(Check("a process node is ready", main.PauseOnNodes, v => main.PauseOnNodes = v));
            pb.AddChild(Check("something goes badly wrong", main.PauseOnBadNews, v => main.PauseOnBadNews = v));
            pb.AddChild(Check("an event needs a decision", main.PauseOnDecisions, v => main.PauseOnDecisions = v));
            left.AddChild(pauseCard);

            var (newsCard, nb) = Ui.CardV("News");
            news = new RichTextLabel { BbcodeEnabled = true, ScrollActive = true };
            news.SizeFlagsVertical = SizeFlags.ExpandFill;
            news.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            nb.AddChild(news);
            nb.SizeFlagsVertical = SizeFlags.ExpandFill;
            newsCard.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            newsCard.SizeFlagsVertical = SizeFlags.ExpandFill;
            AddChild(newsCard);
        }

        CheckBox Check(string text, bool on, Action<bool> set)
        {
            var c = new CheckBox { Text = text, ButtonPressed = on };
            c.Toggled += v => { set(v); main.SaveSettings(); };
            return c;
        }

        public override void Refresh()
        {
            if (S == null || books == null) return;
            RefreshGoals();
            RefreshDecisions();
            RefreshWorld();
            RefreshAlerts();
            RefreshBooks();
            RefreshBank();
            RefreshStanding();
            Ui.Clear(model);
            model.AddChild(Ui.Title(Foundry.Model(S), 15));
            model.AddChild(Ui.L(Foundry.SellsOwnChips(S) ? "Foundry clients see you as a competitor." : "Foundry clients trust you with their designs.", 12, Ui.Muted));
            model.AddChild(Ui.Btn("Foundry tab", () => main.ShowTab("Foundry")));
            model.AddChild(IntegrateButton(main, S));
            RefreshDivisions();
            RefreshSpinOffs();
            RefreshCharts();
            RefreshNews();
        }

        /// <summary>For fabless and foundry companies: grow into an integrated maker (unlocks fabs and research, or selling your own chips).</summary>
        public static Control IntegrateButton(Main main, GameState s)
        {
            var box = Ui.V(4);
            if (s.StartType == StartType.Integrated) return box;
            box.AddChild(Ui.Wrap(s.StartType == StartType.Fabless
                ? "You're fabless: no fabs or process research of your own. Becoming an integrated maker unlocks both (the Research tab and building fabs)."
                : "You're a foundry: you make other companies' wafers and custom chips, not chips of your own. Becoming an integrated maker opens the Market tab, but clients will trust you less.", 12, Ui.Muted));
            box.AddChild(Ui.Btn("Become an integrated maker", () =>
            {
                string err = Foundry.BecomeIntegrated(s);
                if (err != null) main.Toast(err);
                main.RefreshAll();
            }, "You can't switch back"));
            return box;
        }

        // ---------------------------------------------------------------- divisions and spin-offs

        void RefreshDivisions()
        {
            Ui.Clear(divisions);
            var active = Divisions.Active(S);
            divisionCard.Visible = active.Count > 0;
            foreach (var div in active)
            {
                var r = Divisions.Results(S, div, 12);
                divisions.AddChild(Ui.Title(Divisions.Name(div), 14));
                divisions.AddChild(Ui.Row("  Revenue", Format.Money(r.Revenue), null, 13));
                divisions.AddChild(Ui.Row("  Profit", Format.Money(r.Profit), r.Profit < 0 ? Ui.Bad : Ui.Ok, 13));
                divisions.AddChild(Ui.Row("  Last month", Format.Money(r.LastMonthProfit), r.LastMonthProfit < 0 ? Ui.Bad : Ui.Ok, 13));
            }
            divisions.AddChild(Ui.Wrap("Each chip's sales and making costs go to its division (memory if it holds DRAM); fab costs split by what each fab makes, idle capacity going to the fab's main division. " +
                                       "Corporate carries head office, interest, process research and dividends from subsidiaries.", 12, Ui.Muted));
        }

        /// <summary>Rebuilds after the control that asked has finished handling its own signal.</summary>
        static void Later(Action a) => Callable.From(a).CallDeferred();

        void RefreshSpinOffs()
        {
            Ui.Clear(spin);
            bool any = false;
            foreach (var sub in S.Subsidiaries)
            {
                spin.AddChild(SubsidiaryPanel(sub));
                spin.AddChild(Ui.Rule());
                any = true;
            }
            bool memoryChips = S.Designs.Any(c => c.Stage == DesignStage.Released && c.CustomFor == null && Divisions.Of(D, c) == Divisions.Memory);
            if (Subsidiaries.For(S, Divisions.Memory) == null && memoryChips && S.StartType != StartType.Fabless)
            {
                SpinOffPlanner();
                any = true;
            }
            spinCard.Visible = any;
        }

        void SpinOffPlanner()
        {
            spin.AddChild(Ui.Title("Spin off the memory division", 15));
            spin.AddChild(Ui.Wrap("Memory becomes a company of its own: your memory chips, the memory chips in design and their teams, memory contracts and stock, " +
                                  "and the fabs you choose go to it. Investors buy the shares you don't keep. It then runs itself like a rival, paying its own costs and " +
                                  "dividends on your stake, and you promise not to sell memory for five years.", 12, Ui.Muted));

            var candidates = S.Fabs.Where(f => !f.External && f.Stage != FabStage.Closed).ToList();
            spinFabs ??= new HashSet<string>(Subsidiaries.MemoryFabs(D, S).Select(f => f.Id));
            spinFabs.RemoveWhere(x => !candidates.Any(c => c.Id == x));
            spin.AddChild(Ui.L("Fabs that go with it", 13, Ui.Muted));
            foreach (var f in candidates)
            {
                string id = f.Id;
                string home = Divisions.Name(Divisions.Home(D, S, f)).ToLower();
                var check = new CheckBox { Text = $"{f.Name} ({D.Node(f.NodeId).Name}, {f.Capacity:N0} wafers a month, mostly {home})", ButtonPressed = spinFabs.Contains(id) };
                check.Toggled += on => { if (on) spinFabs.Add(id); else spinFabs.Remove(id); Later(RefreshSpinOffs); };
                spin.AddChild(check);
            }

            var row = Ui.H(8);
            row.AddChild(Ui.L("You keep", 13, Ui.Muted));
            row.AddChild(Ui.Options(Keeps.Select(k => k.ToString("P0")).ToArray(), spinKeep, i => { spinKeep = i; Later(RefreshSpinOffs); }));
            row.AddChild(Ui.L("Name", 13, Ui.Muted));
            spinName ??= (S.CompanyName.Split(' ')[0] + " Memory");
            var name = new LineEdit { Text = spinName, CustomMinimumSize = new Vector2(200, 0) };
            name.TextChanged += txt => spinName = txt;
            row.AddChild(name);
            spin.AddChild(row);

            double keep = Keeps[Math.Clamp(spinKeep, 0, Keeps.Length - 1)];
            var q = Subsidiaries.QuoteSpinOff(D, S, spinFabs, keep);
            if (q.Problem != null)
            {
                spin.AddChild(Ui.Wrap(q.Problem, 13, Ui.Warn));
                return;
            }
            spin.AddChild(Ui.Row("Memory revenue, a year", Format.Money(q.AnnualRevenue), null, 13));
            spin.AddChild(Ui.Row("Memory profit, a year", Format.Money(q.AnnualProfit), q.AnnualProfit < 0 ? Ui.Bad : Ui.Ok, 13));
            spin.AddChild(Ui.Row("Fabs' book value", Format.Money(q.BookValue), null, 13));
            spin.AddChild(Ui.Row("Stock it takes (at cost)", Format.Money(q.Inventory), null, 13));
            spin.AddChild(Ui.Row("Investors value it at", Format.Money(q.Value), Ui.Accent, 14));
            spin.AddChild(Ui.Wrap(q.AnnualProfit * Subsidiaries.EarningsMultiple > q.AssetValue
                ? $"That's {Subsidiaries.EarningsMultiple:0} years of its profit."
                : "Its profit doesn't justify more than its equipment (book value plus a quarter of what it cost new).", 12, Ui.Muted));
            spin.AddChild(Ui.Row($"Your {keep:P0} is worth", Format.Money(q.Value * keep), null, 13));
            spin.AddChild(Ui.Row("Cash to you, after fees", Format.Money(q.Proceeds), Ui.Ok, 14));
            spin.AddChild(Ui.Row("Gain on your books", Format.Money(q.Gain), q.Gain < 0 ? Ui.Bad : Ui.Ok, 13));
            spin.AddChild(Ui.Row("It can make", $"{Ui.Units(q.Capacity)} chips a month", null, 13));
            spin.AddChild(Ui.Row("Engineers", $"{q.Engineers}", null, 13));
            spin.AddChild(Ui.Wrap($"Chips: {string.Join(", ", q.Chips.Select(c => c.Name))}" + (q.InProgress.Count > 0 ? $"; in design: {string.Join(", ", q.InProgress.Select(c => c.Name))}" : "") +
                                  $". Contracts: {q.Contracts.Count}.", 12, Ui.Muted));
            foreach (var w in q.Warnings) spin.AddChild(Ui.Wrap(w, 12, Ui.Warn));
            spin.AddChild(Ui.Primary("Spin it off", () =>
            {
                string err = Subsidiaries.SpinOff(D, S, spinFabs, keep, spinName);
                if (err == null) spinFabs = null;
                Act(err);
            }));
        }

        Control SubsidiaryPanel(Subsidiary sub)
        {
            var box = Ui.V(4);
            box.AddChild(Ui.Title(sub.Name + (sub.Failed ? " (bankrupt)" : sub.Merged ? " (merged back)" : ""), 15));
            if (sub.Failed || sub.Merged)
            {
                box.AddChild(Ui.Wrap(sub.Failed ? $"Spun off in {Calendar.DateLabel(sub.SpunOffTick)}; it went under." : $"Spun off in {Calendar.DateLabel(sub.SpunOffTick)}; now part of {S.CompanyName} again.", 12, Ui.Muted));
                return box;
            }
            var r = Rivals.Get(S, sub.Id);
            double value = Subsidiaries.Value(S, sub);
            var h = sub.History.Skip(Math.Max(0, sub.History.Count - 12)).ToList();
            box.AddChild(Ui.Row("Your stake", $"{sub.Stake:P0}, worth {Format.Money(value * sub.Stake)}", Ui.Accent, 14));
            box.AddChild(Ui.Row("Company value", Format.Money(value), null, 13));
            box.AddChild(Ui.Row(sub.Cash >= 0 ? "Its cash" : "Its debt", Format.Money(Math.Abs(sub.Cash)), sub.Cash >= 0 ? (Color?)null : Ui.Warn, 13));
            box.AddChild(Ui.Row($"Revenue, last {h.Count} months", Format.Money(h.Sum(m => m.Revenue)), null, 13));
            double profit = h.Sum(m => m.Profit);
            box.AddChild(Ui.Row($"Profit, last {h.Count} months", Format.Money(profit), profit < 0 ? Ui.Bad : Ui.Ok, 13));
            if (r != null)
                box.AddChild(Ui.Row("Makes", $"{Ui.Units(r.Capacity)} chips a month ({r.LastUtilisation:P0} used) on {Rivals.BestNode(D, r)?.Name ?? "—"}", null, 13));
            box.AddChild(Ui.Row("Dividends paid to you", Format.Money(sub.DividendsToYou), Ui.Ok, 13));
            if (S.MonthIndex <= sub.NonCompeteUntilMonth)
                box.AddChild(Ui.L($"You may not sell memory until {Calendar.DateLabel(sub.NonCompeteUntilMonth * Calendar.WeeksPerMonth)}.", 12, Ui.Muted));
            if (sub.DistressMonths > 0)
                box.AddChild(Ui.Wrap($"Over its credit line: {sub.DistressMonths} of {Subsidiaries.DistressLimit} months before its lenders close it.", 13, Ui.Bad));

            if (h.Count >= 2)
            {
                var chart = new LineChart { ValueFormat = v => Format.Big(v) };
                chart.CustomMinimumSize = new Vector2(300, 160);
                var hist = sub.History.Skip(Math.Max(0, sub.History.Count - 60)).ToList();
                chart.SetData(hist.Select(m => Calendar.DateLabel(m.Month * Calendar.WeeksPerMonth)).ToList(),
                    ("Value", Ui.Accent, hist.Select(m => m.Value).ToList()),
                    ("Profit", Ui.Ok, hist.Select(m => m.Profit).ToList()),
                    ("Cash", Ui.Rival2, hist.Select(m => m.Cash).ToList()));
                box.AddChild(chart);
            }

            var row = Ui.H(8);
            string id = sub.Id;
            double tenth = Math.Min(0.1, sub.Stake);
            var sell = Ui.Btn($"Sell {tenth:P0} ({Format.Big(Subsidiaries.SellPrice(S, sub, tenth))})", () => Act(Subsidiaries.SellStake(S, id, tenth)));
            sell.Disabled = sub.Stake <= 0;
            row.AddChild(sell);
            var sellAll = Ui.Btn($"Sell all ({Format.Big(Subsidiaries.SellPrice(S, sub, sub.Stake))})", () => Act(Subsidiaries.SellStake(S, id, sub.Stake)));
            sellAll.Disabled = sub.Stake <= 0;
            row.AddChild(sellAll);
            double buy = Math.Min(0.1, 1 - sub.Stake);
            var buyBtn = Ui.Btn($"Buy {buy:P0} ({Format.Big(Subsidiaries.BuyPrice(S, sub, buy))})", () => Act(Subsidiaries.BuyStake(S, id, buy)), "Other shareholders want a premium");
            buyBtn.Disabled = buy <= 1e-9 || Subsidiaries.BuyPrice(S, sub, buy) > S.Cash;
            row.AddChild(buyBtn);
            if (sub.Stake > 0.5)
            {
                double merge = Subsidiaries.MergeCost(S, sub);
                var mergeBtn = Ui.Btn($"Merge it back ({Format.Big(merge)})", () => Act(Subsidiaries.MergeBack(D, S, id)), "Buy out the other shareholders and fold it back into the company");
                mergeBtn.Disabled = merge > S.Cash;
                row.AddChild(mergeBtn);
            }
            box.AddChild(row);

            var pay = Ui.H(8);
            pay.AddChild(Ui.L("Pays out", 13, Ui.Muted));
            int idx = Array.FindIndex(Payouts, p => Math.Abs(p - sub.PayoutRatio) < 1e-6);
            if (sub.Stake > 0.5)
            {
                pay.AddChild(Ui.Options(Payouts.Select(p => p.ToString("P0") + " of profit").ToArray(), idx < 0 ? 2 : idx, i => Later(() => Act(Subsidiaries.SetPayout(S, id, Payouts[i])))));
                pay.AddChild(Ui.L("(you control the board)", 12, Ui.Muted));
            }
            else pay.AddChild(Ui.L($"{sub.PayoutRatio:P0} of profit (the board decides: you need over half the shares)", 13));
            box.AddChild(pay);
            return box;
        }

        void RefreshGoals()
        {
            Ui.Clear(goals);
            var sc = S.Scenario;
            goalCard.Visible = sc != null;
            if (sc == null) return;
            goals.AddChild(Ui.Title(sc.Name, 15));
            if (sc.Goals.Count == 0) return;
            string when = S.ScenarioResult == "won" ? "Won." : S.ScenarioResult == "lost" ? "Not won, but you can play on." : $"Judged at the end of {sc.EndYear}.";
            goals.AddChild(Ui.L(when, 13, S.ScenarioResult == "won" ? Ui.Ok : S.ScenarioResult == "lost" ? Ui.Bad : Ui.Muted));
            foreach (var g in sc.Goals)
            {
                var p = Scenarios.Progress(D, S, g);
                var row = Ui.H(8);
                row.AddChild(Ui.Wrap((p.Met ? "✓ " : "· ") + p.Text, 13, p.Met ? Ui.Ok : Ui.Fg));
                if (g.Kind != GoalKind.Survive) row.AddChild(Ui.Bar(Math.Min(p.Current, p.Target), p.Target, p.Met ? Ui.Ok : Ui.Accent));
                goals.AddChild(row);
            }
        }

        void RefreshDecisions()
        {
            Ui.Clear(decisions);
            decisionCard.Visible = S.Decisions.Count > 0;
            foreach (var x in S.Decisions.OrderBy(x => x.DeadlineTick))
            {
                decisions.AddChild(Ui.Title(x.Title, 15));
                decisions.AddChild(Ui.Wrap(x.Text, 13, Ui.Fg));
                for (int i = 0; i < x.Options.Count; i++)
                {
                    int pick = i;
                    var row = Ui.H(8);
                    row.AddChild(Ui.Btn(x.Options[i].Label, () => Act(Events.Choose(D, S, x.Id, pick))));
                    row.AddChild(Ui.Wrap(x.Options[i].Detail + (i == x.Default ? " (happens if you don't decide)" : ""), 12, Ui.Muted));
                    decisions.AddChild(row);
                }
                decisions.AddChild(Ui.L($"Decide by {Calendar.WeekLabel(x.DeadlineTick)}.", 12, Ui.Warn));
            }
        }

        void RefreshWorld()
        {
            Ui.Clear(world);
            var effects = S.Effects.Where(e => e.EndMonth >= S.MonthIndex).ToList();
            foreach (var e in effects)
            {
                string until = Calendar.DateLabel(e.EndMonth * Calendar.WeeksPerMonth);
                string what = e.Kind switch
                {
                    "demand" => $"demand for {(e.Target == null ? "all chips" : D.Segment(e.Target)?.Name.ToLower())} {e.Factor - 1:+0%;-0%}",
                    "materials" => $"wafer materials {e.Factor - 1:+0%;-0%}",
                    "grant" => $"extra {e.Factor:P0} subsidy for new fabs in {D.Location(e.Target)?.Name}",
                    _ => e.Kind,
                };
                world.AddChild(Ui.L($"{e.Text}: {what} until {until}", 13, e.Kind == "grant" || e.Factor >= 1 && e.Kind == "demand" ? Ui.Ok : Ui.Warn));
            }
            foreach (var f in S.Fabs.Where(f => f.OutageWeeks > 0))
                world.AddChild(Ui.L($"{f.Name}: {(f.OutageFactor <= 0 ? "down" : $"at {f.OutageFactor:P0}")} for {f.OutageReason}, about {f.OutageWeeks} weeks to go", 13, Ui.Bad));
            foreach (var r in S.Rivals.Where(r => r.PriceWar))
                world.AddChild(Ui.L($"{r.Name} is in a price war", 13, Ui.Warn));
            if (world.GetChildCount() == 0) world.AddChild(Ui.L("Business as usual.", 13, Ui.Muted));
            if (S.EventRate <= 0) world.AddChild(Ui.L("Events are switched off in this game.", 12, Ui.Muted));
        }

        void RefreshAlerts()
        {
            Ui.Clear(alerts);
            var list = Advisor.Alerts(D, S);
            if (list.Count == 0) alerts.AddChild(Ui.L("Nothing needs your attention.", 13, Ui.Ok));
            foreach (var al in list)
            {
                var row = Ui.H(8);
                var l = Ui.Wrap(al.Text, 13, al.Severity >= 3 ? Ui.Bad : al.Severity == 2 ? Ui.Warn : Ui.Fg);
                row.AddChild(l);
                string tab = al.Tab;
                if (tab != "Company") row.AddChild(Ui.Btn(tab, () => main.ShowTab(tab)));
                alerts.AddChild(row);
            }
        }

        void RefreshBooks()
        {
            Ui.Clear(books);
            var m = S.Ledger.LastMonth;
            if (m == null)
            {
                books.AddChild(Ui.Wrap("No month closed yet.", 13, Ui.Muted));
                return;
            }
            books.AddChild(Ui.L(Calendar.DateLabel(m.Month * Calendar.WeeksPerMonth), 13, Ui.Muted));
            foreach (var kv in m.Lines.OrderByDescending(x => x.Value))
                books.AddChild(Ui.Row(kv.Key, Format.Money(kv.Value), kv.Value < 0 ? Ui.Bad : Ui.Ok));
            books.AddChild(Ui.Rule());
            books.AddChild(Ui.Row("Revenue", Format.Money(m.Revenue)));
            books.AddChild(Ui.Row("Costs", Format.Money(-m.Costs)));
            books.AddChild(Ui.Row("Profit", Format.Money(m.Profit), m.Profit < 0 ? Ui.Bad : Ui.Ok, 16));
            if (m.Capex > 0) books.AddChild(Ui.Row("Spent on fabs (capital)", Format.Money(-m.Capex), Ui.Warn));
            books.AddChild(Ui.Wrap("Depreciation and write-offs reduce profit but not cash; fab construction uses cash but is charged to profit later as depreciation.", 12, Ui.Muted));
        }

        void RefreshBank()
        {
            Ui.Clear(bank);
            double limit = Finance.LoanLimit(S);
            double room = Finance.Headroom(S);
            bank.AddChild(Ui.Row("Owed", Format.Money(S.Ledger.Debt)));
            bank.AddChild(Ui.Row("Credit limit", Format.Money(limit)));
            bank.AddChild(Ui.Row("A new loan would cost", $"{Finance.InterestRate(S):P1} a year"));
            foreach (var l in S.Ledger.Loans)
                bank.AddChild(Ui.Row($"  Loan from {Calendar.DateLabel(l.TakenTick)}", $"{Format.Money(l.Principal)} at {l.AnnualRate:P1}", Ui.Muted, 13));
            bank.AddChild(Ui.Wrap("The limit grows with revenue, your fabs' book value and your reputation.", 12, Ui.Muted));

            double step = Math.Max(100_000, Math.Round(500_000 * S.Inflation / 100_000) * 100_000);
            var row = Ui.H(8);
            foreach (double amt in new[] { step, step * 4 })
            {
                var b = Ui.Btn($"Borrow {Format.Big(amt)}", () => Act(Finance.Borrow(S, amt)));
                b.Disabled = room < amt;
                row.AddChild(b);
            }
            var all = Ui.Btn($"Borrow all ({Format.Big(room)})", () => Act(Finance.Borrow(S, room)));
            all.Disabled = room < 1000;
            row.AddChild(all);
            var repay = Ui.Btn("Repay what I can", () => Act(Finance.Repay(S, Math.Min(S.Ledger.Debt, S.Cash))));
            repay.Disabled = S.Ledger.Debt <= 0 || S.Cash <= 0;
            row.AddChild(repay);
            bank.AddChild(row);

            var recent = S.Ledger.Months.Skip(Math.Max(0, S.Ledger.Months.Count - 3)).ToList();
            double cashFlow = Advisor.MonthlyCashFlow(S);
            if (S.Cash < 0)
                bank.AddChild(Ui.Wrap($"Overdrawn for {S.OverdrawnMonths} month{(S.OverdrawnMonths == 1 ? "" : "s")}. After {Simulation.MaxOverdrawnMonths} the company is bankrupt.", 14, Ui.Bad));
            else if (cashFlow < 0)
            {
                int months = (int)(S.Cash / -cashFlow);
                bank.AddChild(Ui.Wrap($"Cash is falling by about {Format.Money(-cashFlow)} a month: about {months} month{(months == 1 ? "" : "s")} left without borrowing.", 14, months < 6 ? Ui.Bad : Ui.Warn));
            }
            else if (recent.Count > 0) bank.AddChild(Ui.Wrap($"Cash is rising by about {Format.Money(cashFlow)} a month.", 14, Ui.Ok));
        }

        void RefreshStanding()
        {
            Ui.Clear(standing);
            standing.AddChild(Ui.Wrap($"Reputation {S.Rep * 100:+0;-0;0} on a scale of −100 to 100: {GameState.RepWord(S.Rep)}. Customers and distributors weigh it in every decision, and the bank lends more to a trusted name.", 14));
            standing.AddChild(Ui.Wrap("It grows as you ship chips and deliver contracts in full, and falls with missed deliveries and cancelled contracts.", 12, Ui.Muted));
            int contracts = S.Contracts.Count(k => k.SupplierId == Market.Player && k.Status == ContractStatus.Active);
            int chips = S.Designs.Count(c => c.Stage == DesignStage.Released);
            int fabs = S.Fabs.Count(f => f.Stage != FabStage.Closed);
            standing.AddChild(Ui.L($"{chips} chip{(chips == 1 ? "" : "s")} on sale · {fabs} fab{(fabs == 1 ? "" : "s")} · {contracts} active contract{(contracts == 1 ? "" : "s")}", 13, Ui.Muted));
        }

        void RefreshCharts()
        {
            var months = S.Ledger.Months.Skip(Math.Max(0, S.Ledger.Months.Count - 72)).ToList();
            var labels = months.Select(m => Calendar.DateLabel(m.Month * Calendar.WeeksPerMonth)).ToList();
            moneyChart.SetData(labels,
                ("Revenue", Ui.Accent, months.Select(m => m.Revenue).ToList()),
                ("Profit", Ui.Ok, months.Select(m => m.Profit).ToList()));
            cashChart.SetData(labels,
                ("Cash", Ui.Accent, months.Select(m => m.Cash).ToList()),
                ("Debt", Ui.Bad, months.Select(m => m.Debt).ToList()));
        }

        void RefreshNews()
        {
            var sb = new StringBuilder();
            foreach (var n in S.News.AsEnumerable().Reverse().Take(150))
            {
                string col = Ui.Hex(Ui.Sev(n.Severity));
                sb.Append($"[color={Ui.Hex(Ui.Muted)}]{Calendar.DateLabel(n.Tick)}[/color]  [color={col}]{Ui.Esc(n.Text)}[/color]\n\n");
            }
            news.Text = sb.ToString();
        }
    }
}
