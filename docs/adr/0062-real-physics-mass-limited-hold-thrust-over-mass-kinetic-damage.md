# 0062. Real physics: a mass-limited hold, thrust over mass and kinetic damage; log version 36

- Status: accepted
- Date: 2026-11-29
- Area: simulation
- Builds on: [ADR 0052](0052-physical-units-are-a-display-layer-one-cell-is-one-metre.md) (physical units as a display layer; this is its step 2), [ADR 0033](0033-ship-flight-has-inertia.md) (flight with inertia), [ADR 0028](0028-collisions-boost-and-hazards.md) (collision damage by closing speed)

## Context

ADR 0052 made the interface speak metres, kilograms and kilowatts, but the simulation still counted items in the hold, gave every ship the same acceleration and damaged a ship by speed alone. The owner decided to make the three of them real, in the order the spec gave (unit values, hold, acceleration, kinetic damage): `docs/superpowers/specs/2026-11-28-physical-units-design.md`, section 4.2 (P1, P2, P5) and section 12.

## Decision

- **A physics block in `content/core.json`** (`physics`): the mass of every item in kilograms (the table of `physical_units.json`: a lot is 25 kg, hydrogen 2.5 kg, ammo 5 kg), the mass of every module kind (the relative masses of `ship_handling.json` times 25 t), the reference lot (25 kg), the reference ship (172.5 t, the seven-module starter) and the thrust of one engine at 100 percent power (862.5 kN, the reference mass times the old 5 m/s2). It is parsed into integers (grams and newtons), mixed into the content hash **only when present**, and a test pins it to `physical_units.json`. Content without the block has no physics and hashes as before.
- **The hold is limited by mass.** Its capacity is the old item capacity times the 25 kg lot, in grams; what it carries is the sum of the masses of its items (plus the outputs a craft in progress will add). Slots stay as a second, shape limit. The classic belt-factory mode (worlds without structures) keeps its item-count bag. Ore (30 kg) fills the hold slightly before the old count did; hydrogen (2.5 kg) and ammo (5 kg) pack five to ten times denser. `HoldTotal` and `HoldCapacity` stay item counts; the mass readouts are `HoldMassGrams`, `HoldCapacityGrams` and `HoldFillPercent`. Every hold check (mining, drones, drops, depots, the bench, the designer, salvage and the starting kit) goes through one set of helpers.
- **Acceleration is thrust over loaded mass.** `a = F / m` with `F` the engine thrust at the power the ship has (engines, power satisfaction, research bonus, boost, clouds) and `m` the module masses plus the hold of the pilot, in 128-bit integer arithmetic (1 m/s2 is 800/3 thousandths of a unit per tick per tick). The reference ship with one engine and an empty hold gets the old 1,333; the braking limit keeps its old ratio to the acceleration (36 to 18 ticks). The speed limit, the cruise drive and the system drive are unchanged.
- **Collision damage follows kinetic energy.** The safe speed and the reference speed of the content were tuned for the reference ship. A ship of loaded mass `m` hits as if it closed at the speed whose square is the real one times `m / 172.5 t`: the bump threshold and the damage curve use that scaled square. A heavier ship is hurt more, a lighter one less, and a ship at the reference mass takes exactly the old damage.
- **Three legacy flags** in the fourth flags byte of the world rules: `LegacyMassHold` (bit 3), `LegacyMassFlight` (bit 4) and `LegacyKineticDamage` (bit 5), one per rule so each can be measured and, if the owner wants, switched off alone. Logs older than version 36 read with all three on. They are not difficulty settings and are not shown.
- **Hashing.** The flags hash as default rules when off (the golden checksums of legacy worlds do not move); nothing else is added to the checksum, because mass is derived from the hold and the modules.
- **Log version 36.** No command and no tag changes. (35 is the hull-shape work, ADR 0061.)
- **Interface.** The hold gauge, the inventory gauge, the hold tooltip and the cockpit displays read kilograms when the hold is mass-limited; the flight display shows the ship's loaded mass and thrust-to-weight, and a warning line (impacts at N percent) once the ship hits 30 percent harder than the reference ship. Every string is in Spanish and English.
- **Balance bot.** `tools/Starfoundry.Balance` asks the simulation whether the hold is at the mining limit instead of comparing item counts.

## Consequences

- Loading the hold now costs speed: a hold of ore slows the ship, so an overloaded miner is a slow target. A light, empty scout is quicker than the starter and bumps less.
- Hydrogen logistics get easier (denser) and ore logistics very slightly harder; the bands are re-measured below.
- Costs: one pass over the modules and the hold per acceleration and per collision test, only for the pilot.
- Not decided here: thrust that differs per engine kind, fuel mass as part of the hold mass of the reactor (it is counted, because hydrogen sits in the hold), recoil by projectile mass (P6), and a different thrust for a bigger engine module.

## Verification

- `PhysicsTests` (new): the block agrees with `physical_units.json`; content without the block has no physics; the flag bits and their round trip; a mass-limited hold takes light items in bulk and ore before the count; the old count rule under the flag; the loaded mass slows the ship; the reference ship keeps 1,333; a loaded ship reaches less speed and repeats exactly; the impact factor; a version 35 log reads with the flags on and a version 36 log replays; the content hash.
- The tests that assert the log version were moved from 34 to 36; the other old tests pass unchanged (the legacy fixture has no physics block).
- Balance bot (`--structures --delay=6`, seeds 20261121, 20261120 and 777), mm:ss, new rules: Relaxed 46:17, 46:44, 45:47 (band 44 to 50); Normal 48:14, 49:18, 48:47 (band 48 to 53); Hard 51:46, 55:38, 51:54 (band 51 to 56). Before: Relaxed 46:19, 46:43, 45:48; Normal 48:15, 49:17, 48:45; Hard 51:41, 55:35, 51:50. With the three legacy flags on (`--legacy-mass-hold --legacy-mass-flight --legacy-kinetic`) the first seed gives exactly the old 46:19, 48:15 and 51:41. One rule at a time (Normal, 20261121): mass hold alone 48:15, mass flight alone 48:18, kinetic damage alone 48:14. The scripted player never loses a module, so it hardly tests the damage rule.
- Full `dotnet test`: see the pull request.

## Alternatives considered

- **Store the hold as grams.** Rejected: every consumer wants item counts; grams are computed on demand from the counts.
- **One flag for all three rules.** Rejected: the three can be measured one at a time and one could be reverted alone.
- **Per-engine thrust from the module kind.** Rejected for now: the starter has one engine and the research bonus already scales it.
- **Damage by the mass of the rock as well.** Rejected: rocks are far heavier than any ship, so the ship's own energy is what the damage curve should read.
