# 0054. Rock scale: rocks of tens of metres to 1.6 km in wider sectors and clusters, log version 31

- Status: accepted
- Date: 2026-11-29
- Area: simulation, content, client
- Builds on: [ADR 0053](0053-world-scale-realistic-spacing-with-a-cruise-drive.md) (world scale, cruise drive; this is the first item of its deferred list), [ADR 0040](0040-infinite-rock-field-generated-on-demand.md) and [ADR 0046](0046-clustered-rock-fields-with-voids-size-classes-and-giants.md) (the rock field), [ADR 0052](0052-physical-units-are-a-display-layer-one-cell-is-one-metre.md) (1 cell = 1 m)
- Design: [world scale](../superpowers/specs/2026-11-28-world-scale-design.md), section 2 (rock sizes) and section 7 (the generator at the new scale)

## Context

After ADR 0053 the clusters are 100 km apart, but a rock is still 3 to 24 m, a field sector 200 m, a cluster a few kilometres across and the scanner reaches 300 m. The cruise drive takes the ship to a cluster fast and then there is nothing to see from afar. The design asks for rocks of tens of metres to 1.6 km and clusters of 4 to 10 km radius.

## Decision

A `rocks` object nested in the `world.scale` block of the content. The sizes are data, the code only applies them.

- **Rocks**: the radius of a rock is multiplied by a percent per size class (small, medium, large, giant; `class_radius_percent`: 1500, 2500, 4000, 10000). Radii become about 33 to 52 m, 86 to 129 m, 206 to 313 m and 800 to 1600 m. Mass, ore amount and the number of rocks per sector do not change, so the economy does not move.
- **Field**: `sector_cells` 10,000 (was 200), `load_cells` 40,000, `keep_cells` 60,000, `exclusion_cells` 25,000 around a system anchor, `margin_cells` 700 and `giant_margin_cells` 3,000 (the reach of the biggest regular rock and of the biggest giant, validated), cluster radius `4,000 + 2,000 * richness` cells.
- **Scanner**: 13,334 percent of the base range, so 300 m becomes 40 km (the load radius). Without it a rock could never be found.
- **Cruise zone**: a cluster is a zone of its radius plus `zone_cells` 3,000 (was 2 sectors, which would be 20 km). The 3 km is bigger than the reach of the biggest giant, which a property test checks for every generated rock.
- **Validation** (load time): `keep` above `load` by more than a quarter of a sector; a super-sector of at least two sectors; the cluster reach within a super-sector; margins at least the reach of the biggest rock of their class and room left in the sector; the exclusion under the field radius; the load radius under half the field radius; the far glow beyond the load radius.
- **Flag and log**: `WorldRules.LegacyRockScale` (third flags byte, bit 6, value 64) and log version 31. `CommandCodec` sets the flag when it reads a log older than 31, so every older log replays with the old rock sizes, byte for byte. The world scale of version 30 (spacing, drive, bounded field) stays in those logs; `LegacyWorldScale` also disables the rock scale. The flag is in the header only when set, so a default world hashes as before. The content hash mixes the block only when it is present, so the fixtures without it are untouched.
- **Client**: a rock keeps its model and its size word by class (the size class is derived by dividing the class percent out). The camera far plane is 150 km (reversed-Z depth keeps the precision), the fog is 0.04 times as dense, the near and far tiers of the rock batches are 20 times wider, the far glow of the clusters reaches 400 km and its fade follows the sector size. The floating origin of ADR 0053 stage 1 already keeps the float32 positions near the camera.

## Alternatives considered

- **Scale the whole field by one factor.** Rejected: the rock count per sector must stay, and a factor on the radius alone cannot tell a 30 m rock from a 1.6 km giant.
- **A new flag per knob.** Rejected: one block and one flag keep the legacy gate small, the way ADR 0046 did.
- **Change the stage 2 block in place.** Rejected: the world scale of version 30 has been released and must replay unchanged.

## Consequences

- Rocks are much larger and farther apart, mining takes place within a 40 km scan, and the rocks stream within 40 km of the ship. The load is capped as before (`MaxLoaded`).
- The bots never leave the working area and never mine field rocks, so the bands do not move. Measured on seeds 20261121, 20261120 and 777 at 6 s per action, with and without the flag, the minute of victory is the same in every run: Relaxed 46:19, 46:43 and 45:48 (band 44 to 50), Normal 48:15, 49:17 and 48:45 (band 48 to 53), Hard 51:41, 55:35 and 51:50 (band 51 to 56).
- **Not verified**: the client was only compiled and run headless. No visual check was possible, so the fog density, the far plane, the tier distances and the glow are unverified by eye and may need tuning.
- Flight at the new rock sizes is untested by a human (hit volumes of 1.6 km rocks, collisions at cruise speed in a cluster).

## Deferred

- System bubbles, planets, structures and obstacles as cruise zones, and the `long` position refactor (stage 2 of the design). The migration plan is still open.
- System crossing and light-year distances.
