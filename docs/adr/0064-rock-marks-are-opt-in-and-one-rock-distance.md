# 0064. Rock marks are opt-in and every rock distance is the gap to its surface

- Status: accepted
- Date: 2026-11-29
- Area: client
- Builds on: [ADR 0052](0052-physical-units-are-a-display-layer-one-cell-is-one-metre.md) (display units), [ADR 0054](0054-rock-scale-rocks-sectors-and-clusters-at-realistic-size.md) (rocks of 33 m to 1.6 km), [ADR 0046](0046-clustered-rock-fields-with-voids-size-classes-and-giants.md) (a big rock is reached at its surface)

## Context

After playing, the owner found the guidance covers too much of the view: a diamond with a name and a distance over every known rock and deposit, plus edge arrows, is far more than the rest of the HUD says. The target card, the scanner and the Nav page already tell where the ore is. A second problem: a mark said a rock was 19 m away while the hazard line said 1 m. They measured different things: the mark and the cockpit list measured from the camera to the *centre* of the rock, the target card and the selected-deposit line from the ship's position to the centre, and the hazard warning from the nearest module box to the *surface*. With rocks of 33 m to 1.6 km in radius those differ by up to a kilometre.

## Decision

- **Rock and deposit marks are off by default.** `O` taps to toggle them (saved as `rock_marks` in the settings, so the choice follows the player's settings), holding `O` for more than about a quarter of a second shows them only while it is down (a peek), and a small `MARKS [O]` button under the speed readout does the same by click. The key is a registered action (`rockMarks`), so it is rebindable and in the F1 help.
- **What stays on without asking:** threats (red, full strength), the docking port while it is close, the gate chosen on the star map, the station and base marks, and the marks the guided steps use (the ice deposit while making hydrogen, the deposit for an unassigned drone bay). Everything else is quieter: smaller diamonds and chips, a smaller font, quiet marks drawn at 70 percent and fading sooner with distance, and only one extra deposit besides the chosen one.
- **One rock distance: the gap from the hull to the rock's surface.** `RockRange.Surface` (engine-free, `src/Starfoundry.Ui/RockRange.cs`) is the distance to the centre less the rock's hit radius and less the hull's reach (half a module box, 4 cells, from the nearest module centre; a ship with no modules is a point at its position), never below zero. The client calls it through one function, `Play.RockGap`, for the markers, the target card, the selected-deposit line, the cockpit Nav list (and so its sort order and big readout) and the hazard warning. A rock text says what it measures: "to surface" / "de superficie".
- **The laser's range is unchanged** (simulation): a laser reaches a rock when its mount is within the laser's range of the rock's hit surface, from the mount, not from the hull. The gap shown is therefore a close guide to it, not the exact test, and the "in range" state still comes from the simulation.

## Consequences

- No simulation change, no log version bump and no replay impact: the setting and the key are client only.
- The marker, the target card, the Nav list and the hazard line agree for a given rock and ship. Tests cover `RockRange` (surface, hull reach, nearest point, touching, non-finite input, the direction not mattering), the setting round trip and the registered key; the headless blueprint check asserts the default and the formula.
- A player who liked the marks presses `O` once. The key panel does not list the row (a full panel always dropped it first); the HUD button and the F1 help do.

## Alternatives considered

- *Keep the marks but make them smaller:* still a mark per rock in view, the cluttered look the owner reported.
- *Distance to the centre everywhere:* simple, but meaningless for a rock hundreds of metres wide.
- *A separate peek key:* two keys for one idea; one key with tap and hold is as discoverable and takes one slot of the table.
- *Changing the simulation's range test to the hull:* would alter replays (log version) for a readout problem.

## Addendum: marks nobody asked for stop at a horizon

In a world with system bubbles (ADR 0056) the next system is 8 gigametres away, and marks that had no distance limit still showed from there: the station mark, the deposit the game selected on its own and the nearest other deposit (with the rock marks on), the ice mark of the hydrogen step, drone deposits, the gate of the system the star map selected on its own, and, outside every system, enemies of all systems. The target card of the HUD likewise named a deposit 10 Gm away.

The rule (`MarkReach`, engine-free, in cells, measured from the ship or camera):

| Mark | Drawn up to |
| --- | --- |
| rock and deposit marks (selected, nearest other, drones, ice, drone target) and the deposit row of the target card | the navigation range (150 km on the starter ship, farther with antennas) |
| station and base marks, enemy marks | the rock field region of a system (the working area), or the navigation range when wider |
| the docking port | only while close, as before |
| **anything the player marked**: the destination he chose on the star map (a dot, the arrow keys or Jump), a deposit he picked by click, by key, on the nav page or for the autopilot | no limit |

- Rock marks stay opt-in at any distance: marking a deposit does not switch them on.
- The system the star map selects on its own when it opens gets no gate mark until the player chooses one.
- The deposit being mined always shows in the target card.
- Worlds without system bubbles have nothing gigametres away and keep their marks as they were.
- Beyond the horizon the way back is where it already was: the Nav page lists the anchor and the planets, and the system map shows the rest.
- A mark of the player is client state: it is not saved, so after a load the deposit has to be picked again.
- The cockpit navigation list is unchanged (it already filters by range, and always lists the selected deposit and the gate).

No simulation change. `MarkReachTests` covers the horizons, the player's marks, worlds without bubbles and that nothing a system away shows in the shipped world; `--ore-shot=path` prints the marks at home, ten gigametres away and with a deposit marked there.
