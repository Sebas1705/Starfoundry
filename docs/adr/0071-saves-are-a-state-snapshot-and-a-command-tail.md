# 0071. A save is a snapshot of the state plus the command tail

- Status: accepted
- Date: 2026-12-10
- Area: simulation, tooling
- Supersedes: the format and the loading of [ADR 0016](0016-saves-are-the-command-log-replayed.md) (a save was the whole command log, replayed). The slot files, checkpoints and screens of [ADR 0049](0049-save-slots-checkpoints-and-slot-files.md) stay.

## Context
- Loading replayed the whole game, so its cost grew with the time played, and so did the file. The campaign is heading for about 14 hours and the sandbox has no end.
- ADR 0016 rejected writing the state out because it would be a second serialiser to keep in step with every feature. A hand written one still would be.
- The simulation is integer only, lives in plain objects with no engine references and keeps nothing mutable in statics, so its object graph is the state.

## Decision
- **A save holds the state and the commands after it.** `SaveGame.Write` takes a snapshot at the moment of saving; the tail is the commands logged since the snapshot (none, unless the caller passes an earlier one) and the commands submitted and not applied yet. Loading creates the same starting world from the header (content, mode, seed, rules, scenario), puts the snapshot into it, plays the tail and compares the checksum.
- **The snapshot is the object graph, not a list of fields.** `StateCodec` writes every instance field of every object reachable from the world, found by reflection, so a new field is saved without anyone doing anything. The only fields left out are marked `[NotSaved]`: the command log, the queue (carried by the tail) and two per-tick scratch lists. Content, galaxy, rules and scenario are not written; a reference into them is an index into the same objects of the freshly created world. A field of a type the codec does not know (a delegate, an interface, an unknown collection, a collection with its own comparer) makes the save fail.
- **Counters outside the state hash are saved** like any other field: produced, mined and used totals, and the rest of the statistics' sources. The history of the statistics panel is client state and starts again after a load, as before ([ADR 0075](0075-production-statistics-read-the-simulation.md)).
- **The layout is part of the file.** A hash of every simulation type's fields and enum values is stored; a build with another hash refuses the save and says it was made by another version. No migration.
- **Damage is refused.** The payload ends in a SHA-256, sizes are bounded, and any failure while reading becomes `InvalidDataException`, which the game shows as a localised message. Files are still written through a temporary file and a rename (ADR 0049).
- The snapshot is compressed with Deflate at its fastest level.

## Consequences
- Load time and file size depend on how big the world is, not on how long it was played. Measurements: [saves](../prototypes/saves.md).
- **A save no longer outlives a change to the simulation's state.** Before, a new build could replay an older log behind a legacy rule flag; now any change of a field or an enum refuses older saves. The log format and its legacy flags stay for replays and tests. Keeping saves across releases will need either a versioned state format or the whole log kept as a fallback; that is open ([open questions](../specs/12-open-questions.md)).
- A save is no longer a recording of the game: it cannot be replayed from the start to reproduce a bug. The world's in-memory log after loading holds only the tail.
- State set by calling the network directly (tests, demos) is saved too.
- `StateSnapshotTests` checks that no field type is unsupported, that the `[NotSaved]` list is exactly the four above, that there is no mutable static, that a loaded world equals the one saved field by field (an independent walk), and that worlds loaded part way through bot-played games stay equal to the full replay to the end.

## Alternatives considered
- **A hand written serialiser.** Faster and able to version fields, but a forgotten field is silent until a game diverges; guarding it takes the same reflection walk anyway.
- **Snapshot plus the whole log.** Keeps recordings and a fallback for new builds, but the file keeps growing with play time, and a fallback is the slow load this replaces.
- **Periodic snapshots during play with a tail.** The format allows it; taking the snapshot at save time costs little enough that the game does not need it.
