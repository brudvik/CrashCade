# CrashCade

Top-down 2.5D arcade multiplayer racer. Vision and MVP scope: `docs/crashcade-visjon.txt` (Norwegian).
The user writes in Norwegian; answer in Norwegian. Code, identifiers and comments are in English. In-game text is
Norwegian (the key) with English translations in `game/scripts/Loc.cs`; the language follows the computer
(Norwegian → Norwegian, else English) unless chosen in the settings.

## Stack

- C# / .NET 10 everywhere. Godot 4.7.2 (.NET build) for presentation.
- Godot editor (not on PATH): `D:\Development\Tools\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe`
  (`..._console.exe` for command-line use).

## Layout

- `src/CrashCade.Sim` — pure C# simulation, **no Godot types** (uses `System.Numerics`). Car physics, track,
  collisions, laps, autopilot, `World` (fixed 60 Hz tick), `Race` (Classic Race rules).
  Tracks: a `Track` is control points + width + `TrackFeatures`, named by a `TrackCode` (`TrackCode.cs`): theme
  letter (L/K/B/S) + version + 30-bit seed, written `K2-7KQ2MX`. Version 0 = a hand-made classic from `TrackLayouts` (seed =
  `TrackId`: Toybox = "Lekerommet", Kitchen = "Kjøkkenet"; only append), version ≥ 1 = `TrackGenerator`.
  `TrackTheme` (Playroom/Kitchen/Bathroom/Sandbox, only append) decides scenery and which features the generator uses;
  Bathroom ("Badet") is generator-only: a bridge over bath water, `SurfaceKind.Soap` (slides like butter, a bit
  longer) in corners and after the ramp, the ball drawn as a duck family, a `Drain` at a corner apex (pulls cars in and
  round, spins them over the middle; bots steer round it) and a `Shower` over a straight that runs on a schedule
  (`Hazards.Shower`, its own seeded stream; wet road slows and slides). `--shower-on` draws it running all the time
  (`--digger-on` likewise loops the sandbox digger; both are looks only). New theme features go inside the
  theme's own branch in `FeaturePlacer` so the other themes' `TrackRandom` draw order (and saved codes) stays.
  Sandbox ("Sandkassa", generator v2 only) always crosses itself, plus a `Tunnel` (60–80 m, round walls:
  `TrackCollision` pushes the car back from the last `Tunnel.CurveWidth` m and sets `CarState.WallRide`, never a slam;
  the camera drops behind the car, `Main.TunnelBlend`), 2–4 `SandCastle`s (crumble, stand again after
  `CastleRebuild`; per game like gift boxes), a `WaterChannel` with a `Ramp` before it (splash on the ground, jump it),
  a `DiggerSpot` (`Hazards.Digger` schedule, own stream; its heap is deep sand on one half), and the `SandBucket` gift
  instead of the fake gift (drops a `DropKind.Castle`).
  **Crossings (generator v2):** `TrackGenerator.Version` = 2; v1 output is frozen (every change is behind
  `version >= 2`) and `TrackCatalog.Create` builds a code with its own version. 35 % of v2 tracks (all sandbox ones)
  cross themselves once, 720–860 m: a figure-8 (`FigureEight`: two squircle lobes, arms crossing at 60–90°) or a
  loop with a loop inside (`Curl`: a limaçon with its inner loop blown up 2.1–2.4×, about a third of them); the crossing
  (`TrackAnalysis.Crossings`) becomes an `Overpass` on the straighter pass (`RoadHeightAt`, 4.5 m, 24 m ramps),
  nothing else within ±40 m of it on either pass, start ≥ 85 m away (`CrossingStart`). `CarState.Ground` = road height
  under the car (set in `World.Step`, also for remote cars, not sent); `Height` stays height above the road. Anything
  that compares two things in 2D also compares level (`CarState.Level`, `MarblePatch.Level`). Hintless
  `Track.Query` can land on the wrong pass: use the car's hint (`ResetToTrack`, grid via `Track.GridDistance`) or
  `Track.ControlPointDistance`. `TrackBuilder` raises road and rails, opens the deck over the lower road; the minimap draws the upper pass
  on top and tunnels darker.
  `TrackCatalog.Create(code)` builds either kind. `TrackSelection` is the host's choice: `Fixed` (classic or code) or
  `Random` (a new track of the theme every race; `Next` is the coming one, shown in the lobby). Menu choices: the two
  classics, random playroom/kitchen/bathroom/sandbox, or a typed code (`ClientSettings.Track` 5 = random bathroom and 6 = random sandbox were
  appended; `MainMenu.TrackMenuOrder` lists it before the code); saved codes live in `ClientSettings.SavedTracks` ("★ Lagre" on
  the results screen). `--track toybox|kitchen|random-playroom|random-kitchen|random-bathroom|random-sandbox|CODE` overrides (`TrackSelection.Parse`).
  `TrackGenerator` (deterministic `TrackRandom`, never `System.Random`): star-shaped loop of 10–16 points with
  wobble and dents → scale to 620–740 m → `Relax` eases too-tight bends → start inserted mid longest straight →
  `FeaturePlacer` puts features by rules from the classics (rows at 28 m and ~half way, exit pads on the inside line,
  ramp with a pad lined up before it, narrowing on a straight, crossing where the rails stay clear, bridge ≥ 190 m
  in with a pad before it, butter inside / syrup outside corners, ball ranges) → `TrackValidator` (curve radius
  > 13 m, parts ≥ 35 m apart, grid on a straight, no overlapping features, rails clear); a failed attempt tries the
  next one from the same seed (~2 attempts, a few ms). **Changing the generator output breaks saved codes:** bump
  `TrackGenerator.Version` and the fingerprints in `TrackGeneratorTests.Saved_codes_keep_giving_the_same_track`.
  `TrackAnalysis` (curvature, straights, corners, bounds, open infield spot) is shared by generator and scenery.
  `TrackGeneratorTests` fuzz hundreds of seeds (validity, must-have features, bots finish, bridge falls on par with
  the classic kitchen). `tools/TrackGallery` draws many tracks to an HTML page (`--stats` prints rejection reasons).
  Gameplay: `TrackFeatures` (boost pads, narrowings, ramps, gift-box rows, train crossing, ball ranges, bridges with
  no rails — off the deck the car falls in (`CarState.FallTime`, negative `Height`) and is put back — and butter/syrup
  `SurfacePatch`es; placed in `TrackLayouts`), `Hazards` (train + ball schedule from race time and a seed), `Items` (marbles, butter, rubber ball, soap bubble, spring, turbo, joker;
  position-weighted roll), `TrackHazards` (what they do to a car). Catch-up ("medvind") and slipstream live in `World`.
  Bot difficulty (`BotDifficulty` → `BotSkill`: speed scale, share of catch-up, marbles, item delay, how hard it steers around cars — Easy/Normal avoid, Hard rams) is chosen in
  the main menu and applies offline and to the host's bots. Easy must stay winnable for small children.
  Cars per race (menu "Biler", 1–8): offline `OfflineSession(bots:)`, hosting `ServerOptions.BotFillTarget`.
  Bots keep drops (marbles, butter, fake gift) away from bridges (`AutoPilot.NearBridge`).
  Kitchen extras: the rolling ball is an egg that cracks on the first car (`World.CrackEgg`) and leaves a
  `DropKind.Yolk` patch (slides like butter; the drop message also hides the egg in other games); a cheese
  `SurfaceKind.Grater` on the classic kitchen's left straight slows without stopping. The fake gift
  (`ItemKind.FakeBox` → `DropKind.FakeBox`) bursts on the first car to touch it in every game and spins it.
  Rotten egg: last on the results (`Race.RottenEggFor`) wears it next race (`RaceCar.RottenEgg`, sent in
  `RaceStart`), only for show. Trophies (`game/scripts/Trophies.cs`): stats in `ClientSettings.Stats`, titles,
  and hats appended to `HatKind` that a trophy unlocks; best lap per track code in `ClientSettings.BestLaps`.
  Boosts: drifts (tier 1 = one, tier 2 = two) and slipstreams put boosts in a store (`CarState.BoostCharges`, max
  `CarState.MaxBoostCharges` = 3, local only, not sent); `CarInput.Boost` fires one (`World.FireBoost`), and fired
  boosts stack up to three charges' worth. Boost pads and the turbo gift still boost at once. Bots fire on straights.
  Gifts queue the same way: `CarState.Item` (next used) + `Item2`/`Item3`, max `CarState.MaxItems` = 3, oldest first;
  one gift per box row per pass (`RaceCar.LastGiftRow`); a full store raises `CarEvents.ItemStoreFull`.
  Gifts against the front (rolled mostly at the back): `Magnet` (`CarState.MagnetTime`: pulled towards the nearest
  car ahead, a bit faster), `Ink` and `Shrink` hit `World.FrontTarget` (the leader, or 2nd if you lead). Ink and
  shrink travel as a `HitEffect` with `HitKind.Ink/Shrink` + `StatusTime` (like knocks: applied locally if the
  target is simulated here, else `OutgoingHits` → host → victim); a soap bubble takes them. Shrunk = slower
  (`ShrinkSpeed`) and light in `CarCollision.Mass` (`ShrinkMass`); ink covers the HUD and makes bots wander.
  Horn: `CarInput.Horn` (H / D-pad up) sets `CarState.HornTime`; works on the grid and after the finish too. Each
  hat has its own horn (`game/scripts/Horns.cs` → `Synth.CarHorn`) and comic word; bots toot at the car ahead now and then.
  Catch-up level (`CatchUpPresets`: Off/Low/Normal/High; `Off` was appended, so the menu lists `MenuOrder`; the HUD shows
  tailwind/headwind and the guaranteed turbo — tailwind for cars behind incl. a small floor, headwind for a
  leader far ahead of cars that can catch up, guaranteed turbo when far behind) is also a main-menu choice; it is
  written into the host's `CarParams`, so every player uses the same. Tuned by simulating a good driver against one
  10 % slower: Normal leaves the slower one ~1 s behind and lets them win about a third of the time.
  Scoring (`Scoring.cs`): place points (10/7/5/3/…, +1 for finishing) plus capped style points (spins, gifts, jumps,
  drift boosts, slipstream, fly-overs, clean laps, last-lap comeback), scaled down when earned far behind; DNF halves
  style points; the joker gift doubles the race. Results and podium rank by points. `Championship` adds races up
  (1/3/5, chosen in the menu) and blocks the joker for 2 races after use. The host keeps score: players report their
  own style events (`MessageType.ScoreEvent`), scores ride in snapshots.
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

## Look and sound (game/scripts)

- Cartoon style: `Toon` (toon-shaded materials + a full-screen ink-outline pass on the camera), `UiTheme`
  (Lilita One / Bangers fonts in `game/fonts`, OFL). Godot does not pass themes through CanvasLayer, so assign
  `UiTheme.Shared` to each top-level Control on a CanvasLayer.
- World: `Playroom` ("Lekerommet": wooden floor shader, rug, toys, spectators, bunting, start gantry with lights,
  podium; `PlayroomKitchen.cs` swaps in the tiled floor and giant food for the Kitchen, Main rebuilds it when the
  track changes and `Playroom.PodiumCenter` follows; classics keep their hand-placed podium, rug and second
  spectator group, generated tracks get them from `TrackAnalysis`; toys are seeded by the track code;
  `PlayroomBathroom.cs`: small white/aqua tiles, bath mat, bathtub, toiletries, rubber-duck spectators), `TrackBuilder` (road mat + toy-block rails, none over a bridge),
  `TrackProps` (boost pads, narrowing blocks, book ramp, gift boxes, rail crossing + train, beach ball, marbles;
  `TrackPropsSandbox.cs`: tunnel hill and tube, castles, channel, digger and heap, sand ramp; `PlayroomSandbox.cs`: sand floor, wooden frame, buckets, spades, trucks; `TrackPropsKitchen.cs`: ruler bridge over spaghetti, butter, syrup, cutting board, sugar cubes, orange; `TrackPropsBathroom.cs`:
  toothbrush bridge over a bathtub, soap suds, sponge ramp, soap bars, a duck family on the ball's path — animated
  from `IRaceSession.World`), `CarVisual` (car with a face, squash/stretch, impact
  detection from velocity changes), `Effects` (comic shouts, sparks, confetti, `SkidMarks`, `SpeedLines`),
  `Showcase` (menu/lobby cars on the podium).
- Audio: recorded CC0 sounds in `game/assets/sfx` (sources in `CREDITS.md`): six engine loops played inside each
  car's `AudioStreamGenerator` (two neighbouring loops blended and pitched to the rev level, `EngineLoops`; the
  `.wav.import` files keep them uncompressed 16-bit, which the code needs), Kenney knocks and menu clicks
  (`GameAudio.RecordedImpact`). Settings → Lyd → "Motor og smell" (`ClientSettings.RecordedSounds`,
  `--synth-sounds`) switches back to the synthesised ones, which are also the fallback. A hard limiter on the
  master bus stops pile-ups clipping. Otherwise `Synth` generates the sound effects in code; the music is the user's own theme song
  (`game/assets/music/ka-brudvik-crashcade-theme.mp3`, "CrashCade Theme" by Kjell Arne Brudvik), with the old
  synth loop as fallback. `GameAudio` plays them (buses Music/Sfx, live engine synth per car). `--dump-audio DIR` writes them all to WAV.
- Logo and icon: `game/assets/logo` (menu logo, start-up `LogoIntro`, boot splash, window/exe icon). `--no-intro` skips the intro.
  The music is not started by `GameAudio`: the intro starts it on the impact (Main starts it when there is no
  intro). The intro ends by flying its logo into the menu's (`MainMenu.LogoRect`, `HoldForIntro`/`Reveal`).
- Test flags also include `--lang en|no` (UI language without saving it), `--settings-tab N` (open settings on start), `--howto`, `--trophies`, `--open-pause` (open those panels), `--tuning` (tuning panel outside the editor), `--seed N` (offline train/ball schedule, to reproduce a situation), `--autodrift` (autopilot drifts through corners), `--hold-boosts` (autopilot keeps its boosts and gifts, to see the HUD fill up), `--gift bubble|butter|bouncer|…` (offline: every car gets that gift now and then), `--laps N` (offline), `--rotten-egg` (offline: you and a bot wear the rotten egg), `--crash-test`
  (a bot T-bones you after the start), `--screenshot-interval S`, `--perf` (frame times, printed every 10 s —
  printing to the console every second caused the very stutter it measured), and `--no-fx/--no-skids/
  --no-outline/--no-shadows/--no-audio/--no-vsync` to isolate costs. F3 in game shows FPS and the slowest frame.
- Don't run test instances while the user is playing: they compete for the machine and look like lag.
- Race camera (`ClientSettings.Camera` → `CameraView`: Above (default), Behind, Driver; settings → Skjerm, and
  `GameInput.CycleCamera` = C / R3 in a race, saved): `FollowCamera.Follow`. Behind follows the direction of travel
  (a spin doesn't whirl it) and goes low in tunnels and under overpasses (`Main.UnderpassBlend`); Driver hides the
  own car. Closer views shrink comic words (`Effects.WordScale`) and name labels (`CarVisual.LabelScale`).
  `--camera above|behind|driver` picks one for a test run. The HUD shows the three cameras under the minimap
  (`Hud.SetCamera`, clickable). The driver's view has a rear-view mirror (`RearMirror`: a second camera into a
  small `SubViewport`, shown flipped; renders only while shown). Floating text (comic words, names) is made with
  `RearMirror.WithTwin`: the normal label on `TextLayer` for the main camera, a mirrored twin on `MirrorTextLayer`
  that the mirror turns to face itself, so words read the right way in the mirror. Each camera has its own outline
  pass on its own layer (`Toon.MainOutlineLayer`/`MirrorOutlineLayer`): a full-screen pass seen by both cameras
  inked the main view twice. Comic words also shrink in a full field (`Effects.WordScale`, 8 cars = 0.7).
- Rocket start (`StartLine`, sim): throttle down from 0.15 s before "GO" to 0.3 s after gives a 0.9 s boost
  (`CarEvents.RocketStart`); held through the countdown it only revs (`CarVisual.Revving`). Bots get one by chance
  (more for harder bots). Runs only for simulated cars (online: own car here, bots on the host).
- Snapshots stamp each car with the tick of the game that drives it (16 bits; the player's send sequence, or the
  host's tick for bots), and every remote car has its own render clock (`SnapshotBuffer.RenderTick`): updates that
  reach the host unevenly no longer make cars jump and stall.
- Feel: drift dust in the theme's colour (`CarVisual.DustColor`), rail-scrape sparks and landing ink
  (`Effects.Scrape/Landing`), stacked boosts burn bigger, rolling sound per surface (`RoadSound`: deck, slick,
  sticky, sand, tunnel echo, water) and engine pitch per class. Finish: the winner's name (`Hud.WinnerBanner`) and,
  offline, 0.9 s of slow motion (`Engine.TimeScale`). Podium: third, second, first hop up in turn
  (`RaceVisuals.PodiumTime`), the winner toots, the last car gets the rotten egg thrown at it. HUD: seconds to the
  car ahead/behind (`Hud.UpdateGaps`), arrows/marks for balls and magnets coming at you (`ThreatArrows`). Menu ↔
  race go through an iris wipe (`TransitionWipe`).
- Look polish: the ink pass (`Toon.OutlineShader`) takes a deep shade of what it outlines (`hint_screen_texture`),
  gets thicker near the camera and thinner far off, and adds lighter inner lines at strong colour changes; toon
  `light()` puts halftone dots in sun shadow (global `toon_halftone`, 0 on low graphics); glossy paint has a sky
  streak (`sheen`, `toon_sheen`); floors/water get `toon_fresnel` shine and SSR on high. `Toon.Blob` puts soft
  patches under toys (`PlaceToy`), gift boxes and spectators; `TrackBuilder.RailShade` darkens the foot of the rails.
  Tilt-shift from above (`FollowCamera.TiltShift`, DOF on the camera's own attributes; off on menu/podium because
  labels write no depth, `--no-tiltshift`). `PlayroomLight.cs`: window light shafts with dust and a floor patch
  (angle/colour per light), sunset panes (`EveningSwap`), steam from pots, `Grade` per theme → `ScreenGrade`
  (canvas layer 0, multiply tint + vignette) and environment saturation/contrast. `Ambience`: dust motes, flour,
  soap bubbles, butterflies/leaves, fireflies at night, following `FollowCamera.Focus`.
- Evening: `TimeOfDay.Evening` (appended; Random = 25 % night, 20 % evening) resolves per race to `Daylight`
  (`World.Light`, a byte in RaceStart; `World.Night` reads it). `Main.ApplyLight`: low orange sun (long shadows),
  warm `night_tint`, sunset sky in the garden, car lights on. `--evening` for a test run.
- Boost reminder (`Hud.RemindOfBoosts`): boosts held 9 s (5 s with a full store) blink the boost slots; a full
  store sends a wave over gift and boost slots (each to 1.5× and back).
- Beyond the play area (`PlayroomRoom.cs`, for the low cameras): indoor themes stand in a room `RoomMargin` (175 m)
  past the track's bounds, ~×30 real size (walls with a world-space pattern shader, skirting, ceiling, window,
  door, furniture per theme: bed/bookshelf/sofa, counter/stove/fridge/table, basin/mirror/toilet/towel); the
  sandbox is a garden (lawn, picket fence as multimeshes, trees, house, clouds, procedural sky; the sand floor
  only fills the frame). None of it casts shadows. `Playroom.ApplyAtmosphere` sets depth fog per theme from 150 m
  (the view from above never reaches it) and the ink outline fades far away.
- Graphics quality (`ClientSettings.Graphics`, settings → Skjerm; `Main.ApplyGraphics`): Low = no outline pass, no
  shadows, no glow, 3D at 75 % with FSR, `Effects.Reduced` (a third of the particles), no skid marks; Medium =
  2048 shadow atlas, 60 m shadows; High = everything. The `--no-*` flags still switch things off on top.
- Crash log (`CrashLog`, installed first in `Main._Ready`): a Godot `Logger` + unhandled-exception hooks write
  errors (with game version, hardware and the last output lines) to `user://crash-logs/crash-*.txt`, one file per
  session that had errors, newest 20 kept; settings → Generelt → "Feillogger" opens the folder.
- Game state flags that other players must see (horn, ink, shrink, magnet, bubble…) are picked up from the car
  states in `Main.ReactToCarFlags`, not from `CarEvents`: remote cars have no events, only the flags in the snapshot.
- HUD (`Hud`): bottom centre is the driving cluster: three gift slots (left, next one gold-rimmed) and three boost
  slots (right) with their keys, the speed, the boost meter, and the drift meter while drifting. New gifts and boosts
  are announced mid-screen below the car (stacked, newest on top, at most three); key hints run along the top.
- Input: `GameInput.Pause` (Esc / Start) opens the pause menu in a race and backs out of panels elsewhere (never quits);
  `Confirm` (Enter / A) is only the results-screen rematch; menus are navigated by focus (ui_accept). Don't use
  `ui_cancel` in a race: on a gamepad it is B, the brake. The tuning panel only exists in the editor or with `--tuning`.
- Version: `application/config/version` in `project.godot` (shown in the menu with the protocol number) and the
  file/product version in `export_presets.cfg` — bump them together.
- Test instances write their `--name` into the player's `user://client.json`: back it up and restore it around
  two-instance runs.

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
- Dedicated server: `dotnet run --project src/CrashCade.Server -- --port 7777 [--track kitchen|random-kitchen|K1-7KQ2MX]`
- Track gallery: `dotnet run --project tools/TrackGallery -- --count 48 --out tracks.html [CODE ...]`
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
- Bump `Protocol.Version` whenever a message layout changes (now 15).
- Compact wire format: a car state is 21 bytes of fixed point (`Codec.WriteCarState`: position 1/32 m in int16, so
  coordinates must stay within ±1024 m; timers in 25 ms bytes; a second flags byte for horn/magnet/ink/shrink). Snapshots
  carry finish times, stats and scores only when they changed or every 20 ticks (`RaceServer.BroadcastSnapshot`).
- The host sends the whole track in `RaceStart` (`WriteTrack`: code, width, control points, every feature), not just
  its code, so players never depend on having the same generator version; `Lobby` carries the `TrackSelection`.
- Train and ball need no messages: every game computes them from `World.HazardTime` (the host's race clock) and
  the seed sent in `RaceStart`. Gift boxes and item rolls are local to each game. Dropped marbles and butter
  (`MessageType.ItemDrop`, a `MarblePatch` with a `DropKind`) and rubber balls (`MessageType.BallThrown`) go player →
  host → everyone else. A `RollingBall` moves in track coordinates (distance + fixed lateral), so every game rolls it
  the same way from the throw; like marbles, a ball only affects the car in its own game (the victim decides), and
  the thrower gets the style points. The soap bubble (`CarState.BubbleTime`, a flag on the wire) takes the next spin:
  marbles, butter, balls and the beach ball check `PopBubble`, local car knocks are undone by `World.Absorb`, and
  `HitEffect.ApplyTo` pops it for knocks from other players. Car height (jumps) travels in `CarState`.
- Car looks (`CarLook`: palette colour, `HatKind`, `PaintPattern`, `StickerKind`, `WheelStyle` and `CarClass`, one
  byte each via `Codec.WriteLook/ReadLook`, only append to the enums): colour and hat in the menu, the rest in the
  garage (`GaragePanel`; parts in `CarParts`: pattern shader, sticker meshes, wheel styles), sent in `Hello`; the host keeps the wanted colour if it is free, else the lowest free one, and sends looks in `Lobby` and
  `RaceStart` (`RaceCar.Look`). Bots get a fixed look each (`CarLook.ForBot`). Hats are built in `CarHats`.
  Garage parts not listed in `Unlocks` (game/scripts/Trophies.cs) are free; the rest open with trophies
  (`ClientSettings.Look` drops locked parts).
- Car classes (`CarClasses.Apply(shared, class)`): Allround uses the host's `CarParams` itself (live tuning still
  works), Light/Bully/Drifter a scaled copy (`CarParams.Mass` feeds `CarCollision.Mass`). Every game builds each car's
  params from its look, so only the shared params go on the wire. `CarClassTests` keeps lap times within ±5 % per
  track and ±2 % on average — retune the multipliers if car physics change.
- Night races: the host's `TimeOfDay` (Day/Night/Random 25 % from the race seed, `TimeOfDayRules`) sets
  `World.Night`, sent in `RaceStart`. Looks only: `Main.ApplyNight` sets the global shader uniform `night_tint`
  (declared in project.godot, multiplies `toon_ambient`), moonlight, dark haze/sky; `Playroom.SetNight` switches
  `PlayroomNight.cs` (fairy lights on the rails, lamps, glow stars, moon/stars) and window materials; cars get head-
  and tail-lights (`CarVisual.SetNight`). Toon `light()` scales shadow fill and rim by a lamp's attenuation — without
  that, lamps tinted whole clustered-render tiles (blocky patches). `--night` (offline), `--garage` open them.
- Car-on-car knocks (`CarCollision`): attacker/victim, where the victim was hit (bump/skid, rear push, side spin,
  PIT on a rear corner, head-on), boost counts as extra mass, protection after a spin, wall graze vs slam.
  Online the **attacker decides**: only the attacker sees the victim as it was before the hit, so its `World`
  queues a `HitEffect` (`OutgoingHits`) that goes via the host to the victim's game (`MessageType.HitOn`). The
  host counts knocks (`Race.RecordHit`) for the awards (`RaceAwards`). Head-ons are detected by both sides.
- Hosting = `CompositeServerTransport(loopback for the host's own player, LiteNet :7777, Steam)`.
  Joining: the menu field takes a room code (5 chars → Steam lobby search) or an IP address.

## Plan

0. Driving sandbox with live tuning — done
1. Race flow (`Sim/Race.cs`): countdown, laps, finish, grace period, results, rematch, bots — done
2. Online via LiteNetLib: host / join by IP, lobby with names + ready, rematch, UPnP — done
3. Steam transport: lobby, friend invite, room code, Windows export — done
4. Gameplay depth: catch-up, slipstream, boost pads, narrowing, ramp, train crossing, rolling ball, gift boxes
   with marbles/spring/turbo — first version done
5. Playtest: "is it fun for four people for ten minutes?" — confirmed by beta testers (Nov 2026)
6. Expansion (0.9.0): horn, new gifts (magnet, ink, shrink ray), Bathroom theme, smaller snapshots,
   graphics quality setting, crash log
7. Crossing tracks and the sandbox (0.10.0): generator v2 figure-8s and loops-in-loops with overpasses, tunnel,
   sand castles, digger, water channel, sand bucket; camera from behind and from the driver's seat
8. Night races, car classes and the garage (0.11.0) ← **now**: playtest these ← **now**: playtest these
