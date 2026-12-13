# Night Artillery

Multiplayer 3D artillery game for PC (Godot 4.8 .NET, C#). See `CLAUDE.md` for the design and
`docs/ROADMAP.md` for progress.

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

Settings (language, window, forest density, volumetric fog, mouse sensitivity, volumes) and the last new-game choices
are saved to `user://settings.cfg`. Any of `--seed`, `--bots`, `--name`, `--play`, `--screenshots`, `--preview`
skips the menu and starts a match; Esc in a match opens the pause menu.

Client options (after `--`): `--seed N`, `--bots N` (1–9), `--name X`, `--play`, `--lang uk|en`,
`--no-volumetric` (turn off volumetric fog on weak GPUs), `--trees 0.5` (tree density),
`--screenshots DIR` (scripted camera tour that saves PNGs and quits, use with `--fixed-fps 30`),
`--preview DIR` (dev: renders figures, gun crews, builders at work and fortification levels to PNGs and quits; use with `--fixed-fps 10`),
`--ui-shots DIR` (dev: renders the menu, its forms, the pause menu and the end screen to PNGs and quits),
`--export-sounds DIR` (dev: writes every synthesized sound to a WAV file and quits).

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
| C | shell camera |
| Tab | scoreboard |
| F12 | screenshot to `user://` |

## Layout

```
src/Artillery.Core        game rules, no Godot dependency
src/Artillery.Core.Tests  xUnit
src/Artillery.Sim         console bot match
game/                     Godot project (client; server wrapper in scripts/Server)
```

Everything visual is procedural: terrain chunks come from `Terrain.HeightAt`, castles and guns
are built by `MeshBuilder`, materials are shaders in `game/assets/shaders` (masonry, roof tiles,
planks, worn paint, night sky with moon and stars, fireballs, smoke).
