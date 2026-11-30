# 0065. A roomy starting hold and a hold you can see; log version 38

- Status: accepted
- Date: 2026-11-30
- Area: simulation, content, interface
- Builds on: [ADR 0062](0062-real-physics-mass-limited-hold-thrust-over-mass-kinetic-damage.md) (the mass-limited hold), [ADR 0051](0051-large-modules-are-spans-of-ordinary-cells-with-a-joined-floor.md) (large modules; the 2x2 cargo), [ADR 0057](0057-the-storage-crate-keeps-items-in-a-machine.md) (storage crate)

## Context

The owner found the starting ship's hold too small (400 lots, 10 t once the hold is mass-limited) and the hold itself invisible: the cargo module is a room with a fixed set of decorative crates that say nothing about what the ship carries. Cargo modules already add capacity (`hold_capacity` per cell, a 2x2 large cargo adds four cells), but neither the editor nor the player could see that clearly.

## Decision

- **A roomy hold, new worlds only.** The cargo module kind gains an optional content field `roomy_hold_capacity` (800 lots in `content/core.json`; `hold_capacity` stays 400). A ship uses the roomy size unless the world carries the new legacy flag `LegacyHoldSize` (bit 7 of the fourth flags byte). The starter ship therefore holds 800 lots, 20 t, instead of 400 lots, 10 t; every further cargo cell adds 800 lots, and the research bonus applies as before. The classic no-structures bag (60) and the station stock capacity keep their size.
- **Log version 38.** A log older than 38 reads with `LegacyHoldSize` on, so it replays byte for byte; the golden checksums do not move (a default-rules world hashes as before, and the flag is hashed only when set). The content hash mixes the new field only when it is non-zero, so content without it hashes as before.
- **The editor.** The stat panel (`BlueprintStats`) takes the roomy size into account for a ship draft of a world without the flag, so the capacity and the cost panel agree with the simulation.
- **Cargo modules.** The existing cargo module and the 2x2 large cargo already scale capacity linearly per cell (ADR 0051); a second cargo cell now adds 800 lots. No new module is needed.
- **Balance tool.** `tools/Starfoundry.Balance` takes `--legacy-hold-size` to measure the old hold.
- **A hold you can see (client).** The items of the hold lie as piles with count chips on the cargo floors; see the last section.

## Consequences

- Fewer trips for a hauler in new worlds; ore and hydrogen runs last twice as long before the hold is full. The balance bot is not hold-limited, so the bands barely move (below).
- Old saves and replays are untouched.
- Cost: one extra bool on the capacity lookups.

## Verification

- `HoldSizeTests` (new, 10): flag bit and round trip; a v38 log reads without the flag and an older log with it; the starter hold is 800 lots / 20,000,000 g, legacy 400 / 10,000,000 g; the classic bag is unchanged; a second cargo cell adds 800; content validation and hash; a v37 log replays; the editor stat panel; ore double in the hold.
- Tests that assert the log version moved from 37 to 38.
- Balance bot (`--structures --delay=6`, seeds 20261121, 20261120 and 777), mm:ss, roomy hold: Relaxed 46:18, 46:47, 45:47 (band 44 to 50); Normal 48:11, 49:17, 48:48 (band 48 to 53); Hard 51:46, 55:39, 51:55 (band 51 to 56). With `--legacy-hold-size`: Relaxed 46:17, 46:44, 45:47; Normal 48:14, 49:18, 48:47; Hard 51:46, 55:38, 51:54. The shift is at most 3 s, so no content was tuned.

## Alternatives considered

- **Raise `hold_capacity` for everybody.** Rejected: it would change every old replay and the stations.
- **A new "large hold" module.** Rejected: the cargo module and its 2x2 span already scale capacity; doubling the base is what the owner asked for.

## The hold you can see

- **Piles on the cargo floor.** The client (`game/HoldDisplay.cs`) draws the items of the player's hold on the floors of the ship's cargo modules: one pile per item kind and cargo cell, made of the item's own model (the same models as the ground stacks), with 1 piece for one item up to 8 for four hundred or more, and a small billboard chip that names the item and counts it (`iron ore 480`, `1.2k` and `12k` above a thousand). It updates live (the display only rebuilds when the hold or the ship's cargo cells change).
- **Every cargo cell.** Each item kind is split evenly over all the ship's cargo cells (the first cells take the remainder), so a second cargo cell, or the four cells of a 2x2 large cargo, shows its share of the hold.
- **Caps.** Pieces of one cell that share a mesh are one `MultiMesh` instance; a cell shows at most 24 piles (3 x 8 floor slots, the biggest first; a kind that does not fit is not drawn but still counts in the gauge), the whole hold at most 1,200 pieces and 48 chips (the biggest piles get one first), and chips fade out beyond 16 units.
- **No more decorative crates.** The cargo model of a ship keeps its empty shelves and drops the fixed crates, which said nothing about the cargo; stations keep them.
- **Engine-free plan.** The layout (`Starfoundry.Ui.HoldLayout`) has no Godot types and is tested by `HoldLayoutTests` (the split, the slots, the caps, the chip text, determinism).
- **Capture.** `--hold-shot=path` fills the hold, stands inside the first cargo module and saves `path` (loaded), `path.empty.png`, `path.more.png` (after more ore came aboard), `path.wide.png` and `path.cells.png` (a second cargo cell added; capacity 1,600 lots), and prints `HOLDSHOT` lines with the cells, pieces and chips drawn. Client only: no log or save change.
- **Hover card (addendum).** Aiming the crosshair at a pile (the one it is most nearly on, within 14 units) or at an item lying on the ground shows an item card instead of plain text: the item's turning 3D model (`ItemPreview`), its name and category, and rows for the quantity held (and the part on that pile when the hold spreads over several cells), the stacks it fills (quantity over the item's stack size), the unit and total mass, and the share of the hold in lots and in mass against the nominal capacity (a mass hold counts a lot as 25 kg, a count hold as one item). The text is the engine-free `ItemCards` (`ItemCardTests`: rows, units, shares, es and en, placement that flips and clamps at the screen edges); `ItemCardView` only draws it and never takes the mouse. A ground item keeps its "F to pick up" line and reads "would take" for the share. The capture saves `path.card.png` and `path.card2.png`.
- **Shelves (addendum).** The piles no longer lie loose on the floor: they rest on shelf tiles. A tile is a 2.2 x 2.2 unit floor plate with an amber front edge and, against the wall behind it, a back panel, two posts and a top rail; it holds four slots (2 x 2, one pile each). A cargo cell has six tiles (three along the wall, two rows with a 2.6 unit aisle between them to walk through), 24 slots as before. **An empty hold shows no shelf at all**: a tile is only built when it carries a pile. Kinds fill the slots in order (the biggest pile first); the fifth kind opens a second tile, the ninth a third, and so on, so a full tile is the cue for "more shelves". With several cargo cells each item kind is still split evenly over the cells, and each cell builds only the tiles its own share needs. The caps are unchanged (24 piles a cell, 1,200 pieces and 48 chips for the hold, hover card unchanged) and a cell's shelves are one MultiMesh of boxes, a single draw call. The ship's cargo module no longer draws its fixed three-level rack (stations keep theirs). Chips are smaller (font 44) and each slot of a tile floats at its own height, so the four chips of a tile never share a line. The layout is HoldLayout.TileOf, TileCentre, TileBack, SlotPosition and TilesUsed, tested in HoldLayoutTests (empty means zero tiles, a tile is full at four kinds, the fifth opens a second, a seventh tile never opens, every cell builds its own, tiles stay on the floor apart and leave the aisle, slots stay inside their tile). The capture camera now stands up by the right wall looking along the aisle (the old one sat behind a rack); it saves path.empty.png, .partial.png, .tile.png, .overflow.png too. Client only: no log, save or capacity change.