using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.UI
{
    /// <summary>
    /// Graphics cards: the card market, your own-brand cards and their prices, board partners who build cards around your
    /// chips, and the card designer (video memory, board, power stage, cooler, slot).
    /// </summary>
    public partial class GraphicsTab : GameTab
    {
        VBoxContainer left, right;
        CardDesign draft;
        string editingId;
        // partner offer form
        string offerChip;
        double offerPrice;
        int offerMonths = 12;
        readonly Dictionary<string, double> listPrices = new Dictionary<string, double>();

        static readonly string[] SizeNames = { "Half length", "Full length" };
        static readonly string[] StageNames = Enum.GetValues(typeof(PowerStage)).Cast<PowerStage>().Select(Cards.StageName).ToArray();
        static readonly string[] CoolerNames = Enum.GetValues(typeof(Cooler)).Cast<Cooler>().Select(Cards.CoolerName).ToArray();
        static readonly string[] BusNames = Enum.GetValues(typeof(HostBus)).Cast<HostBus>().Select(b => Cards.SlotName(b) + " slot").ToArray();

        public GraphicsTab() { }
        public GraphicsTab(Main m) : base(m, "Graphics") { }

        protected override void Build()
        {
            left = Ui.V(10);
            var ls = Ui.Scroll(left);
            ls.SizeFlagsStretchRatio = 1.3f;
            AddChild(ls);
            right = Ui.V(10);
            AddChild(Ui.Scroll(right));
        }

        static void Later(Action a) => Callable.From(a).CallDeferred();

        SegmentDef CardSegment => D.Segments.FirstOrDefault(x => x.Cards);

        List<ChipDesign> GraphicsChips() =>
            S.Designs.Where(c => c.Stage == DesignStage.Released && c.CustomFor == null && c.Stats != null && c.Stats.GraphicsUnits > 0).OrderByDescending(c => c.ReleasedTick).ToList();

        public override void Refresh()
        {
            if (S == null || left == null) return;
            Ui.Clear(left);
            Ui.Clear(right);
            var seg = CardSegment;
            if (seg == null) return;
            left.AddChild(MarketCard(seg));
            left.AddChild(CardsCard(seg));
            left.AddChild(PartnersCard(seg));
            right.AddChild(DesignerCard(seg));
        }

        // ---------------------------------------------------------------- the market

        Control MarketCard(SegmentDef seg)
        {
            var (card, b) = Ui.CardV(seg.Name);
            double year = S.YearF;
            if (!seg.Active(year))
            {
                b.AddChild(Ui.Wrap($"Personal computers with plug-in display adapters arrive in {seg.From}. Until then, graphics chips sell to consoles and as display controllers on the Market tab.", 13, Ui.Muted));
                return card;
            }
            b.AddChild(Ui.Row("Cards bought a year", Ui.Units(seg.DemandAt(year) * 12), null, 13));
            b.AddChild(Ui.Row("Sold through shops and catalogues", $"{seg.OpenShare:P0} (the rest are built into computers)", null, 13));
            b.AddChild(Ui.Row("Going price", Format.Money(Market.MarketPrice(S, seg, year)), Ui.Accent, 14));
            b.AddChild(Ui.Row("A competitive card has", $"graphics {seg.NeedAt(year):0.##}, {seg.VramAt(year):0} KB video memory", null, 13));
            b.AddChild(Ui.Row("Buyers won't look below", $"graphics {seg.NeedAt(year) * Market.OpenMarketMinShare:0.##}", null, 13));
            var req = seg.RequiredAt(year).ToList();
            if (req.Count > 0) b.AddChild(Ui.Row("Must have", Features.List(req), null, 13));
            var wants = seg.WantsAt(year).Where(w => !req.Contains(w.Feature)).ToList();
            if (wants.Count > 0) b.AddChild(Ui.Row("Buyers like", Features.List(wants.Select(w => w.Feature)), null, 13));
            var rec = S.MarketHistory.LastOrDefault(r => r.SegmentId == seg.Id);
            if (rec != null)
            {
                double share = rec.OpenDemand > 0 ? rec.PlayerUnits / rec.OpenDemand : 0;
                b.AddChild(Ui.Row("Last month, cards with your chips", $"{Ui.Units(rec.PlayerUnits)} ({share:P0} of shop sales), {Format.Big(rec.PlayerRevenue)} to you", rec.PlayerUnits > 0 ? Ui.Ok : (Color?)null, 13));
                if (rec.Shortage > 0.05) b.AddChild(Ui.L($"Cards are short: {rec.Shortage:P0} of buyers went without.", 12, Ui.Warn));
            }
            b.AddChild(Ui.Wrap("A card is judged as a whole: the chip's graphics, held back if the video memory can't feed it, plus a little for more memory than buyers expect (more colours and resolution). " +
                               "Your cards are built to order from the chips in your warehouse; memory, board and assembly are bought as each card sells.", 12, Ui.Muted));
            return card;
        }

        // ---------------------------------------------------------------- your cards

        Control CardsCard(SegmentDef seg)
        {
            var (card, b) = Ui.CardV("Your cards");
            if (S.Cards.Count == 0)
            {
                b.AddChild(Ui.Wrap(GraphicsChips().Count == 0
                    ? "Design a chip with a graphics unit and a memory interface (Design tab), release it, then design a card around it on the right."
                    : "Design a card around one of your graphics chips on the right.", 13, Ui.Muted));
                return card;
            }
            foreach (var c in S.Cards.ToList())
            {
                var chip = S.Design(c.ChipId);
                var st = Cards.Analyze(D, S, c, chip, seg);
                bool fits = seg.Active(S.YearF) && Cards.Qualifies(seg, st, S.YearF);
                b.AddChild(Ui.Title(c.Name, 15));
                b.AddChild(Ui.L($"{chip?.Name ?? "missing chip"} ({c.Bin}) · {c.VramChips} × {c.VramDensityK}K (×{Cards.DramWidth(c.VramDensityK)}) = {st.VramKB:0} KB on a {st.BusBits}-bit bus · " +
                                $"{(c.Size == BoardSize.Full ? "full" : "half")} length, {c.Layers} layers · {BusNames[(int)c.Bus]}", 12, Ui.Muted));
                b.AddChild(Ui.Row("Graphics", $"{st.Graphics:0.##} (chip {st.ChipGraphics:0.##}; memory {st.BandwidthMBs:0.#} of {st.NeededMBs:0.#} MB/s)", fits ? Ui.Ok : Ui.Warn, 13));
                b.AddChild(Ui.Row("Power", $"{st.PowerW:0.#} W on the board, {st.SlotW:0.#} of {st.SlotLimitW:0} W from the slot", null, 13));
                b.AddChild(Ui.Row("Cost to build", $"{Format.Money(st.Cost)} (chip {Format.Money(st.ChipCost)}, memory {Format.Money(st.VramCost)}, board {Format.Money(st.BoardCost)})", null, 13));
                foreach (var e in st.Errors) b.AddChild(Ui.Wrap(e, 12, Ui.Bad));
                if (!fits && st.Valid && seg.Active(S.YearF)) b.AddChild(Ui.Wrap("Shops won't stock it this year: too slow, too little video memory or a missing feature.", 12, Ui.Warn));
                double stock = chip == null ? 0 : Market.Stock(S, chip.Id, c.Bin);
                b.AddChild(Ui.L($"{Ui.Units(stock)} {chip?.Name} chips in stock to build with.", 12, stock < 1 ? Ui.Warn : Ui.Muted));

                var listing = S.CardListings.FirstOrDefault(l => l.CardId == c.Id);
                string id = c.Id;
                double going = Market.MarketPrice(S, seg, S.YearF);
                if (!listPrices.ContainsKey(id)) listPrices[id] = listing?.Price ?? Math.Round(going, 2);
                var row = Ui.H(8);
                row.AddChild(Ui.Spin(1, 100000, 1, listPrices[id], v => listPrices[id] = v, "$"));
                row.AddChild(Ui.Btn(listing == null ? "Put on sale" : "Change price", () => Act(Cards.SetListing(D, S, id, listPrices[id]))));
                row.AddChild(Ui.Btn("At market price", () => { listPrices[id] = Math.Round(going, 2); Act(Cards.SetListing(D, S, id, listPrices[id])); }));
                if (listing != null) row.AddChild(Ui.Btn("Take off sale", () => Act(Cards.SetListing(D, S, id, 0))));
                b.AddChild(row);
                if (listing != null)
                {
                    double margin = listing.Price > 0 ? (listing.Price - st.Cost) / listing.Price : 0;
                    b.AddChild(Ui.L($"On sale at {Format.Money(listing.Price)} ({margin:P0} margin) · sold {Ui.Units(listing.SoldLastMonth)} last month", 12, margin < 0 ? Ui.Bad : Ui.Muted));
                }
                var edit = Ui.H(8);
                edit.AddChild(Ui.Btn("Edit", () => { draft = c.Clone(); editingId = id; Refresh(); }));
                edit.AddChild(Ui.Btn("Delete", () => { if (editingId == id) { editingId = null; draft = null; } Act(Cards.Delete(S, id)); }));
                b.AddChild(edit);
                b.AddChild(Ui.Rule());
            }
            return card;
        }

        // ---------------------------------------------------------------- board partners

        Control PartnersCard(SegmentDef seg)
        {
            var (card, b) = Ui.CardV("Board partners");
            var partners = Cards.Partners(D, S);
            if (partners.Count == 0 || !seg.Active(S.YearF))
            {
                b.AddChild(Ui.Wrap("Board makers who build cards around other companies' chips set up shop once the PC card market opens.", 13, Ui.Muted));
                return card;
            }
            b.AddChild(Ui.Wrap("A partner builds its own cards around your chip and buys the chips from you. It only signs if your chip price leaves it its margin at its selling price; its reach sets how many buyers see its cards.", 12, Ui.Muted));
            var chips = GraphicsChips();
            foreach (var p in partners)
            {
                b.AddChild(Ui.Title($"{p.Name} ({p.Country})", 14));
                b.AddChild(Ui.L($"Reach {p.Reach:P0} · needs {p.MinMargin:P0} margin · prices at {p.PriceFactor:P0} of the going rate · reputation {p.Rep * 100:+0;-0;0}", 12, Ui.Muted));
                var deal = Cards.Deal(S, p.Id);
                if (deal != null)
                {
                    var chip = S.Design(deal.DesignId);
                    b.AddChild(Ui.L($"Building cards on the {chip?.Name} at {Format.Money(deal.ChipPrice)} a chip until {Calendar.DateLabel(deal.EndMonth * Calendar.WeeksPerMonth)} · {Ui.Units(deal.LastMonthUnits)} chips last month, {Ui.Units(deal.Units)} in all", 13, Ui.Ok));
                    string pid = p.Id;
                    b.AddChild(Ui.Btn("End the deal", () => Act(Cards.EndPartner(D, S, pid))));
                }
                if (chips.Count == 0) continue;

                // offer form, shared by all partners: one chip, one price
                offerChip ??= chips[0].Id;
                if (!chips.Any(c => c.Id == offerChip)) offerChip = chips[0].Id;
                var q = Cards.QuotePartner(D, S, p.Id, offerChip, null, offerPrice > 0 ? offerPrice : 1);
                if (offerPrice <= 0 && q.MaxChipPrice > 0) offerPrice = Math.Floor(q.MaxChipPrice * 100) / 100;
                q = Cards.QuotePartner(D, S, p.Id, offerChip, null, offerPrice);
                if (q.Card != null && q.Card.Valid)
                    b.AddChild(Ui.L($"   Their card: {Format.Money(q.CardPrice)}, costs them {Format.Money(q.PartnerCost)} ({q.Margin:P0} margin). They'd pay up to {Format.Money(q.MaxChipPrice)} a chip.", 12, q.Problem == null ? Ui.Fg : Ui.Muted));
                if (q.Problem != null) b.AddChild(Ui.Wrap("   " + q.Problem, 12, Ui.Warn));
                string partnerId = p.Id;
                var offer = Ui.Btn(deal == null ? "Offer this deal" : "Replace the deal", () => Act(Cards.SignPartner(D, S, partnerId, offerChip, null, offerPrice, offerMonths)));
                offer.Disabled = q.Problem != null;
                b.AddChild(offer);
            }
            if (chips.Count > 0)
            {
                b.AddChild(Ui.Rule());
                b.AddChild(Ui.L("The offer", 13, Ui.Muted));
                var row = Ui.H(8);
                int ci = Math.Max(0, chips.FindIndex(c => c.Id == offerChip));
                row.AddChild(Ui.Options(chips.Select(c => c.Name).ToArray(), ci, i => { offerChip = chips[i].Id; offerPrice = 0; Later(Refresh); }));
                row.AddChild(Ui.Spin(0.01, 100000, 0.5, offerPrice, v => { offerPrice = v; Refresh(); }, "$", " a chip"));
                row.AddChild(Ui.Options(new[] { "12 months", "24 months" }, offerMonths == 24 ? 1 : 0, i => { offerMonths = i == 1 ? 24 : 12; Later(Refresh); }));
                b.AddChild(row);
                var chipNow = S.Design(offerChip);
                if (chipNow?.Stats != null) b.AddChild(Ui.L($"The {chipNow.Name} costs you about {Format.Money(chipNow.Stats.CostPerGoodDie)} to make.", 12, Ui.Muted));
            }
            return card;
        }

        // ---------------------------------------------------------------- the designer

        Control DesignerCard(SegmentDef seg)
        {
            var (card, b) = Ui.CardV(editingId != null ? "Edit card" : "Design a card");
            var chips = GraphicsChips();
            if (chips.Count == 0)
            {
                b.AddChild(Ui.Wrap("You have no released chip with a graphics unit. A card chip needs a graphics unit (a CRT controller for text, a display controller for bitmaps) and a memory interface: the wider its bus, the more video memory bandwidth the card can use.", 13, Ui.Muted));
                return card;
            }
            if (draft == null)
            {
                var first = chips[0];
                draft = Cards.Standard(D, S, first, Binning.BinsFor(first)[0].Name, seg);
                draft.OwnMemory = true;
                draft.Name = first.Name + " card";
            }
            if (!chips.Any(c => c.Id == draft.ChipId)) draft.ChipId = chips[0].Id;
            var chip = S.Design(draft.ChipId);
            var bins = Binning.BinsFor(chip);
            if (!bins.Any(x => x.Name == draft.Bin)) draft.Bin = bins[0].Name;

            var name = new LineEdit { Text = draft.Name ?? "", PlaceholderText = "Card name", CustomMinimumSize = new Vector2(240, 0) };
            name.TextChanged += t => draft.Name = t;
            b.AddChild(name);

            b.AddChild(Field("Chip", Ui.Options(chips.Select(c => $"{c.Name} ({D.Node(c.NodeId).Name})").ToArray(), chips.FindIndex(c => c.Id == draft.ChipId),
                i => { draft.ChipId = chips[i].Id; draft.Bin = Binning.BinsFor(chips[i])[0].Name; Later(Refresh); })));
            if (bins.Count > 1)
                b.AddChild(Field("Bin", Ui.Options(bins.Select(x => x.Name).ToArray(), bins.FindIndex(x => x.Name == draft.Bin), i => { draft.Bin = bins[i].Name; Later(Refresh); })));

            var dens = Cards.DensitiesAt(D, S.YearF);
            if (dens.Count > 0)
            {
                if (!dens.Contains(draft.VramDensityK)) draft.VramDensityK = dens.Last();
                b.AddChild(Field("Memory chips", Ui.Options(dens.Select(k => $"{(k >= 1048576 ? $"{k / 1048576}G" : k >= 1024 ? $"{k / 1024}M" : $"{k}K")} DRAM ×{Cards.DramWidth(k)} ({Format.Money(Cards.VramPrice(D, S, k))} each)").ToArray(), dens.IndexOf(draft.VramDensityK),
                    i => { draft.VramDensityK = dens[i]; Later(Refresh); })));
            }
            b.AddChild(Field("How many", Ui.Spin(1, 72, 1, draft.VramChips, v => { draft.VramChips = (int)v; Refresh(); }, "", " chips")));
            var own = Cards.OwnMemoryChip(S, draft.VramDensityK);
            if (own != null && Subsidiaries.For(S, Divisions.Memory) == null)
            {
                double ownStock = S.Inventory.Where(x => x.DesignId == own.Id).Sum(x => x.Units);
                var check = new CheckBox { Text = $"Use our own {own.Name} chips first ({Ui.Units(ownStock)} in stock; the memory division is paid the market price)", ButtonPressed = draft.OwnMemory };
                check.Toggled += on => { draft.OwnMemory = on; Later(Refresh); };
                b.AddChild(check);
            }
            b.AddChild(Field("Board", Ui.Options(SizeNames, (int)draft.Size, i => { draft.Size = (BoardSize)i; Later(Refresh); })));
            b.AddChild(Field("Layers", Ui.Options(new[] { "2 layers", "4 layers" }, draft.Layers >= 4 ? 1 : 0, i => { draft.Layers = i == 1 ? 4 : 2; Later(Refresh); })));
            b.AddChild(Field("Power stage", Ui.Options(StageNames, (int)draft.Power, i => { draft.Power = (PowerStage)i; Later(Refresh); })));
            b.AddChild(Field("Cooling", Ui.Options(CoolerNames, (int)draft.Cooler, i => { draft.Cooler = (Cooler)i; Later(Refresh); })));
            b.AddChild(Field("Slot", Ui.Options(BusNames, (int)draft.Bus, i => { draft.Bus = (HostBus)i; Later(Refresh); })));
            if (Cards.TakesAux(draft.Bus) && S.YearF >= Cards.AuxYear)
                b.AddChild(Field("Power connectors", Ui.Spin(0, Cards.MaxAux, 1, draft.AuxConnectors, v => { draft.AuxConnectors = (int)v; Refresh(); }, "", $" × {Cards.AuxW(S.YearF):0} W")));
            else draft.AuxConnectors = 0;

            var st = Cards.Analyze(D, S, draft, chip, seg);
            b.AddChild(Ui.Rule());
            b.AddChild(Ui.Row("Video memory", $"{st.VramKB:0} KB ({seg.VramAt(S.YearF):0} KB expected)", st.VramKB >= seg.VramAt(S.YearF) ? Ui.Ok : Ui.Warn, 13));
            b.AddChild(Ui.Row("Memory bus", $"{st.BusBits} bits (the chip drives {st.ChipBusBits})", null, 13));
            b.AddChild(Ui.Row("Bandwidth", $"{st.BandwidthMBs:0.#} MB/s of the {st.NeededMBs:0.#} the chip can use", st.BandwidthMBs >= st.NeededMBs * 0.95 ? Ui.Ok : Ui.Warn, 13));
            b.AddChild(Ui.Row("Graphics", $"{st.Graphics:0.##} (market wants {seg.NeedAt(S.YearF):0.##})", null, 14));
            b.AddChild(Ui.Row("Power on the board", $"{st.PowerW:0.#} W (chip {st.ChipW:0.##} W)", null, 13));
            b.AddChild(Ui.Row("From the slot", $"{st.SlotW:0.#} of {st.SlotLimitW:0} W", st.SlotW > st.SlotLimitW ? Ui.Bad : (Color?)null, 13));
            b.AddChild(Ui.Row("Memory chips the board can route", $"{st.MaxVramChips}", null, 13));
            b.AddChild(Ui.Row("Chip", Format.Money(st.ChipCost), null, 13));
            b.AddChild(Ui.Row("Memory", Format.Money(st.VramCost), null, 13));
            b.AddChild(Ui.Row("Board, power, cooling, glue and assembly", Format.Money(st.BoardCost), null, 13));
            b.AddChild(Ui.Row("Cost per card", Format.Money(st.Cost), Ui.Accent, 14));
            if (seg.Active(S.YearF))
            {
                double going = Market.MarketPrice(S, seg, S.YearF);
                b.AddChild(Ui.Row("Going price", $"{Format.Money(going)} ({(going - st.Cost) / Math.Max(1e-9, going):P0} margin)", null, 13));
                b.AddChild(Ui.L(Cards.Qualifies(seg, st, S.YearF) ? "Shops would stock it." : "Shops wouldn't stock it this year.", 13, Cards.Qualifies(seg, st, S.YearF) ? Ui.Ok : Ui.Warn));
            }
            foreach (var e in st.Errors) b.AddChild(Ui.Wrap(e, 12, Ui.Bad));
            foreach (var w in st.Warnings) b.AddChild(Ui.Wrap(w, 12, Ui.Warn));

            var buttons = Ui.H(8);
            buttons.AddChild(Ui.Primary(editingId != null ? "Save changes" : "Create card", SaveDraft));
            buttons.AddChild(Ui.Btn("Standard board", () =>
            {
                var std = Cards.Standard(D, S, chip, draft.Bin, seg);
                std.Name = draft.Name;
                std.OwnMemory = draft.OwnMemory;
                draft = std;
                Refresh();
            }, "Fill the bus and buyers' memory needs as cheaply as possible, on the smallest board that works"));
            if (editingId != null) buttons.AddChild(Ui.Btn("New card", () => { editingId = null; draft = null; Refresh(); }));
            b.AddChild(buttons);
            return card;
        }

        void SaveDraft()
        {
            if (editingId == null)
            {
                var c = draft.Clone();
                c.Id = null;
                string err = Cards.Save(D, S, c);
                if (err == null) draft = null;
                Act(err, err == null ? $"The {c.Name} is ready: put it on sale on the left." : null);
                return;
            }
            var edited = draft.Clone();
            edited.Id = editingId;
            string e = Cards.Save(D, S, edited);
            if (e == null)
            {
                int i = S.Cards.FindIndex(x => x.Id == editingId);
                if (i >= 0) { edited.CreatedTick = S.Cards[i].CreatedTick; S.Cards[i] = edited; }
                editingId = null;
                draft = null;
            }
            Act(e, e == null ? "Card updated." : null);
        }

        static Control Field(string label, Control c)
        {
            var row = Ui.H(8);
            var l = Ui.L(label, 13, Ui.Muted);
            l.CustomMinimumSize = new Vector2(120, 0);
            row.AddChild(l);
            row.AddChild(c);
            return row;
        }
    }
}
