# 12 Open questions

Update this file in the same change as any decision. Move resolved items into an ADR.

## Needs owner decision
1. ~~Engine~~ Decided: Godot 4 with C#, see [ADR 0001](../adr/0001-engine.md).
2. **Name:** "Starfoundry" is a working title. A web search on 2026-11-19 found no game or studio with that exact name, but close names exist (Starfactory on itch.io, Obelisk Foundry, Foundry, StarWorks, Astrofactories). Still needs a real trademark search (USPTO, EUIPO) and a domain check before any store page or art.
3. **Art direction:** stylised low-poly (assumed) vs realistic.
4. **Scope:** solo-only first, or co-op in the vertical slice?
5. **Distribution:** Steam Early Access, Epic, itch.io demo; owner-only account steps.
6. **GitHub:** repo visibility (public vs private) and org.

## Design
- Tier count (four proposed) and gates.
- Belts: individual items vs lane buckets for performance.
- Fluids: pressure model or simple flow.
- Flight: fuel for basic thrust? Assisted autopilot detail.
- Docking (ADR 0029, a proposal; ADR 0041 makes the dock module the only port and gives every ship and station one): ports on a dock module (before ADR 0041: the core, the cockpit flanks and a dock module); range 12 cells and 12 units a tick; stock of 60 + 40 per dock + cargo. TBD: several ships per port rules, ship-to-ship docking, stations powering a docked ship's machines, depots and ports that use the station stock, a fee or an exchange with traders.
- Ship attitude (ADR 0030, a proposal): a quaternion command, about 15 degrees of docking alignment, the pilot seat as pivot. TBD: ship against station and ship against ship collision, docking with a yawed or upside-down port, a turn rate limit in the simulation, a pivot that survives losing the cockpit.
- Flight feel (ADR 0033, a proposal): 36 ticks to full speed and 18 to stop at one engine, a hit sphere per rock at 155 percent of its radius plus half a cell for the hull, deposits solid. TBD: whether the numbers feel right by hand, a Mk2 engine module, a setting to reduce the camera effects, a rock that shrinks when hit, the assisted docking approach tuned for the ramp.
- Personal inventory (ADR 0035, a proposal): a bag of 24 slots (stacks of 100, fuel cells 20), reach of 12 cells, one move command for the bag, hold, stock, reactor slot and machine buffers, auto-feed per reactor (default the hold). TBD: item weight, crates and dropping items in the world, picking up from the world on foot, turret ammo and drone slots as containers, the bag after a ship loss (kept in the first version), a second player's bag, whether stack sizes should scale with research.
- Station storage ([ADR 0070](../adr/0070-a-station-works-from-its-own-storage.md)): whether wave strength on Normal and Hard needs retuning (the balance bot loses a few more runs), whether hauling should be automated between ship and station or between stations (supply routes), and whether storage needs its own modules or filters.
- Saves across releases ([ADR 0071](../adr/0071-saves-are-a-state-snapshot-and-a-command-tail.md)): a save is refused by a build whose state layout differs. Before saves are promised to players across updates it needs a versioned state format or the whole log kept as a fallback.
- Inter-system travel: lanes only or open jump.
- Finite vs regenerating asteroids.
- Quiet play: can a player avoid waves entirely?
- Fleet AI depth (formations, orders).
- Trade: static NPC prices vs simple market.
- Factions: scope and timing (post-MVP assumed).

## Technical
- Fixed-point vs integer-only simulation in the chosen language (ADR 0002 sets determinism as the goal).
- Content format (JSON vs binary) and schema language.
- Networking transport (engine built-in vs Steam sockets).
- Host migration, dedicated server, cross-play.
- Maximum build volume size at target performance.

## Research gaps
Reference specifics we could not read: recipes, resource list, module stats, system count, co-op cap, modding. Verify by playing the reference or reading the official wiki ([unofficial wiki](https://mainsequenceguide.wiki/game/) not yet reviewed) before treating any comparison as fact.

## Pilot feedback round (2026-11-24)
See [the spec](../superpowers/specs/2026-11-24-pilot-feedback-round-design.md).
- What "antenna" meant in the ship-editing request: sensor antenna types, or ship designs and hull types in general (the spec covers both).
- Hold overflow while mining: surplus drifts as collectable pickups (proposed) versus jettisoned or voided.
- Mining pace: raise yield and retune enemy pressure so Normal stays near 49 minutes, versus a faster game.

## Infinite rock field (2026-11-26, ADR 0040)
- Systems on the sector grid (an infinite galaxy of named systems with lanes, depth and jump goals) versus the finite campaign galaxy plus an infinite rock field.
- Obstacle kinds, hazards and wrecks in the field (the scheme supports them; only resource asteroids are generated now).
- A floating origin for the renderer: float positions lose precision hundreds of thousands of cells from home.
- Whether a scanned rock should stay revealed after its sector is forgotten (today it must be scanned again).

## Clustered rock fields (2026-11-27, ADR 0046)
- Chosen for now, to tune with play: super-sectors of 800 cells, the study's core rates, 0.8 percent giants, radius 250 percent. The ore scale of a cluster against a late-game ore demand nobody has measured: one number, `unit_amount`.
- Clusters are visible from afar as a glow before any scan (a design choice); a survey item or a discovery rule is the alternative.
- Not done: a floating origin, a bias toward the galactic plane (clusters are a 3D volume, the home galaxy is flat), cluster markers on the map and the scanner readout beyond the tooltip and the scan toast.

## Resource fields, lighting and the route (2026-11-27, studies)
See the [resource fields study](../superpowers/specs/2026-11-27-resource-fields-design.md), the [lighting study](../prototypes/lighting-study.md) and the [improvement route](../superpowers/specs/2026-11-27-improvement-route.md). All proposals.
- Fields: the gap between clusters (800, 1,000 or 1,300 cells), the ore scale of a cluster, how rare giants are, the rock radius scale, a bias toward the galactic plane, and whether clusters are visible before a scan.
- Look: a shadowed key light, star-coloured sun, lower ambient and lamp-lit interiors are now in (a *proposal* look, [lighting pass](../prototypes/lighting-pass.md)); still open for the owner: is the darker mood right, the default level (Medium), a Compatibility renderer target and a client-only versus content-file star light table.
- Floating origin: keep the 4,000,000-cell world limit or cap it until the origin shift exists.
- Route: the hand-test pass, audio listening, minimum hardware, accessibility target, save promise and the co-op go or no-go.

## Multi-cell machines, large modules and the small dock (2026-11-27)
See [the design](../superpowers/specs/2026-11-27-multicell-and-large-modules-design.md) and [ADR 0047](../adr/0047-the-dock-is-a-small-collar-on-a-module-face.md) (stage 1, built).
- Large modules (ADR 0051, built): the 15 percent discount and the research cost are proposals; spans in templates and scenarios, and spans saved in designs.
- Multi-cell machines (ADR 0050, built): the price, throughput and research cost of the four machines are proposals; whether turrets, walls and repair bays may get footprints; whether a footprint may cross a module seam.
- Whether a collar may also sit on a roof or a floor (vertical docking), and whether a ship that docks from its nose needs a second collar variant.
- Stage 2 and 3 are proposals: the machine footprint size limit (4 x 4), the price and throughput of the large machines, the span discount (0.85), which module kinds may be large, and the research node that gates them.

## Hull shapes (2026-11-27)
See [the spec](../superpowers/specs/2026-11-27-hull-shapes-design.md) and [ADR 0061](../adr/0061-hull-shapes-cut-the-module-box.md) (step B, built: 26 shapes on hull, cargo, workshop, reactor, drone bay, shield and defence modules; step A is the drawn-only [visual pass 3](../prototypes/visual-pass-models.md#visual-pass-3-hull-curves-ships-and-stations)).
- Decided in ADR 0061: a shape and a turn on a module, free of cost, hit points and mass, no research gate. Still open: ring and bend pipe sections, slopes steeper than 1.2 cells, shapes on a core, a dock or a shipyard, partial faces that meet a matching neighbour, and whether shapes should cost or weigh something once the physics work lands.
- The module turn of the editor's rotate tool is still only kept on the client; a shape carries its own turn in the shape code, so a shaped module turns with it.
- Scale: a deposit rock is smaller than one module (8 cells) and a ship is 40 cells long and 5 : 1; a bigger rock radius, a lower module height or a wider starter footprint are sim-level choices listed in the visual pass.

## Opening and balance outliers (2026-12-04)
See [ADR 0069](../adr/0069-a-shorter-opening-fair-outliers-and-research-that-does-something.md).
- Whether a station at about minute 3.5 and a large smelter worth four small ones feel right needs play; the balance bot uses neither large smelters nor heavy cannons.
- Ship modules can reach 120 percent more hit points with all hull research. Whether that is too much late in a game is open.
- `Carbon processing` is only a machine hit point bonus in structure worlds; it could unlock something there.

## Losing a ship or a station (2026-12-04)
See [ADR 0068](../adr/0068-a-lost-ship-is-rebuilt-and-a-lost-station-leaves-salvage.md).
- Whether 25 percent of the hold, 5 s, a 20 s shield, 60 s for the drift repair and half as salvage feel right needs play.
- A death is a cheap way home. Whether it should cost more far from a station is open.
- Extra cargo modules and weapons are not rebuilt; rebuilding from a saved design could replace that.

## Wave strength and the first wave (2026-12-04)
See [ADR 0066](../adr/0066-wave-overflow-and-a-held-first-wave.md).
- Past the enemy cap waves grow without a ceiling, so an endless game ends once the defence cannot grow with it. Whether late growth should flatten, or the cap should rise, needs play.
- Whether a grace of 11 and a half minutes (5 and a half to 13 and a half by preset, ADR 0069), a hold of half the grace and the amber countdown feel right to a human.

## Saves (2026-11-28)
See [ADR 0049](../adr/0049-save-slots-checkpoints-and-slot-files.md) and [saves](../prototypes/saves.md). All proposals.
- Checkpoints: how many are kept per game (6 now), the gap between event checkpoints (30 s) and the timer (5 minutes), whether a checkpoint should also be taken on arrival in a new system and before the first wave, and whether the player should be able to pin one so it never rotates (duplicating it does that today).
- Whether the end screen should also list every save of the game (it only has the one button, Reload last checkpoint, and the full screen is under the pause menu).
- Cloud saves and a share-a-save export.

## Physical units (2026-11-28)
See [the design](../superpowers/specs/2026-11-28-physical-units-design.md) (step 1, the display layer, is decided; step 2, real physics, is a proposal).
- Whether 1 cell = 1 m and one linear scale for the galaxy (systems 1.8 km apart) stay, or the galaxy gets a strategic scale 1,000 times larger.
- The item lots (about 25 kg per item, hydrogen 2.5 kg, ammo 5 kg), the power unit (100 kW) and the walking speed (4 m/s).
- Which real-physics changes to build (hold capacity by mass, acceleration from mass and thrust, kinetic collision damage) and in which order; whether balance may move.
- An imperial display option: not in step 1.

## World scale (2026-11-28)
See [the design](../superpowers/specs/2026-11-28-world-scale-design.md) and [ADR 0053](../adr/0053-world-scale-realistic-spacing-with-a-cruise-drive.md). Stages 0 and 1, a first slice of stage 2 (distances, the cruise drive, nav in km) and the rock scale ([ADR 0054](../adr/0054-rock-scale-rocks-sectors-and-clusters-at-realistic-size.md): rocks, sectors, clusters, scanner) are built; the `long` position refactor ([ADR 0055](../adr/0055-simulation-positions-and-velocities-are-64-bit.md)) is built; the system bubbles with planets and the system cruise ([ADR 0056](../adr/0056-system-bubbles-wide-wire-and-128-bit-safe-geometry.md)) are built in the simulation (the client does not draw them yet); light years are deferred. The other numbers are proposals. It replaces the first physical-units question above for the galaxy: the local scale stays, the spacing grows.
- Whether planets and moons should ever offer something (ice, gas, a base) or stay nav targets and danger zones.
- Whether a jump should need a gate structure (we propose none: the jump drive is the gate).
- Whether system cruise at 10 Mm/s (3.3 percent of the speed of light) is acceptable fiction, or 3 Mm/s with a longer trip.
- Whether the field limit of 600 km around each anchor and the 100 km cluster spacing feel right once flown.
- Bubbles (ADR 0056): whether the ore distance thresholds should be measured from each system's anchor instead of from home (today a far system's ore is as rich as the nearest one's), whether stations should be solid for other ships in the system regime, and whether planets and the heliopause need more than a wall (a bounce, a warning, a damage).
- Whether the 8 Gm spacing and the 10 Mm/s system cruise feel right once flown (a bubble is crossed in about 150 s plus spin-up and braking).
