using System;
using System.Collections.Generic;
using System.Linq;

namespace SiliconeTycoon.Sim
{
    public enum BoardSize { Half, Full }
    /// <summary>The card's voltage regulation: a linear regulator, a switcher, then multi-phase and digitally controlled VRMs.</summary>
    public enum PowerStage { Linear, Switching, Multiphase, Digital }
    /// <summary>What sits on the chip: nothing, a heatsink, a fan, then ever bigger heatsinks with heat pipes and vapour chambers.</summary>
    public enum Cooler { None, Heatsink, Fan, BigFan, DualSlot, TripleFan, VapourChamber }
    /// <summary>The slot a card plugs into: ISA (8- then 16-bit), the VESA local bus, PCI, AGP, then PCI Express.</summary>
    public enum HostBus { Isa8, Isa16, Vlb, Pci, Agp, Pcie }

    /// <summary>A board maker that builds and sells cards around other companies' graphics chips (partners.json).</summary>
    public class PartnerDef
    {
        public string Id;
        public string Name;
        public string Country;
        public int From = 1981;
        /// <summary>Share of the card market's shelves and catalogues it reaches (scales how much it can sell).</summary>
        public double Reach = 0.2;
        /// <summary>Gross margin it needs on each card before it will sign.</summary>
        public double MinMargin = 0.25;
        /// <summary>Its cards' price as a share of the going price.</summary>
        public double PriceFactor = 1;
        public double Rep;
    }

    /// <summary>
    /// A graphics card of your own design: one of your graphics chips on a board with video memory (DRAM chips: each gives
    /// the bus as many data bits as it is wide, one for the early densities, more for later ones, up to what the chip can
    /// drive), a power stage, a cooler and a host bus connector.
    /// </summary>
    public class CardDesign
    {
        public string Id;
        public string Name;
        public string ChipId;
        public string Bin;
        /// <summary>DRAM density of the video memory chips, Kbit.</summary>
        public int VramDensityK = 16;
        public int VramChips = 16;
        /// <summary>Use your own memory chips of that density when you have them in stock (at an internal transfer price), else buy them.</summary>
        public bool OwnMemory = true;
        public BoardSize Size = BoardSize.Half;
        public int Layers = 2;
        public PowerStage Power = PowerStage.Linear;
        public Cooler Cooler = Cooler.None;
        public HostBus Bus = HostBus.Isa8;
        /// <summary>Auxiliary power connectors from the PSU (AGP and PCI Express cards only).</summary>
        public int AuxConnectors;
        public int CreatedTick;

        public CardDesign Clone() => (CardDesign)MemberwiseClone();
    }

    public class CardStats
    {
        public bool Valid;
        public List<string> Errors = new List<string>();
        public List<string> Warnings = new List<string>();
        public double VramKB;
        /// <summary>Data bits the board's video memory delivers per cycle: each DRAM chip's width, up to the chip's memory bus.</summary>
        public int BusBits;
        public int ChipBusBits;
        public double BandwidthMBs;
        /// <summary>Bandwidth the chip's graphics units could use at its clock.</summary>
        public double NeededMBs;
        public double ChipGraphics;
        /// <summary>The card's graphics performance: the chip's, held back by memory bandwidth, lifted a little by extra memory (more colours and resolution).</summary>
        public double Graphics;
        public double ChipW;
        public double PowerW;
        /// <summary>Drawn from the slot, after the power stage's losses.</summary>
        public double SlotW;
        public double SlotLimitW;
        /// <summary>What the auxiliary power connectors add.</summary>
        public double AuxW;
        public int Packages;
        public int MaxVramChips;
        /// <summary>Per card, current dollars.</summary>
        public double ChipCost;
        public double VramCost;
        public double BoardCost;
        public double Cost;
        public List<string> Features = new List<string>();
        public string FirstError => Errors.FirstOrDefault();
    }

    public class CardListing
    {
        public string CardId;
        public double Price;
        public double SoldLastMonth;
        public double SoldThisMonth;
    }

    /// <summary>A board partner building cards around one of your chips, buying the chips from you at an agreed price.</summary>
    public class PartnerDeal
    {
        public string Id;
        public string PartnerId;
        public string DesignId;
        public string Bin;
        public double ChipPrice;
        public int StartMonth;
        public int EndMonth;
        public bool Active = true;
        public double Units;
        public double UnitsThisMonth;
        public double LastMonthUnits;
    }

    public class PartnerQuote
    {
        public string Problem;
        public CardStats Card;
        /// <summary>What a card costs the partner to build with your chip at the offered price.</summary>
        public double PartnerCost;
        /// <summary>What the partner would sell it for.</summary>
        public double CardPrice;
        public double Margin;
        public double MinMargin;
        /// <summary>The most you can charge for the chip and still have the partner sign.</summary>
        public double MaxChipPrice;
    }

    /// <summary>
    /// Graphics cards: board design and analysis, the card market (your own-brand cards, partners' cards built on your
    /// chips, rivals' cards and the rest of the industry), and board partner deals.
    /// </summary>
    public static class Cards
    {
        // ---- board engineering (prices in 1970 dollars)
        public const int Isa8Year = 1981;
        public const int Isa16Year = 1984;
        public const int SwitchingYear = 1980;
        public const int VlbYear = 1992;
        public const int PciYear = 1993;
        public const int FanYear = 1990;
        public const int AgpYear = 1997;
        public const int PcieYear = 2004;
        /// <summary>The first auxiliary power plugs on graphics cards.</summary>
        public const int AuxYear = 2000;
        public const int MaxAux = 3;
        /// <summary>Glue logic, video DAC, connectors and crystal: watts and parts.</summary>
        public const double GlueW = 2.0;
        public const int GluePackages = 14;
        public const double GlueCost = 12;
        public const double AssemblyCost = 4;
        public const double AssemblyPerPackage = 0.1;
        public const double AuxCost = 0.5;
        /// <summary>Bandwidth a unit of chip graphics performance can use, MB/s.</summary>
        public const double MBsPerGraphics = 0.25;
        /// <summary>How much better a card does with more video memory than buyers expect (per doubling), capped.</summary>
        public const double VramBonusPerDoubling = 0.12;
        public const double VramBonusCap = 1.4;
        /// <summary>Internal price for your own memory chips used on cards, as a share of the market price.</summary>
        public const double TransferShare = 1.0;
        /// <summary>Buying memory chips costs a little over the market price.</summary>
        public const double BuyMarkup = 1.05;
        public const int PartnerMonths = 12;
        /// <summary>Most a card's chip should burn: what the best cooler of the year sheds, less a margin. Design briefs for card chips use it.</summary>
        /// <summary>What the best cooler of the day lets a card's chip burn (with a margin): what a card chip is designed to.</summary>
        public static double ChipPowerBudget(double year) => CoolerLimit(BestCooler(year)) * 0.85;

        public static int CoolerYear(Cooler c) => c switch
        {
            Cooler.Fan => FanYear, Cooler.BigFan => 1999, Cooler.DualSlot => 2004, Cooler.TripleFan => 2010, Cooler.VapourChamber => 2018, _ => 1970,
        };
        public static Cooler BestCooler(double year) => Enum.GetValues(typeof(Cooler)).Cast<Cooler>().Where(c => year >= CoolerYear(c)).Max();
        public static int StageYear(PowerStage p) => p switch { PowerStage.Switching => SwitchingYear, PowerStage.Multiphase => 1998, PowerStage.Digital => 2008, _ => 1970 };

        public static readonly int[] Densities = { 1, 4, 16, 64, 256, 1024, 4096, 16384, 65536, 262144, 1048576, 4194304, 16777216 };

        public static double SlotLimit(HostBus b) => b switch { HostBus.Isa16 => 15, HostBus.Vlb => 20, HostBus.Pci => 25, HostBus.Agp => 40, HostBus.Pcie => 75, _ => 10 };
        public static int SlotYear(HostBus b) => b switch
        {
            HostBus.Isa16 => Isa16Year, HostBus.Vlb => VlbYear, HostBus.Pci => PciYear, HostBus.Agp => AgpYear, HostBus.Pcie => PcieYear, _ => Isa8Year,
        };
        public static string SlotName(HostBus b) => b switch
        {
            HostBus.Isa16 => "16-bit ISA", HostBus.Vlb => "VESA local bus", HostBus.Pci => "PCI", HostBus.Agp => "AGP", HostBus.Pcie => "PCI Express", _ => "8-bit ISA",
        };

        /// <summary>The newest slot available in a year.</summary>
        public static HostBus NewestSlot(double year) => Enum.GetValues(typeof(HostBus)).Cast<HostBus>().Where(b => year >= SlotYear(b)).Max();
        /// <summary>Watts one auxiliary connector carries: a 4-pin drive plug, then the 6- and 8-pin PCI Express plugs, then the 16-pin high-power plug.</summary>
        public static double AuxW(double year) => year >= 2022 ? 600 : year >= 2008 ? 150 : year >= 2004 ? 75 : 50;
        public static bool TakesAux(HostBus b) => b == HostBus.Agp || b == HostBus.Pcie;
        public static double StageLimit(PowerStage p) => p switch { PowerStage.Switching => 25, PowerStage.Multiphase => 150, PowerStage.Digital => 700, _ => 10 };
        public static double StageEfficiency(PowerStage p) => p switch { PowerStage.Switching => 0.82, PowerStage.Multiphase => 0.87, PowerStage.Digital => 0.91, _ => 0.6 };
        public static double StageCost(PowerStage p) => p switch { PowerStage.Switching => 4, PowerStage.Multiphase => 8, PowerStage.Digital => 16, _ => 1.5 };
        public static double CoolerLimit(Cooler c) => c switch
        {
            Cooler.Heatsink => 4, Cooler.Fan => 10, Cooler.BigFan => 35, Cooler.DualSlot => 120, Cooler.TripleFan => 280, Cooler.VapourChamber => 450, _ => 1.5,
        };
        public static double CoolerCost(Cooler c) => c switch
        {
            Cooler.Heatsink => 1, Cooler.Fan => 3, Cooler.BigFan => 5, Cooler.DualSlot => 9, Cooler.TripleFan => 14, Cooler.VapourChamber => 22, _ => 0,
        };
        public static double CoolerW(Cooler c) => c switch { Cooler.Fan => 1, Cooler.BigFan => 1.5, Cooler.DualSlot => 3, Cooler.TripleFan => 6, Cooler.VapourChamber => 8, _ => 0 };
        public static string CoolerName(Cooler c) => c switch
        {
            Cooler.Heatsink => "Heatsink", Cooler.Fan => "Fan and heatsink", Cooler.BigFan => "Large fan-sink", Cooler.DualSlot => "Dual-slot blower",
            Cooler.TripleFan => "Triple-fan heat-pipe cooler", Cooler.VapourChamber => "Vapour-chamber cooler", _ => "No heatsink",
        };
        public static string StageName(PowerStage p) => p switch
        {
            PowerStage.Switching => "Switching regulator", PowerStage.Multiphase => "Multi-phase VRM", PowerStage.Digital => "Digital multi-phase VRM", _ => "Linear regulator",
        };

        /// <summary>
        /// Memory bandwidth a chip of this graphics rate can use. Early on every pixel is fetched from memory; later chips
        /// cache textures and compress colour and depth, so the need grows more slowly than the rate.
        /// </summary>
        public static double NeededBandwidth(double graphics) =>
            graphics <= BandwidthKnee ? graphics * MBsPerGraphics : BandwidthKnee * MBsPerGraphics * Math.Pow(graphics / BandwidthKnee, BandwidthExponent);
        public const double BandwidthKnee = 2000;
        public const double BandwidthExponent = 0.55;
        public static double PcbCost(BoardSize size, int layers) => (size == BoardSize.Full ? 7 : 4) * (layers >= 4 ? 1.8 : 1);
        public static int MaxVram(BoardSize size, int layers) => (size == BoardSize.Full ? 48 : 24) * (layers >= 4 ? 3 : 2) / 2;

        /// <summary>Cycles a second a DRAM of this density manages in a video memory, MHz.</summary>
        /// <summary>From 64M on, graphics parts (SGRAM, then GDDR) of that density: the transfer rate per pin.</summary>
        public static double DramMHz(int densityK) => densityK switch
        {
            1 => 2.0, 4 => 2.5, 16 => 3.0, 64 => 3.5, 256 => 4.0, 1024 => 10, 4096 => 20, 16384 => 40,
            65536 => 300, 262144 => 800, 1048576 => 3600, 4194304 => 7000, _ => 18000,
        };
        /// <summary>Watts a DRAM chip of this density draws while being read for the screen.</summary>
        public static double DramW(int densityK) => densityK switch
        {
            1 => 0.4, 4 => 0.35, 16 => 0.3, 64 => 0.25, 256 => 0.3, 1024 => 0.4, 4096 => 0.4, 16384 => 0.5,
            65536 => 0.8, 262144 => 1.5, 1048576 => 2.0, 4194304 => 2.5, _ => 3.0,
        };
        /// <summary>Data bits a DRAM chip of this density delivers at once: one for the early parts, then ×4, ×8 and ×16 organisations.</summary>
        public static int DramWidth(int densityK) => densityK switch { <= 64 => 1, 256 => 4, 1024 => 4, 4096 => 8, 16384 => 16, 65536 => 16, _ => 32 };

        public static SegmentDef DensitySegment(GameData d, int densityK) =>
            d.Segments.FirstOrDefault(x => x.Metric == Metric.Memory && !IsFlash(x) && x.Need != null && Math.Abs(x.NeedAt(x.From) - densityK) < 1e-6);

        static bool IsFlash(SegmentDef seg) => seg.Wants.Any(w => w.Feature == "flash");

        /// <summary>Memory densities you can put on a card this year: on sale now, or still made in volume.</summary>
        public static List<int> DensitiesAt(GameData d, double year) =>
            Densities.Where(k => DensitySegment(d, k) is SegmentDef x && year >= x.From && year < x.To + 1).ToList();

        /// <summary>What a memory chip of a density costs to buy this month (current dollars).</summary>
        public static double VramPrice(GameData d, GameState s, int densityK)
        {
            var seg = DensitySegment(d, densityK);
            return seg == null ? double.PositiveInfinity : Market.MarketPrice(s, seg, s.YearF) * BuyMarkup;
        }

        /// <summary>Your released memory chip of a density with the most stock, if any.</summary>
        public static ChipDesign OwnMemoryChip(GameState s, int densityK) =>
            s.Designs.Where(c => c.Stage == DesignStage.Released && c.CustomFor == null && c.Stats != null && Math.Abs(c.Stats.DramKbits - densityK) < 1e-6
                                 && !c.Stats.Features.Contains("flash"))
                     .OrderByDescending(c => s.Inventory.Where(x => x.DesignId == c.Id).Sum(x => x.Units)).FirstOrDefault();

        public static CardDesign Card(GameState s, string id) => s.Cards.FirstOrDefault(c => c.Id == id);

        // ------------------------------------------------------------------ analysis

        /// <summary>Works out a card from its chip (any company's: rivals and partners use this too) and board choices.</summary>
        public static CardStats Analyze(GameData d, GameState s, CardDesign card, ChipDesign chip, SegmentDef seg = null)
        {
            var st = new CardStats();
            double year = s.YearF;
            seg ??= d.Segments.FirstOrDefault(x => x.Cards);
            if (chip?.Stats == null) { st.Errors.Add("Choose a graphics chip."); return st; }
            string bin = card.Bin ?? Binning.BinsFor(chip)[0].Name;
            if (chip.Stats.GraphicsUnits <= 0 && chip.Stats.ChipletGraphics <= 0) st.Errors.Add($"The {chip.Name} has no graphics unit.");
            if (card.VramChips < 1) st.Errors.Add("A card needs video memory.");
            if (!DensitiesAt(d, year).Contains(card.VramDensityK)) st.Errors.Add($"{card.VramDensityK}K memory chips aren't available in {s.Year}.");
            if (year < SlotYear(card.Bus)) st.Errors.Add($"The {SlotName(card.Bus)} slot arrives in {SlotYear(card.Bus)}.");
            if (card.Cooler == Cooler.Fan && year < FanYear) st.Errors.Add($"Fans small enough for a card arrive in {FanYear}.");
            else if (year < CoolerYear(card.Cooler)) st.Errors.Add($"The {CoolerName(card.Cooler).ToLowerInvariant()} arrives in {CoolerYear(card.Cooler)}.");
            if (card.Power == PowerStage.Switching && year < SwitchingYear) st.Errors.Add($"Switching regulators small enough for a card arrive in {SwitchingYear}.");
            else if (year < StageYear(card.Power)) st.Errors.Add($"The {StageName(card.Power).ToLowerInvariant()} arrives in {StageYear(card.Power)}.");
            if (card.AuxConnectors < 0 || card.AuxConnectors > MaxAux) st.Errors.Add($"A card takes up to {MaxAux} auxiliary power connectors.");
            else if (card.AuxConnectors > 0 && (!TakesAux(card.Bus) || year < AuxYear)) st.Errors.Add("Only AGP and PCI Express cards take auxiliary power connectors.");
            if (card.Layers != 2 && card.Layers != 4) st.Errors.Add("Boards have 2 or 4 layers.");

            st.ChipBusBits = (int)Math.Round(chip.Blocks.Select(p => (b: d.Block(p.BlockId), p)).Where(x => x.b?.Kind == BlockKind.MemoryInterface)
                                                  .Sum(x => DesignLab.Eff(x.b, x.p).BytesPerClock) * 8);
            if (st.ChipBusBits <= 0) st.Errors.Add($"The {chip.Name} has no memory interface to drive video memory.");
            int width = DramWidth(card.VramDensityK);
            st.BusBits = Math.Min(Math.Max(0, card.VramChips) * width, st.ChipBusBits);
            st.VramKB = Math.Max(0, card.VramChips) * card.VramDensityK / 8.0;
            st.BandwidthMBs = st.BusBits / 8.0 * DramMHz(card.VramDensityK);
            st.ChipGraphics = Market.Perf(chip, bin, Metric.Graphics);
            st.NeededMBs = NeededBandwidth(st.ChipGraphics);
            double bwFactor = st.NeededMBs <= 0 ? 0 : Math.Min(1, st.BandwidthMBs / st.NeededMBs);
            double minVram = seg?.VramAt(year) ?? 0;
            double vramFactor = minVram > 0 && st.VramKB > minVram ? Math.Min(VramBonusCap, 1 + VramBonusPerDoubling * Math.Log2(st.VramKB / minVram)) : 1;
            st.Graphics = st.ChipGraphics * bwFactor * vramFactor;
            if (bwFactor < 0.95 && st.ChipBusBits > 0)
                st.Warnings.Add(st.BusBits < st.ChipBusBits
                    ? $"Video memory holds the chip back to {bwFactor:P0}: {card.VramChips} ×{width} chips give a {st.BusBits}-bit bus; the chip can drive {st.ChipBusBits} bits."
                    : $"Video memory holds the chip back to {bwFactor:P0}: even a {st.BusBits}-bit bus of {card.VramDensityK}K chips gives only {st.BandwidthMBs:0.#} of the {st.NeededMBs:0.#} MB/s it could use.");
            if (card.VramChips * width > st.ChipBusBits && st.ChipBusBits > 0)
                st.Warnings.Add($"{card.VramChips - (st.ChipBusBits + width - 1) / width} chips beyond the {st.ChipBusBits}-bit bus add capacity, not speed.");
            if (minVram > 0 && st.VramKB < minVram)
                st.Warnings.Add($"Buyers expect at least {minVram:0} KB of video memory this year; this card has {st.VramKB:0.#} KB.");

            st.MaxVramChips = MaxVram(card.Size, card.Layers);
            st.Packages = 1 + card.VramChips + GluePackages;
            if (card.VramChips > st.MaxVramChips)
                st.Errors.Add($"A {(card.Size == BoardSize.Full ? "full" : "half")}-length {card.Layers}-layer board has room to route {st.MaxVramChips} memory chips; this one has {card.VramChips}.");

            st.ChipW = Market.Power(chip, bin);
            st.PowerW = st.ChipW + card.VramChips * DramW(card.VramDensityK) + GlueW + CoolerW(card.Cooler);
            st.SlotW = st.PowerW / StageEfficiency(card.Power);
            st.AuxW = TakesAux(card.Bus) ? Math.Clamp(card.AuxConnectors, 0, MaxAux) * AuxW(year) : 0;
            st.SlotLimitW = SlotLimit(card.Bus) + st.AuxW;
            if (st.PowerW > StageLimit(card.Power)) st.Errors.Add($"The card needs {st.PowerW:0.#} W; a {(card.Power == PowerStage.Linear ? "linear" : "switching")} stage delivers {StageLimit(card.Power):0} W.");
            if (st.SlotW > st.SlotLimitW) st.Errors.Add($"It draws {st.SlotW:0.#} W (after the power stage's losses); the {SlotName(card.Bus)} slot{(st.AuxW > 0 ? " and its power connectors give" : " gives")} {st.SlotLimitW:0} W.");
            else if (st.SlotW > st.SlotLimitW * 0.85) st.Warnings.Add($"{st.SlotW:0.#} W is close to the slot's {st.SlotLimitW:0} W.");
            if (st.ChipW > CoolerLimit(card.Cooler))
                st.Errors.Add($"The {chip.Name} burns {st.ChipW:0.##} W; {(card.Cooler == Cooler.None ? "bare, it can shed" : card.Cooler == Cooler.Fan ? "a fan sheds" : card.Cooler == Cooler.Heatsink ? "a heatsink sheds" : $"a {CoolerName(card.Cooler).ToLowerInvariant()} sheds")} {CoolerLimit(card.Cooler):0.#} W.");

            double infl = s.Inflation;
            st.ChipCost = Finite(chip.Stats.CostPerGoodDie);
            st.VramCost = card.VramChips * Finite(VramPrice(d, s, card.VramDensityK));
            st.BoardCost = (PcbCost(card.Size, card.Layers) + StageCost(card.Power) + CoolerCost(card.Cooler) + AuxCost * Math.Max(0, card.AuxConnectors)
                            + GlueCost + AssemblyCost + AssemblyPerPackage * st.Packages) * infl;
            st.Cost = st.ChipCost + st.VramCost + st.BoardCost;
            st.Features = Features.OfBin(d, chip, bin).ToList();
            st.Valid = st.Errors.Count == 0;
            return st;
        }

        static double Finite(double v) => double.IsInfinity(v) || double.IsNaN(v) ? 0 : v;

        /// <summary>Whether card buyers would take this card: valid, fast enough, enough video memory and the features they insist on.</summary>
        public static bool Qualifies(SegmentDef seg, CardStats st, double year) =>
            st.Valid && st.Graphics >= seg.NeedAt(year) * Market.OpenMarketMinShare && st.VramKB >= seg.VramAt(year) - 1e-9
            && seg.RequiredAt(year).All(st.Features.Contains);

        /// <summary>
        /// The board a partner or rival builds around a chip: the cheapest memory that fills the chip's bus and buyers'
        /// expectations, on the smallest board, power stage and cooler that work, on the newest slot.
        /// </summary>
        public static CardDesign Standard(GameData d, GameState s, ChipDesign chip, string bin, SegmentDef seg)
        {
            double year = s.YearF;
            var card = new CardDesign { ChipId = chip?.Id, Bin = bin, OwnMemory = false, Bus = NewestSlot(year) };
            if (chip?.Stats == null) return card;
            int busBits = (int)Math.Round(chip.Blocks.Select(p => (b: d.Block(p.BlockId), p)).Where(x => x.b?.Kind == BlockKind.MemoryInterface)
                                              .Sum(x => DesignLab.Eff(x.b, x.p).BytesPerClock) * 8);
            double minKB = seg?.VramAt(year) ?? 0;
            double best = double.PositiveInfinity;
            foreach (int k in DensitiesAt(d, year))
            {
                int w = DramWidth(k);
                int n = Math.Max(Math.Max(1, (busBits + w - 1) / w), (int)Math.Ceiling(minKB * 8 / k));
                double cost = n * VramPrice(d, s, k);
                if (cost < best) { best = cost; card.VramDensityK = k; card.VramChips = n; }
            }
            double chipW = Market.Power(chip, bin);
            var coolers = Enum.GetValues(typeof(Cooler)).Cast<Cooler>().Where(c => year >= CoolerYear(c)).ToList();
            card.Cooler = coolers.Where(c => chipW <= CoolerLimit(c)).DefaultIfEmpty(coolers.Max()).First();
            card.Size = card.VramChips > MaxVram(BoardSize.Half, 2) ? BoardSize.Full : BoardSize.Half;
            card.Layers = card.VramChips > MaxVram(card.Size, 2) ? 4 : 2;
            double watts = chipW + card.VramChips * DramW(card.VramDensityK) + GlueW + CoolerW(card.Cooler);
            double feed = SlotLimit(card.Bus) + (TakesAux(card.Bus) && year >= AuxYear ? MaxAux * AuxW(year) : 0);
            var stages = Enum.GetValues(typeof(PowerStage)).Cast<PowerStage>().Where(p => year >= StageYear(p)).ToList();
            card.Power = stages.Where(p => watts <= StageLimit(p) * 0.9 && watts / StageEfficiency(p) <= feed * 0.9).DefaultIfEmpty(stages.Max()).First();
            // the fewest power connectors that cover the draw
            card.AuxConnectors = 0;
            if (TakesAux(card.Bus) && year >= AuxYear)
                while (card.AuxConnectors < MaxAux && watts / StageEfficiency(card.Power) > (SlotLimit(card.Bus) + card.AuxConnectors * AuxW(year)) * 0.9) card.AuxConnectors++;
            return card;
        }

        /// <summary>Whether a chip can be the heart of a card buyers would take (on the standard board): what the market checks for rivals' chips.</summary>
        public static bool ChipQualifies(GameData d, GameState s, SegmentDef seg, ChipDesign chip, string bin, double year)
        {
            var st = Analyze(d, s, Standard(d, s, chip, bin, seg), chip, seg);
            return Qualifies(seg, st, year);
        }

        // ------------------------------------------------------------------ your cards

        public static string Save(GameData d, GameState s, CardDesign card)
        {
            if (card == null) return "No card.";
            card.Name = card.Name?.Trim();
            if (string.IsNullOrEmpty(card.Name)) return "Give the card a name.";
            if (s.Cards.Any(c => c.Name == card.Name && c.Id != card.Id)) return $"You already have a card called {card.Name}.";
            var chip = s.Design(card.ChipId);
            if (chip == null || chip.Stage != DesignStage.Released) return "Choose a released graphics chip.";
            if (chip.CustomFor != null) return $"The {chip.Name} was made for another customer.";
            if (!Binning.BinsFor(chip).Any(b => b.Name == card.Bin)) card.Bin = Binning.BinsFor(chip)[0].Name;
            var st = Analyze(d, s, card, chip);
            if (!st.Valid) return st.FirstError;
            if (card.Id == null)
            {
                card.Id = s.NewId("card");
                card.CreatedTick = s.Tick;
                s.Cards.Add(card);
                s.Log($"You design the {card.Name}: the {chip.Name} with {st.VramKB:0} KB of video memory on a {st.BusBits}-bit bus.", 0);
            }
            return null;
        }

        public static string Delete(GameState s, string cardId)
        {
            var c = Card(s, cardId);
            if (c == null) return "Unknown card.";
            s.Cards.Remove(c);
            s.CardListings.RemoveAll(l => l.CardId == cardId);
            return null;
        }

        /// <summary>Puts a card on sale at a price (0 takes it off sale). Cards are built to order from your chip stock.</summary>
        public static string SetListing(GameData d, GameState s, string cardId, double price)
        {
            var c = Card(s, cardId);
            if (c == null) return "Unknown card.";
            if (price < 0) return "The price can't be negative.";
            if (price > 0 && Foundry.FoundryBlock(s) is string blocked) return blocked;
            if (price > 0 && Subsidiaries.NonCompete(d, s, s.Design(c.ChipId)) is string promised) return promised;
            var l = s.CardListings.FirstOrDefault(x => x.CardId == cardId);
            if (price <= 0) { s.CardListings.RemoveAll(x => x.CardId == cardId); return null; }
            if (l == null) s.CardListings.Add(new CardListing { CardId = cardId, Price = price });
            else l.Price = price;
            return null;
        }

        // ------------------------------------------------------------------ board partners

        public static List<PartnerDef> Partners(GameData d, GameState s) => d.Partners.Where(p => p.From <= s.Year).ToList();

        public static PartnerDeal Deal(GameState s, string partnerId) => s.PartnerDeals.FirstOrDefault(x => x.PartnerId == partnerId && x.Active);

        /// <summary>What a partner would make of your chip at a price: the card it would build, its cost and price, and its margin.</summary>
        public static PartnerQuote QuotePartner(GameData d, GameState s, string partnerId, string designId, string bin, double chipPrice)
        {
            var q = new PartnerQuote();
            var p = d.Partner(partnerId);
            var seg = d.Segments.FirstOrDefault(x => x.Cards && x.Active(s.YearF));
            if (p == null || p.From > s.Year) { q.Problem = "That board maker isn't in business yet."; return q; }
            if (seg == null) { q.Problem = "There's no graphics card market yet."; return q; }
            if (Foundry.FoundryBlock(s) is string blocked) { q.Problem = blocked; return q; }
            var chip = s.Design(designId);
            if (chip == null || chip.Stage != DesignStage.Released || chip.CustomFor != null) { q.Problem = "Choose a released graphics chip of your own."; return q; }
            if (Subsidiaries.NonCompete(d, s, chip) is string promised) { q.Problem = promised; return q; }
            bin ??= Binning.BinsFor(chip)[0].Name;
            q.Card = Analyze(d, s, Standard(d, s, chip, bin, seg), chip, seg);
            q.MinMargin = p.MinMargin;
            q.CardPrice = Market.MarketPrice(s, seg, s.YearF) * p.PriceFactor;
            double board = q.Card.VramCost + q.Card.BoardCost;
            q.PartnerCost = chipPrice + board;
            q.Margin = q.CardPrice > 0 ? (q.CardPrice - q.PartnerCost) / q.CardPrice : 0;
            q.MaxChipPrice = Math.Max(0, q.CardPrice * (1 - p.MinMargin) - board);
            if (!Qualifies(seg, q.Card, s.YearF))
                q.Problem = q.Card.Valid
                    ? $"{p.Name} can't build a card buyers would take around the {chip.Name}: it needs {seg.NeedAt(s.YearF) * Market.OpenMarketMinShare:0.##} graphics and {seg.VramAt(s.YearF):0} KB of video memory" +
                      (seg.RequiredAt(s.YearF).Any() ? $" with {Features.List(seg.RequiredAt(s.YearF))}" : "") + "."
                    : $"{p.Name} can't build a working card around the {chip.Name}: {q.Card.FirstError}";
            else if (chipPrice <= 0) q.Problem = "Set a price for the chip.";
            else if (q.Margin < p.MinMargin - 1e-9)
                q.Problem = $"{p.Name} needs {p.MinMargin:P0} margin on its cards; at {Format.Money(chipPrice)} a chip it would make {q.Margin:P0}. It would sign at {Format.Money(q.MaxChipPrice)} or less.";
            return q;
        }

        /// <summary>Signs a board partner to build cards around your chip for <paramref name="months"/>, buying chips from your stock at <paramref name="chipPrice"/>.</summary>
        public static string SignPartner(GameData d, GameState s, string partnerId, string designId, string bin, double chipPrice, int months = PartnerMonths)
        {
            var q = QuotePartner(d, s, partnerId, designId, bin, chipPrice);
            if (q.Problem != null) return q.Problem;
            if (months != 12 && months != 24) return "Partner deals run 12 or 24 months.";
            var old = Deal(s, partnerId);
            if (old != null) old.Active = false;
            var chip = s.Design(designId);
            s.PartnerDeals.Add(new PartnerDeal
            {
                Id = s.NewId("deal"),
                PartnerId = partnerId,
                DesignId = designId,
                Bin = bin ?? Binning.BinsFor(chip)[0].Name,
                ChipPrice = chipPrice,
                StartMonth = s.MonthIndex,
                EndMonth = s.MonthIndex + months - 1,
            });
            s.Log($"{d.Partner(partnerId).Name} signs up to build cards around the {chip.Name}, buying the chips at {Format.Money(chipPrice)} for {months} months.", 1);
            return null;
        }

        public static string EndPartner(GameData d, GameState s, string partnerId)
        {
            var deal = Deal(s, partnerId);
            if (deal == null) return "You have no deal with them.";
            deal.Active = false;
            s.Log($"You end the deal with {d.Partner(partnerId)?.Name}.", 0);
            return null;
        }

        // ------------------------------------------------------------------ the card market

        class Offer
        {
            public string Supplier;
            public CardListing Listing;
            public CardDesign Card;
            public PartnerDeal Deal;
            public PartnerDef Partner;
            public RivalState Rival;
            public RivalProduct Product;
            public ChipDesign Chip;
            public string Bin;
            public CardStats Stats;
            public double Price;
            public double Rep;
            public double Reach = 1;
            public double Supply;
            public double Attract;
        }

        /// <summary>
        /// A month of a card market's open demand: buyers choose between your own-brand cards, your partners' cards (built
        /// on your chips), rivals' cards and the rest of the industry, on card performance, price, reputation and reach.
        /// Returns true if you sold anything.
        /// </summary>
        public static bool OpenMarket(GameData d, GameState s, double year, SegmentDef seg, MarketRecord rec)
        {
            double demand = rec.OpenDemand;
            if (demand <= 0) return false;
            double need = seg.NeedAt(year);
            var offers = new List<Offer>();
            foreach (var l in s.CardListings)
            {
                var card = Card(s, l.CardId);
                var chip = card == null ? null : s.Design(card.ChipId);
                if (chip == null || chip.Stage != DesignStage.Released || l.Price <= 0 || chip.EnjoinedBy != null) continue;
                var st = Analyze(d, s, card, chip, seg);
                if (!Qualifies(seg, st, year)) continue;
                double stock = Market.Stock(s, chip.Id, card.Bin);
                if (stock <= 0) continue;
                offers.Add(new Offer { Supplier = Market.Player, Listing = l, Card = card, Chip = chip, Bin = card.Bin, Stats = st, Price = l.Price, Rep = s.RepFactor, Supply = stock });
            }
            int month = s.MonthIndex;
            foreach (var deal in s.PartnerDeals.Where(x => x.Active && x.StartMonth <= month && x.EndMonth >= month))
            {
                var p = d.Partner(deal.PartnerId);
                var chip = s.Design(deal.DesignId);
                if (p == null || chip == null || chip.Stage != DesignStage.Released || chip.EnjoinedBy != null) continue;
                var card = Standard(d, s, chip, deal.Bin, seg);
                var st = Analyze(d, s, card, chip, seg);
                if (!Qualifies(seg, st, year)) continue;
                double stock = Market.Stock(s, chip.Id, deal.Bin);
                if (stock <= 0) continue;
                double price = Math.Max(Market.MarketPrice(s, seg, year) * p.PriceFactor, (deal.ChipPrice + st.VramCost + st.BoardCost) * (1 + p.MinMargin));
                offers.Add(new Offer { Supplier = p.Id, Deal = deal, Partner = p, Card = card, Chip = chip, Bin = deal.Bin, Stats = st, Price = price, Rep = GameState.RepFactorOf(p.Rep), Reach = p.Reach, Supply = stock });
            }
            foreach (var r in s.Rivals)
            {
                var rp = Rivals.OpenMarketOffer(d, s, r, seg);
                if (rp == null) continue;
                string bin = Rivals.BinOf(rp);
                var st = Analyze(d, s, Standard(d, s, rp.Design, bin, seg), rp.Design, seg);
                offers.Add(new Offer { Supplier = r.Id, Rival = r, Product = rp, Chip = rp.Design, Bin = bin, Stats = st, Price = Rivals.Price(s, r, rp, seg), Rep = GameState.RepFactorOf(r.Rep), Supply = Math.Max(0, r.Capacity - r.UsedThisMonth) });
            }
            if (offers.Count == 0) return false;

            // your cards and your partners' cards draw on the same chip stock: count each stock once
            double supply = offers.Where(o => o.Rival != null).Sum(o => o.Supply)
                            + offers.Where(o => o.Rival == null).GroupBy(o => o.Chip.Id + "|" + o.Bin).Sum(g => g.First().Supply);
            rec.Shortage = Math.Clamp((demand - supply) / demand, 0, 1);
            double expected = Market.ExpectedPrice(seg, year) * Events.PriceFactor(s, seg.Id) * (1 + Market.ShortagePremium * rec.Shortage);
            foreach (var o in offers)
                o.Attract = Market.Attract(o.Stats.Graphics / need, expected / o.Price, seg, o.Rep) * Features.Factor(seg, o.Stats.Features, year) * o.Reach;

            double outside = Math.Pow(Market.OthersRep, Market.ShareExponent);
            double total = outside + offers.Sum(o => Math.Pow(o.Attract, Market.ShareExponent));
            bool sold = false;
            foreach (var o in offers)
            {
                double want = demand * Math.Pow(o.Attract, Market.ShareExponent) / total;
                if (o.Listing != null)
                {
                    double got = Market.TakeExact(s, o.Chip.Id, o.Bin, want);
                    if (got <= 0) continue;
                    sold = true;
                    o.Listing.SoldThisMonth += got;
                    s.Ledger.Book(Accounts.Sales, got * o.Price, Divisions.Graphics);
                    Market.Earn(s, o.Chip.Id, got * o.Price);
                    BuyParts(d, s, o.Card, o.Stats, got);
                    rec.PlayerUnits += got;
                    rec.PlayerRevenue += got * o.Price;
                }
                else if (o.Deal != null)
                {
                    double got = Market.TakeExact(s, o.Chip.Id, o.Bin, want);
                    if (got <= 0) continue;
                    sold = true;
                    o.Deal.UnitsThisMonth += got;
                    o.Deal.Units += got;
                    s.Ledger.Book(Accounts.Sales, got * o.Deal.ChipPrice, Divisions.Graphics);
                    Market.Earn(s, o.Chip.Id, got * o.Deal.ChipPrice);
                    rec.PlayerUnits += got;
                    rec.PlayerRevenue += got * o.Deal.ChipPrice;
                }
                else
                {
                    double got = Math.Min(want, o.Supply);
                    o.Rival.UsedThisMonth += got;
                    o.Rival.RevenueThisMonth += got * o.Price;
                    o.Rival.CostThisMonth += got * (Rivals.Cost(s, o.Product) + o.Stats.VramCost + o.Stats.BoardCost);
                    rec.RivalUnits += got;
                }
            }
            return sold;
        }

        /// <summary>
        /// The rest of a card you built: video memory (your own chips from stock at an internal transfer price, booked as a
        /// sale by the memory division; the rest bought) and the board, power stage, cooler, glue logic and assembly.
        /// </summary>
        static void BuyParts(GameData d, GameState s, CardDesign card, CardStats st, double cards)
        {
            double chipsNeeded = cards * card.VramChips;
            double market = Finite(VramPrice(d, s, card.VramDensityK)) / BuyMarkup;
            double own = 0;
            if (card.OwnMemory && Subsidiaries.For(s, Divisions.Memory) == null)
            {
                var mem = OwnMemoryChip(s, card.VramDensityK);
                if (mem != null)
                {
                    own = Market.TakeWithDownBin(s, mem, Binning.BinsFor(mem)[0].Name, chipsNeeded);
                    if (own > 0)
                    {
                        double transfer = own * market * TransferShare;
                        s.Ledger.Book(Accounts.Transfers, transfer, Divisions.Memory);
                        s.Ledger.Book(Accounts.Transfers, -transfer, Divisions.Graphics);
                    }
                }
            }
            double bought = chipsNeeded - own;
            double parts = bought * market * BuyMarkup + cards * st.BoardCost;
            if (parts > 0) s.Ledger.Book(Accounts.CardParts, -parts, Divisions.Graphics);
        }

        /// <summary>Month end, after the market: listings and deals roll their counters; deals end on time, or early if the chip no longer makes a card buyers want.</summary>
        public static void MonthEnd(GameData d, GameState s)
        {
            foreach (var l in s.CardListings)
            {
                l.SoldLastMonth = l.SoldThisMonth;
                l.SoldThisMonth = 0;
            }
            var seg = d.Segments.FirstOrDefault(x => x.Cards);
            int month = s.MonthIndex;
            foreach (var deal in s.PartnerDeals.Where(x => x.Active))
            {
                deal.LastMonthUnits = deal.UnitsThisMonth;
                deal.UnitsThisMonth = 0;
                var p = d.Partner(deal.PartnerId);
                var chip = s.Design(deal.DesignId);
                if (month >= deal.EndMonth)
                {
                    deal.Active = false;
                    s.Log($"{p?.Name}'s deal for the {chip?.Name} ends after {Format.Units(deal.Units)} chips.", 0);
                }
                else if (chip == null || seg == null || !ChipQualifies(d, s, seg, chip, deal.Bin, s.YearF))
                {
                    deal.Active = false;
                    s.Log($"{p?.Name} drops the {chip?.Name ?? "chip"}: buyers won't take cards built on it any more.", 2);
                }
            }
            s.PartnerDeals.RemoveAll(x => !x.Active && x.EndMonth < month - 24);
        }
    }
}
