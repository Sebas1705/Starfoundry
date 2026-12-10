# 0070. A station works from its own storage; log version 42

- Status: accepted
- Date: 2026-12-10
- Area: simulation, content, interface
- Changes: [ADR 0015](0015-cargo-ports-unload-the-hold-onto-belts.md) (what ports take from), [ADR 0029](0029-docking-ship-and-station-are-different.md) (what the stock is for), [ADR 0035](0035-personal-inventory-container-moves-and-reactor-fuel-slots.md) (reactor fuel in stations)

## Context

The ship's hold acted as a wireless global bus. A depot in a station put its goods into the hold of a ship that could be kilometres away, ore ports and cargo ports took from it, station reactors burnt hydrogen out of it and drones filled it. Where the ship was did not matter, so docking had no economic role and a player could not tell where an item came from. The owner decided: items move between ship and station only when docked or near, and a station keeps its own storage that its factory feeds and takes from.

## Decision

The rule is: **a machine, a drone bay or a reactor works on the storage of the structure it is in.** It applies to stations of structure worlds; ships and older kinds of world keep using the hold.

| What | Rule for a station |
| --- | --- |
| Depot | Delivers into the station storage. It stops at two fifths of the capacity for one item and at 90 percent in total, so the player can always put something in. |
| Ore ports and cargo port | Take from the station storage (the cargo port still keeps 10). |
| Drones of the station | Deliver into the storage, same limits as a depot. Drones of the ship still fill the hold. |
| Station reactor | Burns fuel from the storage. The owner's hold or bag counts only while the owner's ship is docked there. |
| Ship reactor | Unchanged: the storage of the station it is docked at, then the hold. |
| Building and blueprints in a station | Paid from the storage first, then from the hold if the ship is at the station (docked, or within build range of a module). Refunds go into the storage, even above its capacity. |
| Founding a station | Paid from the hold. |
| Ship designer, ship modules, jumps, workbench, ship guns | Unchanged: the hold (the ship is where they are). |
| Laboratories, turrets, repair bays | Unchanged: fed by belt only, so by ports, so from the storage. |
| Moving items by hand | `TransferItems` needs the ship docked; `MoveItems` needs it docked or within reach (12 cells). |

Capacities grow to hold a factory's stock: station core 600 (was 60), dock module 100 (was 40), fabrication bay 200 (new), cargo module its hold capacity.

Station templates may carry a starting `stock` (the siege, cold and foundry stations do), so scenarios do not open with a dead factory.

In the client, port and depot status lines name the station storage, a station out of reach shows its storage in a read-only tab of the inventory panel, tips say when a station reactor is dry or a port waits for something the hold carries, and the load key (`.`) leaves in storage what the station's ports use and takes fuel only up to 40.

The command log version is 42. No `Legacy*` flag and no compatibility code is written (owner decision): a save with a factory from an earlier version no longer replays to its checksum and is refused.

## No soft-lock

- The opening is unchanged up to the first port: mine, use the workbench, found the station from the hold, build in it from the hold while its storage is empty.
- Ore, ice and fuel enter the storage only by hand (inventory panel in reach, or docked with `,`), and every station gets a dock module when founded.
- A ship without fuel still reaches its station on emergency power, and once docked the station reactors take from the hold and the ship takes from the storage.
- A lost station leaves salvage that includes half of its storage (ADR 0068); the respawned ship is never refused.
- A storage clogged with one item can be emptied by hand (take it, or throw it into the bin).

## Consequences

- The ship has to visit or stand near its station. Where to put the station relative to the ore now matters, and drones become more valuable.
- Two stores of fuel to watch. In the headless balance bot, time on emergency power in a campaign rose from about 170 to 240 s to about 435 to 520 s.
- Balance (bot, 5 seeds, 2 action delays, before and after): Relaxed 10/10 wins both; Normal 10/10 and then 9/10; Hard 9/10 and then 7/10; Brutal 0/10 both. Winning times are mostly 0 to 2 minutes later. Wave strength is not retuned here.
- The bot now unloads, loads and, when the station is just out of reach of its mining spot, adds a module towards it.
- Checked by `StationStorageTests`, the structure bot tests and the scenario bot tests.

## Alternatives considered

- Keep the hold as the bus and only limit it by range: stations would still have no economy of their own.
- Let reactors and ports fall back to the hold when the ship is near: the source of an item would again depend on invisible distance.
- Cargo shuttles between ship and station: a later feature; it needs the storage first.
