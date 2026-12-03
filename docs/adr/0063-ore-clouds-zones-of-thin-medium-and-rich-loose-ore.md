# 0063. Ore clouds: zones of thin, medium and rich loose ore and a starter cluster at every anchor; log version 37

- Status: accepted
- Date: 2026-11-30
- Area: simulation, content, tools
- Builds on: [ADR 0046](0046-clustered-rock-fields-with-voids-size-classes-and-giants.md) (clusters, voids, size classes), [ADR 0053](0053-world-scale-realistic-spacing-with-a-cruise-drive.md) (world scale, ore distance), [ADR 0054](0054-rock-scale-rocks-sectors-and-clusters-at-realistic-size.md) (rock scale, 10 km sectors, scanner), [ADR 0056](0056-system-bubbles-wide-wire-and-128-bit-safe-geometry.md) (system bubbles)
- Design: [resource fields](../superpowers/specs/2026-11-27-resource-fields-design.md), section 11 (ore clouds)

## Context

After ADR 0053 and ADR 0054 the rock field is clustered at the scale of a real asteroid belt: clusters are 4 to 10 km across, one parent per 100 km super-sector at most two, the background rate between clusters is zero, and no rock lies within 25 km of a system anchor. The owner played a fresh free-exploration game and found too few ores and too much empty space between them. The measurement agrees (`tools/Starfoundry.FieldStudy -- content/core.json start 30 150000 legacy`, 30 seeds, the rules a fresh game runs with):

| What the start shows (legacy field) | p10 | p50 | p90 | worst |
| --- | --- | --- | --- | --- |
| nearest rock from the start anchor | 26.8 km | 54.1 km | 82.4 km | 91.7 km |
| nearest cluster edge | 20.5 km | 49.8 km | 79.7 km | 91.0 km |
| rocks inside the 40 km scanner | 0 | 0 | 96 | 0 |
| rocks within 20 km | 0 | 0 | 0 | 0 |
| rocks within 50 km | 0 | 0 | 197 | 0 |
| distinct ores within 50 km | 0 | 0 | 3 | 0 |

In 22 of 30 seeds the scanner shows no rock at the start and in 18 of 30 there is none within 50 km. At random points of the field 65.8 percent of the scanner spheres hold no rock at all. The player flies a long dead stretch before the first ore.

## Decision

- **A smooth ore density field under the clusters.** `world.scale.clouds` (optional, it needs the rock scale of ADR 0054) defines a three-dimensional value noise over the whole rock field: three octaves with lattices of 400, 150 and 60 km, weights 6, 3 and 1, stretched by a contrast of 220 percent, an integer value from 0 to 1023 at every point. A curve of five control points turns the noise into the loose rocks per sector (from 0.04 up to 1.0 in the richest air, at resource density 100), and into the share of medium and large rocks. Noise below 420 is a **thin zone**, from 870 a **rich zone**, between them a **medium zone**; over the volume that is about 37, 45 and 18 percent.
- **No zone is empty.** The thinnest air still has 0.04 loose rocks per sector, all of them small. A scanner sphere of 40 km holds at least 11 rocks in the 240 points measured, and in a thin zone a median of 54 against 179 (medium) and 366 (rich).
- **A thin zone is not a weak cluster.** A cluster has a centre, an edge, a core, a shape and a dominant ore. A zone has none of them: it is only the density of the loose rocks (and of the small ones) at that point, it fades smoothly and carries its colour from the region (below). The clusters of ADR 0046 still exist, sit on top of the zones, and are fewer and poorer in a thin zone and more numerous and richer in a rich one: the chance of no parent, one parent or two, and the richness weights, are tabled per zone.
- **Ore by region.** The field is cut into cubes of 600 km; each cube favours one ore (the usual distance-gated pick) and 55 percent of the loose rocks of a cube hold it. The rest follow the old per-rock pick, so every region has several ores and the ores that need distance still start where they did, but at 24 times the content's distance instead of 50 times (`ore_distance_percent`).
- **A starter cluster at every anchor.** Each system anchor gets one cluster of richness 3 whose centre lies 18 to 24 km from the anchor in a direction drawn from the seed and the system id (id index 2 in the cluster id). The rock-free zone around an anchor shrinks from 25 km to 6 km, so the cluster is close. Every system, not only the start, has ore a short cruise away.
- **Integer arithmetic and determinism.** The noise is a pure function of the seed and the point; the generator reads it at every candidate point; the cluster parents read it at their super-sector centre and at the parent point. Each sector is still generated from the seed alone, so streaming, saves and replays are unchanged in kind.
- **Content and hashing.** The `clouds` block is part of `world.scale`; it mixes into the content hash **only when present**, so content without it hashes as before (the golden checksums). Validation refuses a block that would break a rule (a starter cluster that reaches out of its super-sector, an exclusion smaller than the biggest giant, a curve that does not rise).
- **One legacy flag.** `WorldRules.LegacyOreClouds` (bit 64 of the fourth flags byte) turns the rule off; logs older than version 37 read with it on and replay byte for byte, as do worlds made with the flag. It is not a difficulty setting and is not shown.
- **Log version 37.** No command and no tag changes.
- **Contacts.** The nav screen contact list and the cluster glow use the same parents, starter clusters included (`ParentsInBox` takes the system list). Thin zones are found by the scanner (40 km) like any rock; they have no contact because they have no centre.
- **Tools.** `tools/Starfoundry.FieldStudy` has two new sections: `start` (what a fresh game shows near the start anchor, over many seeds) and `clouds` (zone shares and the rocks inside a scanner sphere at random points, per zone). Both take `legacy` as the last argument to measure the old field.

## Consequences

Measured with the same tool and seeds (30 seeds, 150 km), clouds on against the legacy field above:

| What the start shows | p10 | p50 | p90 | worst |
| --- | --- | --- | --- | --- |
| nearest rock from the start anchor | 6.4 km | 8.8 km | 12.6 km | 14.2 km |
| nearest cluster edge | 8.1 km | 10.6 km | 14.0 km | 14.6 km |
| rocks inside the 40 km scanner | 134 | 297 | 823 | 118 |
| rocks within 20 km | 33 | 68 | 131 | 22 |
| rocks within 50 km | 152 | 387 | 1,198 | 148 |
| distinct ores within 50 km | 3 | 3 | 3 | 3 |
| distinct ores within 100 km | 5 | 5 | 5 | 5 |

No seed lacks a rock in scanner range at the start. At random points, 0.0 percent of the scanner spheres are empty (65.8 percent before), 3.3 percent hold fewer than 20 rocks.

- The field is denser: up to 1 loose rock per sector of 10 km (about 400 in a scanner sphere in a rich zone), against a cap of 4,000 loaded rocks. The cluster cores are unchanged.
- The world has regions: a rich zone is a place worth finding and a thin one is a place to cross, but none is a desert.
- Costs: three noise octaves per candidate point and per parent roll; the field generation test and the study run in about a second.
- Not decided here: drawing the zones on the nav screen as a density haze, and a scanner mode that reads the zone.

## Verification

- `OreCloudTests` (new): the flag is bit 64 of the fourth flags byte, round-trips and hashes as default rules; a new log is version 37 and older logs read with the flag on; a version 36 log replays byte for byte with the old field; content without the block is unaffected and the hash covers the block only when present; the shipped block validates; every start has rocks in scanner range and a starter cluster near; thin zones are sparse but never empty and every zone appears; the zone is a pure function of the seed and changes smoothly; a cloned world keeps its clouds and the checksum.
- The tests that assert the log version moved from 36 to 37; the other old tests pass unchanged.
- Balance bot (`--structures --delay=6`, seeds 20261121, 20261120 and 777), mm:ss: Relaxed 46:17, 46:44, 45:47 (band 44 to 50); Normal 48:14, 49:18, 48:47 (band 48 to 53); Hard 51:46, 55:38, 51:54 (band 51 to 56): identical to the numbers before this change, because the scripted player mines the home system and the bubble deposits and never flies into the rock field, so it does not exercise the clouds (said plainly: the bands are unmoved, not tested against the new field).
- Full `dotnet test`: see the pull request.

## Alternatives considered

- **Raise the background rate.** Rejected: a flat rate gives no zones, no regions to find and no reason to explore.
- **A bigger or richer cluster only.** Rejected: clusters are far apart by design (ADR 0053); the dead stretch between them is the complaint.
- **Move the start anchor next to a cluster.** Rejected: it fixes one start; every system anchor needs the same.
- **Make thin zones weak clusters.** Rejected: a cluster has an edge and a core the nav screen can name; a zone is a field, and it should not look like a target.

## Addendum: the ore zone layer of the map (client only)

The zones are drawn on the Map page of the ship computer. This settles the haze this ADR left open; the scanner mode that reads a zone stays open.

- **A layer, off by default.** A button in the top right corner of the map (`Ore zones` / `Zonas de mineral`, saved as `ore_zones`) swaps the galaxy or system map for a top-down chart of a horizontal slice through the field at the ship's height. Pressing it again brings the map back. Dragging and the arrows turn the chart, the wheel zooms.
- **What it tells, and no more.** Only the zone class (thin, medium, rich) and where the field ends. It names no ore of a region, marks no rock and no cluster, and reaches only as far as the navigation range (150 km on the starter ship, farther with antennas), the horizon within which the navigation page already charts clusters from the seed. Beyond it the chart is blank. The scanner circle is drawn for scale; finding rocks is still the scanner's job.
- **Legend** in es and en: the three zones, "no rocks" beyond the field radius of every anchor, the zone the ship is in, and that the chart is a slice and no zone is empty.
- **Deterministic and cheap.** `OreZoneChart` (engine-free) samples 96 by 96 points on a lattice of the world (whole squares, about 3 km at the base range), one square short of the range so that the rounding of the centre never shows anything beyond it. `OreZoneCache` samples again only when the ship crosses a square, the range changes or the world changes, and only while the layer is on and the map open; the result is one texture, drawn in one call.
- No simulation change, no log version, no replay impact. `OreZoneChartTests` covers the lattice, the range limit at the worst rounding, the cache, determinism and agreement with `OreZoneAt` on the shipped content, and the setting. `--ore-shot=path` saves the captures and prints the sampling cost.
