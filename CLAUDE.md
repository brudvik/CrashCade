# CrashCade

Top-down 2.5D arcade multiplayer racer. Vision and MVP scope: `docs/crashcade-visjon.txt` (Norwegian).
The user writes in Norwegian; answer in Norwegian. Code, identifiers and comments are in English; in-game text is Norwegian.

## Stack

- C# / .NET 10 everywhere. Godot 4.7.2 (.NET build) for presentation.
- Godot editor (not on PATH): `D:\Development\Tools\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe`
  (`..._console.exe` for command-line use).

## Layout

- `src/CrashCade.Sim` — pure C# simulation, **no Godot types** (uses `System.Numerics`). Car physics, track,
  collisions, laps, autopilot, `World` (fixed 60 Hz tick), `Race` (Classic Race rules).
- `src/CrashCade.Net` — networking, no Godot: `ITransport` (LiteNetLib + in-memory loopback), binary `Protocol`,
  `RaceServer` (host), `RaceClient` (player), `IRaceSession` (offline and online look the same to the game).
- `src/CrashCade.Steam` — Steam: `SteamService` (init, AppID 480 for now), `SteamServerTransport`/`SteamClientTransport`
  (Steam Networking Sockets over Valve relay), `SteamLobbyService` (room code as lobby metadata, invites).
  Uses `third_party/steamworks` (Steamworks.NET standalone 2025.165.0 + Valve-signed `steam_api64.dll`).
- `src/CrashCade.Server` — dedicated server console app (same `RaceServer`, direct UDP only).
- `tests/CrashCade.Sim.Tests` — xUnit tests for simulation and networking (loopback + real UDP on localhost).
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
- Run game from CLI: `<godot>_console.exe --path game`. Test flags after `--`: `--offline`, `--host`,
  `--join ADDRESS`, `--name NAME`, `--ready`, `--autopilot`, `--screenshots DIR`.
- Two-instance online check: headless host `--headless --path game -- --host --name Vert --ready --autopilot`
  plus a windowed client `-- --join 127.0.0.1 --name Gjest --ready --autopilot --screenshots <dir>`.
- Dedicated server: `dotnet run --project src/CrashCade.Server -- --port 7777`
- Windows build for friends: `powershell -ExecutionPolicy Bypass -File tools/export-windows.ps1` → `export/CrashCade-windows.zip`
  (needs Godot export templates in `%APPDATA%\Godot\export_templates\4.7.2.stable.mono`).
- Steam can't be tested between two processes on one account (P2P to yourself across processes hangs), but
  works inside one process: a scratch console app with `RaceServer(new SteamServerTransport())` +
  `RaceClient(new SteamClientTransport(SteamService.LocalId))` runs a full race. Real tests need two accounts.
- Record frames for a visual check: `--resolution 1280x720 --fixed-fps 30 --write-movie <dir>/f.png --quit-after 900`

## Online architecture (decided)

Friends play remotely, and the game must not depend on servers the author runs.
- The host's game runs the server in-process (listen server); a dedicated .NET server is also shipped so anyone can self-host.
- Networking behind an `ITransport` abstraction: LiteNetLib direct IP (+ UPnP) for development and as a fallback;
  Steam (lobbies, friend invites, room code as lobby metadata, Valve relay) as the main path. Dev uses AppID 480.
- MVP netcode: each client is authoritative for its own car; the host owns the `Race` (phases, laps, results, later power-ups).
  Remote cars are interpolated ~100 ms behind. Sends are 60 Hz; the render clock is corrected gently
  (see `RaceClient.AdvanceRenderClock`) — aggressive correction caused visible stutter.
- Bump `Protocol.Version` whenever a message layout changes.
- Hosting = `CompositeServerTransport(loopback for the host's own player, LiteNet :7777, Steam)`.
  Joining: the menu field takes a room code (5 chars → Steam lobby search) or an IP address.

## Plan

0. Driving sandbox with live tuning — done
1. Race flow (`Sim/Race.cs`): countdown, laps, finish, grace period, results, rematch, bots — done
2. Online via LiteNetLib: host / join by IP, lobby with names + ready, rematch, UPnP — done
3. Steam transport: lobby, friend invite, room code, Windows export — done; first playtest with friends ← **now**
4. Two original power-ups + juice (sound, particles, shake)
5. Playtest: "is it fun for four people for ten minutes?" Don't expand scope before that is shown.
