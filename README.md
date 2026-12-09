<p align="center">
  <img src="docs/images/logo.png" alt="CrashCade" width="640">
</p>

<p align="center">
  <b>Chaos racing in the playroom!</b><br>
  A top-down 2.5D arcade party racer for the whole family: toy cars, a giant playroom floor, gifts, trains,<br>
  and points for style as well as speed. Play against bots or online with friends.
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="C#" src="https://img.shields.io/badge/C%23-game%20code-239120?logo=csharp&logoColor=white">
  <img alt="Godot 4.7" src="https://img.shields.io/badge/Godot-4.7%20.NET-478CBF?logo=godotengine&logoColor=white">
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows-0078D6?logo=windows&logoColor=white">
  <img alt="Multiplayer" src="https://img.shields.io/badge/online-up%20to%208%20players-ff8a00">
  <img alt="Steam" src="https://img.shields.io/badge/Steam-lobbies%20%26%20invites-1b2838?logo=steam&logoColor=white">
  <img alt="Accessibility" src="https://img.shields.io/badge/accessibility-keyboard%20%7C%20controller%20%7C%20remappable-2ea44f">
  <img alt="Languages" src="https://img.shields.io/badge/languages-English%20%7C%20Norsk-blueviolet">
  <img alt="Status" src="https://img.shields.io/badge/status-playtesting-yellow">
</p>

<p align="center"><a href="https://www.brudvik.org/prosjekter/crashcade?utm_source=github.com">Project page on brudvik.org</a></p>

---

<p align="center">
  <img src="docs/images/race-train.png" alt="Cars waiting at the toy train crossing" width="49%">
  <img src="docs/images/race-chaos.png" alt="Boost pad, marbles and gift boxes in the middle of a race" width="49%">
</p>

## What is CrashCade?

CrashCade is an arcade racer where the race is only half the fun. Up to eight toy cars with cartoon faces race on a
road mat across a giant playroom floor, past spectators, building blocks and crayons. You drift for boosts, ride in
each other's slipstream, jump off a picture book, squeeze through a gap in the toy blocks, wait for the toy train and
dodge the big beach ball. Or race in the kitchen, across a thin ruler bridge over a dish of spaghetti. Gift boxes hand
out marbles, butter, rubber balls, soap bubbles, springs, turbos and the rare joker. Pick your car's colour and hat.

Crossing the line first isn't everything: knocking others into a spin, jumping, collecting gifts and driving clean
laps all score points, so the winner of a championship is the one with the **most points**. Players who fall behind
get a tailwind and better gifts, so everybody stays in the race. That makes it fun for small children and grown-ups
at the same table.

## Features

**Racing**
- Arcade handling with drifting: hold drift through a corner and let go to earn a boost (a long drift earns two)
- Slipstream: tuck in behind another car to earn a boost
- Boosts go into a store of up to three, shown at the bottom of the screen. Fire them when you want; fired back to
  back, they stack
- Catch-up help for whoever is behind ("tailwind"), a little headwind for a runaway leader, and a guaranteed turbo
  when you are far behind. Choose *Little*, *Normal* or *A lot* in the menu
- Car-on-car knocks that depend on where you hit: bumps, rear pushes, side spins, PIT manoeuvres and head-ons
- Your car, your look: eight colours and nine hats (cap, top hat, chef's hat, cowboy hat, crown, propeller cap,
  Viking helmet, party hat), chosen in the main menu. Online, everyone sees yours; if two want the same colour, the
  first one keeps it

**The track: the Playroom**
- Boost pads, a book you can jump off, and toy blocks that let only one car through at a time
- A toy train crossing: when the lights flash and the barriers come down, you wait (or slam into them)
- A giant beach ball that rolls across the road at random
- The train and the ball come at the same moments for every player online, without extra network traffic

**The track: the Kitchen**
- A thin ruler bridge with no rails over a dish of spaghetti and meatballs: drive off the edge and you splash in
- Butter on the road is slippery, syrup is sticky
- A cutting board to jump off, sugar cubes that let one car through, and a rolling orange
- Choose the track in the main menu; when you host, everyone races on yours

**Random tracks**
- *Random playroom* and *Random kitchen* build a new track for every race: a new shape, with the boost pads, ramps,
  narrowings, gift boxes, train crossing or bridge, butter and syrup placed to fit it
- Every track has a code like `K1-7KQ2MX`. Liked one? Press *★ Save* on the results screen, pick it later from
  *Saved* in the menu, or choose *Track code* and type a code a friend sent you
- Online, the host's track is sent to everyone, so all players drive exactly the same one

**Gifts**
- **Marbles**: drop them behind you, and whoever drives into them spins
- **Butter**: drop a lump behind you; whoever drives into it slides and wobbles
- **Rubber ball**: rolls ahead along the road and spins the first car it hits (steer aside or jump to dodge)
- **Soap bubble**: a bubble round your car that takes the next knock, marbles, butter or ball for you
- **Spring**: jump over cars and obstacles
- **Turbo**: full speed ahead. Mostly for those at the back
- **Joker**: all your points in this race count double. Rare, and blocked for two races after you use it
- Carry up to three gifts; the oldest is used first. Each row of boxes gives one gift per pass

**Points and championships**
- Place points (10 / 7 / 5 / 3 …) plus style points for spins, gifts, jumps, drift boosts, slipstreams, fly-overs,
  clean laps and last-lap overtakes
- Style points are capped per kind and count less when earned far behind the leader, so nobody can farm one trick
- Championships of 1, 3 or 5 races. Results and the podium go by points
- End-of-race awards: *Bump King*, *Unluckiest Driver* and *Kamikaze*

**Play your way**
- Against bots offline, with three difficulty levels: *Easy* (winnable for small children), *Normal* and *Hard*
- Online with friends: host from the game, join with a 5-letter **room code** or a Steam invite (Valve relay, no port
  forwarding needed), or by IP address. A dedicated server is included for anyone who wants to self-host
- English and Norwegian: picked from your computer's language, changeable in the settings
- Your own names for the bots. When you host, everyone sees them

**Look and sound**
- Toon shading with ink outlines, coloured shadows, a wooden playroom floor and a tiled kitchen
- Comic-book shouts (*CRASH!*, *BOING!*), confetti, skid marks, squash and stretch
- Theme song *CrashCade Theme* by Kjell Arne Brudvik. Every sound effect is synthesised in code

<p align="center">
  <img src="docs/images/results.png" alt="Results ranked by points, with the podium" width="49%">
  <img src="docs/images/menu.png" alt="Main menu" width="49%">
</p>

## Accessibility

CrashCade should be playable by as many people as possible, including small children and players who can't or
don't want to use a mouse.

- **Everything works with the keyboard alone.** Every menu, window and choice can be reached with Tab / Shift+Tab or
  the arrow keys, Enter selects and Esc goes back. Settings tabs switch with PgUp / PgDn. The results screen has
  buttons for the next race and for the menu
- **Full controller support**, in menus too: the D-pad moves, A selects, Start pauses
- **A clear focus ring** (bright yellow) always shows which control is selected
- **Remappable keys**: two keys per action, with a one-click reset to the defaults. On-screen hints and the
  how-to-play screen always show *your* keys
- **Pause at any time** (Esc / Start). Offline the race stands still; leaving asks for confirmation first
- **Adjustable challenge**: bot difficulty and the amount of catch-up help are chosen in the main menu. *Easy* bots
  are slow, never catch up and never drop marbles
- **How to play** is shown before your first race and from the main menu, in short, simple lines
- **Comfort options**: camera shake can be turned off; master, music and effects volume are separate; music can be
  muted with one key
- **Skippable intro**: any key skips it. Note that the intro has bright flashes and shaking
- **Language** follows your computer (English or Norwegian) and can be changed at any time

Planned: a reduced-flashing mode, larger text, colour-blind friendly cues for gifts and hazards, and an optional
auto-accelerate mode. Ideas and feedback are very welcome.

<p align="center">
  <img src="docs/images/how-to-play.png" alt="How to play screen" width="49%">
  <img src="docs/images/settings.png" alt="Settings with remappable keys" width="49%">
</p>

## Controls

| Action | Keyboard (default) | Controller |
|---|---|---|
| Accelerate | W / ↑ | RT or A |
| Brake / reverse | S / ↓ | LT or B |
| Steer | A D / ← → | Left stick / D-pad |
| Drift | Space / Shift (or brake while steering) | RB |
| Fire a boost | Q / Enter | LB / Y |
| Use gift | E / Ctrl | X |
| Back on track | R | Back |
| Pause | Esc | Start |
| Music on/off · FPS counter | M · F3 | |

All keyboard keys can be changed in **Settings → Controls**.

## Getting started

### Play
Download `CrashCade-windows.zip` from the [latest release](../../releases/latest), unzip it and run `CrashCade.exe`.
Steam is optional: without it, you can still play offline and online by IP address (UDP port 7777). Everyone in an
online game needs the same version.

### Build from source
Requirements:
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Godot 4.7.2 .NET](https://godotengine.org/) (the *mono* build), plus its export templates if you want to export

```powershell
dotnet build CrashCade.sln                 # build everything
dotnet test tests/CrashCade.Sim.Tests      # simulation and networking tests
<godot>_console.exe --path game            # run the game
powershell -ExecutionPolicy Bypass -File tools/export-windows.ps1   # Windows zip in export/
dotnet run --project src/CrashCade.Server -- --port 7777            # dedicated server (direct UDP)
```

Useful flags after `--`: `--offline`, `--host`, `--join <address>`, `--name <name>`, `--lang en|no`, `--laps N`,
`--seed N`, `--track toybox|kitchen|random-playroom|random-kitchen|<code>`, `--autopilot`, `--no-intro`.

To look through many generated tracks at once: `dotnet run --project tools/TrackGallery -- --count 48` writes
`tracks.html` with a drawing of each.

## How it's built

```
src/CrashCade.Sim     Pure C# simulation (no Godot types): car physics, track, collisions, race rules,
                      track features, hazards, gifts, scoring, catch-up, bots. Fixed 60 Hz tick.
src/CrashCade.Net     Networking: transports (LiteNetLib UDP, in-memory loopback), binary protocol,
                      race server (host) and client. Offline and online look the same to the game.
src/CrashCade.Steam   Steam: lobbies with room codes, friend invites, Valve relay transport.
src/CrashCade.Server  Dedicated server (console app).
tools/TrackGallery    Draws many generated tracks on one page, to judge the track generator by eye.
game/                 Godot project: scene built in code, toon rendering, UI, audio, intro.
tests/                xUnit tests for the simulation and networking.
```

Online, each player simulates their own car (so steering always feels instant) and the host runs the race: phases,
laps, results and points. Other cars are shown slightly in the past and interpolated smoothly. Knocks are decided by
the car that hits, and the train and ball are computed from the race clock and a shared seed.

## Credits

- **Game design, development and music:** Kjell Arne Brudvik
- **Fonts:** [Lilita One](https://fonts.google.com/specimen/Lilita+One) and
  [Bangers](https://fonts.google.com/specimen/Bangers) (SIL Open Font License)
- **Steam integration:** [Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET) (MIT) and the Steamworks SDK
- **Engine:** [Godot Engine](https://godotengine.org/) · Networking: [LiteNetLib](https://github.com/RevenantX/LiteNetLib)

## License

No open-source license has been chosen yet, so all rights are reserved by the author. The fonts and third-party
libraries keep their own licenses.
