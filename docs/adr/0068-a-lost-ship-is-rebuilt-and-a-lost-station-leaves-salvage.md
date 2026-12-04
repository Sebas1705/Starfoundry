# 0068. A lost ship is rebuilt and a lost station leaves salvage; log version 40

- Status: accepted
- Date: 2026-12-04
- Area: simulation, interface
- Builds on: [ADR 0021](0021-per-module-hit-points-and-structure-defence-rules.md) (module hit points and loss rules), [ADR 0022](0022-command-layer-world-rules-spectator-view-and-agent-bridge.md) (world rules), [ADR 0038](0038-slot-inventory-on-the-person-and-droppable-stacks.md) (stacks lying in space)

## Context

In structure worlds, losing the last cockpit ended the game, and losing the core of a station removed every module, machine and item in it without a trace. One bad wave after an hour of play threw all of it away. The older spec ([core loop](../specs/01-core-loop.md)) already asked for a respawn.

## Decision

New worlds only, behind `LegacyDeath` (value 4 of the fifth flags byte; logs of versions 5 to 39 read with it set). A new world rule, `Hardcore` (value 128 of the same byte, a choice rather than a legacy flag), keeps the old behaviour: one ship, nothing left of a lost station. The new-game screen offers it for the campaign and the sandbox.

### The ship

- Losing the last cockpit **wrecks** the ship: 25 % of every item in the hold is lost (rounded down per item), the ship goes dark and can neither fly, mine, jump nor dock for the content's respawn time (5 s).
- It is then **rebuilt** beside the nearest of the player's stations (those of the same system first), or at the anchor of its system when the player has none, in a place that overlaps no structure and no deposit rock, level and undocked, with its hull full and module damage cleared.
- The cockpit, an engine and a reactor always come back; cargo, mining laser, gun and dock come back where they were lost, if the ship has no other of the kind. Extra modules of a kind the ship still has are not replaced.
- Their normal cost is taken from the hold **as far as the hold has it** (campaign with paid building only), so a rebuild can never be refused. A Mk2 part comes back only if the hold can pay all of it, else the plain part is fitted. The hold is topped up to 10 reactor fuel.
- For 20 s the rebuilt ship takes no damage and draws no fire.
- **Drift repair.** A ship that kept its cockpit but lost its only engine, reactor, cargo module or mining laser to damage is repaired where it drifts after 60 s without an enemy in its system, at the same price. Without it a ship could be alive and unable to ever move or earn again. Modules the player removes by hand are never put back.

### The station

- A destroyed core still takes the station with it. Now half (rounded down per item) of what its modules, machines and belts cost (nothing in free-building worlds) and of everything it held (stock, reactor fuel, machine buffers, crafts in progress, items on belts) floats where the core stood, as dropped stacks marked as salvage. They lie for 30 minutes like any dropped stack and are picked up the same way.
- Salvage stacks make room for themselves under the pickup cap (loose ore goes first).

### Client

- Toasts for the wreck, the rebuild (where, and how much was paid), the repair and the salvage; an amber or red banner with the rebuild or repair countdown; the walking player is put back in the seat.
- The navigation page lists each heap of salvage whatever the antenna range, and the autopilot can fly to it.

## Consequences

- Death is a setback, not the end: only Hardcore worlds, old saves and old logs can show the "ship lost" defeat from combat or collisions. Scenario goals that forbid losses still fail on them.
- The state gains a respawn shield, a repair clock and a list of lost parts per player (hashed and mixed only when set), and a salvage mark on pickups. Command logs move to version 40.
- A player can use a death to travel home for 25 % of the hold. Accepted: the price grows with what is carried.
- The balance bot does not found a second station and cannot rebuild a stripped ship's layout, so a run that used to end in "Lost" now idles to the time limit. Wins are unchanged in the sweep below.

## Verification

- `RespawnTests`: penalty and rounding, delay, rebuild beside a station and at the anchor without overlap, a penniless and stripped ship comes back able to fly and mine, the shield, drift repair and its conditions, salvage amounts, pick-up and free building, Hardcore and legacy worlds, flag round trip and preset ids, log version 40, a version 39 log replays byte for byte, a session with a death replays.
- Balance bot, `--structures --minutes=150`, four presets, delays 6, 12 and 20 s, five seeds: wins are the same as with [ADR 0066](0066-wave-overflow-and-a-held-first-wave.md) alone (Relaxed and Normal 5 of 5 at every delay, Hard 5, 5 and 3, Brutal 0).
- Not verified: how death feels to a player, and the salvage flight by hand.

## Alternatives considered

- **Charge the whole rebuild up front and wait until it can be paid.** Rejected: a wrecked ship cannot earn, so it would lock the game.
- **Rebuild the ship exactly as it was.** Rejected: it would need a stored design and would give back an expensive ship for nothing.
- **Keep the station and only disable it.** Rejected: the core as the thing to defend is what gives waves their weight.
- **Salvage as a wreck structure to cut up.** Rejected: dropped stacks already exist, are saved, drawn and collected.
