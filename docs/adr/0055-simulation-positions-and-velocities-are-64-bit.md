# 0055. Simulation positions and velocities are 64-bit, with no flag and no log change

- Status: accepted
- Date: 2026-11-29
- Area: simulation, client, tooling
- Builds on: [ADR 0053](0053-world-scale-realistic-spacing-with-a-cruise-drive.md) (world scale; this is the "`long` refactor" of its deferred list), [ADR 0002](0002-deterministic-simulation-core.md) (integer simulation), [ADR 0016](0016-saves-are-the-command-log-replayed.md) (saves are the log)
- Design: [world scale](../superpowers/specs/2026-11-28-world-scale-design.md), section 5 (integer range)

## Context

Positions of the ship, enemies, pickups and projectiles are `int` in units of 1/240 m, deposit and system coordinates are `int` cells, and ship velocities are `int` in thousandths of a unit per tick. An `int` of units reaches 2.1e9 units, 8.9 Mm. A system bubble of 1.5 Gm is 3.6e11 units, the frame of the shared space is 7.7e12 units, and the system cruise of 10 Mm/s is 8e10 in the milli-units of a velocity. None of it fits, so the system bubbles of the design (stage 2, next step) need 64-bit positions first. The previous step of the design recommended doing that as a separate change with no flag, so that the refactor can be judged by one question: does anything that fits 32 bits still come out the same.

## Decision

Positions and velocities of the simulation are `long`. The change is a type widening and changes no value, no rule and no order of operations for a value that fits 32 bits.

- **Widened** (about 40 members): `Player` `X/Y/Z`, `StepDx/Dy/Dz` and `VelX/VelY/VelZ` (and the matching `PlayerInfo` fields), `Deposit` `X/Y/Z` and `DepositInfo`, `OrePickup` and `Projectile` position and velocity, `PickupInfo`, `ProjectileInfo`, `ImpactEvent`, `ShotEvent`, `Enemy` and `EnemyInfo`, `StarSystem`, `GeneratedDeposit`, `GeneratedObstacle`, `DepositPosition`, `ShipVelocityMilli`, the world limit (`WorldLimit`, `FieldContent.WorldLimitUnits`, computed in 64 bits) and the generators' position lists. Structure origins, obstacle states and the view origin were already `long`.
- **Not widened, on purpose**: station-grid and structure-local cells (`Machine`, `BlueprintMachine`, the module keys, `StructureGrid`: bounded by `InLocalBounds`), `Attitude` (a quaternion), thrust (`ThrustX/Y/Z`, bounded by `PlayerRules.ThrustScale`), the sub-unit remainders (`VelRem*`, `ThrustRem*`: below 1,000), the aim direction, the field generator's `FieldRock` and `ClusterParent` coordinates (sector-relative values far below 2^31 at the field size of ADR 0054), and the hash inputs of the client's rock views.
- **The log**: the command encoding does not change and no log version is added. The only commands that carry a position, `DropItems` and `PickUp` (tags 60 and 61), keep their 32-bit fields on the wire: the records take `long`, `CommandCodec` writes `(int)` and `IsWellFormed` is false for a position that does not fit, so a command that cannot be stored is refused at the door rather than saved wrongly. Widening them to 64 bits on the wire is a log version, taken with the next step (below).
- **The state hash does not change**: `BeltNetwork.Checksum` already mixes every value as a `long`, and sign extension of an `int` is the value itself, so the 32-bit and 64-bit hashes of the same state are equal. No golden checksum moves and no legacy flag is needed. The save format is the command log, so it does not change either.
- **Arithmetic**: every product and square that could overflow was already taken in `long`; the widening only removes `(int)` casts of results and carries the sub-unit remainder in an `int` (`rem = (int)(acc % 1000)`). Squares of velocities in milli-units overflow `long` above about 3e9 per axis (a speed of 12.5 km/s), which no existing world reaches; the next step must take them in units or `Int128` (listed below).
- **Client and tools**: the view math already subtracts in `long` before converting to float (ADR 0053 stage 1), so almost every client call site compiles unchanged through the implicit widening. A handful of sites needed a type change (bot steering and the velocity delta of the flight feel) and the rock view hash takes the low 32 bits of a cell exactly as before. The balance bots work in the 320 m working area and cast their local build cells to `int`.

## Verification

- `dotnet test` (fast and slow tiers): every replay, golden-checksum, save round-trip and bot test passes with no assertion changed. Test code only changed types (`int` locals and helper signatures to `long`).
- New `LongPositionTests`: the types hold values past 32 bits; `ISqrt` is exact at 3 x (1.5e9)^2; `DropItems` and `PickUp` encode at the `int` limits and are refused beyond.
- Balance bot, seeds 20261121, 20261120 and 777 at 6 s per action, identical to the figures of [ADR 0054](0054-rock-scale-rocks-sectors-and-clusters-at-realistic-size.md): see Consequences.
- `dotnet build game` compiles and the Godot headless self-checks pass.

## Consequences

- A world can hold a position up to 9.2e18 units, 3.8e16 m. Nothing yet creates one: `AddDeposit` and the world limit still bound the world to what the field's `WorldLimitCells` says, and the generator places systems as before.
- The command log is unchanged for every existing log; old logs replay byte for byte.
- A position that needs more than 32 bits in a `DropItems` or `PickUp` is refused, which cannot happen until a bubble is larger than 8.9 Mm.

## Next step (system bubbles, ADR 0056 or later; not in this change)

1. A log version that writes the positions of `DropItems` and `PickUp` in 64 bits (versions before it read 32).
2. Squares of speeds and distances in `CruiseTarget`, `CruiseCap`, the flight governor and the collision tests taken in metres or `Int128`, with limit tests.
3. Systems as bubbles of 1.5 Gm in a frame 8 Gm apart, the bubble radius as the system zone of the cruise governor, planets, structures and obstacles as governor zones, behind a world flag.

## Alternatives considered

- **One change with the bubbles.** Rejected: the diff of a type refactor hides behaviour changes; as a separate change it is judged by "nothing moves".
- **Widen the log fields now.** Rejected: it changes the encoding of existing logs for no value that exists yet.
- **`Int128` for positions.** Rejected: `long` reaches 3.8e16 m, 4 light years at 1/240 m is the whole range, and the design keeps strategic distances as a display value.
