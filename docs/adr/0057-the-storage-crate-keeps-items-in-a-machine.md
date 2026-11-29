# 0057. The storage crate: a machine that keeps items, loaded by hand or by belt (log version 33)

- Status: accepted
- Date: 2026-11-29
- Area: simulation, inventory
- Builds on: [ADR 0035](0035-personal-inventory-container-moves-and-reactor-fuel-slots.md) (containers and `MoveItems`), [ADR 0038](0038-dropping-items-and-picking-them-up-by-hand.md) (its "not decided here: storage crates"), [ADR 0044](0044-the-station-interior-is-drawn-on-a-floor-plan.md) (the floor plan), [ADR 0050](0050-machines-cover-several-cells-in-irregular-footprints.md) (the flag idiom)

## Context

Every machine buffers only what its recipe needs, so a player who wants to keep a stock of plates or ore in a station has the station stock (one per station, only through the reactor and hold tabs) and nothing placeable. The pilot feedback asked for a crate you put on the floor, fill by hand and empty by hand, and that a belt can fill. ADR 0038 left it undecided.

## Decision

- **A new machine role `storage`** (`MachineRole.Storage`) with a `storage` block, `{ "capacity": n }` (1 to 10,000), the most items of all kinds together it keeps. The loader rejects a storage machine without the block, the block on another role, a capacity out of range, a recipe for it, and a belt that leaves it. The block is part of the content hash only for a machine that has it, so content without a crate hashes as before.
- **No new state.** The crate keeps its items in the machine's existing output buffer, which the checksum, the conservation law (`Destroyed` when it is taken down), clone and replay already cover. Nothing is hashed that was not hashed before.
- **By hand.** `MoveItems` may now put items into a storage machine's `MachineOut` container (any item, up to the capacity) and, as before, take them out. For every other machine the output container still takes nothing (`WrongItem`). Reach is the machine reach of ADR 0035. The moves count in `HandIntoMachines` and `HandOutOfMachines`, so the belt conservation law holds.
- **By belt.** A belt that ends at a crate hands it its front item whenever the crate has room; a full crate leaves the item on the belt. A crate needs no power and feeds no belt (`WrongRole`).
- **Where it goes.** The `core` and `workshop` module kinds allow `storage`; it is a one-cell machine, not gated by research, costing 12 iron plates and 8 iron ingots, 120 hit points, signature 1, capacity 200.
- **World flag `LegacyStorage`**, the first bit of a new fourth flags byte. The third byte is full (bubbles took bit 128), so the rules serialisation has a format 4 that adds the byte; a world without the flag is written in the older format it would have had, so existing rules and hashes do not move. The reader sets the flag for every log older than version 33, and a world with it refuses to place a storage machine (`NotPlaceable`) in the world, in a ship or station cell, or in a blueprint.
- **Log version 33.** No tag changes; the version only separates logs that may hold a crate.
- **Client.** The inventory panel shows a crate as one grid with a fill gauge in its own tab, takes drops and shift-clicks into it, and the build palette lists it with the logistics machines (an icon, es and en names and description, a status line). It uses the existing generic crate model.

## Consequences

- Every log up to version 32 reads and replays unchanged; golden checksums and fixtures are unchanged. A new log is version 33.
- A crate and its contents are lost when it is demolished or destroyed, like any machine's buffers (the player is warned by the existing demolish refund only; a later change could return the contents to the stock).
- Not decided here: stacks that ride with a ship ([ADR 0060](0060-stacks-dropped-on-the-ship-ride-with-it.md)), a count prompt for hand moves, a crate that can be set to take one item only, and a crate of other sizes.

## Verification

- `StorageCrateTests`: content validation and hash, the shipped crate, hand moves in and out, a full crate, no other machine takes output items, removal destroys the contents and the conservation law holds, a belt fills a crate, a crate feeds no belt, the flag and format 4, logs older than 33 refuse the crate, a log with a crate replays to the same checksum.
- `dotnet test`, fast and slow tiers; the old logs of versions 5 to 32 still replay byte for byte.
- Balance bot (`--structures --delay=6`, seeds 20261121, 20261120 and 777), identical to the numbers before the crate (the bots never place one): Relaxed 46:19, 46:43, 45:48 (band 44 to 50); Normal 48:15, 49:17, 48:45 (band 48 to 53); Hard 51:41, 55:35, 51:50 (band 51 to 56).
- Godot headless: `--self-check` passes and `--blueprint-check` is 205 of 205. Not seen on screen: the crate panel, its model in a station and the build palette entry.

## Alternatives considered

- **A new hashed buffer on the machine.** Rejected: the output buffer already has everything a crate needs.
- **Putting the flag in an existing byte.** Not possible: all eight bits of the third byte are used.
- **A crate that feeds belts (an unloader of its own).** Left for later: it needs a rule for which item and how fast, and the unloader already covers the hold.
