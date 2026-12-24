# 0076. Build on .NET 10 and Godot 4.8

- Status: accepted
- Date: 2026-12-24
- Area: engine, tooling
- Extends: [ADR 0001](0001-engine.md) (Godot 4 with C#) and [ADR 0048](0048-windows-release-pipeline.md) (the release pipeline)

## Context

The game used .NET 8 and Godot 4.7.2. Support for .NET 8 ended on 10 November 2026, so the runtime shipped inside the exported game no longer gets security fixes. .NET 10 is the current long-term release, supported until 14 November 2028. Godot 4.8 needs .NET 10.

The simulation must give the same result for the same commands (ADR 0002), and a save is a snapshot guarded by a hash of the state layout (ADR 0071), so a new runtime must not change either.

## Decision

- Every project targets `net10.0`, and the game uses `Godot.NET.Sdk/4.8.0`.
- `global.json` pins the SDK to 10.0.405 with `rollForward: latestFeature`: a newer 10.0 SDK is accepted, another major version is not. The workflows install the SDK from that file.
- The Godot version has one source, the SDK reference in `game/Starfoundry.Game.csproj`. The scripts under `tools/` read it and look for exactly that engine version. Godot names its releases without a trailing zero, so the SDK `4.8.0` belongs to the engine and templates `4.8`; `Get-GodotVersion` does that conversion.
- Godot 4.8 toggles full screen with `Alt+Enter` by default. The project turns this off, because the change would bypass the game's own window setting.

## Consequences

- The runtime and the engine are supported versions again. Contributors need the .NET 10 SDK and Godot 4.8 Mono; Godot 4.7.2 can stay installed next to it, but it cannot build this project.
- The simulation did not change. On .NET 8 and .NET 10 the benchmark ends with checksum `079EEA1E3D6360A4`, a 60-minute scripted campaign prints the same report, and a save written on .NET 8 loads on .NET 10 with the same layout hash and stays on the same checksum for 9,000 more ticks.
- Performance is not worse: 0.075 ms per tick on average against 0.083 ms, and 0.148 ms at p99 on both.
- The text-fit audit finds no overflow in Spanish or English at 800x600, 1024x600, 1280x720 and 1920x1080. At 1920x1080 some panels miss the 100 ms opening budget on the development PC; they miss it with Godot 4.7.2 too, with the same average.
- The next Godot upgrade changes the SDK reference, `config/features`, the credits and the documents.

## Alternatives considered

- Stay on .NET 8 and Godot 4.7: no work now, but the game would ship an unsupported runtime.
- Move only the simulation to .NET 10: the game project references it, so both have to move together.
- Leave the SDK unpinned: a machine with a later major SDK would build with other analyzers and defaults than CI.
