# 0067. The research queue lives in the client

- Status: accepted
- Date: 2026-12-04
- Area: interface
- Builds on: [ADR 0003](0003-commands-as-the-only-way-to-change-the-world.md) (commands are the only way to change the world), [ADR 0014](0014-repeatable-research-with-rising-cost.md) (repeatable research), [ADR 0049](0049-save-slots-checkpoints-and-slot-files.md) (save slots)

## Context

The simulation works on one research node at a time and clears the selection when a level completes, so a campaign asks the player to pick a node again about 45 times. The player wants to line nodes up in advance. This can be a rule of the simulation (a queue in the world state, new commands, a new command-log version) or a convenience of the client on top of the existing select-research command.

## Decision

- **The queue is client state.** `ResearchQueue` (engine-free, `src/Starfoundry.Ui`) holds the nodes in order, each with the level it is to reach. The first entry is the research in progress. The client selects it with the ordinary `SetResearch` command; the simulation, the command log and its version do not change.
- **Order is always valid.** Queuing a locked node queues its missing requirements in front of it. An entry never stands before something it requires: moving is refused, removing an entry also removes what depends on it, and so the first entry can always be researched. A repeatable node queues one level at a time, up to its last. "Research now" moves a node and what it still needs to the front.
- **It advances between ticks.** After every simulation tick the client drops finished levels and, when the head is not what the labs work on, submits the command. A command is applied at the start of the next tick, before belts move, so a lab fed by a belt loses no tick between two nodes.
- **Replays need no queue.** Every selection the queue makes is an ordinary command in the log, so a saved game replays to the same checksum without running any client code.
- **The queue is saved with the slot**, as the header line `queue=id@level,...` of the slot file (ids, not indices). An old build ignores the line; a slot without it keeps whatever the world was researching. On load the queue is fitted to the replayed world: finished levels and unknown nodes leave, and the head is selected again. This covers the two moments where the world in the file lags behind the queue: a node that completed on the tick of the save, and a choice made while paused whose command had not been applied. An empty `queue=` line means the queue was emptied, so loading it stops a research the world still has selected.

## Consequences

- No new simulation rule, command or log version; old saves and replays are untouched, and the queue can change freely later.
- The queue is not part of the world: it is not in the checksum, not in the bare `SaveGame` bytes, and a tool that drives the simulation without the client has no queue.
- **Co-op** will need a decision: research is shared, so a queue per client would let two players overwrite each other's choice. A shared queue would then move into the simulation, with commands that edit it.
- A lab that accepts items between ticks outside the client loop (a future headless server) would need the same pump on the server side.

## Alternatives considered

- **A queue in the simulation.** Deterministic and shared by construction, but it adds state, commands, validation, save and checksum changes and a log version, for a single-player convenience that the existing command already expresses. Rejected for now; see co-op above.
- **Keep the queue in the settings file.** It belongs to a game, not to the machine: two slots of different games would share it.
