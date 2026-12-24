using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace SiliconeTycoon.Sim
{
    /// <summary>
    /// A manufacturing process. Money values are in 1970 dollars; the sim multiplies them by
    /// <see cref="Calendar.Inflation"/> when it charges them.
    /// </summary>
    public class ProcessNodeDef
    {
        public string Id;
        public string Name;
        /// <summary>Feature size in nanometres.</summary>
        /// <summary>
        /// Static (leakage) power per logic transistor at 85 °C, nanowatts. Negligible on the old nodes, it climbs as gate
        /// oxides thin and threshold voltages fall, peaks around 90 nm, then high-k metal gates (45 nm) and FinFETs (22 nm) cut it back.
        /// </summary>
        public double LeakageNw;
        public double FeatureNm;
        /// <summary>Year the node first reaches production in history.</summary>
        public int Year;
        /// <summary>Previous node that must be ready before research can start (null for the first node).</summary>
        public string Requires;

        /// <summary>Logic transistors per mm².</summary>
        public double LogicDensity;
        /// <summary>SRAM transistors per mm².</summary>
        public double SramDensity;
        public double MaxClockMHz;
        public double Voltage;

        public double WaferMm;
        /// <summary>Materials and consumables per wafer start.</summary>
        public double WaferCost;
        public double MaskSetCost;
        /// <summary>Weeks from wafer start to finished wafer.</summary>
        public int CycleWeeks;

        /// <summary>Defects per cm² when the node is new.</summary>
        public double D0Launch;
        /// <summary>Defects per cm² the node settles at when mature.</summary>
        public double D0Mature;
        /// <summary>Time constant of the learning curve, in months of normal-volume production.</summary>
        public double LearningMonths;

        /// <summary>Capital cost of a fab with 1,000 wafer starts per month.</summary>
        public double FabCostPer1000;
        public int BuildMonths;
        public int RampMonths;

        public double ResearchCost;
        public int ResearchMonths;
        /// <summary>Chance the research programme slips at the normal budget.</summary>
        public double SlipRisk;
    }

    /// <summary>A real-world place you can build in. Index values are relative to the United States (1.0); tuning values.</summary>
    public class LocationDef
    {
        public string Id;
        public string Name;
        public string Region;
        public int From = 1970;
        public int To = 9999;
        public double LabourIndex = 1;
        public double PowerIndex = 1;
        /// <summary>Share of fab capex paid by government grants.</summary>
        public double Subsidy;
        /// <summary>Annual chance of an earthquake disruption.</summary>
        public double QuakeRisk;
        /// <summary>Annual chance of a political or trade disruption.</summary>
        public double PoliticalRisk;
    }

    public enum BlockKind { Core, Ram, Rom, MemoryInterface, Io, Graphics, Peripheral, Dram }

    /// <summary>A functional block a chip can be built from. Transistor counts set its area on each node.</summary>
    public class BlockDef
    {
        public string Id;
        public string Name;
        public BlockKind Kind;
        public int Year;
        /// <summary>The rival that invented it: it files the patent in the block's year (unless you've taken it over).</summary>
        public string Inventor;
        public double LogicTransistors;
        /// <summary>Transistors in dense memory arrays (RAM and ROM cells), which use the node's SRAM density.</summary>
        public double SramTransistors;
        /// <summary>Area that barely shrinks (bond pads, analog drivers), in mm² at 10 µm.</summary>
        public double FixedAreaMm2;
        /// <summary>Share of transistors switching each clock, for power.</summary>
        public double Activity = 0.1;
        /// <summary>Critical-path length relative to the node's reference logic. Higher = lower top clock.</summary>
        public double LogicDepth = 1.0;
        /// <summary>For I/O rings: pads supplied. For other blocks: pins needed.</summary>
        public int Pins;
        /// <summary>Instructions per clock this core contributes.</summary>
        public double Ipc;
        /// <summary>Graphics work per clock.</summary>
        public double Graphics;
        /// <summary>Memory bandwidth per clock for memory interfaces.</summary>
        public double BytesPerClock;
        public int RamBytes;
        public int RomBytes;
        /// <summary>Defects the block's spare rows can repair.</summary>
        public int RepairCapacity;
        /// <summary>If true, a defect switches this block off instead of killing the die (core and unit harvesting).</summary>
        public bool Disableable;
        public string Description;
        /// <summary>What the block gives the chip that markets and customers ask for (see <see cref="Features"/>).</summary>
        public List<string> Features = new List<string>();
        /// <summary>Cores: most pipeline stages a design can split the core into.</summary>
        public int MaxPipeline = 1;
        /// <summary>RAM, ROM and memory interfaces: how many times bigger (or wider) a design can make the block.</summary>
        public int MaxScale = 1;
        /// <summary>Extra compute (share) this block adds, e.g. an FPU or multiplier.</summary>
        public double ComputeBoost;
        /// <summary>Extra control performance (share), e.g. timers and interrupts.</summary>
        public double ControlBoost;
        /// <summary>Extra effective memory bandwidth (share), e.g. a prefetch queue or DMA.</summary>
        public double BandwidthBoost;
        /// <summary>How much the wire from a core to this block slows the clock (0 = use the default for its kind).</summary>
        public double WireWeight;
        /// <summary>DRAM arrays: bits stored per unit of size (Scale multiplies it).</summary>
        public long Bits;

        public double Transistors => LogicTransistors + SramTransistors;
    }

    /// <summary>A chip package. Money in 1970 dollars.</summary>
    public class PackageDef
    {
        public string Id;
        public string Name;
        public int Year;
        public int Pins;
        public double MaxPowerW;
        public double MaxDieMm2;
        public double Cost;
        /// <summary>Share of good dies that survive assembly.</summary>
        public double Yield = 0.99;
        /// <summary>Heat the package can draw out of the hottest spot on the die, W per mm².</summary>
        public double MaxWPerMm2 = 0.15;
        /// <summary>DIP, PLCC, QFP, PGA, SOJ, TSOP, BGA, MCM: for display.</summary>
        public string Family;
        /// <summary>Fastest the chip's external bus can run through this package's leads and bond wires (0 = no limit): a faster core runs at a multiple of it.</summary>
        public double MaxBusMHz;
        /// <summary>Current one supply pin (or bump) carries: a hungry chip needs extra power and ground pins.</summary>
        public double AmpsPerPin = 0.5;
        /// <summary>Hottest the silicon may run, °C. MaxPowerW is what the package sheds bare at a 45 °C box temperature.</summary>
        public double TjMaxC = 85;
        /// <summary>Flip chip: solder bumps over the whole die instead of bond wires at its edge, so I/O can sit anywhere and dies aren't pad-limited.</summary>
        public bool FlipChip;
        /// <summary>Dies the package holds: more than one is a multi-chip module (side by side) or a stacked package.</summary>
        public int MaxDies = 1;
        /// <summary>Several dies stacked on top of each other: the footprint is the biggest die, but the heat has further to go.</summary>
        public bool Stacked;
    }

    /// <summary>Static game data loaded from the JSON files in /data.</summary>
    public class GameData
    {
        public List<ProcessNodeDef> Nodes = new List<ProcessNodeDef>();
        public List<LocationDef> Locations = new List<LocationDef>();
        public List<BlockDef> Blocks = new List<BlockDef>();
        public List<PackageDef> Packages = new List<PackageDef>();
        public List<SegmentDef> Segments = new List<SegmentDef>();
        public List<CustomerDef> Customers = new List<CustomerDef>();
        public List<RivalDef> Rivals = new List<RivalDef>();
        public List<EventDef> Events = new List<EventDef>();
        public List<FoundryDef> Foundries = new List<FoundryDef>();
        public List<ClientDef> Clients = new List<ClientDef>();
        public List<PartnerDef> Partners = new List<PartnerDef>();
        public PartnerDef Partner(string id) => Partners.FirstOrDefault(x => x.Id == id);
        public List<ScenarioDef> Scenarios = new List<ScenarioDef>();
        public List<IsaDef> Isas = new List<IsaDef>();
        public List<PolicyDef> Policies = new List<PolicyDef>();
        public List<ToolMakerDef> Tools = new List<ToolMakerDef>();
        public IsaDef Isa(string id) => Isas.FirstOrDefault(x => x.Id == id);

        public FoundryDef Foundry(string id) => Foundries.FirstOrDefault(x => x.Id == id);
        public ClientDef Client(string id) => Clients.FirstOrDefault(x => x.Id == id);

        public ProcessNodeDef Node(string id) => Nodes.FirstOrDefault(n => n.Id == id);
        public LocationDef Location(string id) => Locations.FirstOrDefault(l => l.Id == id);
        public BlockDef Block(string id) => Blocks.FirstOrDefault(b => b.Id == id);
        public PackageDef Package(string id) => Packages.FirstOrDefault(p => p.Id == id);
        public SegmentDef Segment(string id) => Segments.FirstOrDefault(x => x.Id == id);
        public CustomerDef Customer(string id) => Customers.FirstOrDefault(x => x.Id == id);
        public RivalDef Rival(string id) => Rivals.FirstOrDefault(x => x.Id == id);

        public static GameData FromJson(string nodesJson, string locationsJson, string blocksJson = null, string packagesJson = null,
            string segmentsJson = null, string customersJson = null, string rivalsJson = null, string eventsJson = null,
            string foundriesJson = null, string clientsJson = null, string partnersJson = null, string scenariosJson = null,
            string isasJson = null, string policiesJson = null, string toolsJson = null)
        {
            var d = new GameData
            {
                Nodes = JsonSerializer.Deserialize<List<ProcessNodeDef>>(nodesJson, SimJson.Data),
                Locations = JsonSerializer.Deserialize<List<LocationDef>>(locationsJson, SimJson.Data),
                Blocks = blocksJson == null ? new List<BlockDef>() : JsonSerializer.Deserialize<List<BlockDef>>(blocksJson, SimJson.Data),
                Packages = packagesJson == null ? new List<PackageDef>() : JsonSerializer.Deserialize<List<PackageDef>>(packagesJson, SimJson.Data),
                Segments = segmentsJson == null ? new List<SegmentDef>() : JsonSerializer.Deserialize<List<SegmentDef>>(segmentsJson, SimJson.Data),
                Customers = customersJson == null ? new List<CustomerDef>() : JsonSerializer.Deserialize<List<CustomerDef>>(customersJson, SimJson.Data),
                Rivals = rivalsJson == null ? new List<RivalDef>() : JsonSerializer.Deserialize<List<RivalDef>>(rivalsJson, SimJson.Data),
                Events = eventsJson == null ? new List<EventDef>() : JsonSerializer.Deserialize<List<EventDef>>(eventsJson, SimJson.Data),
                Foundries = foundriesJson == null ? new List<FoundryDef>() : JsonSerializer.Deserialize<List<FoundryDef>>(foundriesJson, SimJson.Data),
                Clients = clientsJson == null ? new List<ClientDef>() : JsonSerializer.Deserialize<List<ClientDef>>(clientsJson, SimJson.Data),
                Partners = partnersJson == null ? new List<PartnerDef>() : JsonSerializer.Deserialize<List<PartnerDef>>(partnersJson, SimJson.Data),
                Scenarios = scenariosJson == null ? new List<ScenarioDef>() : JsonSerializer.Deserialize<List<ScenarioDef>>(scenariosJson, SimJson.Data),
                Isas = isasJson == null ? new List<IsaDef>() : JsonSerializer.Deserialize<List<IsaDef>>(isasJson, SimJson.Data),
                Policies = policiesJson == null ? new List<PolicyDef>() : JsonSerializer.Deserialize<List<PolicyDef>>(policiesJson, SimJson.Data),
                Tools = toolsJson == null ? new List<ToolMakerDef>() : JsonSerializer.Deserialize<List<ToolMakerDef>>(toolsJson, SimJson.Data),
            };
            var problems = d.Validate();
            if (problems.Count > 0) throw new InvalidOperationException("Game data problems:\n" + string.Join("\n", problems));
            return d;
        }

        /// <summary>Loads the data files from a folder on disk (tests and the headless runner).</summary>
        public static GameData FromFolder(string folder)
        {
            string Read(string name) => System.IO.File.ReadAllText(System.IO.Path.Combine(folder, name));
            return FromJson(Read("nodes.json"), Read("locations.json"), Read("blocks.json"), Read("packages.json"),
                Read("segments.json"), Read("customers.json"), Read("rivals.json"),
                Optional("events.json"), Optional("foundries.json"), Optional("clients.json"), Optional("partners.json"), Optional("scenarios.json"),
                Optional("isas.json"), Optional("policies.json"), Optional("tools.json"));
            string Optional(string name) => System.IO.File.Exists(System.IO.Path.Combine(folder, name)) ? Read(name) : null;
        }

        public List<string> Validate()
        {
            var p = new List<string>();
            foreach (var g in Nodes.GroupBy(n => n.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate node id {g.Key}");
            foreach (var g in Locations.GroupBy(l => l.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate location id {g.Key}");
            foreach (var n in Nodes)
            {
                if (n.Requires != null && Node(n.Requires) == null) p.Add($"{n.Id} requires unknown node {n.Requires}");
                if (n.D0Mature <= 0 || n.D0Mature >= n.D0Launch) p.Add($"{n.Id}: D0Mature must be above 0 and below D0Launch");
                if (n.LearningMonths <= 0) p.Add($"{n.Id}: LearningMonths must be positive");
                if (n.WaferMm <= 0 || n.LogicDensity <= 0) p.Add($"{n.Id}: wafer size and density must be positive");
                if (n.BuildMonths <= 0 || n.RampMonths <= 0 || n.CycleWeeks <= 0) p.Add($"{n.Id}: build, ramp and cycle times must be positive");
                if (n.Requires != null && n.ResearchMonths <= 0) p.Add($"{n.Id}: a researched node needs ResearchMonths");
            }
            foreach (var l in Locations)
                if (l.LabourIndex <= 0 || l.PowerIndex <= 0 || l.Subsidy < 0 || l.Subsidy >= 1) p.Add($"{l.Id}: bad indexes");
            foreach (var g in Blocks.GroupBy(b => b.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate block id {g.Key}");
            foreach (var b in Blocks)
            {
                if (b.Transistors <= 0) p.Add($"{b.Id}: a block needs transistors");
                if (b.LogicDepth <= 0) p.Add($"{b.Id}: LogicDepth must be positive");
                if (b.Activity < 0 || b.Activity > 1) p.Add($"{b.Id}: Activity must be 0-1");
                if (b.Kind == BlockKind.Io && b.Pins <= 0) p.Add($"{b.Id}: an I/O ring must supply pads");
                if (b.MaxPipeline < 1 || b.MaxScale < 1) p.Add($"{b.Id}: MaxPipeline and MaxScale must be at least 1");
                if (b.MaxPipeline > 1 && b.Kind != BlockKind.Core) p.Add($"{b.Id}: only cores can be pipelined");
                foreach (var f in b.Features) if (!Sim.Features.Known(f)) p.Add($"{b.Id}: unknown feature {f}");
            }
            foreach (var g in Packages.GroupBy(k => k.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate package id {g.Key}");
            foreach (var k in Packages)
                if (k.Pins <= 0 || k.MaxPowerW <= 0 || k.MaxDieMm2 <= 0 || k.Yield <= 0 || k.Yield > 1) p.Add($"{k.Id}: bad package values");
            foreach (var g in Segments.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate segment id {g.Key}");
            foreach (var x in Segments)
            {
                if (!Curves.Valid(x.Demand) || !Curves.Valid(x.Price) || !Curves.Valid(x.Need)) p.Add($"{x.Id}: Demand, Price and Need must be [[year, value], ...] in year order");
                if (x.Cards && !Curves.Valid(x.Vram)) p.Add($"{x.Id}: a card market needs Vram [[year, KB], ...]");
                if (x.OpenShare < 0 || x.OpenShare > 1) p.Add($"{x.Id}: OpenShare must be 0-1");
                foreach (var w in x.Wants)
                    if (!Sim.Features.Known(w.Feature) || w.Weight < 0 || w.Weight >= 1) p.Add($"{x.Id}: bad wanted feature {w.Feature}");
            }
            foreach (var g in Customers.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate customer id {g.Key}");
            foreach (var x in Customers)
            {
                if (Segment(x.SegmentId) == null) p.Add($"{x.Id}: unknown segment {x.SegmentId}");
                if (x.Share <= 0 || x.Share > 1 || x.CycleMonths < 6 || x.LeadMonths < 1) p.Add($"{x.Id}: bad share, cycle or lead time");
                foreach (var nd in x.Needs) if (!Sim.Features.Known(nd.Feature)) p.Add($"{x.Id}: unknown feature {nd.Feature}");
                if (x.MinClock != null && !Curves.Valid(x.MinClock)) p.Add($"{x.Id}: MinClock must be [[year, MHz], ...]");
            }
            foreach (var seg in Segments)
                for (int year = Calendar.StartYear; year <= 2030; year++)
                {
                    double shares = Customers.Where(x => x.SegmentId == seg.Id && x.Active(year)).Sum(x => x.Share);
                    if (shares + seg.OpenShare > 1.0001) { p.Add($"{seg.Id}: customer shares plus OpenShare exceed 100% in {year}"); break; }
                }
            foreach (var x in Customers)
                if (x.InHouse != null && !Curves.Valid(x.InHouse)) p.Add($"{x.Id}: InHouse must be [[year, share], ...]");
            foreach (var x in Rivals)
            {
                if (x.PriceFactor <= 0 || x.StartShare <= 0 || x.StartShare > 1 || x.Engineers <= 0) p.Add($"{x.Id}: bad price factor, start share or engineers");
                if (x.MaxShare < x.StartShare || x.MaxShare > 1) p.Add($"{x.Id}: MaxShare must be between StartShare and 1");
            }
            foreach (var x in Rivals)
                foreach (var id in x.Segments)
                    if (Segment(id) == null) p.Add($"{x.Id}: unknown segment {id}");
            foreach (var g in Foundries.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate foundry id {g.Key}");
            foreach (var x in Foundries)
            {
                if (Location(x.LocationId) == null) p.Add($"{x.Id}: unknown location {x.LocationId}");
                if (x.RivalId != null && Rival(x.RivalId) == null) p.Add($"{x.Id}: unknown rival {x.RivalId}");
                if (x.Capacity <= 0 || x.Margin < 0 || x.Growth < 0) p.Add($"{x.Id}: bad capacity, margin or growth");
            }
            foreach (var g in Clients.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate client id {g.Key}");
            foreach (var x in Clients)
            {
                if (x.Kind == ClientKind.Wafers && !Curves.Valid(x.Wafers)) p.Add($"{x.Id}: a wafer client needs Wafers [[year, wafers], ...]");
                if (x.Kind == ClientKind.Asic && (Segment(x.SegmentId) == null || !Curves.Valid(x.Units))) p.Add($"{x.Id}: an ASIC client needs a SegmentId and Units");
                if (x.CycleMonths < 6 || x.LeadMonths < 1 || x.PriceFactor <= 0) p.Add($"{x.Id}: bad cycle, lead time or price factor");
            }
            foreach (var x in Packages)
                if (x.Pins <= 0 || x.MaxPowerW <= 0 || x.MaxDieMm2 <= 0 || x.MaxDies < 1 || x.AmpsPerPin <= 0 || x.TjMaxC <= DesignLab.BoxTempC || x.MaxBusMHz < 0)
                    p.Add($"{x.Id}: bad pins, power, die size, dies, amps per pin, junction limit or bus speed");
            foreach (var b in Blocks.Where(b => b.Inventor != null && Rival(b.Inventor) == null)) p.Add($"{b.Id}: unknown inventor {b.Inventor}");
            foreach (var g in Partners.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate partner id {g.Key}");
            foreach (var g in Scenarios.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate scenario id {g.Key}");
            foreach (var x in Scenarios)
            {
                if (x.Year < Calendar.StartYear || x.EndYear < x.Year) p.Add($"{x.Id}: Year must be 1970 or later and EndYear not before it");
                if (x.TakeOver != null && Rival(x.TakeOver) == null) p.Add($"{x.Id}: unknown rival {x.TakeOver}");
                if (x.TakeOver != null && Rival(x.TakeOver)?.From > x.Year) p.Add($"{x.Id}: {x.TakeOver} isn't in business in {x.Year}");
                foreach (var f in x.Fabs)
                    if (Node(f.NodeId) == null || Location(f.LocationId) == null || Node(f.NodeId).Year > x.Year) p.Add($"{x.Id}: bad fab {f.NodeId} at {f.LocationId}");
                foreach (var c in x.Chips) if (Segment(c.SegmentId) == null) p.Add($"{x.Id}: unknown segment {c.SegmentId}");
                foreach (var id in x.Licenses) if (Isa(id) == null) p.Add($"{x.Id}: unknown instruction set {id}");
                foreach (var g in x.Goals) if (g.Kind == GoalKind.Share && Segment(g.SegmentId) == null) p.Add($"{x.Id}: a share goal needs a segment");
            }
            foreach (var x in Partners)
                if (x.Reach <= 0 || x.Reach > 1 || x.MinMargin < 0 || x.MinMargin >= 1 || x.PriceFactor <= 0) p.Add($"{x.Id}: bad reach, margin or price factor");
            foreach (var g in Isas.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate instruction set id {g.Key}");
            foreach (var x in Isas)
            {
                if (x.OwnerId != null && Rival(x.OwnerId) == null) p.Add($"{x.Id}: unknown owner {x.OwnerId}");
                if (x.Royalty < 0 || x.Royalty >= 1 || x.Fee < 0) p.Add($"{x.Id}: bad fee or royalty");
                if (x.Id.StartsWith(Sim.Isas.OwnPrefix)) p.Add($"{x.Id}: ids starting {Sim.Isas.OwnPrefix} are reserved");
            }
            foreach (var x in Rivals)
            {
                if (x.Isa != null && (Isa(x.Isa) == null || Isa(x.Isa).Platform)) p.Add($"{x.Id}: unknown instruction set {x.Isa}");
                if (x.Platform != null && (Isa(x.Platform) == null || !Isa(x.Platform).Platform)) p.Add($"{x.Id}: unknown platform {x.Platform}");
            }
            foreach (var x in Segments) if (x.SoftwareWeight < 0 || x.SoftwareWeight > 1) p.Add($"{x.Id}: SoftwareWeight must be 0-1");
            foreach (var g in Policies.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate policy id {g.Key}");
            foreach (var x in Policies)
            {
                if (x.Year < Calendar.StartYear || x.Month < 1 || x.Month > 12 || x.EndYear < x.Year) p.Add($"{x.Id}: bad dates");
                foreach (var id in x.Locations) if (Location(id) == null) p.Add($"{x.Id}: unknown location {id}");
                foreach (var id in x.Segments) if (Segment(id) == null) p.Add($"{x.Id}: unknown segment {id}");
                if (x.Rate < 0 || x.Rate > 1) p.Add($"{x.Id}: Rate must be 0-1");
                if ((x.Kind == PolicyKind.ExportControl || x.Kind == PolicyKind.ToolControl) && x.MaxNm <= 0) p.Add($"{x.Id}: a control needs MaxNm");
            }
            foreach (var g in Tools.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate tool maker id {g.Key}");
            foreach (var x in Tools)
                if (!Curves.Valid(x.Supply) || x.MaxNm <= 0 || x.WafersPerTool <= 0 || x.OthersShare < 0 || x.OthersShare >= 1) p.Add($"{x.Id}: bad supply, MaxNm, wafers per tool or share");
            foreach (var g in Events.GroupBy(x => x.Id).Where(g => g.Count() > 1)) p.Add($"Duplicate event id {g.Key}");
            foreach (var e in Events)
            {
                if (string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Name)) p.Add("An event needs an Id and a Name");
                if (!e.Scripted && e.Chance <= 0) p.Add($"{e.Id}: a random event needs a Chance");
                if (e.Scripted && (e.Month < 1 || e.Month > 12)) p.Add($"{e.Id}: Month must be 1-12");
                if (e.Factor <= 0) p.Add($"{e.Id}: Factor must be positive");
                if (e.MaxWeeks < e.MinWeeks || e.MaxShare < e.MinShare) p.Add($"{e.Id}: Min values must not exceed Max values");
                foreach (var id in e.Segments) if (Segment(id) == null) p.Add($"{e.Id}: unknown segment {id}");
            }
            return p;
        }
    }
}
