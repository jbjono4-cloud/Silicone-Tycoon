using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SiliconeTycoon.Sim
{
    public class NewsItem
    {
        public int Tick;
        public string Text;
        /// <summary>0 info, 1 good, 2 warning, 3 bad.</summary>
        public int Severity;
        /// <summary>What happened, for the UI to react to (see <see cref="NewsKinds"/>). Null for general news.</summary>
        public string Kind;
    }

    /// <summary>News types the UI can react to, such as pausing the game.</summary>
    public static class NewsKinds
    {
        /// <summary>A customer opened a request for quotes.</summary>
        public const string Rfq = "rfq";
        /// <summary>A chip's silicon came back from validation and needs a decision (release or step).</summary>
        public const string Validated = "validated";
        /// <summary>A process node became ready.</summary>
        public const string NodeReady = "node";
        /// <summary>A world event happened.</summary>
        public const string Event = "event";
        /// <summary>An event needs the player's decision.</summary>
        public const string Decision = "decision";
        /// <summary>Foundry work: a client wants wafers or a custom chip.</summary>
        public const string FoundryWork = "foundry";
        /// <summary>A scenario's briefing or result.</summary>
        public const string Scenario = "scenario";
    }

    /// <summary>Everything that changes during a game. Saved and loaded whole as JSON.</summary>
    public class GameState
    {
        public int SaveVersion = SaveGame.Version;
        public string CompanyName = "Your Company";
        public string ScenarioId = "campaign";
        /// <summary>The scenario being played (null for the campaign or a free takeover), and "won" or "lost" once judged.</summary>
        public ScenarioDef Scenario;
        public string ScenarioResult;
        /// <summary>Rivals that are gone for good (taken over).</summary>
        public List<string> RemovedRivals = new List<string>();

        /// <summary>Patents on blocks (see <see cref="Sim.Patents"/>), your licenses, and each of your chips' revenue this month and to date.</summary>
        public List<Patent> Patents = new List<Patent>();

        /// <summary>Your shares, your stakes in rivals and the stock market's mood (see <see cref="Stocks"/>).</summary>
        public CompanyEquity Equity = new CompanyEquity();
        public List<Holding> Holdings = new List<Holding>();
        public double MarketMood = 1;
        public List<PatentLicense> Licenses = new List<PatentLicense>();
        /// <summary>Software ecosystems (see <see cref="Isas"/>): installed base by "segment|software", your instruction-set licenses, the instruction sets you own, what you charge others for yours, and rivals that use yours.</summary>
        public Dictionary<string, double> Software = new Dictionary<string, double>();
        public List<IsaLicense> IsaLicenses = new List<IsaLicense>();
        public List<string> OwnedIsas = new List<string>();
        public double OwnIsaRoyalty;
        public Dictionary<string, string> RivalIsa = new Dictionary<string, string>();
        public double IsaIncomeThisMonth, IsaIncomeLastMonth;
        /// <summary>Policies already announced, and scarce tools allocated to you but not yet installed (see <see cref="Policies"/>).</summary>
        public List<string> PoliciesAnnounced = new List<string>();
        public Dictionary<string, double> ToolCredit = new Dictionary<string, double>();
        public Dictionary<string, double> ChipRevenue = new Dictionary<string, double>();
        public Dictionary<string, double> ChipRevenueTotal = new Dictionary<string, double>();
        public int Tick;
        public int StartTick;
        public ulong Seed;
        public Rng Rng;
        public int NextId = 1;

        /// <summary>Reputation from -1 (notorious) through 0 (unknown newcomer) to 1 (industry legend). Shown as -100 to 100.</summary>
        public double Rep;

        public Ledger Ledger = new Ledger();
        public int OverdrawnMonths;
        public bool GameOver;
        /// <summary>How hard the world is, whether this is a sandbox (no going under, no score), the final year (0: none), whether it has been reached, and the legacy kept for the score.</summary>
        public Difficulty Difficulty = Difficulty.Normal;
        public bool Sandbox;
        public int EndYear;
        public bool Finished;
        public LegacyStats Legacy = new LegacyStats();
        /// <summary>The guided start: on or off, and the next step.</summary>
        public bool Tutorial;
        public int TutorialStep;
        public string EndText;

        public List<string> NodesReady = new List<string>();
        public List<NodeProgram> NodePrograms = new List<NodeProgram>();
        public List<Fab> Fabs = new List<Fab>();
        /// <summary>Best process learning (months) any of your fabs has reached on each node. Carries over to new fabs and research.</summary>
        public Dictionary<string, double> NodeExperience = new Dictionary<string, double>();
        public List<ChipDesign> Designs = new List<ChipDesign>();
        public List<DesignTeam> DesignTeams = new List<DesignTeam>();

        public List<StockItem> Inventory = new List<StockItem>();
        /// <summary>Tested dies of multi-chip products waiting for their companion dies before they can be packaged.</summary>
        public List<StockItem> DieBank = new List<StockItem>();
        public List<Listing> Listings = new List<Listing>();
        public List<Rfq> Rfqs = new List<Rfq>();
        public List<Contract> Contracts = new List<Contract>();
        public List<CustomerState> Customers = new List<CustomerState>();
        public List<RivalState> Rivals = new List<RivalState>();
        public List<MarketRecord> MarketHistory = new List<MarketRecord>();
        public List<NewsItem> News = new List<NewsItem>();

        /// <summary>How often random events happen (0 = never, 1 = normal). Scripted history happens whenever it's above 0.</summary>
        public double EventRate = 1;
        public StartType StartType = StartType.Integrated;
        public List<ActiveEffect> Effects = new List<ActiveEffect>();
        public List<Decision> Decisions = new List<Decision>();
        /// <summary>Scripted events that have happened (or were history before the game began).</summary>
        public List<string> FiredEvents = new List<string>();

        public List<FoundryState> Foundries = new List<FoundryState>();
        public List<ClientState> Clients = new List<ClientState>();
        public List<WaferRfq> WaferRfqs = new List<WaferRfq>();
        public List<WaferContract> WaferContracts = new List<WaferContract>();
        public List<AsicDeal> AsicDeals = new List<AsicDeal>();

        /// <summary>Divisions spun off as companies of their own (see <see cref="Sim.Subsidiaries"/>).</summary>
        public List<Subsidiary> Subsidiaries = new List<Subsidiary>();

        /// <summary>Graphics cards of your design, their price list and board partner deals (see <see cref="Sim.Cards"/>).</summary>
        public List<CardDesign> Cards = new List<CardDesign>();
        public List<CardListing> CardListings = new List<CardListing>();
        public List<PartnerDeal> PartnerDeals = new List<PartnerDeal>();

        [JsonIgnore] public double Cash => Ledger.Cash;
        [JsonIgnore] public int Year => Calendar.YearOf(Tick);
        [JsonIgnore] public double YearF => Calendar.YearF(Tick);
        [JsonIgnore] public int MonthIndex => Calendar.MonthIndex(Tick);
        [JsonIgnore] public double Inflation => Calendar.Inflation(YearF);

        /// <summary>How reputation affects buyers and lenders: 0.25 at -100, 0.65 for a newcomer, 1.25 for a legend. (From Console Tycoon.)</summary>
        [JsonIgnore] public double RepFactor => RepFactorOf(Rep);

        public static double RepFactorOf(double rep) => rep >= 0 ? 0.65 + 0.6 * rep : 0.65 + 0.4 * rep;

        public static string RepWord(double rep) => rep >= 0.75 ? "industry legend" : rep >= 0.45 ? "well respected" : rep >= 0.15 ? "known in the trade" : rep > -0.15 ? "newcomer" : rep > -0.5 ? "distrusted" : "notorious";

        public string NewId(string prefix) => prefix + (NextId++);
        public bool NodeReady(string nodeId) => NodesReady.Contains(nodeId);
        public ChipDesign Design(string id) => id == null ? null : Designs.FirstOrDefault(c => c.Id == id);

        public void Log(string text, int severity = 0, string kind = null)
        {
            News.Add(new NewsItem { Tick = Tick, Text = text, Severity = severity, Kind = kind });
            if (News.Count > 500) News.RemoveAt(0);
        }
    }
}
