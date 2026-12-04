# 0069. A shorter opening, fairer outliers and research that does something; log version 41

- Status: accepted
- Date: 2026-12-04
- Area: simulation, content, interface
- Builds on: [ADR 0022](0022-command-layer-world-rules-spectator-view-and-agent-bridge.md) (world rules and presets), [ADR 0050](0050-machines-cover-several-cells-in-irregular-footprints.md) (large machines), [ADR 0066](0066-wave-overflow-and-a-held-first-wave.md) (first wave)

## Context

Checked in the code and the content before changing anything.

1. **Research that did nothing.** In structure worlds (every new game) `Ship armour` and `Alloy hulls` only raised a `ship_hull` bonus that nothing read: the ship is a structure of modules there. `Medical bay` and `Composites` lost the same part of their reward. `Jump drive`, `Titanium smelting`, `Nickel smelting` and `Resonance` listed ore ports as unlocks, although ports need no research in structure worlds, and `Carbon processing` listed a drill that cannot be built there.
2. **Large smelter recipes.** Per second, against a small smelter: iron 1.6 times, titanium 1.6, nickel 1.2, silicon 8 (1.6 against 0.2). The large smelter covers four cells, so iron, titanium and nickel were far worse than four small ones and silicon far better.
3. **Heavy cannon.** 450 percent at three times the interval is 150 percent per gun interval, below the Mk2 gun (170 percent) for a higher price.
4. **The opening.** The station core took 12 ingots and 8 plates (36 workbench crafts, 288 s) and the ship started with 20 hydrogen (10 minutes of reactor).

## Decision

### The rule (new worlds only)

`LegacyResearch` (value 8 of the fifth flags byte; logs of versions 5 to 40 read with it set). Command logs move to version 41. In structure worlds the `ship_hull` bonus adds to the hit points of the modules of ships (on top of `module_hp`, which counts for every structure). With all four nodes a ship module has 120 percent more hit points.

### The research panel

A node lists only what the world makes of it: ore ports are left out in station and structure worlds, drills and their recipes in structure worlds. Every node still lists at least one thing there (`Carbon processing` keeps its 20 percent machine hit points; `Jump drive` keeps the jump). The descriptions of the changed nodes were rewritten in Spanish and English.

### The numbers (content)

| What | Before | After | Why |
| --- | --- | --- | --- |
| Large smelter, iron | 4 in 2.5 s (1.6/s) | 4 in 1 s (4/s) | four small smelters (1/s each) |
| Large smelter, titanium | 4 in 10 s (0.4/s) | 4 in 4 s (1/s) | four small ones (0.25/s) |
| Large smelter, nickel | 4 in 10 s (0.4/s) | 4 in 3 s (1.33/s) | four small ones (0.33/s) |
| Large smelter, silicon | 4 in 2.5 s (1.6/s) | 4 in 5 s (0.8/s) | four small ones (0.2/s) |
| Heavy cannon strength | 450 percent | 660 percent | 220 percent per gun interval, 29 percent over the Mk2 gun |
| Heavy cannon recoil | 4000 | 2730 | the push of one shot stays as it was |
| Station core | 12 ingots, 8 plates | 8 ingots, 6 plates | 26 workbench crafts instead of 36, about 80 s less |
| Starter hydrogen | 20 | 40 | 20 minutes of ship reactor instead of 10 |
| First wave grace (Relaxed, Normal, Hard, Brutal) | 720, 600, 420, 240 s | 810, 690, 510, 330 s | the station is founded about 80 s earlier; the hold of ADR 0066 stays half the grace |

At four times the rate the large smelter matches four small ones on the same floor; it is cheaper than the four (30 ingots and 20 plates against 56 ingots), draws less power (25 against 40) and has fewer hit points (220 against 400). It needs the heavy industry research.

The "make hydrogen" first step now compares with the hydrogen the content's starter ship holds instead of a fixed 20.

## Consequences

- **Existing saves and replays.** The content hash changes, so saves and replays written with earlier content are refused when they are loaded, as with every content change ([ADR 0032](0032-faster-research.md) and later). No version has been released. The legacy flag keeps the old rule for logs replayed against their own content.
- Ships are tougher late in a game.
- A large-module factory makes metal much faster than before.
- Sandbox presets saved earlier keep the grace they stored.

## Verification

- `ResearchHullTests`: ship and station module hit points per node, adding up, damaged armoured modules stay valid, legacy worlds, flag round trip, log version 41, a version 40 log replays byte for byte, core cost and starter hydrogen.
- `ResearchViewTests` (every node lists something in a structure world), `MultiCellTests` (large smelter recipes), `AntennaCannonTests` (heavy cannon against the Mk2 gun), `FirstWaveTests` and `WorldRulesTests` (graces).
- Balance bot, `--structures --minutes=150`, five seeds (20261121, 20261120, 777, 4242, 99), against the state after [ADR 0068](0068-a-lost-ship-is-rebuilt-and-a-lost-station-leaves-salvage.md):

| Preset | Delay | Wins before | Wins after | Win time before | Win time after | First warning before | First warning after |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Relaxed | 6 s | 5/5 | 5/5 | 46:52 to 48:21 | 46:21 to 47:30 | 26:27 to 26:31 | 26:20 to 26:22 |
| Relaxed | 12 s | 5/5 | 5/5 | 48:31 to 50:02 | 47:29 to 49:22 | 26:32 to 26:35 | 26:42 to 26:46 |
| Relaxed | 20 s | 5/5 | 5/5 | 57:30 to 59:25 | 54:11 to 58:53 | 27:05 to 27:07 | 27:14 to 27:18 |
| Normal | 6 s | 5/5 | 5/5 | 48:34 to 50:21 | 47:51 to 49:34 | 24:27 to 24:31 | 24:20 to 24:23 |
| Normal | 12 s | 5/5 | 5/5 | 50:49 to 52:29 | 49:05 to 51:03 | 24:32 to 24:35 | 24:41 to 24:46 |
| Normal | 20 s | 5/5 | 5/5 | 56:37 to 61:08 | 55:36 to 60:27 | 25:04 to 25:07 | 25:14 to 25:18 |
| Hard | 6 s | 5/5 | 5/5 | 51:24 to 55:44 | 49:40 to 54:18 | 21:34 to 21:46 | 21:20 to 21:23 |
| Hard | 12 s | 5/5 | 5/5 | 57:37 to 60:41 | 55:00 to 58:47 | 22:36 to 22:54 | 21:42 to 21:45 |
| Hard | 20 s | 2/5 | 2/5 | 69:19 to 69:23 | 67:10 to 67:43 | 24:29 to 24:47 | 22:50 to 23:15 |
| Brutal | 6 s | 0/5 | 0/5 | - | - | 21:37 to 21:46 | 18:35 to 18:56 |
| Brutal | 12 s | 0/5 | 0/5 | - | - | 22:36 to 22:40 | 20:15 to 20:29 |
| Brutal | 20 s | 0/5 | 0/5 | - | - | 23:01 to 23:05 | 22:26 to 22:30 |

The station is founded at 4:56 to 4:59 before and 3:35 to 3:39 after.

- The bot builds neither large smelters nor heavy cannons and researches in its own fixed order, so the sweep measures the opening and the graces only. The new smelter and cannon numbers are checked by arithmetic, not by play. On Brutal at a 6 s delay the first warning follows the alert meter rather than the grace, so there it comes about 3 minutes earlier than before; the bot wins no Brutal run either way.
- Not verified: how the shorter opening feels to a person.

## Alternatives considered

- **Remove `Carbon processing`'s drill or the dead nodes.** Rejected: older world modes still use them, and removing nodes would move research indices.
- **Lower the small smelters or the silicon bulk recipe only.** Rejected: the large smelter was weak for the other three metals.
- **Keep the grace and let the first wave come earlier.** Rejected: the study behind this work asked for a first wave that is later and fair.
