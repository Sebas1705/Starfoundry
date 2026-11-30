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
- **A hold you can see (client).** See the section at the end of this record, added with the visualisation.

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
