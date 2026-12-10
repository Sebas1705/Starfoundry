# 0072. Belt routing, bridges and floor-plan joins

- Status: accepted
- Date: 2026-12-10
- Area: simulation, content, interface
- Changes: [ADR 0044](0044-the-station-interior-is-drawn-on-a-floor-plan.md) (the station interior is a floor plan)

## Context

A belt could carry items and connect machines, but a split had no way to choose how its two outputs shared items. A straight belt also could not cross another belt in a station floor plan. The simulation, blueprint editor and saved designs need to describe these choices consistently, including when a belt has two inputs.

## Decision

- A belt with two outputs has one of three routing modes. **Even** alternates between the outputs and skips an output that is full. **Priority** tries the marked output first and sends overflow to the other. **Filter** sends the marked item only to the marked output and every other item to the other output. An item waits when its required output does not exist or cannot accept it; a filter never sends it the wrong way. Routing state is part of the network checksum and survives cloning and loading.
- A belt bridge is exactly three cells long. It rises on its first cell, crosses on its second and comes down on its third. Its middle cell passes over a belt without occupying that belt's cell, and the two belts cannot be connected to each other at the crossing. Bridges cannot be vertical or overlap another bridge.
- The floor plan links belts by their touching ends. Two belt ends may feed the same belt start, making a merge; the simulation rotates the input turn when items transfer. A belt end may feed a machine, and a machine may feed up to two belt starts. In the floor plan, a new rule can be set only on a belt that splits in two, but an existing rule remains if an output is later removed. The plan reports that rule as broken and the simulation lets items wait rather than routing them incorrectly.
- Dragging a straight path across a belt creates the three-cell bridge when the crossing is clear and research allows it. The draft keeps bridge segments separate from the belt underneath; erasing either one leaves the other. It refuses a path along a belt, a bridge over a bridge, an invalid crossing, or a bridge without the required research.
- In campaign mode, Logistics is a research node with no prerequisites. It costs 90 iron plates and grants the `sorting` and `bridges` abilities. A bridge costs 4 iron plates and a filter costs 2 iron plates. The cost is charged when a blueprint is applied, included in its preview, and refunded when the part is removed. Priority and ordinary even routing do not add a filter cost.
- The blueprint editor selects a junction with `Y`, cycles its route with `H`, changes the marked side with `J`, and changes the filter item with `K` and `L`. These actions are rebindable through the normal controls system.
- A saved station blueprint writes the bridge flag, route mode, marked direction and filter item after the ordinary belt fields. A belt without any of these additions keeps the six-field form. The command codec carries the same four fields in the routed `ApplyBlueprint` command (tag 79). Command logs are version 43; a log older than version 43 is refused if it contains a bridge or a non-even belt rule. There is no migration for that command data.
- Production statistics distinguish a machine held by a filter with no usable path (`No way past filter`) from a full output. If the front item on a mixed input belt is not accepted by the machine, the reason is `Input jammed by` followed by that item. A filter dead end and a mixed-belt input jam are read from the running belt network.

## Consequences

- Factory layouts can divide a stream deliberately, keep one item on a chosen branch, cross belts in a compact floor plan and merge two feeds.
- A rule can deliberately hold items when its marked branch disappears or a filter has nowhere valid to send an item; the plan and the statistics expose those stalls.
- Bridges and filters add blueprint data, content costs, research gating and command-log incompatibility. Existing unruled belts retain their compact blueprint representation.
- The behaviour is covered by `BeltRoutingTests`, including network flow, conservation, bridge validation, blueprint apply/readback, prices, research locks, saved blueprints, command-log versioning and floor-plan editing.

## Alternatives considered

- Add separate splitter and bridge entities: this would make a split or crossing harder to edit as part of the belt run and would not preserve the route with the segment.
- Let a filter send an item to any available output: a missing branch would silently change the factory's meaning.
- Treat a crossing as two belts sharing a cell: items and connections would become ambiguous, and removing one belt could damage the other.
