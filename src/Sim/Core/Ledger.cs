using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SiliconeTycoon.Sim
{
    /// <summary>Account names used in the monthly income statement.</summary>
    public static class Accounts
    {
        public const string Sales = "Chip sales";
        public const string FoundryRevenue = "Foundry revenue";
        public const string Materials = "Wafer materials";
        public const string FabRunning = "Fab running costs";
        public const string FabEngineering = "Fab engineering";
        public const string Depreciation = "Depreciation";
        public const string ProcessResearch = "Process research";
        public const string Interest = "Interest";
        public const string Overhead = "Head office";
        public const string DesignStaff = "Design engineers";
        public const string MaskSets = "Mask sets";
        public const string DesignHouse = "Design house fees";
        public const string Penalties = "Contract penalties";
        public const string FabClosure = "Fab closures";
        public const string Retooling = "Retooling write-offs";
        public const string BrokerSales = "Surplus sold to brokers";
        public const string Warehousing = "Warehousing";
        public const string FabDamage = "Disaster repairs";
        public const string Recalls = "Recalls";
        public const string FoundryWafers = "Wafers bought from foundries";
        public const string UnusedWafers = "Unused foundry wafers";
        public const string SupplyPenalty = "Supply agreement penalties";
        public const string Nre = "Custom chip engineering fees";
        public const string FabSale = "Gain or loss on fab sales";
        public const string SpinOff = "Gain or loss on spin-offs";
        public const string Dividends = "Dividends from subsidiaries";
        public const string CardParts = "Graphics card parts";
        public const string Royalties = "Patent royalties";
        public const string Legal = "Legal costs and damages";
        public const string Investments = "Gain or loss on investments";
        public const string IsaLicenses = "Instruction set licenses";
        public const string Software = "Software and developer support";
        /// <summary>Your own chips used by another division (memory on your graphics cards): income for one, cost for the other, nothing for the company.</summary>
        public const string Transfers = "Internal transfers";
    }

    public class Loan
    {
        public string Id;
        public double Principal;
        public double AnnualRate;
        public int TakenTick;
    }

    /// <summary>One closed month: income statement lines plus cash position.</summary>
    public class MonthReport
    {
        public int Month;
        public Dictionary<string, double> Lines = new Dictionary<string, double>();
        public double Revenue;
        public double Costs;
        public double Profit;
        public double Capex;
        public double Cash;
        public double Debt;
        /// <summary>The same lines split by division (see <see cref="Divisions"/>). Null in older saves.</summary>
        public Dictionary<string, Dictionary<string, double>> Divisions;
    }

    /// <summary>
    /// Cash and the books. Income and running costs hit both cash and profit (<see cref="Book"/>), depreciation hits
    /// profit only (<see cref="Accrue"/>), and capital spending hits cash only (<see cref="Invest"/>).
    /// </summary>
    public class Ledger
    {
        public double Cash;
        public List<Loan> Loans = new List<Loan>();
        public Dictionary<string, double> Current = new Dictionary<string, double>();
        /// <summary>This month's lines by division.</summary>
        public Dictionary<string, Dictionary<string, double>> CurrentByDivision = new Dictionary<string, Dictionary<string, double>>();
        public double CurrentCapex;
        public List<MonthReport> Months = new List<MonthReport>();

        public const int MaxMonthsKept = 720;

        [JsonIgnore] public double Debt => Loans.Sum(l => l.Principal);

        /// <summary>Income (positive) or expense (negative) that moves cash and counts toward profit.</summary>
        public void Book(string account, double amount) => Book(account, amount, null);

        /// <summary>The same, charged to a division (null = corporate).</summary>
        public void Book(string account, double amount, string division)
        {
            Cash += amount;
            Add(account, amount, division);
        }

        /// <summary>A non-cash expense, such as depreciation. Pass a negative amount.</summary>
        public void Accrue(string account, double amount) => Add(account, amount, null);

        public void Accrue(string account, double amount, string division) => Add(account, amount, division);

        /// <summary>Capital spending: cash goes out, but profit is charged later through depreciation.</summary>
        public void Invest(double amount)
        {
            Cash -= amount;
            CurrentCapex += amount;
        }

        void Add(string account, double amount, string division)
        {
            Current.TryGetValue(account, out var v);
            Current[account] = v + amount;
            string div = division ?? Sim.Divisions.Corporate;
            if (!CurrentByDivision.TryGetValue(div, out var lines)) CurrentByDivision[div] = lines = new Dictionary<string, double>();
            lines.TryGetValue(account, out var w);
            lines[account] = w + amount;
        }

        /// <summary>This month's revenue so far in one division.</summary>
        public double DivisionRevenue(string division) =>
            CurrentByDivision.TryGetValue(division, out var lines) ? lines.Values.Where(v => v > 0).Sum() : 0;

        public MonthReport Close(int month)
        {
            var r = new MonthReport
            {
                Month = month,
                Lines = new Dictionary<string, double>(Current),
                Revenue = Current.Values.Where(v => v > 0).Sum(),
                Costs = -Current.Values.Where(v => v < 0).Sum(),
                Profit = Current.Values.Sum(),
                Capex = CurrentCapex,
                Cash = Cash,
                Debt = Debt,
                Divisions = CurrentByDivision.ToDictionary(kv => kv.Key, kv => new Dictionary<string, double>(kv.Value)),
            };
            Months.Add(r);
            if (Months.Count > MaxMonthsKept) Months.RemoveAt(0);
            Current.Clear();
            CurrentByDivision.Clear();
            CurrentCapex = 0;
            return r;
        }

        [JsonIgnore] public MonthReport LastMonth => Months.Count > 0 ? Months[Months.Count - 1] : null;

        /// <summary>Average monthly revenue over the last <paramref name="n"/> closed months.</summary>
        public double AverageRevenue(int n) => Months.Count == 0 ? 0 : Months.Skip(System.Math.Max(0, Months.Count - n)).Average(m => m.Revenue);
    }
}
