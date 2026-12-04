# 06 Threats and combat

Status: proposal. Reference states: an ancient alien defence network detects industry, sends waves, you defend or strike first, endgame battleship, trade with NPCs. Our implementation is original.

> **Implementation status:** a first version exists ([threat and combat](../prototypes/threat-and-combat.md), [ADR 0008](../adr/0008-remnant-threat-as-signature-driven-waves.md)): machine signatures, a per-system alert meter, warned waves of two enemy types, machine hit points, ammo-fed turrets and an armed ship. Heat and power as signature sources, stealth and quiet-play modules, decoys, fleets with orders, assaults on Remnant nodes, shields and damage types are still design only.

## The Remnant
Dormant automated sentinels left by a vanished civilisation. They are tuned to heat and power signatures above a **threshold** and respond with waves of drones.

## Detection model (the core design hook)
- Each build volume and ship emits a **signature** = heat + power output + radio traffic.
- A system has a **Remnant alert** meter. Signature above the local threshold raises alert; below it, alert decays.
- Players choose between **loud and fast** (high output, frequent waves) and **quiet and slow** (radiators, shielding, stealth modules, lower output).
- Alert thresholds trigger waves; they are never random timer spam.

## Waves

Implemented rules ([ADR 0066](../adr/0066-wave-overflow-and-a-held-first-wave.md), new worlds): a wave never has fewer hit points than the one before. Past the enemy cap of a system (60) the heaviest types take the places and the hit points of the rest are shared among them. The first wave of a system waits for the alert to fill and for a grace (11 and a half minutes on Normal, [ADR 0069](../adr/0069-a-shorter-opening-fair-outliers-and-research-that-does-something.md)), then is held while no powered turret holds ammunition, for at most half the grace; the screen counts down to it.

Losses ([ADR 0068](../adr/0068-a-lost-ship-is-rebuilt-and-a-lost-station-leaves-salvage.md), new worlds): a wrecked ship is rebuilt (25 percent of the hold lost, 20 s without damage), a ship crippled but alive is repaired after 60 quiet seconds, and a destroyed station core leaves half of the station as salvage. Hardcore worlds keep the hard loss.
```mermaid
flowchart LR
  Alert[Alert meter fills] --> Warn[Warning: 90 s]
  Warn --> Wave[Wave spawns at a Remnant node]
  Wave --> Attack[Targets highest-signature structure]
  Attack --> Resolve[Win / retreat / damage]
  Resolve --> Cool[Alert resets partially]
```

- Warning time (default 90 s, scales with difficulty) shown with direction and strength.
- Wave composition scales with alert level and tier: scouts, strikers, bombers, then heavy "bastion" drones.
- Players can **pre-empt**: destroy the Remnant node that spawns the wave (a timed assault with a boss-like guardian).

## Defence options
| Option | Notes |
| --- | --- |
| Fixed turrets | Station modules; cheap, powered, fed ammo by belts |
| Fleet | Frigates on patrol or assigned to a station |
| Shields and armour | Passive resistance, repairable by drones |
| Decoys | Cheap high-signature beacons that draw attacks away from the factory |
| Quiet play | Lower signature and radiators |

## Combat model
- Mostly assisted, first-person flight with turret and gimbal weapons; not a twitch dogfight sim.
- Damage types: kinetic, thermal, EM; armour and shields resist differently.
- Ship AI for fleet: orders (escort, patrol, hold, attack target), formations optional (TBD).
- Friendly fire off in co-op by default.

## Enemy archetypes (illustrative)
| Archetype | Role |
| --- | --- |
| Scout drone | Probes, weak, attracts waves if it escapes |
| Striker | Fast, low HP |
| Bomber | Targets machines |
| Lancer | Long range |
| Bastion | Tanky, shielded |
| Warden | Guardian of a node |

## Endgame
The capstone battleship (see [03-ship-station-builder](03-ship-station-builder.md)) enables an assault on the **core node** of a system and unlocks Remnant alloy.

## Difficulty
Threat frequency, wave size, warning time, and resource richness are independent sliders. A **peaceful** option turns waves into optional raids.

## Open questions
Wave interaction with multiple players' stations, whether quiet play can fully avoid waves. See [12-open-questions](12-open-questions.md).
