# Design summary

The full, living design doc is here: <https://claude.ai/artifact/LQmY5vYonfsrpmkjyUby5T>. This file keeps the decisions and slice plan next to the code.

## Decisions

| Topic | Decision |
| --- | --- |
| Name | Silicone Tycoon |
| Time | Real time with pause; weekly sim ticks |
| Locations | Real countries and regions; fictional companies |
| Shared code | Copy what can be reused from Console Tycoon's `Core/`; no shared submodule |
| DRAM | Full product line; can be spun off as a subsidiary or kept in house |
| Product depth | DRAM and graphics cards get the same design depth as CPUs/SoCs |
| Starts | Found a new company or take over a pre-existing one; 1970 campaign plus era scenarios |
| Packaging | Full system, chiplets and stacking included |
| Stock market and takeovers | After core gameplay is done |
| Modes | Engineering only; no simplified mode |

## Vertical slice (1970–1985, integrated company)

1. Sim core: calendar, ledger, process nodes, fab with learning curve, yield model, tests, headless runner
2. Design model: blocks, floorplan, derived stats, binning
3. Market: segments, customers, bids, contracts, rival AI
4. Godot shell: main screen, time controls, dashboard, charts
5. Floorplan editor and wafer map
6. Fab and market screens, events
7. Balance pass and playtest

Done when a new player can found a company in 1970, ship at least three chips, survive one bust and finish 1985 with a score.

## Phases after the slice

Each phase ends with a build, the tests passing and a playtest. The order can change.

| Phase | Scope | Status |
| --- | --- | --- |
| 8 | Foundry and fabless: company types, wafer supply, foundry clients, custom chips, selling fabs, switching model | Done |
| 9 | DRAM line: density markets, DRAM cell arrays, memory rivals, price cycles | Done |
| 10 | Divisions and spin-offs: profit and loss by division, memory spin-off as a subsidiary with its own books, stake, dividends, non-compete | Done |
| 11 | Graphics line: display controllers, PC graphics cards with board design (video memory, bus, power stage, cooling, slot), board partners and own-brand cards | Done |
| 12 | 1985–1995: sub-micron nodes, PCs and workstations, new DRAM generations and flash, late-entering rivals, the pure-play foundry, the DRAM trade deal | Done |
| 13 | Packaging through the eras: families, thermals and cooling, power delivery pins, bus limits, flip chip, multi-chip modules, stacking | Done |
| 14 | Starts: era scenarios with goals, taking over a pre-existing company | Done |
| 15 | Patents and licensing: filing, inventors, royalties both ways, lawsuits (settle or fight), injunctions, exclusivity and designing around | Done |
| 16 | Stock market: IPO, monthly share prices, offerings, buybacks, dividends, founder stake and net worth, hostile bids, stakes in and tender offers for rivals, merging subsidiaries back | Done |
| 17 | 1995 to today: nodes to 2 nm, multi-core, mobile and server processors, GPUs and AI accelerators, DRAM to 16G and NAND to 512G, modern packages and coolers, the reticle limit, AGP/PCIe cards with GDDR, history to the AI boom | Done |
| 18 | Leakage power: per-node static power, temperature feedback and thermal runaway, power gating, leakage-aware clock caps and bin power | Done |
| 19 | Chiplets: die-to-die links, linked compute and graphics companions at their own clock and link efficiency, past-the-reticle packages, the design house adding block copies | Done |
| 20 | Instruction sets and software ecosystems: ISAs and GPU platforms, owners' licensing terms and years, open ISAs, installed software base by market, funding software, licensing your own to rivals | Done |
| 21 | Governments and equipment: subsidies, tariffs in contract bids, export controls (contracts barred, open-market reach), tool controls, EUV rationing and fabs waiting for tools, a Chinese rival | Done |
| 22 | Modern scenarios (2000, 2007, 2014, 2020, 2022), scenario start months and licenses | Done |
| 23 | New customer types: in-house chips at cloud companies (and as custom-chip and wafer clients), semi-custom console deals with engineering fees, HBM2 and HBM3 stacks | Done |
| 24 | Endgame: difficulty levels, sandbox, final year and legacy score, hall of fame, tutorial; headless balance runner | Done |
