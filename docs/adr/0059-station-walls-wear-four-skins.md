# 0059. Station walls wear four skins

- Status: accepted
- Date: 2026-11-29
- Area: client, visual
- Builds on: [ADR 0031](0031-construction-rules.md) (modules and their shells), `docs/prototypes/structures.md` section 5 (ship wall skins)

## Context

Ship modules take one of several section families (`HullProfile.SkinOf`), so a long ship does not read as one repeated tube. Station modules had no skin: every wall of every station was the same two raised panels, so a large station looked like a copy of its first module. Item 3.3 of the improvement route asks for the same variety on stations.

## Decision

- **A station module wears one of four wall skins**: panelled (the old two raised panels), ribbed (six slim ribs under a head rail), plinth (a dark steel base with a light cap rail) and banded (up to three horizontal bands). `HullProfile.StationSkinOf(kind, mx, my, mz)` picks one from a hash of the kind and the place, so the same module always looks the same. Panelled takes two in five, the others one in five each. The core and the docking module are always panelled, so the places a pilot looks for stay recognisable.
- **A large module (a span) takes the skin of its origin cell**, so all its cells match.
- **The skin rides in the own-skin bits of the neighbour mask** (bits 24 and 25, which a station never used), so the model cache key (`mod.t<variant>.<kind>.n<mask>`) already tells two skins apart and no new parameter reaches the builders. `StationView` fills the bits; the gallery fills them for its layouts.
- **It is decoration only.** Every added piece is at most 0.035 thick, inside the reach of the existing trim band (0.02), so the shell, the walking body, the hit volumes and the walkable volumes do not change. No rule, command, log version or flag changes, nothing new is hashed, and every old log replays as before.
- Windowed walls keep their windows and carry no skin.

## Consequences

- A station of many modules shows all four looks; screenshots of an existing station change, saves and logs do not.
- A module that changes neighbour does not change skin (it depends on kind and place only), so building next to a module never restyles it.
- Not decided here: skins for the roof or the floor, a player choice of skin per module, and skins for ship-like section shapes on a station.

## Verification

- `StationSkinTests`: the skin is a pure function of kind and place, the core and the dock are panelled, all four appear and panelled is the most common without taking everything, the bits round-trip and leave the neighbour bits alone.
- Gallery audits (`--focus=station-skins --audit=all` and `--focus=station-demo`): 0 points see the sky and 0 are seen from outside, the glass audit is unchanged, and no skin piece is listed among the floating or the coplanar parts (the ones listed are older lamps, strobes, masts and roof skins that were there before).
- Godot headless: `--self-check` passes and `--blueprint-check` is 212 of 212.
- Balance bot: unchanged by construction (client only); see the pull request for the numbers.
- Not seen on screen: the four skins on a real station in the game window and in the 3D plan of the editor.

## Alternatives considered

- **A skin from the neighbour mask.** Rejected: building next to a module would restyle it.
- **Reuse the ship skins (arched, boxy, wide).** Rejected: they change the section of a ship hull; a station is a box shell, and its walls differ by what stands on them.
