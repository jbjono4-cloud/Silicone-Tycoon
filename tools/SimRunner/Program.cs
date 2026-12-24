using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SiliconeTycoon.Sim;

namespace SiliconeTycoon.SimRunner
{
    /// <summary>
    /// Headless balance runner: plays whole games without Godot, with a scripted company in the player's seat (or none),
    /// and writes what happened and a list of balance findings to a folder.
    ///
    ///   dotnet run -c Release --project tools/SimRunner -- [options]
    ///
    ///   --start=1970        first year (later starts begin with rivals' chips on sale)
    ///   --end=2026          year to stop at (or --years=N)
    ///   --seeds=1,2,3       one game per seed, run side by side
    ///   --events=1          world events: 0 none, 0.5 calm, 1 normal, 1.5 turbulent
    ///   --type=integrated   the scripted company: integrated, fabless or foundry
    ///   --idle              no scripted company: the rivals' world on its own
    ///   --difficulty=normal easy, normal, hard or brutal
    ///   --scenario=id       start from a scenario in data/scenarios.json
    ///   --parallel=N        games at once (default: half the cores)
    ///   --out=runs/headless where to write (each seed in its own folder, summary.txt on top)
    ///   --data=folder       game data (default: the copy next to the program)
    ///
    /// It runs at low priority so the game stays smooth while you playtest. Exit code 0 when every game ran to the end
    /// with nothing marked BROKEN, 1 when a finding is marked BROKEN, 2 when a game threw an exception.
    /// </summary>
    static class Program
    {
        sealed class Options
        {
            public int Start = 1970, End = 2026;
            public List<ulong> Seeds = new List<ulong> { 1, 2, 3 };
            public double Events = 1;
            public StartType Type = StartType.Integrated;
            public bool Idle;
            public Difficulty Difficulty = Difficulty.Normal;
            public string Scenario;
            public int Parallel = Math.Max(1, Environment.ProcessorCount / 2);
            public string Out = Path.Combine("runs", "headless");
            public string Data = Path.Combine(AppContext.BaseDirectory, "data");
        }

        sealed class Result
        {
            public ulong Seed;
            public string Folder;
            public List<Finding> Findings = new List<Finding>();
            public string Exception;
            public string End;
            public double Seconds, SecondsPerYear;
            public int YearsRun;
            public string Table;
        }

        static int Main(string[] args)
        {
            Options o;
            try { o = Parse(args); }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 2; }

            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* not allowed here: run at normal priority */ }

            var d = GameData.FromFolder(o.Data);
            Directory.CreateDirectory(o.Out);
            Console.WriteLine($"Silicone Tycoon headless run: {o.Start}–{o.End}, seeds {string.Join(",", o.Seeds)}, events {o.Events}, " +
                              $"{(o.Idle ? "no company" : o.Scenario != null ? "scenario " + o.Scenario : o.Type + " company")}, {o.Parallel} at once → {Path.GetFullPath(o.Out)}");

            var results = new Result[o.Seeds.Count];
            var lockObj = new object();
            Parallel.For(0, o.Seeds.Count, new ParallelOptions { MaxDegreeOfParallelism = o.Parallel }, i =>
            {
                results[i] = Run(d, o, o.Seeds[i], line => { lock (lockObj) Console.WriteLine(line); });
            });

            string summary = Summary(o, results);
            File.WriteAllText(Path.Combine(o.Out, "summary.txt"), summary);
            Console.WriteLine();
            Console.WriteLine(summary);
            return results.Any(r => r.Exception != null) ? 2 : results.Any(r => r.Findings.Any(f => f.Severity >= 2)) ? 1 : 0;
        }

        static Options Parse(string[] args)
        {
            var o = new Options();
            foreach (var raw in args)
            {
                var a = raw.TrimStart('-');
                int eq = a.IndexOf('=');
                string key = (eq < 0 ? a : a[..eq]).ToLowerInvariant(), val = eq < 0 ? "" : a[(eq + 1)..];
                switch (key)
                {
                    case "start": o.Start = int.Parse(val); break;
                    case "end": o.End = int.Parse(val); break;
                    case "years": o.End = o.Start + int.Parse(val); break;
                    case "seeds": o.Seeds = val.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => ulong.Parse(x.Trim())).ToList(); break;
                    case "seed": o.Seeds = new List<ulong> { ulong.Parse(val) }; break;
                    case "events": o.Events = double.Parse(val, CultureInfo.InvariantCulture); break;
                    case "type": o.Type = Enum.Parse<StartType>(val, ignoreCase: true); break;
                    case "idle": o.Idle = true; break;
                    case "difficulty": o.Difficulty = Enum.Parse<Difficulty>(val, ignoreCase: true); break;
                    case "scenario": o.Scenario = val; break;
                    case "parallel": o.Parallel = Math.Max(1, int.Parse(val)); break;
                    case "out": o.Out = val; break;
                    case "data": o.Data = val; break;
                    case "help": case "h": case "?": throw new ArgumentException("See the comment at the top of tools/SimRunner/Program.cs for the options.");
                    default: throw new ArgumentException($"Unknown option '{raw}'. Try --start=1970 --end=2026 --seeds=1,2,3.");
                }
            }
            if (o.End <= o.Start) throw new ArgumentException("--end must be after --start.");
            return o;
        }

        static Result Run(GameData d, Options o, ulong seed, Action<string> print)
        {
            var res = new Result { Seed = seed, Folder = Path.Combine(o.Out, $"seed{seed}") };
            var clock = Stopwatch.StartNew();
            Directory.CreateDirectory(res.Folder);
            var log = new StreamWriter(Path.Combine(res.Folder, "log.txt"));
            GameState s = null;
            Recorder rec = null;
            var table = new StringBuilder();
            try
            {
                if (o.Scenario != null)
                {
                    var sc = d.Scenarios.FirstOrDefault(x => x.Id == o.Scenario) ?? throw new ArgumentException($"No scenario '{o.Scenario}'.");
                    s = Scenarios.Start(d, sc, "Runner Semiconductor", seed, o.Events, o.Difficulty);
                }
                else
                    s = Simulation.NewGame(d, new NewGameOptions
                    {
                        CompanyName = "Runner Semiconductor", Seed = seed, StartYear = o.Start, EventRate = o.Events, StartType = o.Type,
                        StartingCash = 6_000_000, StartingEngineers = 8, SeedWorld = o.Start > Calendar.StartYear, Difficulty = o.Difficulty,
                    });
                var company = o.Idle ? null : new Company(d, s, line => log.WriteLine(line));
                rec = new Recorder(d, s, company, res.Folder);
                int endTick = Calendar.TickOf(o.End);
                int startYear = s.Year;
                table.AppendLine($"{"Year",-6} {"Cash",9} {"Debt",8} {"Revenue",9} {"Profit",9} {"Rep",4}  Biggest rivals (yearly revenue)");
                while (s.Tick < endTick && !s.GameOver)
                {
                    Simulation.Advance(d, s);
                    company?.Week();
                    rec.Week();
                    if (Calendar.WeekInMonth(s.Tick) == 0) rec.Month();
                    if (Calendar.WeekInMonth(s.Tick) == 0 && Calendar.MonthInYear(s.Tick) == 0)
                    {
                        var year = s.Ledger.Months.Skip(Math.Max(0, s.Ledger.Months.Count - 12)).ToList();
                        string rivals = string.Join(", ", s.Rivals.OrderByDescending(r => r.LastMonthRevenue).Take(4).Select(r => $"{r.Name.Split(' ')[0]} {Format.Big(r.LastMonthRevenue * 12)}"));
                        string line = $"{s.Year - 1,-6} {Format.Big(s.Cash),9} {Format.Big(s.Ledger.Debt),8} {Format.Big(year.Sum(m => m.Revenue)),9} {Format.Big(year.Sum(m => m.Profit)),9} {s.Rep * 100,4:0}  {rivals}";
                        table.AppendLine(line);
                        print($"seed {seed}: {line}   ({clock.Elapsed.TotalMinutes:0.0} min)");
                    }
                }
                res.YearsRun = s.Year - startYear;
                var score = s.Legacy.Final ?? Legacy.Score(d, s);
                res.End = (s.GameOver ? s.EndText : $"Reached {Calendar.DateLabel(s.Tick)} with {Format.Big(s.Cash)} cash, {Format.Big(s.Ledger.Debt)} debt, reputation {s.Rep * 100:0}.")
                          + $" Legacy {score.Total:N0} ({score.Title}).";
                if (s.GameOver && !o.Idle)
                    rec.Findings.Add(new Finding { Severity = 0, Where = "scripted company", Text = $"{Calendar.DateLabel(s.Tick)}: the game ended ({s.EndText}). The script is simple, so this is a hint, not proof." });
            }
            catch (Exception e)
            {
                res.Exception = $"{(s == null ? "starting the game" : Calendar.DateLabel(s.Tick))}: {e}";
                print($"seed {seed}: EXCEPTION {e.GetType().Name}: {e.Message}");
            }
            finally
            {
                clock.Stop();
                res.Seconds = clock.Elapsed.TotalSeconds;
                res.SecondsPerYear = res.Seconds / Math.Max(1, res.YearsRun);
                if (rec != null)
                {
                    rec.Finish(res.SecondsPerYear);
                    res.Findings.AddRange(rec.Findings);
                    rec.Dispose();
                }
                if (s != null) WriteState(d, s, Path.Combine(res.Folder, "final.txt"));
                res.Table = table.ToString();
                File.WriteAllText(Path.Combine(res.Folder, "years.txt"), res.Table);
                log.Dispose();
            }
            return res;
        }

        static void WriteState(GameData d, GameState s, string path)
        {
            var b = new StringBuilder();
            b.AppendLine("Our chips:");
            foreach (var c in s.Designs.Where(c => c.Stats != null))
            {
                var st = c.Stats;
                b.AppendLine($"  {c.Name,-7} {d.Node(c.NodeId)?.Name,-26} {c.Stage,-10} {st.Transistors,16:N0} tr {c.DieAreaMm2,7:0.0} mm² {st.ClockMHz,8:0.0} MHz {st.PowerW,7:0.00} W  {d.Package(c.PackageId)?.Name}");
            }
            b.AppendLine();
            b.AppendLine("Rivals:");
            foreach (var r in s.Rivals)
            {
                string node = Rivals.BestNode(d, r)?.Name ?? "?";
                string chips = string.Join(", ", r.Products.Select(p => $"{p.Design.Name} ({p.SegmentId}, {d.Node(p.Design.NodeId)?.Name})"));
                b.AppendLine($"  {r.Name}: {node}, capacity {r.Capacity:N0}/month, lifetime revenue {Format.Big(r.TotalRevenue)}. Selling: {chips}");
            }
            b.AppendLine();
            b.AppendLine(s.GameOver ? s.EndText : $"Finished at {Calendar.DateLabel(s.Tick)}.");
            File.WriteAllText(path, b.ToString());
        }

        static string Summary(Options o, Result[] results)
        {
            var b = new StringBuilder();
            b.AppendLine($"Headless run {DateTime.Now:yyyy-MM-dd HH:mm}: {o.Start}–{o.End}, events {o.Events}, " +
                         $"{(o.Idle ? "no company" : o.Scenario != null ? "scenario " + o.Scenario : o.Type + " company")}");
            b.AppendLine();
            foreach (var r in results)
            {
                b.AppendLine($"Seed {r.Seed}: {(r.Exception != null ? "EXCEPTION" : r.End)}  ({r.Seconds / 60:0.0} min, {r.SecondsPerYear:0.0} s a game year)");
                if (r.Exception != null) b.AppendLine("  " + r.Exception.Replace("\n", "\n  "));
            }

            // findings that turn up in more than one game matter most: group them by place and kind
            b.AppendLine();
            var all = results.SelectMany(r => r.Findings.Select(f => (r.Seed, f))).ToList();
            if (all.Count == 0) b.AppendLine("No balance findings.");
            else
            {
                b.AppendLine("Findings (most severe and most widespread first):");
                foreach (var g in all.GroupBy(x => (x.f.Where, Kind: x.f.Text.Substring(x.f.Text.IndexOf(':') + 1).Trim()))
                                     .OrderByDescending(g => g.Max(x => x.f.Severity)).ThenByDescending(g => g.Count()))
                {
                    var first = g.First().f;
                    string seeds = string.Join(",", g.Select(x => x.Seed).Distinct());
                    string when = string.Join("; ", g.Select(x => x.f.Text.Substring(0, Math.Max(0, x.f.Text.IndexOf(':')))).Where(x => x.Length > 0).Distinct().Take(4));
                    b.AppendLine($"  [{(first.Severity >= 2 ? "BROKEN" : first.Severity == 1 ? "CHECK" : "note")}] {first.Where}: {g.Key.Kind}  (seeds {seeds}{(when.Length > 0 ? "; " + when : "")})");
                }
            }

            b.AppendLine();
            b.AppendLine("Year by year, first seed:");
            b.Append(results.FirstOrDefault()?.Table ?? "");
            b.AppendLine();
            b.AppendLine("Each seed's folder has markets.csv, company.csv and rivals.csv (one row a month), news.txt, log.txt (the script's failed actions) and final.txt.");
            return b.ToString();
        }
    }
}
