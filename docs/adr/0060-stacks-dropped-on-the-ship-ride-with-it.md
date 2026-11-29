# 0060. Stacks dropped on the ship ride with it; log version 34

- Status: accepted
- Date: 2026-11-29
- Area: simulation
- Builds on: [ADR 0038](0038-dropping-items-and-picking-them-up-by-hand.md) (ground stacks, which lie in world space), [ADR 0030](0030-ship-attitude-in-the-simulation.md) (a ship has an attitude and a frame)

## Context

A stack dropped inside a ship lay at a world point. Once the ship flew off, the stack stayed where it fell, a few kilometres behind, and a ship that turned slid under it. ADR 0038 listed this as a cost and left stacks that ride for later. A pilot who puts a crate of ore on the cargo-bay floor expects it to be there after the jump.

## Decision

- **A stack dropped on the player's own ship rides with it.** When a `DropItems` point is inside a module box of the dropper's ship, or within one cell (`FeelRules.RideReachUnits`) of one, the stack stores the ship's structure id and the point in the ship's own frame. Every tick, after the ship has moved, the stack's world place is computed from that frame (`StructureToWorld`, which includes the attitude), so it travels, turns and docks with the ship. A stack dropped anywhere else lies in the world as before.
- **Merging** only joins stacks of the same item that ride with the same ship (compared in the ship's frame) or that both lie in the world (compared in the world), within a cell.
- **Pick-up is unchanged.** It uses the world place, which is kept up to date, so reach, the tractor range and the client's aim all work as before.
- **If the ship's structure no longer exists**, the stack stops riding and lies where it last was.
- **A new legacy flag**, `LegacyRidingStacks` (bit 1 of the fourth flags byte of the world rules). Logs older than version 34 read with it on, so a stack lies where it fell, as recorded. The flag is not a difficulty setting.
- **Hashing.** A riding stack adds a block (`-617`, id, ship, frame place) to the checksum, only when one rides. A world where nothing rides hashes exactly as before the flag existed, and the rules hash as default rules.
- **Log version 34.** It adds no command and no tag; only the world rules change. The log version gate and the flag decide how an old log replays.
- **Client.** No change is needed: the stack's world place moves, and the crate is drawn there. `PickupInfo` gains a trailing `Ship` (the structure id, -1 when the stack lies in the world) for tools and tests.

## Consequences

- Stacks no longer get left behind by a flight, a turn or a dock; the 30-minute life and the cap of 64 stacks are as before.
- A stack on the floor of a docked ship leaves with the ship when it undocks, and a stack dropped beside the hull at a station, outside one cell of it, stays at the station.
- The crate does not turn as a solid: only its place follows the frame (it is an upright box), which is enough for a small crate.
- Costs: up to 64 frame transforms per tick, and only for riding stacks.
- Not decided here: stacks that ride with a station that moves (stations do not move), stacks dropped from a ship that is not the player's, and a crate that tips when the ship turns.

## Verification

- `RidingStackTests`: a stack on the hull rides and one in open space stays, a riding stack can still be picked up after a long flight, a quarter roll turns it about the pivot and a level ship puts it back, riding and ground stacks do not merge, the legacy flag keeps the old behaviour, a world where nothing rides hashes as before, the flag is bit 1 of the fourth byte and combines with the storage flag, a version 34 log replays and a version 33 log reads with the flag on.
- The tests that assert the log version were moved from 33 to 34; `DropTests` and the other old tests pass unchanged.
- Balance bot (`--structures --delay=6`, seeds 20261121, 20261120 and 777), identical to the numbers before this change (the bot never drops a stack): Relaxed 46:19, 46:43, 45:48 (band 44 to 50); Normal 48:15, 49:17, 48:45 (band 48 to 53); Hard 51:41, 55:35, 51:50 (band 51 to 56).
- Full `dotnet test`: 2,269 of 2,269.
- Not seen on screen: a crate riding on the floor of a flying ship.

## Alternatives considered

- **Store the stack in the hold or the interior of the ship.** Rejected: it would change what a drop is (a container) and what the F key picks up; the stack is still a world item that rides.
- **Always ride (no reach test).** Rejected: a stack dropped on a station floor or in a rock field would be dragged off by the next ship that flew near it.
- **Re-parent the client crate to the ship's node only.** Rejected: the sim and a second client would disagree on where the stack is.
