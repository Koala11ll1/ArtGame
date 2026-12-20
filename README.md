# Night Artillery

Multiplayer 3D artillery game for PC (Godot 4.8 .NET, C#). See `CLAUDE.md` for the design and
`docs/ROADMAP.md` for progress. **Picking the project up in a new session or on another PC: start with
`docs/HANDOFF.md`** (state, setup, what is untested, what is next). All work is on the branch
`claude/optimistic-faraday-j213kq`.

## What is in the game

- 4–10 players or bots, up to 10 castles on 12 possible spots on a 2.7 km map, mortars to rocket launchers, wind, fog of war (enemy bases are
  only rough circles until you hit them).
- Coins for hits: buy weapons, upgrades, a gun crew that fires your last aim, builders that repair and fortify.
- Each base has a **keep** (falls at 0) and **walls** (take most hits from outside). Close hits kill gunners at the
  gun and working builders at the walls.
- Bots at five skill levels (recruit … veteran).
- Three landscapes (forest hills, desert, mountains with castles on summits), each by night or day.
- Leave the gun and walk around your castle and along its walls (F).
- Online: host from the game or a dedicated server, LAN discovery, UPnP, rejoin after a disconnect.

## Requirements

- Godot 4.8 **.NET** edition
- .NET SDK 10

## Commands

```bash
dotnet build NightArtillery.sln
dotnet test src/Artillery.Core.Tests                 # rules, ballistics, economy, bots
dotnet run --project src/Artillery.Sim -- 2024 6     # console match: seed, bot count

godot --headless --path game --build-solutions --quit  # check that the Godot project builds
godot --path game                                       # main menu: new game vs bots, settings
godot --path game -- --seed 7 --bots 7 --name Vlad --lang en   # straight into a match
```

Multiplayer: main menu → Multiplayer → host a server (you play on it too) or join by `ip:port`; servers on the same
network or VPN show up by themselves. How to play with friends over the internet: `docs/PLAY_ONLINE.md`.

```bash
godot --headless --path game -- --server --port 7777 --fill 6   # dedicated server, starts when everyone is ready
godot --path game -- --connect 127.0.0.1:7777 --name Olena       # join a server at once
godot --path game -- --host --port 7777 --fill 6                 # host a server at once
godot --headless --path game --export-release "Windows Desktop" ../build/windows/NightArtillery.exe
```

The Windows zip is built by the "Windows build" workflow (run it by hand in Actions, or push a `v*` tag).

Settings (language, window, forest density, volumetric fog, mouse sensitivity, volumes) and the last new-game choices
are saved to `user://settings.cfg`. Any of `--seed`, `--bots`, `--name`, `--play`, `--screenshots`, `--preview`
skips the menu and starts a match; Esc in a match opens the pause menu.

Client options (after `--`): `--seed N`, `--bots N` (1–9), `--name X`, `--play`,
`--map forest|desert|mountains`, `--time night|day`, `--difficulty recruit|easy|normal|hard|veteran` (bot accuracy; also for `--host` and `--server`), `--lang uk|en`,
`--no-volumetric` (turn off volumetric fog on weak GPUs), `--trees 0.5` (tree density),
`--screenshots DIR` (scripted camera tour that saves PNGs and quits, use with `--fixed-fps 30`),
`--preview DIR` (dev: renders figures, gun crews, builders at work and fortification levels to PNGs and quits; use with `--fixed-fps 10`),
`--ui-shots DIR` (dev: renders the menu, its forms, the pause menu and the end screen to PNGs and quits),
`--export-sounds DIR` (dev: writes every synthesized sound to a WAV file and quits),
`--server`, `--host`, `--connect ip:port`, `--port N`, `--fill N` (multiplayer, see above),
`--ready` (dev: mark ready in the lobby by itself; a leader then starts once a second player is ready),
`--team blue|red|yellow|green` (dev: team to join in the lobby).

Maps: the landscape type changes the relief itself (`Terrain` in Core, so server and clients agree): forest hills
(the original), desert (dunes and two-step mesas, cacti, red rock) and mountains (every base on its own summit,
snow above 245 m, trees below 190 m). Day or night only changes the sky and light. The host picks both in the menu
or in the lobby; clients get them in `LobbyInfo` and `MatchStart`. The network protocol is now 9
(3 added the bot skill, 4 the wall/keep integrity and the `MenKilled` event, 6 teams, looks, the lobby leader and chat).

All sounds are synthesized at startup (`game/scripts/Client/Audio`), there are no audio files.
Far guns and explosions are heard late (speed of sound, 343 m/s); unrevealed enemy guns are heard from the centre of their map circle.

## Controls

| Key | Action |
|---|---|
| A / D | azimuth (Shift = faster) |
| W / S, mouse wheel | distance |
| RMB + mouse | aim azimuth and camera pitch |
| Space / LMB | fire |
| M | tactical map (LMB on the map aims) |
| B | arsenal (buy / equip / upgrade) |
| 1–4 | equip an owned weapon |
| G | crew: hold fire / resume |
| F | leave the gun and walk around the castle (WASD, Shift run, RMB look); F again to return |
| C | shell camera |
| Tab | scoreboard |
| F12 | screenshot to `user://` |

## Layout

```
src/Artillery.Core        game rules, no Godot dependency
src/Artillery.Core.Tests  xUnit
src/Artillery.Sim         console bot match
game/                     Godot project (client; server wrapper in scripts/Server)
tools/soldier/convert.gd  builds game/assets/characters/soldier.glb (dev only)
tools/sculta/             builds game/assets/weapons/{mortar,howitzer,rockets}.glb (dev only)
docs/HANDOFF.md           state of the project and next steps for a new session
tools/textures/           generates the tileable terrain textures (dev only)
```

Everything visual is procedural: terrain chunks come from `Terrain.HeightAt`, castles and guns
are built by `MeshBuilder`, materials are shaders in `game/assets/shaders` (masonry, roof tiles,
planks, worn paint, night sky with moon and stars, fireballs, smoke).

People are the exception: gun crews, sentries and builders are one rigged model, "Soldier" by doctortex
(CC BY 4.0 — the credit in `CREDITS.md` and the main menu must stay). `tools/soldier/convert.gd` explains how
`game/assets/characters/soldier.glb` is made from the downloaded files. The game turns its bones from its own poses,
puts the camouflage or the builders' overalls and orange vest on the uniform and paints the builders' helmets.

The guns (one mortar model for both calibres, the howitzer and the rocket launcher) are text in `tools/sculta/`,
built with [Sculta](https://github.com/wrong-nebula/sculta) 0.4.7: one mesh per moving part, already in the frame of
the node it hangs on. The game puts its own materials on the slots and projects the UVs Sculta does not write; without
the files it falls back to the `MeshBuilder` guns. To rebuild one (`mortar`, `howitzer` or `rockets`):

```bash
sculta eval --no-fs --no-strict --scene --smooth 35 --out game/assets/weapons/howitzer.glb tools/sculta/howitzer.sculta
godot --headless --path game --import
```

The ground uses four tileable textures (grass, dirt, rock, forest floor; albedo + normal, 512 px) made by a numpy
script. The terrain shader keeps its large-scale colours and only takes detail from them, sampled at two rotated
scales so the repeat does not show; rock on cliffs is projected from the side.

```bash
python3 tools/textures/terrain_textures.py game/assets/textures/terrain
```
