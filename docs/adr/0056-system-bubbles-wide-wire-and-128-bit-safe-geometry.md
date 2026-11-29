# 0056. System bubbles: wide hand positions on the wire (log version 32) and 128-bit-safe geometry

- Status: proposed (first slice implemented: the wire, the arithmetic and the flag; the bubbles themselves are the second slice)
- Date: 2026-11-29
- Area: simulation
- Builds on: [ADR 0055](0055-simulation-positions-and-velocities-are-64-bit.md) (64-bit positions; its "Next step" list), [ADR 0054](0054-rock-scale-rocks-sectors-and-clusters-at-realistic-size.md) (rock scale), [ADR 0053](0053-world-scale-realistic-spacing-with-a-cruise-drive.md) (cruise drive and governor)
- Design: [world scale](../superpowers/specs/2026-11-28-world-scale-design.md), sections 5 and 6

## Context

The design makes every system a bubble of 1.5 Gm, 8 Gm apart in one frame, with planets, structures and obstacles as zones of the cruise governor. ADR 0055 widened positions to `long` and listed what had to follow: a log version that writes `DropItems` and `PickUp` positions in 64 bits, squares of distances and speeds that do not overflow at bubble scale, and the bubbles behind a world flag. Doing all of it at once would hide behaviour changes in a very large diff, so the work is split.

## Decision

Slice 1 (this change), with no gameplay change:

- **Log version 32.** `DropItems` and `PickUp` keep tags 60 and 61 when every coordinate fits 32 bits (so every existing log is byte-identical and still reads); a position that does not fit uses the new tags 74 and 75 with 64-bit fields. A log older than 32 cannot hold the new tags and a position that needs them is refused when writing such a log.
- **World flag `LegacySystemBubbles`** (bit 128 of the third flags byte). The reader sets it for every log older than version 32; a new log leaves it off. It changes nothing yet: slice 2 gates the bubble geometry on it, so old logs replay byte for byte.
- **128-bit-safe geometry.** `IntMath.Dist2` is the one way to take a squared distance: exact while it fits a `long` (so every legacy value is unchanged) and saturating at `long.MaxValue` beyond, which only ever answers "very far". `IntMath.Length` sums in `Int128` and takes an exact integer root. All 44 hand-written `dx*dx+dy*dy+dz*dz` expressions of the simulation use them.
- **Wide field data.** `FieldRock` and `ClusterParent` coordinates and `FieldRules.WorldLimitCells` are `long`; `AddDeposit` takes its limit as a `long`.
- Hardening found on the way: `WorldRules.Serialize` omitted `LegacyRockScale` from the "extended rules" test, so a world with only that flag serialised wrongly.

Slice 2 (not in this change): the `world.scale.bubbles` content block, the galaxy generator with `long` positions and 8 Gm spacing, planets and the heliopause, the system regime of the cruise governor with zones for planets, structures and obstacles, the wide sector key, the client (floating origin at 1.5 Gm, planet impostors, km and Mm in the HUD) and the balance bot comparison with and without the flag.

## Consequences

- Every log up to version 31 reads and replays unchanged; fixtures and golden checksums are unchanged; the state hash mixes nothing new.
- A new log is version 32 and an older client cannot read it.
- The flag exists but is inert until slice 2.

## Verification

- `dotnet test`, fast and slow tiers: every existing assertion passes; only the expected log version (31 to 32) and the test helpers' integer types changed.
- New tests in `LongPositionTests`: narrow and wide `DropItems` and `PickUp` round-trip with the old and the new tag; a log of version 31 refuses a wide position.

## Alternatives considered

- **Widen tags 60 and 61.** Rejected: it would change the bytes of every existing log.
- **Saturating squares everywhere instead of `Int128` lengths.** Kept only for comparisons; lengths that are used as values (rock distance from home) use `Int128`.
