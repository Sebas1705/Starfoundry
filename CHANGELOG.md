# Changelog

All notable changes to Starfoundry are listed here, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the version numbers follow [Semantic Versioning](https://semver.org/) (the number lives in the `VERSION` file; see [docs/release.md](docs/release.md)).

How this file is kept: every pull request that a player can notice adds one line under `## [Unreleased]`, in the section that matches its conventional-commit type (`feat` is Added, `fix` is Fixed, a behaviour change is Changed, `perf` is Changed). Cutting a release renames `Unreleased` to the version and date and opens a new empty `Unreleased`. The published release notes are the matching section of this file.

## [Unreleased]

First public build: no version has been released yet (`VERSION` is 0.1.0). The list below summarises the work merged so far, from the conventional commits of `main`.

### Added

- The hold you can see ([ADR 0065](docs/adr/0065-roomy-starting-hold-and-a-hold-you-can-see.md)): the items of the hold lie as piles on the floors of the ship's cargo modules, bigger for more items, each with a chip that names and counts it; every cargo cell shows its share, and the pieces are instanced and capped. Client only.
- A roomy starting hold ([ADR 0065](docs/adr/0065-roomy-starting-hold-and-a-hold-you-can-see.md)): a new ship holds 800 lots (20 t) instead of 400 (10 t), and every cargo cell adds 800; the editor stat panel agrees; new worlds only, behind the `LegacyHoldSize` flag and log version 38.
- Ore clouds ([ADR 0063](docs/adr/0063-ore-clouds-zones-of-thin-medium-and-rich-loose-ore.md)): the rock field has zones of thin, medium and rich loose ore (never empty), regions that favour one ore, and a starter cluster 18 to 24 km from every system anchor, so a fresh game shows rocks in scanner range at once (before: none in 22 of 30 starts) and more ores early; new worlds only, behind the `LegacyOreClouds` flag (log version 37). `tools/Starfoundry.FieldStudy` gains `start` and `clouds` sections.
- Hull shapes ([ADR 0061](docs/adr/0061-hull-shapes-cut-the-module-box.md)): a module of a ship or a station can be chamfered, bevelled, rounded, barrelled or turned into a pillar, an eave or a ramp, from the blueprint editor; a shape is free, cuts the hit volume and the floor to match, is drawn cut with plated edges (the walking body stays inside), and needs a straight face where another module or a docking collar attaches; new worlds only, behind the `LegacyHullShapes` flag (log version 35).
- Stacks dropped on your ship ride with it ([ADR 0060](docs/adr/0060-stacks-dropped-on-the-ship-ride-with-it.md)): a stack dropped inside or against the hull keeps its place in the ship's frame and flies, turns and docks with it instead of staying behind; new worlds only, behind the `LegacyRidingStacks` flag and log version 34.
- Station wall skins ([ADR 0059](docs/adr/0059-station-walls-wear-four-skins.md)): station modules wear one of four wall looks (panelled, ribbed, plinth, banded), chosen from the module kind and place; the core and the dock stay panelled. Client only, no log or save change.
- Ship designs that come with the game ([ADR 0058](docs/adr/0058-ship-designs-ship-with-the-game.md)): a miner, a hauler, a gunship and a scout list as read-only "Built-in" designs in the blueprint editor, load into the draft and apply on the docked starter ship like any design; duplicate one to edit your own copy. Client only, no log change.
- Storage crate: a one-cell machine that keeps items of any kind up to a capacity, filled and emptied by hand from the inventory panel or by a belt that ends at it, for stations and ships; new worlds only, behind the `LegacyStorage` flag and log version 33 ([ADR 0057](docs/adr/0057-the-storage-crate-keeps-items-in-a-machine.md)).
- Level 8, Heavy Foundry: a pre-built station with a 3x3 workshop and a 2x2 cargo large module, a large smelter and a turned long assembler across the floor seam; templates can now carry large modules (`spans`) and turned machines ([ADR 0051](docs/adr/0051-large-modules-are-spans-of-ordinary-cells-with-a-joined-floor.md), [ADR 0050](docs/adr/0050-machines-cover-several-cells-in-irregular-footprints.md)). The balance bot plays it (won at 3:42), and its content hash only changes when a template uses them.
- System bubbles ([ADR 0056](docs/adr/0056-system-bubbles-wide-wire-and-128-bit-safe-geometry.md)): systems 1.5 Gm wide and 8 Gm apart with up to three planets each, a system cruise of 10 Mm/s with a governor that brakes it before the rock field, planets, other ships' structures and the heliopause, and the wide sector key. Log version 32 writes dropped, picked-up and founded positions in 64 bits when they need it; `LegacySystemBubbles` (and logs up to version 31) keeps the 100 km world and replays byte for byte. The balance bands do not move. The client does not draw planets or the new HUD yet.
- Simulation positions and velocities are 64-bit (`long`) so a system bubble of 1.5 Gm fits, with no flag and no change to the log, the state hash or any existing replay ([ADR 0055](docs/adr/0055-simulation-positions-and-velocities-are-64-bit.md)).
- The seams inside a large module are open: no wall, door frame or end ring between two cells of a span, a continuous floor, and the walking body passes along the whole joint ([ADR 0051](docs/adr/0051-large-modules-are-spans-of-ordinary-cells-with-a-joined-floor.md), visual pass); `Gallery.tscn --focus=span-demo`.
- World scale slice (ADR 0053): systems and rock clusters kilometres apart (100 km), ore farther out, a bounded rock field, a 150 km nav range with cluster contacts, and the cruise drive (`N`, 3 km/s, research `cruise_drive`) with a governor that brakes it before any system or cluster; behind `LegacyWorldScale` and log version 30.
- Rock scale (ADR 0054): rocks of 33 m to 1.6 km by size class in sectors of 10 km and clusters of 4 to 10 km radius, a 40 km scanner, a 150 km camera far plane and a thinner fog; behind `LegacyRockScale` and log version 31. Ore, mass and rock counts are unchanged and the bot bands do not move.

- Windows release pipeline: a one-command local build (`tools/release/build-windows.ps1`), a portable zip, an Inno Setup installer, SHA-256 checksums and a manual or tag-triggered GitHub Actions release workflow that only drafts a release ([ADR 0048](docs/adr/0048-windows-release-pipeline.md)).
- Application icon, product version in the main menu, the Credits page and the window title.
- Clustered rock fields with voids, size classes and giant rocks, drawn with batched meshes ([ADR 0046](docs/adr/0046-clustered-rock-fields-with-voids-size-classes-and-giants.md)).
- Realistic, varied item models, item piles on the ground, a belt preview and more detail on turrets and walls.
- Lighting pass: star-coloured shadowed key light, rim light, glare, interior lamps and a graphics quality setting.
- Hull curves pass: rounded ship shoulders, swept wings, chamfered station roofs and round frames.
- Visual pass on the interface: editor panels, toasts, inventory and star map; exterior hardware for modules, machines and belts.
- Blueprint editor for ships and stations, with saved designs, a walkthrough and foot tools ([ADR 0043](docs/adr/0043-stations-are-edited-as-blueprints-with-applyblueprint.md), [ADR 0044](docs/adr/0044-the-station-interior-is-drawn-on-a-floor-plan.md), [ADR 0045](docs/adr/0045-saved-blueprints-live-in-user-data-and-the-walkthrough-is-client-only.md)).
- Dock modules as the only docking ports, antenna variants, heavy cannon and flared walls ([ADR 0041](docs/adr/0041-ship-and-station-dock-through-a-dedicated-dock-module.md), [ADR 0042](docs/adr/0042-antenna-variants-heavy-cannon-and-flared-walls.md)).
- Infinite rock field generated on demand ([ADR 0040](docs/adr/0040-infinite-rock-field-generated-on-demand.md)); ships hold modules only, automation belongs to stations ([ADR 0039](docs/adr/0039-ships-hold-no-automation-stations-do-and-the-workbench-is-slow.md)).
- Dropping items and picking them up by hand ([ADR 0038](docs/adr/0038-dropping-items-and-picking-them-up-by-hand.md)); personal inventory and reactor fuel slots ([ADR 0035](docs/adr/0035-personal-inventory-container-moves-and-reactor-fuel-slots.md)).
- Key rebinding page, bundled fonts, an external-assets policy and a Credits page ([ADR 0037](docs/adr/0037-external-assets-policy.md)).
- Controls redesign around one ship computer (`Tab`), the arsenal bar and weapons as hardpoint modules with the shipyard designer ([ADR 0032](docs/adr/0032-weapons-as-hardpoint-modules-and-the-shipyard.md)).
- Flight inertia, solid deposits and engine research ([ADR 0033](docs/adr/0033-flight-inertia-solid-deposits-and-hit-volumes.md)); free fire with recoil and resource density ([ADR 0036](docs/adr/0036-free-fire-recoil-hold-overflow-and-resource-density.md)).
- Scenarios and goals, seven campaign levels, new materials and goal types ([ADR 0025](docs/adr/0025-scenarios-and-goals.md), [ADR 0034](docs/adr/0034-optional-material-chains-and-read-only-goal-types.md)).
- Ship attitude, docking alignment, the galaxy with obstacles, world rules and difficulty presets ([ADR 0030](docs/adr/0030-ship-attitude-in-the-simulation.md), [ADR 0028](docs/adr/0028-world-generation-obstacles-and-collisions.md), [ADR 0023](docs/adr/0023-world-rules-and-difficulty.md)).
- Test tiers (fast and slow CI jobs), a determinism analyzer, an agent play harness and movie capture.

### Changed

- Simpler guidance ([ADR 0064](docs/adr/0064-rock-marks-are-opt-in-and-one-rock-distance.md)): the marks on rocks and deposits are off until you ask (tap `O` or press the new `MARKS` button under the speed readout; hold `O` to peek; the choice is saved as `rock_marks`), and the markers that remain are smaller, fainter and fewer. Threats, the docking port, the gate and the guided steps still point the way.
- Real physics ([ADR 0062](docs/adr/0062-real-physics-mass-limited-hold-thrust-over-mass-kinetic-damage.md)): the hold is limited by the mass of what it carries (kilograms, a lot is 25 kg), a ship accelerates with engine thrust over its loaded mass (a full hold of ore slows it) and a collision deals damage by kinetic energy relative to the 172.5 t reference ship; the cockpit and the HUD show the hold in kilograms, the ship mass, thrust-to-weight and a heavy-impact warning. New worlds only, behind `LegacyMassHold`, `LegacyMassFlight` and `LegacyKineticDamage` and log version 36.
- Rebalanced pacing (Normal takes about 49 minutes; Hard needs 13 waves at 120 percent enemy scaling).
- Construction happens on the floor of fabrication bays; the starter ship has a workbench instead of a factory ([ADR 0031](docs/adr/0031-construction-rules-fabrication-bays-and-floor-building.md)).
- Performance work on rock rendering and the simulation tick.

### Fixed

- Rock distances disagreed (a mark said 19 m where the hazard line said 1 m): the marks, the target card, the selected-deposit line, the Nav list and the hazard warning now all read the gap from the hull to the rock's surface, through one function, and say so ("to surface").
- Release pipeline: the temporary solution for the Godot export is now always a `.sln` (`dotnet new sln --format sln`), because the .NET 10 SDK on GitHub runners wrote a `.slnx` and the export stopped with "Could not find solution".
- The walking body now respects the drawn hull shell (floor and ceiling chamfers, nose, tail, door frames, station walls).
- Workbench interaction priority, the dock assist cancel, the sandbox cost label and a launch-flag bug found by the headless playability run.
- Warnings about solid rocks, impact speed display and the computer tabs staying in place.
