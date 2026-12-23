# Game data

Plain JSON, loaded by `GameData.FromJson` / `GameData.FromFolder`. Keep these files comment-free: Godot's JSON importer rejects comments.

All values are **game-tuning approximations**, not sourced historical figures. Money is in **1970 dollars**; the sim multiplies by `Calendar.Inflation(year)` when it charges anything.

## nodes.json

| Field | Meaning |
| --- | --- |
| `FeatureNm` | Feature size in nanometres |
| `Year` | Year the node reaches production historically; research can start up to about two years earlier |
| `Requires` | Previous node that must be ready first |
| `LogicDensity`, `SramDensity` | Transistors per mm² |
| `MaxClockMHz`, `Voltage` | Speed ceiling and supply voltage |
| `WaferMm` | Wafer diameter |
| `WaferCost` | Materials per wafer start |
| `MaskSetCost` | One full mask set (used from milestone 2) |
| `CycleWeeks` | Wafer start to finished wafer |
| `D0Launch`, `D0Mature` | Defects per cm² when new and when mature |
| `LearningMonths` | Time constant of the learning curve at normal volume |
| `FabCostPer1000` | Capex for 1,000 wafer starts a month (scales with capacity^0.85) |
| `BuildMonths`, `RampMonths` | Construction and ramp times |
| `ResearchCost`, `ResearchMonths`, `SlipRisk` | Process research budget, planned length and chance of slipping at 1× budget |

## locations.json

Indexes are relative to the United States = 1.0. `Subsidy` is the share of fab capex paid by grants. `QuakeRisk` and `PoliticalRisk` are annual disruption chances (used once events arrive in milestone 6). `From`/`To` limit the years you can build there.

## blocks.json

| Field | Meaning |
| --- | --- |
| `Kind` | `Core`, `Ram`, `Rom`, `MemoryInterface`, `Io` or `Graphics` |
| `LogicTransistors`, `SramTransistors` | Area comes from these over the node's logic and SRAM densities |
| `FixedAreaMm2` | Pads and analog at 10 µm; shrinks only with feature size^0.35 |
| `Activity` | Share of transistors switching each clock (power) |
| `LogicDepth` | Critical path relative to the node; top clock = node MaxClockMHz / LogicDepth |
| `Pins` | I/O rings: pads supplied. Other blocks: pins needed |
| `Ipc`, `Graphics`, `BytesPerClock`, `RamBytes`, `RomBytes` | Performance inputs |
| `RepairCapacity` | Defects spare rows can repair |
| `Disableable` | A defect switches the block off instead of killing the die (harvesting) |
| `Features` | Feature ids the block gives the chip (see `src/Sim/Design/Features.cs` for the list) |
| `MaxPipeline` | Cores: most pipeline stages a design can choose (each stage: shorter critical path, less work per clock, more logic) |
| `MaxScale` | RAM/ROM: size multiple; memory interfaces: width multiple (more bandwidth and pins) |
| `ComputeBoost`, `ControlBoost`, `BandwidthBoost` | Extra compute, control performance or effective memory bandwidth, as a share |
| `Inventor` | Rival that invented it: it files the patent in the block's year (otherwise the first company to release a chip with it does; 1970 blocks are prior art) |
| `WireWeight` | How much a mm of wire from a core to this block costs in clock (0 = default for its kind) |

`Kind` can also be `Peripheral` (timers, serial ports, FPUs and so on) or `Dram` (a DRAM cell array: `Bits` per unit of `MaxScale`, with `SramTransistors` setting its area as if it were that many SRAM transistors).

## packages.json

`Pins`, `MaxPowerW` and `MaxDieMm2` limit what fits; `MaxWPerMm2` is the heat the package can draw from the hottest spot; `Cost` (1970 dollars) is added per chip; `Yield` is the share surviving assembly.

Package fields beyond pins, power, die size, cost and yield: `Family` (DIP, PLCC, QFP, PGA, SOJ, TSOP, BGA, MCM), `MaxBusMHz` (fastest external bus the leads carry; a faster core runs at a multiple), `AmpsPerPin` (current per supply pin: hungry chips need extra power and ground pins), `TjMaxC` (hottest the silicon may run; `MaxPowerW` is what the package sheds bare in a 45 °C box, more with a heatsink or fan on the chip), `FlipChip` (bumps over the whole die: no pad limit, I/O anywhere), `MaxDies` and `Stacked` (multi-chip modules side by side, or stacked dies).

## segments.json

`From`/`To` bound the years a segment exists. Metric `Memory` segments are DRAM densities: `Need` is the capacity in Kbit, and a part qualifies only for its exact density. `Demand` (chips a month), `Price` (1970 dollars per chip) and `Need` (performance a competitive chip has, in the segment's `Metric`: `Control`, `Compute` or `Graphics`) are `[[year, value], ...]` tables. `OpenShare` is the share bought through distributors; `PriceSensitivity` and `PerfWeight` shape how buyers score chips; `MaxPowerW` is what customers' products can cool and `MaxPins` the biggest package boards take. `Wants` lists features buyers look for: `{Feature, From, Weight, RequiredFrom}` — lacking one multiplies a chip's appeal by `1 - Weight`; from `RequiredFrom` distributors won't stock chips without it and requests insist on it.

`Cards: true` marks a board market (PC graphics cards): what sells there is a card built around a graphics chip, judged on the card's graphics (the chip's, held back by video memory bandwidth), its video memory against `Vram` (`[[year, KB], ...]`) and the chip's features. `Price` and `Demand` are per card. Bare chips don't sell there; rivals and board partners sell cards on a standard board around their chips.

## customers.json

`Share` of the segment each buys, `CycleMonths` (product generation and contract length), `LeadMonths` from award to first delivery, `PriceSensitivity` (multiplies the segment's), `Loyalty` (score bonus for the current supplier), `MaxPins` (biggest package their board takes), `Needs` (`{Feature, From}` they insist on beyond their market's must-haves) and `MinClock` (`[[year, MHz], ...]`, lowest clock their product works at). Shares plus the segment's `OpenShare` must not exceed 100%.

## rivals.json

`LicenseRate` (royalty it charges on its patents), `From` (year it enters the industry: it appears in games started earlier when that year comes), `NodeLagYears` behind history's node dates, `PriceFactor` (normal price as a share of the going price; never below cost × 1.1, and down to half in a price war), starting `Rep`, `StartShare` (starting capacity as a share of demand in its segments), `MaxShare` (the most of that demand it will build capacity for), design `Engineers`, and the `Segments` they compete in.

Memory segments whose `Wants` require `flash` (and `flash-if`) are flash markets: a part is made from `Dram`-kind blocks that carry the `flash` feature. DRAM markets require `dram-if`, so the two never sell into each other's sockets.

## partners.json

Board makers that build graphics cards around your chips and buy the chips from you: `From` (year they start), `Reach` (how much of the card market their shelves and catalogues reach), `MinMargin` (gross margin they need before they sign), `PriceFactor` (their cards' price against the going rate) and `Rep`.

## scenarios.json

Era starts: `Year`, `StartType` (`Integrated`, `Fabless`, `Foundry`) or `TakeOver` (a rival id to take over), `Cash` (1970 dollars), `Engineers`, `Rep`, `Fabs` (`{NodeId, LocationId, Capacity, LearningMonths, AgeMonths}`, already running), `Chips` (`{SegmentId, NodeId?}`: released chips the design house plans, listed at the market price), `EndYear` and `Goals` (`{Kind, Value, SegmentId}`: `Revenue` or `FoundryRevenue` a year and `Cash` in 1970 dollars, `Share` of a segment's demand over a year, `Survive`), judged at the end of `EndYear`. `Text` is the briefing.
