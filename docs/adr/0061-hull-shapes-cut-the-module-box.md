# 0061. Hull shapes cut the module box; log version 35

- Status: accepted
- Date: 2026-11-29
- Area: simulation, client
- Builds on: [ADR 0051](0051-large-modules-are-spans-of-ordinary-cells-with-a-joined-floor.md) (the spans pipeline this one copies), [ADR 0047](0047-the-dock-is-a-small-collar-on-a-module-face.md) (a collar needs a straight face), [ADR 0043](0043-stations-are-edited-as-blueprints-with-applyblueprint.md) (station blueprints), [ADR 0030](0030-ship-attitude-in-the-simulation.md) (the module hit volume), [ADR 0002](0002-deterministic-simulation-core.md) (integer maths)
- Spec: [hull shapes design](../superpowers/specs/2026-11-27-hull-shapes-design.md), step B

## Context

Every module is an 8 x 4 x 8 cell box, to the eye and to the hit volume. The owner asked for curves, diagonals and rounded or chamfered hulls on ships and stations. Step A of the spec drew a few of them without touching the simulation; a true cut removes material where a body can walk and where a rock can hit, so the simulation has to know it.

## Decision

- **A shape is a property of a module.** The module stays one grid cell of one kind. A shape is a code `family * 4 + turn` (0 is the plain box and is never stored). The families are Chamfer (one vertical edge, a flat 2 cell leg), Bevel (two adjacent vertical edges), Round (one vertical edge, radius 3 cells), Barrel (two adjacent rounded edges), Pillar (all four edges rounded, one turn only), Eave (the top edge on one side chamfered, leg 2 cells) and Ramp (the roof falls 1.2 cells over the 8 of the module). The turn is the corner or side, in quarter turns about the vertical axis. That is 26 shapes besides the box.
- **Integer half-spaces.** A shape is the box cut by one to four planes with small integer coefficients (`HullPlane`, in units of 1/240 cell), so every test stays exact in `long` (ADR 0002). A rounded edge is *hit* as its tangent plane through the middle of the arc, 421 units from the corner for the 720 unit radius, so the hit volume is never smaller than the drawn arc and a rock never passes through visible hull. The client draws the arc itself.
- **What takes a shape.** Hull, cargo, workshop, reactors, drone bay, shield and defence modules. A core, a cockpit, an engine, a dock, a shipyard, a sensor and a gun keep their box: each has a fixed front, doorway, mount or port. A module that is part of a large module (ADR 0051) keeps its box.
- **Same price, hit points and mass.** A shape is a look and a hit volume, nothing else; the cost report of a design is the same with or without shapes, and no physics, mass or cargo rule reads a shape.
- **Faces.** A lateral face is *open* when its middle four cells are straight (a doorway is 1.8 cells either side of the middle). A flat 2 cell leg leaves every face open; a rounded edge, whose arc runs 3 cells along the wall, closes the two faces it touches; an eave closes its own side. A module next to a shaped module, or carrying a docking collar, needs the face between them open, and a roof cut (Eave, Ramp) may not have a module on top of it. The designer refuses a design that breaks this with `BadShape`.
- **Floor.** A floor cell within the wall thickness of a cut cannot hold a machine or a belt (`HullShapes.CellBlocked`). A blueprint that puts one there, or that shapes a module over a machine already there, is refused with `HullCut`.
- **One pipeline for ships and stations.** `DesignModule` gains a trailing `Shape`; `DesignerApply` and `ApplyBlueprint` carry it. `SimWorld.PlanShapes` checks it after `PlanSpans` and the result is applied with `SetShapes` together with the modules. A design lists the shape of every module it keeps, so a design without a shape takes the shape off; the client sends them all.
- **Commands.** New tags 77 (`DesignerApply`) and 78 (`ApplyBlueprint`) carry a flags byte (interior, collars, large modules, turns) and, per module, a trailing shape byte. A command with no shape keeps every older tag, byte for byte. `IsWellFormed` rejects an unknown code.
- **Hashing.** Shapes add one block (`-831`, count, then module and code) to the structure checksum, only when a structure has one. A world with no shape hashes exactly as before.
- **A new legacy flag**, `LegacyHullShapes` (bit 2 of the fourth flags byte of the world rules). Logs older than version 35 read with it on, so they refuse a shape (`NotAllowedHere`) and replay as recorded. It is not a difficulty setting.
- **Log version 35.**
- **Client.** The model of a module is built by the existing code and then cut by the shape: a generic mesh clipper trims the faces and a ruled strip closes the cut; the model cache key includes the shape. The walking body takes the cut from `HullProfile` (inset by the wall). The blueprint editor gets a shape tool (a family palette and a click that walks the four turns), ghosts and the validation texts; the mirror tool mirrors a shape and the rotate tool turns it.

## Consequences

- Ships and stations can have rounded and chamfered corners, tapered noses and sloped roofs, and a rock bounces off the cut hull instead of the box.
- Nothing changes for a world that does not use shapes: the same hash, the same bots, the same logs.
- A shape is convex and a subset of the box; a hull cannot gain volume, only lose it.
- Costs: one plane test per shaped module in a hit query; a clipped mesh per distinct (kind, shape).
- Not decided here: shapes that cost or weigh something, a research gate, ring and bend pipe sections, slopes steeper than 1.2 cells, and a shape on a core or a dock.

## Client (step B, second part)

- **The model is cut, not rebuilt.** `ModuleModels.Build` makes the plain box model and `ApplyShape` clips every mesh triangle against the planes of the shape (`HullShapeGeometry.Region`, shared with the tests). A triangle that no plane touches keeps its original vertices; a cut one is clipped as a convex polygon and its UVs are recomputed. A rounded edge is a six-segment arc whose chords lie inside the tangent hit plane of the simulation, so what is drawn is always inside what a rock can hit.
- **Caps.** Each cut face is closed by an outer plate and an inner liner, found by clipping a large panel on each plane against the other planes and the module's own outline (a ship's octagon, a station's box inset by its wall face).
- **Limit.** Small attachments (a lamp, a door frame) are clipped by triangle like the hull, not kept or dropped whole, so a cut through one leaves it partly drawn. A large module (a span) does not take a shape.
- **The walking body** is held 0.2 cells inside the drawn cut (`HullShapeGeometry.BodyClear`, used by `HullProfile.Clear`), so the head and the feet never poke through a chamfer, an eave or a ramp.
- **The editor** has a Shape tool (only in a world that uses shapes) with one button per family; each click on a module gives the next turn of the family and then takes the shape off. Ghosts and moves carry the shape (a turn of the holder is a turn of the shape).
- **Checks.** `Gallery.tscn --focus=shapes --audit=all` shows every shape on a ship and on a station and audits holes, floating pieces, glass and the walk; `--blueprint-check` covers the tool, the family row, the cycle and the undo.

## Verification

- `HullShapeTests`: the codes and planes, the hit volume exactness (the arc is inside the hit volume), open faces, blocked floor cells, a free shape that survives a plain resend and clones, the hash with and without a shape, every refusal, the interior check, the draft (set, cycle, undo, turn, mirror, paste), tags 77 and 78 round trip, a version 34 log refuses them, the flag bit, a log before 35 replays, and 300 random shaped blueprints that keep the invariants.
- The tests that assert the log version were moved from 34 to 35; every other old test passes unchanged.
- Balance bot results (`--structures --delay=6`, seeds 20261121 / 20261120 / 777), identical to before because the bots never use shapes: Relaxed 46:19 / 46:43 / 45:48, Normal 48:15 / 49:17 / 48:45, Hard 51:41 / 55:35 / 51:50 (all inside the bands).
- The full simulation test suite passes (2294 tests: the 2285 of the simulation part plus the nine of `HullShapeGeometryTests`).
- Client, headless on a copy of the game: `Gallery.tscn --focus=shapes --audit=all` (52 modules, every shape on a ship and a station) reports no glass problems, no walk problem beyond the details that the plain modules show too, and about 2.5 floating small pieces per module (a plain station shows 2.3, a ship row 0.5); 30 of 22828 inside-looking rays escape at shallow angles near cut edges of ten ship modules (a plain module shows none), none of them seen from outside. `--blueprint-check` passes 217 of 217 checks, five of them for the shape tool. Hidden-window captures of the shape gallery show the cuts, the rounds and the plated edges without flicker.
- Not verified: nobody has used the shape tool by hand, the shape row layout at the four window sizes (it is hidden until the tool is picked), the walking body inside every shape by hand, or a station seen from the flight camera.

## Alternatives considered

- **New module kinds for each shape.** Rejected: shape is orthogonal to role, and twenty-two kinds would multiply by twenty-six.
- **A finer grid (half cells).** Rejected for now: it touches every coordinate in the simulation and the codec.
- **Draw the shape and keep the box as the hit volume.** Rejected: the drawn corner would be a place where nothing is, and a rock would stop in the air.
- **Partial faces with matching neighbours.** Rejected: the rule list grows without a gain; a straight middle is enough for a doorway.
