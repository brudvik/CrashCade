# CrashCade

Top-down 2.5D arcade multiplayer racer. Vision and MVP scope: `docs/crashcade-visjon.txt` (Norwegian).
The user writes in Norwegian; answer in Norwegian. Code, identifiers and comments are in English; in-game text is Norwegian.

## Stack

- C# / .NET 10 everywhere. Godot 4.7.2 (.NET build) for presentation.
- Godot editor (not on PATH): `D:\Development\Tools\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe`
  (`..._console.exe` for command-line use).

## Layout

- `src/CrashCade.Sim` — pure C# simulation, **no Godot types** (uses `System.Numerics`). Car physics, track,
  collisions, laps, autopilot, `World` (fixed 60 Hz tick). Shared later by the dedicated server.
- `tests/CrashCade.Sim.Tests` — xUnit tests for the simulation.
- `game/` — Godot project (`project.godot`, `CrashCade.csproj`). Builds the scene in code from `scripts/Main.cs`.
  `dotnet/project/solution_directory="../"` so Godot builds the root `CrashCade.sln`.
- `game/tuning.json` — car tuning saved from the in-game panel (F1) when run from the editor.

## Conventions

- Sim coordinates: 2D plane, X right, Y down the screen. Heading 0 = +X, positive = clockwise = right turn.
  Godot mapping: sim (x, y) → Godot (x, height, y); car models face +X; yaw = -heading (`game/scripts/Convert.cs`).
- Simulation reads only `CarInput` and writes `CarState`. Rendering interpolates `PreviousState`→`State`.
  Keep it this way so online multiplayer is mostly transport.
- New tunable car values: add a field with `[Tunable(min, max, group, label)]` to `CarParams`; the panel picks it up.

## Commands

- Build all: `dotnet build CrashCade.sln`
- Tests: `dotnet test tests/CrashCade.Sim.Tests`
- Run game from CLI: `<godot>_console.exe --path game` (add `-- --autopilot` for a self-driving demo)
- Record frames for a visual check: `--resolution 1280x720 --fixed-fps 30 --write-movie <dir>/f.png --quit-after 900`

## Plan (from the vision)

0. Driving sandbox with live tuning ← **current**
1. Local 2–4 players on one screen (gamepads), shared camera, laps, finish, results
2. Two original power-ups + juice (sound, particles, shake)
3. Online: dedicated .NET 10 server (LiteNetLib), room code, lobby, rematch
4. Playtest: "is it fun for four people for ten minutes?" Don't expand scope before that is shown.
