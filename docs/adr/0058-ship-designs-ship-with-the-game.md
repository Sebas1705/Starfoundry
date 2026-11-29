# 0058. Four ship designs ship with the game and list in the blueprint editor

- Status: accepted
- Date: 2026-11-29
- Area: client, blueprint editor
- Builds on: [ADR 0045](0045-saved-blueprints-live-in-user-data-and-the-walkthrough-is-client-only.md) (saved designs live in user data, shipped presets were left for later), [ADR 0047](0047-the-dock-is-a-small-collar-on-a-module-face.md) (a ship docks through collars on its cockpit)

## Context

Spec E1 of the pilot feedback round asks for four ship designs that come with the game (a miner, a hauler, a gunship and a scout). ADR 0045 built saved designs, slots, variants and the player's own pinned presets, and left the shipped ones out: they needed a review of their balance and a place to live that is not the player's folder.

## Decision

- **They are client data, not simulation content.** A design is a list of modules that the editor loads into its draft; applying it goes through the same `DesignerApply` command and the same `CheckDesign` as any other design. No rule, command, log version or flag changes, no new state is hashed, and every old log replays as before.
- **`ShippedPresets`** (in `Starfoundry.Ui`) holds the four designs as code: ids `miner`, `hauler`, `gunship` and `scout`, named and described in Spanish and English by `bp.shipped.<id>` and `bp.shipped.<id>.hint`.
- **The library lists them as virtual files** named `shipped:<id>`. No store can hold such a name (a colon is refused), so they never reach the player's `user://blueprints` folder. They list after the player's pinned presets and before the player's other designs, marked "Built-in", in ship lists only. The cap of 64 saved designs counts only the saved ones.
- **They are read only.** Rename, pin and delete refuse a built-in design with a message that points to Duplicate; Duplicate makes an ordinary variant of the player's own that can be changed freely. Ctrl+S on a loaded built-in design opens the list instead of writing a copy.
- **They are built on the starter ship's frame.** The cockpit stays at the origin, so both flank collars of the docked ship stay and its docked port is never lost; only modules that need no research are used, so a campaign player can load any of them at the start; nothing is added in front of the cockpit's view that the starter does not already have. The four are:
  - **Miner**: three more holds (1,600 capacity) and a second mining laser; the starter's gun stays.
  - **Hauler**: six holds (2,400), two engines, one laser and one gun.
  - **Gunship**: a heavy cannon in the nose, a mark 2 gun on top, two reactors, two engines and a defence module; one hold.
  - **Scout**: seven modules, three engines (three times the starter's top speed), one hold and a laser.
- **Cost is the cost of the modules.** Loading a design changes nothing; Apply pays the usual price from the hold and the shipyard stock, refunds the modules that go, and refuses with the usual "not enough items" when the yard is poor. They are not free and not locked.

## Consequences

- A new player has four reasonable ships to try without drawing them, and the starter ship stays the default.
- A heavy design turns slower than the starter. The validation list says so as a warning (the hauler and the gunship do, by 32% and 25%); it blocks nothing.
- The designs name concrete modules, so a later module change (a new mark, a rebalance of masses) may make one worth revisiting; a test checks that each still applies and still differs from the others in what its name promises.
- Not decided here: shipped station designs, designs that carry their own collars or large modules, and unlocking designs by research or by scenario.

## Verification

- `ShippedPresetTests`: the four ids and their order, the list order with pinned and own designs, read-only behaviour and an empty store, duplicate as a variant, both languages, the cap, a clean validation list on a docked starter ship, apply gives exactly that module list and the world keeps running with the invariants, the stats differ as promised, the cost is paid and a poor yard refuses.
- Balance bot (`--structures --delay=6`, seeds 20261121, 20261120 and 777), identical to the numbers before this change (the bot never loads a design): Relaxed 46:19, 46:43, 45:48 (band 44 to 50); Normal 48:15, 49:17, 48:45 (band 48 to 53); Hard 51:41, 55:35, 51:50 (band 51 to 56).
- Godot headless: `--self-check` passes and `--blueprint-check` is 212 of 212 (seven new checks: the four rows, the built-in mark in both languages, the refusals, loading, a clean validation, Ctrl+S). Not seen on screen: the list rows and the four ships in the 3D plan.

## Alternatives considered

- **A `ship_presets` block in `content/core.json`.** Rejected for now: the simulation does not use them and a content block would need a loader, a schema and a hash rule for no gain. The client data can move to content later without changing the format of the `.bp` files.
- **Writing them into the player's folder on first run.** Rejected: the player could not tell them from their own and an update could not fix them.
- **Free or unlocked designs.** Left for later; the price of the modules is the balance.
