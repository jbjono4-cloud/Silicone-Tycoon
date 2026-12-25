# Silicone Tycoon

A semiconductor industry tycoon, from a small chip company in 1970 to today: design chips at floorplan level, build fabs, win customers and survive the node race. Engineering-only — every system shows its real inputs.

Design doc: <https://claude.ai/artifact/LQmY5vYonfsrpmkjyUby5T> (decisions and slice plan in [docs/DESIGN.md](docs/DESIGN.md)).

## Status: phase 24, endgame, difficulty and tutorial

The game covers 1970–1995. The vertical slice (milestones 1–6) is done, and the work now runs in phases (see **Roadmap** below): foundry and fabless companies, the DRAM line, divisions with their own books and memory spin-offs, the graphics line, the decade to 1995, packaging as a full system, era scenarios and takeovers, patents and licensing, and now the stock market.

- **Calendar**: weekly ticks (4 per month, 48 per year), real time with pause comes with the UI.
- **Deterministic RNG** that saves with the game, so a loaded save continues exactly.
- **Ledger and finance**: cash vs profit (capex, depreciation), monthly books, bank loans, overdraft game over.
- **Process nodes** 10 µm → 1.5 µm with density, clock, wafer size, cost and defect data.
- **Node race**: research programmes with a hidden slip roll; more budget cuts the slip risk; slips keep costing money.
- **Fabs** in real-world locations: quote, subsidies, construction, ramp, wafer starts, lots, running costs, depreciation.
- **Fab expansion**: add capacity to a working fab at the marginal cost of a bigger fab (cheaper per wafer than a new one) in half the node's build time, while it keeps producing.
- **Fab retooling and closure**: re-equip a fab for a newer node at about 55% of a new fab's cost (70% if the wafer size changes) and 60% of the build time, with learning starting again and most old equipment written off; or close a fab, salvaging 15% of its book value.
- **Learning curve**: defect density falls faster with volume and engineering spend.
- **Yield model**: dies per wafer, clustered-defect (negative binomial) yield, Monte Carlo lot sampling.
- **Saves**: whole game state as versioned JSON.
- **Chip design** (milestone 2): blocks from `data/blocks.json` (cores, RAM with spare rows, ROM, memory interfaces, I/O rings, graphics units) placed on a floorplan in mm. Analysis checks overlaps, I/O on the die edge, pins vs pads vs package, die size and power against the package; works out transistors, area, clock (slowest block plus wire delay from each core to its partners), power (Σ activity × transistors × C × V² × f), compute/graphics/control performance, dies per wafer and cost per good die.
- **Design house**: auto-placement that's valid but loose, with a fee and a 5% clock penalty.
- **Binning**: Monte Carlo defects dropped on the floorplan — empty silicon is harmless, spare rows repair RAM, extra cores and graphics units are harvested, anything else kills the die — plus per-die speed spread and a bin table.
- **Market** (milestone 3): three segments (calculators and controllers, home computers, games consoles) with demand, price and performance curves, including the 1983 console crash. Each month's demand splits between design-win contracts, an open distribution market and the rest of the industry.
- **Customers** (11, fictional, in real countries) run requests for quotes each product cycle; bids are scored on performance against need, price against the going rate, reputation, loyalty and delivery risk. Winners get contracts for the customer's share of the segment, with yearly price-downs, penalties for short deliveries and cancellation after three bad months. Short orders are topped up from better bins (down-binning).
- **Open market**: list a chip bin at a price; distributors split demand by performance, price and reputation.
- **Rivals**: Meridian Integrated and Kestrel Devices reach nodes on history's schedule plus their lag and slips, design real chips with the same maths as you, bid on requests, grow capacity and start price wars when their fabs sit idle.
- **Floorplan editor and wafer map** (milestone 5), **events, decisions and history screens** (milestone 6): earthquakes, fires, strikes, contamination, errata, poaching, recessions, the oil crises, price wars and memory price crashes.
- **Foundry and fabless** (phase 8): start as an integrated maker, a fabless designer renting wafers from foundries, or a foundry selling wafers and custom chips (ASICs) to clients; sell fabs to foundries and lease wafers back; switch model later.
- **DRAM** (phase 9): five generations (1K to 256K) as markets of their own that sell on price alone, DRAM cell arrays (3-transistor, 1-transistor, redundant, trench), memory rivals Cascade and Hokuto, shortages and the 1985 price collapse.
- **Divisions and spin-offs** (phase 10): every sale and cost is booked to a division (logic, memory, foundry services, corporate), fab costs split by what each fab makes. Spin memory off as a company of its own: choose the fabs that go and how much you keep, investors pay for the rest (valued on its equipment or ten years' profit). It then competes like a rival but keeps real books (running costs, engineers, research, capital for new capacity, borrowing, dividends) and can go bankrupt. Sell or buy shares in it, set its dividend while you control the board, and keep a five-year promise not to compete in memory.
- **Graphics line** (phase 11): display controller chips for terminals and workstations from 1974 (CRT controllers, then bitmap graphics display controllers), and PC graphics cards from 1981. Design a card around your graphics chip: video memory (how many DRAM chips of which density; each is one data bit, so their number sets the memory bus up to what the chip drives), board length and layers (how many chips it can route), linear or switching power stage, heatsink, 8- or 16-bit slot — with bandwidth, power from the slot, cooling and cost worked out. Sell your own-brand cards (built to order from chip stock, memory and board bought as they sell, or your own DRAM at an internal transfer price) and/or sign board partners who build cards on your chip if your chip price leaves them their margin. A graphics specialist rival, Prism Graphics, and a Graphics division.
- **1985–1995** (phase 12): process nodes on to 1 µm, 0.8, 0.6, 0.5 (3.3 V) and 0.35 µm, with 200 mm wafers from 0.6 µm; pipelined, RISC, cache-integrated, 64-bit and superscalar cores, 16 and 64 KB caches, 32- and 64-bit buses, 2D accelerators and 3D rasterisers; quad flat packs, big PGAs and SOJ memory packages. New markets: PC processors (from 1982) and workstations (from 1984) with their makers as customers; 1M, 4M and 16M DRAM; flash memory from 1988 (its own cells and interface, kept apart from DRAM). Graphics cards grow ×4, ×8 and ×16 video memory chips, VESA and PCI slots and fans. Later entrants: a PC second source, a RISC house and a Korean memory maker. History: the US–Japan chip agreement and DRAM price floor, the pure-play foundry, Black Monday, graphical desktops, the 1990 recession, the Korean DRAM flood, the epoxy fire, the famous division bug, 3D consoles. Arrays (SRAM, DRAM, flash) take a tenth of logic's design effort, and rivals' teams grow with the industry.
- **Packaging** (phase 13): packages by family (DIP, PLCC, QFP, PGA, SOJ, TSOP, BGA, multi-chip and stacked). Thermals: each package sheds its rated power bare in a 45 °C box, up to 1.8× with a heatsink on the chip (from 1975) and 2.75× with a fan (from 1989), with the junction temperature shown. Power delivery: every supply pin carries limited current, so hungry chips need extra power and ground pins and pads. Package leads cap the external bus clock, so fast cores run at a multiple of the bus. Flip chip lets I/O sit anywhere and ends pad-limited dies. Multi-chip modules put a cache die beside a processor (its memory counts, assembly losses and both dies' costs too), stacked packages double a memory part; each chip made uses companion dies from stock, with a die bank for dies waiting on them. The design house weighs cooling against dearer packages.
- **Starts** (phase 14): era scenarios (`data/scenarios.json`): the home computer boom (1978), running the market leader (1980), the memory war (1984), the second source (1985), a pure-play foundry (1987) and graphics accelerators (1990), each with its own company, cash, engineers, fabs and chips, and goals judged at a deadline (yearly revenue, market share, foundry revenue, cash, survival) shown on the Company tab; play on afterwards. Or take over any company in business in a year of your choice: its chips, fabs sized to its output, stock, contracts and customers become yours and it leaves the industry (its wafer service closes). Later starts begin with rivals' chips already on sale.
- **Patents and licensing** (phase 15): the first chip released with a new block files a patent (blocks of 1970 are prior art); key blocks are filed by their historical inventor among the rivals in the block's year. Granted two years after filing, then 17 years of protection. Your chips pay royalties on licensed blocks (holders charge 1.5× to a company in their own markets); unlicensed chips that sell risk a lawsuit — settle (back royalties and a license at 1.5×) or fight (legal fees; about one in three to have the patent thrown out; lose and pay triple damages, with the chips barred from sale until licensed at 2×). Rivals pay you royalties on your patents at the rate you set (up to 8%), or design around them if you keep them exclusive. Taking over a rival takes its patents. Lawsuits follow the world events setting.
- **Stock market** (phase 16): your company starts private and yours. Float it once you have a year of accounts and enough revenue: new shares sold at a discount raise cash. Every month the market prices every company at its fundamental value (yours: cash less debt, fabs, stakes and twelve years' profit lifted by growth; rivals': a year's revenue at 1.5× or their capacity) times the market's mood (Black Monday and other crashes hit it) and the company's own sentiment. Issue more shares, buy them back, pay dividends, sell or buy your own stake (your money and net worth are your own). Own less than half while the price is low and rivals may bid for the company: sell (the game ends) or fight. Buy up to 49% of a rival on the market and take it over by tender offer — its chips, fabs, contracts, customers, patents and engineers fold into your company. A spun-off subsidiary you control can be bought out and merged back.
- **1995 to today** (phase 17): fourteen more nodes from 250 nm (1997) through 130 nm on 300 mm wafers, high-k metal gate, FinFET at 22 nm, EUV at 7 nm and gate-all-around at 2 nm, each dearer in wafers, masks, fabs and research. Out-of-order, deep-pipeline, dual-, quad-, 8-, 16- and 32-core complexes, efficiency and big.LITTLE mobile clusters; caches to 32 MB; DDR to DDR5, graphics DRAM, mobile DRAM and HBM interfaces; transform-and-lighting, shader, unified, compute and ray-tracing GPUs; tensor and transformer accelerators; a cellular modem; DRAM arrays to 16G and NAND flash (planar, multi-level, 3D) to 512G. Flip-chip BGAs, LGA sockets, package-on-package, organic chiplet modules and silicon interposers; heat-pipe towers and liquid coolers on chips. No die can be bigger than the 26 × 33 mm lithography field. New markets: servers (1996), smartphones and tablets (2007) at 5 W, AI accelerators (2017) that need tensor units; DRAM from 64M to 16G and NAND from 64M to 512G. Sockets and power budgets grow with the years. Graphics cards gain AGP and PCI Express slots, auxiliary power plugs (up to 600 W each), multi-phase VRMs, big coolers up to vapour chambers, SGRAM and GDDR video memory (×16, ×32), and a bandwidth need that grows more slowly than the chip's rate (texture caches and compression). Rival teams compound after 1995; a mobile designer and a Taiwanese fabless house enter. History: the Asian crisis, DRAM crashes, the dot-com bust, the smartphone, the 2008 crisis, the Tōhoku earthquake, crypto booms and busts, the pandemic, the chip shortage, export controls and the AI boom.
- **Leakage** (phase 18): static power per transistor by node (negligible before 250 nm, peaking at 90 nm, cut by high-k metal gates at 45 nm and FinFETs at 22 nm; array cells leak half as much, DRAM and flash cells almost nothing), doubling every 25 °C of junction temperature and solved together with the package's thermal resistance, so a hot, leaky die can run away. Leakage doesn't fall with the clock or the speed bin; power gating (from 2008) cuts logic leakage by 40% for 6% more design work. The design house caps clocks with leakage counted.
- **Chiplets** (phase 19): a die-to-die link block (2017, and an open standard in 2022). With a link on both dies, a companion die in a multi-chip package lends its cores and shaders to the host at its own clock, through the link (90% on an organic module, 96% on an interposer, 98% stacked), fed by the host's memory interface. Each die has its own node and yield, and the package can carry more silicon than one reticle. The design house adds copies of the core block (from 2005) or graphics block (from 1998) while each pays its way within power, heat, package and reticle limits.
- **Instruction sets and software** (phase 20): every chip runs an instruction set (and an accelerator a GPU compute platform). In PCs, servers, phones, workstations and AI, each market keeps a software base per instruction set (chips sold, retiring slowly, plus what owners spend on tools and developer programmes), and buyers scale a chip's appeal by its base against the leader's. Meridian 86 (licensed only in the second-source years, 1978–86), Kestrel 68, Vectra RISC, Quorum RISC (licensed to all), an open RISC from 2015, Prism Compute (kept to Prism) and an open compute language. License with a fee and a royalty, use an open one, fund your own, or license yours out: rivals short of software adopt it and pay you. Takeovers bring instruction sets and licenses.
- **Governments and equipment** (phase 21): fab subsidies (Taiwan 1987, China's Big Fund, Japan 2021, the CHIPS Act, the EU Chips Act, Korea); US tariffs on Chinese-made chips in contract bids; export controls on advanced phone and AI chips to Chinese buyers (contracts barred, open-market reach cut, Chinese makers exempt); no EUV for fabs in China (no 5 nm or finer there; a Chinese rival, Zhonghe, stuck at 7 nm). EUV scanners are rationed: a 5 nm-or-finer fab needs about seven per 1,000 wafer starts, the rest of the industry has 85% of each year's output on order, and a built fab waits for its tools.
- **Modern scenarios** (phase 22): after the dot-com boom (2000), the pocket computer (2007), the leading edge (a 2014 foundry), the red line (running Zhonghe under export controls, 2020) and the AI gold rush (2022). Scenarios now start in their month and can grant licenses.
- **New kinds of customer** (phase 23): cloud companies move part of their buying in-house and reappear as custom-chip and wafer clients; semi-custom console deals (from 2005) run seven years with the engineering paid up front; HBM2 and HBM3 stacks (through-silicon-via DRAM stacks in 3D packages) sold to accelerator makers. Wafer and custom-chip clients carry on past 1995, and new fabless clients want leading-edge wafers.
- **Endgame** (phase 24): difficulty (Easy, Normal, Hard, Brutal: money, loan rates, how far rivals trail history, how hard they price), sandbox (no going under, no score), a final year (2026 by default, or none) that judges your legacy (net worth, market leadership, processes reached first, patents, reputation, peak revenue, years in business, scaled by difficulty) with a title and a local hall of fame, then play on. Guided first steps for new players.
- **Design lifecycle**: design teams, design time from transistor count and verification effort, tape-out and mask sets, first silicon, validation that finds most bugs, steppings, release; fabs make released chips and bin every lot.

## Playing

Open the project in Godot 4.7 .NET, press **Build**, then **Run** (F5).

- **Time** runs in weeks: Pause / 1× / 2× / 4× / 8× (game weeks per second), **Space** to pause, *Next week* to step. The game pauses itself when a customer asks for bids, a chip's silicon needs a decision, a node is ready, or something goes badly wrong (switch these on the Company tab).
- **Company**: last month's books, results by division, spin-offs and your subsidiaries, the bank (borrow and repay), revenue/profit and cash charts, news.
- **Design**: your design team, chips through tape-out → silicon → validation → steppings → release. New chips come from a market brief laid out by the design house (the floorplan editor is milestone 5); tune the rated clock and verification effort and see area, clock, power, performance, yield, cost per chip and design effort before you commit.
- **Fabs**: build fabs (real sites, grants, live quote), choose what each makes and how many wafer starts, set process-engineering spend, watch defect density and lot binning, expand a working fab, retool it to a newer node or close it.
- **Research**: the node race — start programmes at 0.5–2× budget (more money, less slip risk), watch for slips, see where the rivals are.
- **Graphics** (from 1980): the card market, your cards and their prices, board partners and offers, and the card designer.
- **Market**: demand and prices by segment, customers' requests for quotes (bid with a released or in-development chip, the whole volume or part of it, with a live score against the industry), your contracts, the warehouse and distributor price list, rivals and customers.

A quick start: in **Design**, start a calculator chip on 10 µm; in **Fabs**, build a 10 µm fab; in **Research**, start 8 µm; press Space. Bid on requests as they come, release your chip when its silicon passes, point the fab at it and list it on the **Market** tab.

When exporting, add `data/*.json` to the export's non-resource files filter so the game data ships with it.

## Building and testing

You need the **.NET 8 SDK** (and **Godot 4.7 .NET** for the game itself).

```
dotnet test tests/SiliconeTycoon.Sim.Tests
dotnet run -c Release --project tools/SimRunner -- --start=1970 --end=2026 --seeds=1,2,3
```

**Headless balance runs.** `tools\headless.bat` (double-click it) builds the runner and plays three whole games, 1970 to 2026, side by side at low priority, so you can leave it running while you playtest. A scripted company takes the player's seat: a fab per node, a chip for every market on its newest node, the leading instruction set where it can license it, listings near the going price, bids on every request it can meet. Options pass through, for example `headless.bat --start=1995 --seeds=1,2,3,4 --events=0`, `--idle` (the rivals' world with no company), `--type=fabless`, `--difficulty=hard`, `--scenario=gold_rush`, `--parallel=2` or `--out=runs\other`.

It writes `runs\headless\summary.txt`: each game's ending and legacy score, a year-by-year table, and the balance findings, grouped across seeds and marked BROKEN (a market nobody could supply for a year, or no qualifying chip on sale for a year) or CHECK (prices far off the curve for a year, a need curve 25× below the best chip or within 15% of it, a rival idle, losing money for three years or far behind on processes, the scripted company holding 80% of a market for five years, a slow sim). Each seed's folder has monthly `markets.csv` (demand, units, shortage, price against the curve, qualifying chips, best chip against the need), `company.csv`, `rivals.csv`, `news.txt`, `log.txt` and `final.txt`. The exit code is 0 when clean, 1 with a BROKEN finding and 2 if a game threw an error.

**Overnight runs.** `tools\overnight.bat` pulls, builds, runs the unit tests and then works through a list of headless jobs: four full campaigns, the rivals' world alone, starts in 1995 and 2010, fabless and foundry companies, Hard, Brutal and Easy, calm and turbulent worlds, every scenario, then more campaign seeds while time remains. It keeps the PC awake while running, stops starting jobs after 9 hours (`-Hours 6` to change), stops any job that runs past 3 hours, and writes `runs\overnight\<date>\overnight.txt` (job results, then the findings that came up across jobs) with a copy at `runs\overnight\latest.txt`. `-Quick` is a two-minute check that it works.

To open the game project: Godot project manager → **Import** → `project.godot` → **Build**. If Godot reports an SDK version mismatch, change `Godot.NET.Sdk/4.7.0` in `SiliconeTycoon.csproj` to match your editor.

## Code layout

| Folder | What's there |
| --- | --- |
| `Scenes/Main.tscn`, `src/UI/` | Godot UI built in code: `Main.cs` (menu, top bar, time, auto-pause, saves, interface scaling), `Ui.cs` (theme and helpers), `LineChart.cs`, one file per tab |
| `src/Sim/` | Plain C# simulation, no Godot types. `Core/` calendar, RNG, ledger, finance, state, saves · `Fab/` fabs, learning curve, process research · `Design/` yield model, chip designs, analysis, binning, design teams · `Data/` data definitions and loader · `Market/` inventory, open market, RFQs, contracts, rival AI · `Foundry/` wafer supply, foundry clients, custom chips · `Events/` world events and decisions · `Corporate/` divisions, spin-offs and subsidiaries · `Cards/` graphics card design, the card market and board partners · `Simulation.cs` the weekly loop |
| `data/` | JSON game data (nodes, locations, blocks, packages, segments, customers, rivals) — see `data/README.md` |
| `tests/SiliconeTycoon.Sim.Tests/` | xUnit tests; compiles `src/Sim` directly |
| `tools/SimRunner/` | Headless balance runner (`tools/headless.bat`) |

Code copied from Console Tycoon's `Core/` (calendar lookup, money formatting, reputation, loans, JSON saves) is marked in comments.

## Roadmap

The vertical slice (1970–1985, integrated company):

1. ✅ Sim core
2. ✅ Design model: blocks, floorplan, derived stats, binning, design lifecycle
3. ✅ Market: segments, customers, bids, contracts, rival AI
4. ✅ Godot shell: main screen, time controls, dashboard, charts, and working screens for design, fabs, research and market
5. ✅ Floorplan editor and wafer map
6. ✅ Fab and market screens, events
7. Balance pass and playtest (ongoing, alongside each phase)

Phases after the slice (the order can change):

8. ✅ Foundry and fabless: company types, wafer supply, foundry clients, custom chips, selling fabs, switching model
9. ✅ DRAM line: density markets, DRAM cell arrays, memory rivals, price cycles
10. ✅ Divisions and spin-offs: profit and loss by division, spin memory off as a subsidiary, its own books, your stake and dividends
11. ✅ Graphics line: display controllers, PC graphics cards and board design, board partners and own-brand cards
12. ✅ 1985–1995: sub-micron nodes, PCs and workstations, flash memory, new rivals, the pure-play foundry, the DRAM trade deal
13. ✅ Packaging through the eras: package families, thermals and cooling, power pins, bus limits, flip chip, multi-chip modules and stacking
14. ✅ Starts: era scenarios with goals, taking over an existing company
15. ✅ Licensing and patents
16. ✅ Stock market: IPO, share prices, offerings, buybacks, dividends, hostile bids, buying rivals, merging subsidiaries back
17. ✅ 1995 to today: 250 nm to 2 nm, multi-core and mobile processors, servers, GPUs and AI accelerators, GDDR cards, modern packages, the reticle limit
18. ✅ Leakage power: static power by node and temperature, thermal runaway, power gating
19. ✅ Chiplets: die-to-die links, compute and graphics chiplets, the design house growing multi-block chips
20. ✅ Instruction sets and software ecosystems: licensing, open instruction sets, software bases, funding software, licensing yours out
21. ✅ Governments and equipment: subsidies, tariffs, export controls on chips and tools, rationed EUV scanners, a Chinese rival
22. ✅ Modern scenarios: 2000, 2007, 2014, 2020 and 2022
23. ✅ New kinds of customer: cloud companies' own chips, semi-custom consoles, HBM stacks
24. ✅ Endgame: difficulty, sandbox, final year and legacy score, hall of fame, guided first steps
