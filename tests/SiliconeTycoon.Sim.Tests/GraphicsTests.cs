using System;
using System.Linq;
using Xunit;

namespace SiliconeTycoon.Sim.Tests
{
    public class GraphicsTests
    {
        static GameData D => TestData.Load();
        static SegmentDef CardSeg => D.Segment("cards");

        static ChipDesign Released(GameState s, ChipDesign c)
        {
            c.Id = s.NewId("chip");
            c.Stats = DesignLab.Analyze(D, s, c, ignoreNodeReady: true);
            Assert.True(c.Stats.Valid, c.Stats.FirstError);
            c.Stage = DesignStage.Released;
            c.ReleasedTick = s.Tick;
            s.Designs.Add(c);
            return c;
        }

        static ChipDesign Planned(GameState s, string segId, string node)
        {
            var c = DesignLab.PlanForSpec(D, s, node, ChipSpec.ForSegment(D.Segment(segId), s.YearF), segId + "-" + s.NextId, out string why, ignoreNodeReady: true);
            Assert.True(c != null, $"{segId} on {node} in {s.Year}: {why}");
            return Released(s, c);
        }

        static GameState Game(int year = 1984) => TestData.NewGame(year: year, cash: 50_000_000);

        static string Bin(ChipDesign c) => Binning.BinsFor(c)[0].Name;

        [Fact]
        public void GraphicsDataLoads()
        {
            Assert.True(CardSeg.Cards);
            Assert.Equal(64, CardSeg.VramAt(1984), 6);
            Assert.False(D.Segment("display").Cards);
            Assert.NotNull(D.Block("crtc"));
            Assert.NotNull(D.Block("gdc"));
            Assert.True(D.Partners.Count >= 3);
            Assert.Contains("cards", D.Rival("prism").Segments);
        }

        [Fact]
        public void ADisplayControllerCanBeMadeInTheSeventies()
        {
            var s = Game(1975);
            var c = Planned(s, "display", "n6um");
            Assert.Contains("text", c.Stats.Features);
            Assert.True(Market.Qualifies(D, D.Segment("display"), c, Bin(c), s.YearF));
            Assert.Equal(Divisions.Graphics, Divisions.Of(D, c));
        }

        [Fact]
        public void ABareChipDoesntSellInTheCardMarket()
        {
            var s = Game();
            var c = Planned(s, "cards", "n2um");
            Assert.False(Market.Qualifies(D, CardSeg, c, Bin(c), s.YearF));
            Assert.True(Market.QualifiesIn(D, s, CardSeg, c, Bin(c), s.YearF));   // on a standard board it does
        }

        [Fact]
        public void VideoMemorySetsTheBusAndTheBandwidth()
        {
            var s = Game();
            var chip = Planned(s, "cards", "n2um");
            var card = Cards.Standard(D, s, chip, Bin(chip), CardSeg);
            card.VramDensityK = 64;
            card.Size = BoardSize.Full;
            card.Layers = 4;
            var probe = Cards.Analyze(D, s, card, chip, CardSeg);
            int bus = probe.ChipBusBits;
            Assert.True(bus >= 8, $"the chip drives a {bus}-bit bus");

            card.VramChips = bus / 2;
            var half = Cards.Analyze(D, s, card, chip, CardSeg);
            card.VramChips = bus;
            var full = Cards.Analyze(D, s, card, chip, CardSeg);
            card.VramChips = bus * 2;
            var extra = Cards.Analyze(D, s, card, chip, CardSeg);

            Assert.Equal(bus / 2, half.BusBits);
            Assert.Equal(bus, full.BusBits);
            Assert.Equal(bus, extra.BusBits);                                   // more chips than the bus: capacity only
            Assert.Equal(full.BandwidthMBs, half.BandwidthMBs * 2, 6);
            Assert.Equal(full.BandwidthMBs, extra.BandwidthMBs, 6);
            Assert.Equal(bus * 64 / 8.0, full.VramKB, 6);
            Assert.Equal(full.VramKB * 2, extra.VramKB, 6);
            Assert.True(full.Graphics >= half.Graphics);
            Assert.True(extra.Graphics >= full.Graphics);                       // more memory than buyers expect helps a little
            Assert.Contains(extra.Warnings, w => w.Contains("capacity, not speed"));
        }

        [Fact]
        public void TheBoardHasLimits()
        {
            var s = Game(1982);
            var chip = Planned(s, "cards", "n2um");
            var card = Cards.Standard(D, s, chip, Bin(chip), CardSeg);

            card.Size = BoardSize.Half;
            card.Layers = 2;
            card.VramChips = Cards.MaxVram(BoardSize.Half, 2) + 1;
            Assert.Contains(Cards.Analyze(D, s, card, chip, CardSeg).Errors, e => e.Contains("room to route"));

            card.VramChips = 8;
            card.Bus = HostBus.Isa16;
            Assert.Contains(Cards.Analyze(D, s, card, chip, CardSeg).Errors, e => e.Contains("16-bit ISA slot"));
            card.Bus = HostBus.Isa8;

            card.Cooler = Cooler.None;
            var bare = Cards.Analyze(D, s, card, chip, CardSeg);
            Assert.Equal(bare.ChipW > Cards.CoolerLimit(Cooler.None), bare.Errors.Any(e => e.Contains("shed")));

            card.Size = BoardSize.Full;
            card.Layers = 4;
            card.VramChips = Cards.MaxVram(BoardSize.Full, 4);
            card.Power = PowerStage.Linear;
            var big = Cards.Analyze(D, s, card, chip, CardSeg);
            Assert.True(big.PowerW > Cards.StageLimit(PowerStage.Linear));
            Assert.Contains(big.Errors, e => e.Contains("linear"));
            Assert.Equal(big.SlotW > big.SlotLimitW, big.Errors.Any(e => e.Contains("from the slot")));
        }

        [Fact]
        public void TheStandardBoardIsOneBuyersTake()
        {
            var s = Game();
            var chip = Planned(s, "cards", "n2um");
            var st = Cards.Analyze(D, s, Cards.Standard(D, s, chip, Bin(chip), CardSeg), chip, CardSeg);
            Assert.True(st.Valid, st.FirstError);
            Assert.True(st.VramKB >= CardSeg.VramAt(s.YearF));
            Assert.True(Cards.Qualifies(CardSeg, st, s.YearF));
        }

        static (GameState s, ChipDesign chip, CardDesign card) OwnCardOnSale(bool ownMemory = false)
        {
            var s = Game();
            var chip = Planned(s, "cards", "n2um");
            Market.AddStock(s, chip.Id, Bin(chip), 1e6);
            var card = Cards.Standard(D, s, chip, Bin(chip), CardSeg);
            card.Name = "Vista 1";
            card.OwnMemory = ownMemory;
            card.VramDensityK = 64;
            card.VramChips = Math.Max(card.VramChips, 8);
            card.Power = PowerStage.Switching;   // room for whatever the memory change adds
            card.Bus = HostBus.Isa16;
            Assert.Null(Cards.Save(D, s, card));
            Assert.Null(Cards.SetListing(D, s, card.Id, Market.MarketPrice(s, CardSeg, s.YearF)));
            return (s, chip, card);
        }

        [Fact]
        public void YourOwnCardsSellAndBuyTheirParts()
        {
            var (s, chip, card) = OwnCardOnSale();
            double stock = Market.Stock(s, chip.Id, Bin(chip));
            Simulation.AdvanceMonths(D, s, 1);
            var l = s.CardListings.Single();
            Assert.True(l.SoldLastMonth > 0, "cards sold");
            Assert.Equal(stock - l.SoldLastMonth, Market.Stock(s, chip.Id, Bin(chip)), 3);
            var m = s.Ledger.LastMonth;
            Assert.True(m.Divisions[Divisions.Graphics][Accounts.Sales] > 0);
            Assert.True(m.Divisions[Divisions.Graphics][Accounts.CardParts] < 0);
            Assert.True(s.MarketHistory.Last(r => r.SegmentId == "cards").PlayerUnits > 0);
        }

        [Fact]
        public void YourOwnMemoryGoesOnYourCardsAtAnInternalPrice()
        {
            var (s, _, card) = OwnCardOnSale(ownMemory: true);
            var mem = Planned(s, "dram64k", "n2um");
            Market.AddStock(s, mem.Id, Bin(mem), 1e8);
            double before = Market.Stock(s, mem.Id, Bin(mem));
            Simulation.AdvanceMonths(D, s, 1);
            double sold = s.CardListings.Single().SoldLastMonth;
            Assert.True(sold > 0);
            Assert.Equal(before - sold * card.VramChips, Market.Stock(s, mem.Id, Bin(mem)), 1);
            var m = s.Ledger.LastMonth;
            double toMemory = m.Divisions[Divisions.Memory][Accounts.Transfers];
            Assert.True(toMemory > 0);
            Assert.Equal(-toMemory, m.Divisions[Divisions.Graphics][Accounts.Transfers], 3);
            Assert.True(Math.Abs(m.Lines[Accounts.Transfers]) < 1e-6 * toMemory);   // nothing for the company as a whole
        }

        [Fact]
        public void PartnersNeedTheirMargin()
        {
            var s = Game();
            var chip = Planned(s, "cards", "n2um");
            Market.AddStock(s, chip.Id, Bin(chip), 1e6);
            var q = Cards.QuotePartner(D, s, "hartwell", chip.Id, null, 1e6);
            Assert.NotNull(q.Problem);
            Assert.Contains("margin", q.Problem);
            Assert.True(q.MaxChipPrice > 0, "a partner can make money on this chip");

            double price = Math.Floor(q.MaxChipPrice * 100) / 100;
            Assert.Null(Cards.QuotePartner(D, s, "hartwell", chip.Id, null, price).Problem);
            Assert.Null(Cards.SignPartner(D, s, "hartwell", chip.Id, null, price));
            var deal = Cards.Deal(s, "hartwell");
            Assert.NotNull(deal);

            Simulation.AdvanceMonths(D, s, 1);
            Assert.True(deal.LastMonthUnits > 0, "the partner sold cards with your chips");
            Assert.Equal(deal.LastMonthUnits * price, s.Ledger.LastMonth.Divisions[Divisions.Graphics][Accounts.Sales], 2);
        }

        [Fact]
        public void PartnerDealsRunOut()
        {
            var s = Game();
            var chip = Planned(s, "cards", "n2um");
            Market.AddStock(s, chip.Id, Bin(chip), 1e7);
            var q = Cards.QuotePartner(D, s, "orchard", chip.Id, null, 1);
            Assert.Null(Cards.SignPartner(D, s, "orchard", chip.Id, null, Math.Floor(q.MaxChipPrice * 100) / 100, 12));
            Simulation.AdvanceMonths(D, s, 13);
            Assert.Null(Cards.Deal(s, "orchard"));
        }

        [Fact]
        public void ThePrismRivalMakesGraphicsChips()
        {
            var s = Game(1981);
            Simulation.AdvanceMonths(D, s, 36);
            var prism = Rivals.Get(s, "prism");
            Assert.NotNull(prism);
            Assert.Contains(prism.Products, p => p.Design.Stats.GraphicsUnits > 0);
        }

        [Fact]
        public void CardsAndDealsSurviveSaveAndLoad()
        {
            var (s, chip, card) = OwnCardOnSale();
            var q = Cards.QuotePartner(D, s, "hartwell", chip.Id, null, 1);
            Assert.Null(Cards.SignPartner(D, s, "hartwell", chip.Id, null, Math.Floor(q.MaxChipPrice * 100) / 100));
            var loaded = SaveGame.Deserialize(SaveGame.Serialize(s));
            Assert.Equal(card.Name, loaded.Cards.Single().Name);
            Assert.Single(loaded.CardListings);
            Assert.NotNull(Cards.Deal(loaded, "hartwell"));
            Simulation.AdvanceMonths(D, loaded, 1);
        }
    }
}
