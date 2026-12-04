# 0066. Waves never get weaker and the first one waits for a turret; log version 39

- Status: accepted
- Date: 2026-12-04
- Area: simulation, content, interface
- Builds on: [ADR 0008](0008-remnant-threat-as-signature-driven-waves.md) (signature-driven waves), [ADR 0022](0022-command-layer-world-rules-spectator-view-and-agent-bridge.md) (world rules and presets)

## Context

Two problems found while studying the first hours of a game, both confirmed in the code.

1. `SpawnWave` stopped at `max_enemies` (60) while it walked the wave table in order. Everything listed after the point where the cap was reached never spawned, and the heavy types are listed late. With the shipped content a wave had about 4,400 hit points at wave 19 and about 1,200 around wave 60: the game got easier the longer it lasted.
2. The first wave of a station came after a grace of 480 s once the alert meter was full, whether or not anything could shoot back. A player whose turret or ammunition line was not finished met it unarmed, and nothing on screen said when it would come.

## Decision

Both changes apply to new worlds only, behind two legacy flags in a new fifth flags byte of the world rules block (format 5): `LegacyWaveStrength` (bit 0) and `LegacyFirstWave` (bit 1). Logs of versions 5 to 38 read with both set.

- **Overflow becomes hit points.** A wave that fits under the cap spawns exactly as before, in table order with the same random draws. A wave that does not fit gives the places to the heaviest types first (spawn hit points, table order between equals); the hit points of everything left out are shared among the spawned enemies in proportion to their own (rounded down, the remainder one point at a time to the first ones). The total hit points of a wave are therefore exactly what the table asks for, and never fall from one wave to the next. `Enemy` carries the extra points (`Extra`, hashed only when non-zero) and `EnemyInfo.MaxHp` exposes the spawn value for health bars.
- **The cap counts one system.** The cap used to count every enemy in the world. It now counts the enemies of the system the wave is for. A wave that comes due while its system is already full (possible only when a wave is forced on top of a living one) is postponed tick by tick until there is room.
- **A longer grace.** The content value goes from 480 to 600 s; the presets go from 600/300/120 to 720/420/240 s (Relaxed, Hard, Brutal). Normal uses the content value.
- **A held first wave.** In structure worlds, when the alert is full and the grace is over, the first warning of a system is held while no powered turret there holds ammunition, for at most half the grace (300 s on Normal; 0 when the grace is 0). Loading a turret releases it on the next tick. The ticks spent holding are state (`SystemThreat.Hold`, hashed only when non-zero).
- **A countdown.** `BeltNetwork.GetFirstWave(system)` (not state) says whether the system is counting down or held and how many ticks remain until the wave arrives, the 30 s warning included. The HUD banner shows it in amber before the first wave: `First wave in 8:23`, then `Load a turret: the first wave waits 4:10` while held.

## Consequences

- **Existing saves.** The content hash changes (the grace), so saves and replays written with earlier content are refused when they are loaded, as with every content change ([ADR 0032](0032-faster-research.md) and later). No version has been released.
- Late waves are much harder than before. Waves keep growing without a ceiling past the cap, so an endless game ends when the defence cannot grow with it; the preset goals (8 to 15 waves) reach the cap only on Hard and Brutal.
- The classic five-hour balance run of the cargo ports (`BalanceTests.CargoPortsKeepTheTurretsSuppliedAfterTheHomeOreIsGone`) is now measured with `LegacyWaveStrength`: with growing waves that static base is overrun around wave 70 with or without the ports, which says nothing about the ports.
- A player who builds noise and no turret gets at most 15 minutes on Normal from the moment the base first got loud, not for ever.

## Verification

- `WaveStrengthTests`: waves 0 to 90 never lose hit points and always carry the table's total; under the cap the spawn is identical to the legacy one; heaviest first; wave 5000 fits; a wave forced on a full system waits; the legacy world keeps the old tail.
- `FirstWaveTests`: the held warning arrives at grace plus half the grace; a loaded turret releases it at once and does not shorten the grace; the countdown reaches zero on the tick the wave spawns; a version 38 log replays byte for byte; a held session replays.
- Tests that assert the log version moved from 38 to 39. The golden checksums of the legacy content do not move.
- Balance bot, `--structures --minutes=150`, five seeds (20261121, 20261120, 777, 4242, 99), wins of 5 before and after, with the other shipped content unchanged:

| Preset | delay 6 s | delay 12 s | delay 20 s | First warning at 6 s delay |
| --- | --- | --- | --- | --- |
| Relaxed | 5, 5 | 5, 5 | 5, 5 | 24:29 to 26:29 |
| Normal | 5, 5 | 5, 5 | 1, 5 | 22:30 to 24:29 |
| Hard | 5, 5 | 1, 5 | 0, 3 | 21:32 to 21:46 |
| Brutal | 0, 0 | 0, 0 (one bot crash before) | 0, 0 (one bot crash after) | 20:42 to 21:40 |

The bot is a lower bound for hesitation and an upper bound for planning; whether the pace feels right needs a human.

## Alternatives considered

- **Raise the enemy cap.** Rejected: it costs simulation and drawing time and only moves the wave at which the tail is lost.
- **Hold the first wave without a limit.** Rejected: never loading a turret would switch the threat off.
- **Hold every wave.** Rejected: waves after the first are the game's pressure; only the first meets a player who may never have defended anything.
