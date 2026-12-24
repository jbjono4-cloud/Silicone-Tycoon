using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SiliconeTycoon.Sim
{
    /// <summary>
    /// Standard cells are the default. Fast cells switch quicker (shorter critical path) but are bigger and burn more
    /// power; dense cells are small and frugal but slow.
    /// </summary>
    public enum CellLibrary { Standard, Fast, Dense }

    /// <summary>
    /// What sits on top of the package: nothing, a clip-on heatsink (from 1975), a heatsink with a fan (from 1989), a
    /// heat-pipe tower (from 2003) or a liquid loop (from 2012).
    /// </summary>
    public enum ChipCooling { None, Heatsink, Fan, Tower, Liquid }

    /// <summary>A block placed on the die. Positions and sizes are in mm; W and H are worked out for the design's node.</summary>
    public class PlacedBlock
    {
        public string Id;
        public string BlockId;
        public double X;
        public double Y;
        /// <summary>Width over height, 0.25 to 4. The block keeps its area; the player chooses its shape.</summary>
        public double Aspect = 1;
        public double W;
        public double H;
        /// <summary>Cores: pipeline stages (1 = none). More stages clock higher but do less per clock and cost transistors.</summary>
        public int Pipeline = 1;
        /// <summary>RAM and ROM: size multiple. Memory interfaces: width multiple (more bandwidth and pins).</summary>
        public int Scale = 1;
        public CellLibrary Cells;

        public bool Contains(double x, double y) => x >= X && x < X + W && y >= Y && y < Y + H;
        public PlacedBlock Clone() => (PlacedBlock)MemberwiseClone();
    }

    /// <summary>One row of a bin table. A die goes into the first bin whose requirements it meets.</summary>
    public class BinDef
    {
        public string Name;
        public int MinCores;
        public int MinGraphics;
        public double MinClockMHz;
        /// <summary>Features a die must still have (after defects switch blocks off); null = everything the chip has.</summary>
        public List<string> Features;

        public BinDef Clone()
        {
            var b = (BinDef)MemberwiseClone();
            b.Features = Features?.ToList();
            return b;
        }
    }

    public class DesignNote
    {
        /// <summary>0 info, 1 warning, 2 error (design can't proceed).</summary>
        public int Severity;
        public string Text;
    }

    /// <summary>Everything worked out from a floorplan.</summary>
    public class DesignStats
    {
        public bool Valid;
        public List<DesignNote> Notes = new List<DesignNote>();

        public double Transistors;
        public double LogicTransistors;
        public double SramTransistors;
        public double BlockAreaMm2;
        public double DieAreaMm2;
        public double Utilisation;

        public int Cores;
        public int GraphicsUnits;
        public int RamBytes;
        public int RomBytes;
        /// <summary>DRAM capacity in Kbit.</summary>
        public double DramKbits;
        public int PadsSupplied;
        public int PinsNeeded;

        /// <summary>Clock a typical die reaches.</summary>
        public double MaxClockMHz;
        /// <summary>Rated clock the chip is sold at.</summary>
        public double ClockMHz;
        /// <summary>Longest wire from a core (or other busy link) to what it talks to, weighted by how much that link matters.</summary>
        public double LongestWireMm;
        public string LongestWire;
        /// <summary>Whole package: this die plus any companion dies.</summary>
        public double PowerW;
        /// <summary>This die alone.</summary>
        public double DiePowerW;
        /// <summary>The die's switching power (grows with clock) and leakage (grows with temperature, not clock).</summary>
        public double DynamicW, LeakageW;
        /// <summary>This die's own core throughput (Σ IPC) and graphics rate per MHz: what it lends a host die as a chiplet.</summary>
        public double IpcSum, GraphicsRaw;
        /// <summary>Linked chiplets in the package, and the IPC and graphics they add (scaled by their clock and the link).</summary>
        public int ChipletDies;
        public double ChipletIpc, ChipletGraphics;
        /// <summary>Leakage got hotter and hotter without settling: the die can't run like this.</summary>
        public bool ThermalRunaway;
        /// <summary>Most the package (with its cooling) can shed, and the junction temperature at the rated clock.</summary>
        public double PowerLimitW;
        public double JunctionC;
        /// <summary>Power and ground pins the current needs, and the external bus clock (below the core clock when the package limits it).</summary>
        public int SupplyPins;
        public double BusMHz;
        /// <summary>Area the dies take in the package (side by side, or the biggest when stacked).</summary>
        public double FootprintMm2;
        /// <summary>Hottest spot on the die, W/mm², counting heat from neighbouring blocks.</summary>
        public double PeakHeat;
        public double HeatLimit;
        /// <summary>Highest clock before the hottest spot overheats in this package.</summary>
        public double ThermalClockMHz;
        /// <summary>Clock lost to routing congestion when blocks are packed tight (0 = none).</summary>
        public double CongestionLoss;
        /// <summary>Die perimeter the I/O pads need.</summary>
        public double PadPerimeterMm;
        public int PackagePins;
        public List<string> Features = new List<string>();
        /// <summary>Total compute boost from blocks like FPUs and multipliers, and the part each harvestable feature adds.</summary>
        public double ComputeBoost;
        public Dictionary<string, double> FeatureComputeBoost = new Dictionary<string, double>();
        /// <summary>Per block (by placed id): its heat in W/mm² at the rated clock.</summary>
        public Dictionary<string, double> BlockHeat = new Dictionary<string, double>();

        public double Compute;
        public double Graphics;
        public double Control;

        public int DiesPerWafer;
        public double YieldEstimate;
        public double CostPerGoodDie;

        public double EngineerMonths;
        public double MaskCost;
        public double DesignHouseFee;

        public void Add(int severity, string text) => Notes.Add(new DesignNote { Severity = severity, Text = text });
        [JsonIgnore] public string FirstError => Notes.FirstOrDefault(n => n.Severity >= 2)?.Text;
        [JsonIgnore] public IEnumerable<string> Errors => Notes.Where(n => n.Severity >= 2).Select(n => n.Text);
        [JsonIgnore] public IEnumerable<string> Warnings => Notes.Where(n => n.Severity == 1).Select(n => n.Text);
    }

    public enum DesignStage { Draft, Designing, Silicon, Validated, Released, Cancelled }

    /// <summary>A chip: a floorplan of blocks on one process node, plus its bin table and development state.</summary>
    public class ChipDesign
    {
        public string Id;
        public string Name;
        public string NodeId;
        public string PackageId;
        public double DieW = 4;
        public double DieH = 4;
        public List<PlacedBlock> Blocks = new List<PlacedBlock>();
        /// <summary>Rated clock. 0 = 90% of what a typical die reaches.</summary>
        public double TargetClockMHz;
        /// <summary>Share of engineering time spent on verification, 0.1 to 0.6. More finds bugs before tape-out.</summary>
        public double Verification = 0.3;
        /// <summary>Extra engineering spent on timing closure, 0 to 0.3: raises the clock a typical die reaches, but the project takes longer.</summary>
        public double TimingEffort;
        /// <summary>Layout done by an outside design house: faster, but costs a fee and gives a slightly slower chip.</summary>
        public bool UseDesignHouse;
        public List<BinDef> Bins = new List<BinDef>();
        /// <summary>Cooling shipped on the chip: more power and heat the package can take, at a price per chip.</summary>
        public ChipCooling Cooling;
        /// <summary>Header switches that cut idle logic off from the supply (from 2008): much less leakage, a little more design work.</summary>
        public bool PowerGating;
        /// <summary>The instruction set the chip's cores run, and the GPU compute platform its shaders run (null: the company's own).</summary>
        public string Isa;
        public string Platform;
        /// <summary>
        /// Multi-chip and stacked packages: your other released chips assembled into the same package (a cache die beside a
        /// processor, a second memory die on top of the first). Each finished chip uses one of each from stock.
        /// </summary>
        public List<string> Companions = new List<string>();
        /// <summary>A court has stopped sales of this chip until you license the patent this holder won on.</summary>
        public string EnjoinedBy;

        public DesignStage Stage = DesignStage.Draft;
        public string TeamId;
        public int WeeksLeft;
        public int StartedTick = -1;
        public int ReleasedTick = -1;
        /// <summary>0 = first silicon (A0), 1 = A1 and so on.</summary>
        public int Stepping;
        /// <summary>Hidden: bugs in the silicon nobody has found yet.</summary>
        public int HiddenBugs;
        /// <summary>Bugs found in validation and not yet fixed.</summary>
        public int FoundBugs;
        /// <summary>Found bugs bad enough that the chip can't ship.</summary>
        public int Showstoppers;
        /// <summary>Bugs that shipped unknown (errata waiting to be discovered by customers).</summary>
        public int EscapedBugs;
        public double MaskSpend;
        /// <summary>Reserved for customer-specific chips (foundry and custom work, later): such chips can't be sold to others.</summary>
        public string CustomFor;

        public DesignStats Stats;

        [JsonIgnore] public string SteppingName => "A" + Stepping;
        [JsonIgnore] public double DieAreaMm2 => DieW * DieH;

        public ChipDesign Clone()
        {
            var c = (ChipDesign)MemberwiseClone();
            c.Blocks = Blocks.Select(b => b.Clone()).ToList();
            c.Bins = Bins.Select(b => b.Clone()).ToList();
            c.Companions = new List<string>(Companions ?? new List<string>());
            return c;
        }
    }
}
