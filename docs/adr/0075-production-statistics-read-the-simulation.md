# 0075. Production statistics are read from the running world

- Status: accepted
- Date: 2026-12-10
- Area: interface
- Builds on: [ADR 0002](0002-deterministic-simulation-core.md) (deterministic core), [ADR 0016](0016-saves-are-the-command-log-replayed.md) (saves are the command log), [ADR 0067](0067-the-research-queue-lives-in-the-client.md) (client state over the simulation)

## Context

The player can inspect one machine at a time and cannot see what the factory as a whole makes and uses, or which machines are held up. Finding a bottleneck means walking the station. The figures need history, and part of what they need (what was used of each item) is not visible from outside the simulation: a machine's buffers change by feeding and by working in the same tick.

## Decision

- **A client tracker.** `ProductionTracker` (engine-free, `src/Starfoundry.Ui`) is called after every tick. Once a second it samples the item totals, twice a second what every machine is doing, and keeps five minutes. The Statistics tab of the ship computer (`F4`, rebindable) shows rates per minute over the last minute or five, and the stalled machines grouped by type and reason with the share of the window each reason took.
- **The simulation counts use and nothing else new.** `UsedTotal(item)` grows where an item is spent: craft inputs (machines and the ship's workbench), research fed by labs, turret ammunition, repair items, reactor fuel and ship ammunition. It is **not** in the state hash, in validation or in the command log, and no rule reads it. Production reuses the existing `ProducedTotal`.
- **Not counted:** items that only move (belts, unloaders, depots, transfers by hand) and building costs. The panel says so.
- **Stalls are worked out from public state:** no recipe, no power or low power, a missing input (or no input belt at all), a full output, a drill without a deposit or with one used up, a lab with no research chosen, a full store. Walls, depots and unloaders are left out.

## Consequences

- No log version, save format or checksum change; old worlds and saves show the panel.
- **History is not saved.** After loading a game the figures start again and the title says how much time they cover.
- A lab counts as supplied while any belt feeding it carries something, so a belt blocked by an item the research does not need is not reported.
- The figures cover the whole world, which today has one player.
- Checked by `ProductionStatsTests` (rates against the recipe, each stall reason, the window, the reset, the counter staying out of the hash) and the `computer.stats` steps of the text-fit audit.

## Alternatives considered

- **No new counter, infer use from the buffers.** The client would watch every machine every tick and guess when a craft started; feeding and firing in one tick cancel out and the figures drift.
- **Counters in the state hash.** Every world would hash differently and need a log version, for figures no rule depends on.
- **A history inside the simulation.** It would be saved and shared, at the price of memory and work in every replay and test, for a view only the client shows.
- **A scrolling list.** The page turns instead, as the other computer pages avoid scrolling.
