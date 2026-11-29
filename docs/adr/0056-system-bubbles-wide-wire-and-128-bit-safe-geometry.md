# 0056. System bubbles: wide positions on the wire (log version 32), 128-bit-safe geometry, planets and the system regime of the cruise governor

- Status: accepted (the simulation side and the client work are built; see the status note)
- Date: 2026-11-29
- Area: simulation
- Builds on: [ADR 0055](0055-simulation-positions-and-velocities-are-64-bit.md) (64-bit positions; its "Next step" list), [ADR 0054](0054-rock-scale-rocks-sectors-and-clusters-at-realistic-size.md) (rock scale), [ADR 0053](0053-world-scale-realistic-spacing-with-a-cruise-drive.md) (cruise drive and governor)
- Design: [world scale](../superpowers/specs/2026-11-28-world-scale-design.md), sections 5 and 6

## Context

The design makes every system a bubble of 1.5 Gm, 8 Gm apart in one frame, with planets, structures and obstacles as zones of the cruise governor. ADR 0055 widened positions to `long` and listed what had to follow: a log version that writes positions in 64 bits, squares of distances and speeds that do not overflow at bubble scale, and the bubbles behind a world flag. Doing all of it at once would hide behaviour changes in a very large diff, so the work is split in two slices.

## Decision

### Slice 1 (merged earlier): the wire, the arithmetic and the flag

- **Log version 32.** `DropItems` and `PickUp` keep tags 60 and 61 when every coordinate fits 32 bits (so every existing log is byte-identical and still reads); a position that does not fit uses the new tags 74 and 75 with 64-bit fields. A log older than 32 cannot hold the new tags and a position that needs them is refused when writing such a log.
- **World flag `LegacySystemBubbles`** (bit 128 of the third flags byte). The reader sets it for every log older than version 32; a new log leaves it off.
- **128-bit-safe geometry.** `IntMath.Dist2` is exact while it fits a `long` (so every legacy value is unchanged) and saturates at `long.MaxValue` beyond, which only ever answers "very far". `IntMath.Length` sums in `Int128` and takes an exact integer root.
- **Wide field data.** `FieldRock` and `ClusterParent` coordinates and `FieldRules.WorldLimitCells` are `long`.

### Slice 2 (this change): the bubbles

**Content.** The optional `bubbles` object of `world.scale` (it needs the `rocks` block and a field with clusters, and is part of the content hash only when present):

| Key | Value in `core.json` | Meaning |
| --- | --- | --- |
| `spacing_cells` | 8,000,000,000 | grid spacing of the systems (jitter a quarter of it, so bubbles never touch: at least 4 radii) |
| `radius_cells` | 1,500,000,000 | the bubble: `SystemAt` and the heliopause |
| `world_limit_cells` | 40,000,000,000 | the frame of the ship, stations and enemies (replaces the field's limit) |
| `planets` | weights 25/35/25/15 for 0 to 3 planets, centres 250 to 1,200 Mm from the anchor, radii 1.5 to 40 Mm, gap 20 Mm, zone 100 km | planets from the system seed, apart from each other and from the rock field |
| `cruise` | 8e7 units per tick (10 Mm/s), spin-up 480 ticks, braking 600 ticks, doubling every 30 ticks | the system drive |

The loader rejects: unknown keys, a bubble that would touch its neighbour, a frame that does not hold four spacings, a frame past the sector key (4.19 million sectors a side), a planet inside the rock field or outside the bubble, a system cruise slower or softer than the field cruise, and `bubbles` without the rock scale.

**Galaxy.** With bubbles the systems sit on the usual jittered grid but at 8 Gm and with `long` positions (positions up to about 3.4e10 cells, a little flatter than wide). The lane graph is built on 128-bit squared distances. `Galaxy.SystemAt` takes the nearest anchor within the bubble radius in 128 bits. Planets (`Galaxy.Planets`, `PlanetsOf(system)`) come from a generator of their own (seed, system), so the deposits and obstacles of a galaxy do not depend on them; every planet is outside the rock field and inside its bubble, and planets keep a gap. The anchors, deposits and obstacles keep their working-area geometry (the 320 m system radius).

**Cruise governor, two regimes.** The governor stays a function of the position only.

- *Field regime*: within the rock field region of an anchor (field radius, the reach of a cluster and its zone: about 650 km) the governor of ADR 0053 applies unchanged, capped at the field cruise speed. This also covers every obstacle, which lives inside the working area.
- *System regime*: farther out the cap is the system cruise speed and every zone has a braking curve at 70 percent of the system braking. The region of the nearest anchor, a planet (surface plus 100 km) and the structure of another ship end the curve at the **field cruise speed**, so the ship arrives at the edge of the zone slow enough to carry on in the field regime; inside the planet's zone the field curve ends at rest at the surface. The heliopause ends the curve at rest. The speed squares are `Int128`; `CruiseCap` sheds an excess at the system braking rate. The system drive spools: its acceleration grows with the speed (it doubles every 30 ticks) up to the acceleration limit.
- *Walls*: a ship that reaches the heliopause (a move that would leave the bubble) or a planet is put on the surface with its speed gone, so nothing flies through a planet after the governor has dropped cruise below the drop-out speed.

**Wide sector key.** Worlds with bubbles key their rock sectors with `SectorField.WideKey` (bit 63 set, 23 bits for each horizontal axis and 17 for the vertical one); `Unkey` reads both, and a wide key can never equal a legacy key. Sectors are not even asked for when the ship is farther from every anchor than the field region plus the load radius.

**Wire.** `FoundStation` carries `long` cells; a station that does not fit 32 bits uses the new tag 76 (refused in older logs), otherwise tag 34 as before. No new log version is needed: tags 74, 75 and 76 are all version 32, and no existing byte changes.

**Legacy.** `LegacySystemBubbles` gates all of it (galaxy, regime, wide key, world limit, planets). The reader sets it for logs of versions 5 to 31, so they replay byte for byte; the state hash mixes nothing new; the golden checksums do not move. The balance tool has `--legacy-bubbles`.

### Client work still to do (not in this change; the client compiles and plays the world, but does not draw or announce it)

- Planet models and a far impostor (a planet is 1.5 to 40 Mm in radius), with the star as the light source.
- The system regime in the HUD: speed in km/s and Mm/s, the spool-up, the zone and heliopause brake hints, the cruise-allowed readout beyond the field.
- The map and the navigation computer at gigametre scale (planets, anchors, the heliopause, other systems); labels in Mm and Gm.
- The floating origin rebase at 1.5 Gm: the work of the design's section 6 is stage 1 code, but it has not been exercised beyond 40 km.
- The scanner and the nav range need a pass for the far void.
- The ghost of a station far from the origin (wide `FoundStation`), the key hints for the system drive, the sky of a bubble (the other stars are 8 Gm away), audio at 10 Mm/s.
- Gallery and screenshot checks of planets.

### Client work, done afterwards (status note; the decision above is unchanged)

- `PlanetLayer`: each planet is a lit sphere (own shader, the star is the light: phase from the true planet-to-anchor direction) on a shell of 120,000 cells around the camera, scaled by `shell / distance`, so its angular size is exact; the other systems' anchors are glows on the same shell, fainter with distance. `SystemSpace` (engine-free, in `Starfoundry.Ui`, covered by `SystemSpaceTests`) holds the maths.
- HUD: the speed card reads km/s and Mm/s (`Metric`), the gauge top follows the cruise cap, and a hint under it names the zone that brakes the drive (planet, heliopause, region) with the distance to its edge and the allowed speed (the sim's own `CruiseAllowed`; a test checks the named zone against the sim's governor at spots near a planet and at the heliopause), or the spool-up, or "cruise free".
- Map and nav: the nav display lists the planets of the system and the anchor, with the rim clamp for far targets; the map has a Sistema/Galaxia toggle (`MapPanel.System.cs`: the star, planets, 1-2-5 rings in Mm/Gm, the heliopause, the ship with its nose, the other systems on the rim); lengths read km, Mm and Gm.
- Floating origin: `--view-origin-check` flies to 1.5 Gm and on (three more phases) and checks the exact delta, the snapped origin and the camera; hidden nodes (deposits of other systems) no longer count as "far".
- Scanner and nav range: an empty scan in the system regime states its range and the nav range; the nav list keeps planets and the anchor beyond the range (they are charted).
- Far ghost: the aim cell of a station foundation and the `FoundStation` command are 64-bit, taken from the view origin.
- Sky and audio: the sun and the key light turn to the real direction of the star past the working area of the anchor; the dust streaks warp-stretch at cruise speed (the sim's velocity is used, the old teleport guard ignored speeds over 120 cells/s); the engine loop rises in pitch and level with the drive.
- Checks: `Gallery.tscn --focus=planets` (looks and phases) and `--system-shot=path` (beside a planet, in the void, at the heliopause, the system map).

## Consequences

- Every log up to version 31 reads and replays unchanged; fixtures and golden checksums are unchanged. A new log is version 32 and an older client cannot read it.
- A world created by default now has bubbles: the systems are 8 Gm apart and a jump still takes the ship straight to the anchor of the target system. The balance bots never leave the 320 m working areas, so their minutes are unchanged (see Verification).
- `TestContent.CoreFloor` is the shipped content, so worlds built from it have bubbles; the tests of the earlier slices that measure the 100 km world use the legacy flag.
- Open points kept for the owner (also in the open questions): the ore distance thresholds are still measured from the home system, so the ore of a far system is as rich as that of the nearest one; planets are not yet resources or places to land; a station in the system regime is a zone for the governor but is not solid beyond the ordinary collision rules.

## Verification

- `dotnet test`, fast and slow tiers.
- New `SystemBubbleTests`: content validation and hash; systems 8 Gm apart with disjoint bubbles and `SystemAt` at the radius; planets deterministic, in their bubble, outside the rock field and apart; the legacy flag; the wide key; a flight to a planet at system speeds that never touches it and arrives at no more than the field cruise speed; the heliopause; logs of versions 8 to 31 read with the flag on and a log of version 31 replays byte for byte; a bubble world with a station founded 3e10 cells from the origin replays byte for byte; the wide station is refused in a version 31 log.
- Balance bot (`--structures --delay=6`), with and without `--legacy-bubbles`, identical on every run: Relaxed 46:19, 46:43, 45:48 (band 44 to 50); Normal 48:15, 49:17, 48:45 (band 48 to 53); Hard 51:41, 55:35, 51:50 (band 51 to 56) on seeds 20261121, 20261120 and 777. The bots stay in the working areas and jump, so this shows only that nothing there moved.

## Alternatives considered

- **Widen tags 60 and 61.** Rejected: it would change the bytes of every existing log.
- **Saturating squares everywhere instead of `Int128` lengths.** Kept only for comparisons; lengths that are used as values use `Int128`.
- **One governor regime with the planets as extra zones of the field governor.** Rejected: at 10 Mm/s the braking distance is 100,000 km, so a ship that braked to rest at every zone would take minutes to cross a bubble. Ending the system curve at the field cruise speed lets the ship hand over to the field regime without stopping.
- **A new log version for the bubbles.** Not needed: version 32 is unreleased, and the flag already separates the old worlds.
