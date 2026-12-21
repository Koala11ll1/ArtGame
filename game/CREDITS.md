# Credits

## Props (game/assets/props) — licence audit

Downloaded models, reduced by tools/props/convert.gd (which strips file metadata, so the author can't be read back from the .glb).
Author and licence are NOT recorded for the ones below. Before any public or paid release, find the source of each one
and add it here, or delete the file: the game then draws a plain grey box of the same size in its place (PropModels.StandIn).

| Model in the game | Source file | Where it shows | Author / licence |
|---|---|---|---|
| ammo_box, ammo_lid | wooden.fbx | ammunition box by the gun (AmmoView) | unknown |
| crate | military.fbx | supplies in the castle yard | unknown |
| crate_old, mine | crates_mines.fbx | supplies in the castle yard | unknown |
| barricade_stone | stone.fbx | outside the castle gate | unknown |
| barricade_concrete | concrete.fbx | outside the castle gate | unknown |
| jerrycan | jerrycan.fbx | castle yard | unknown |
| bunker | SanPedroBunker.obj (scan) | old bunkers in the hills (Bunkers.cs) | unknown |

Made by the project itself (no outside licence): weapons (tools/sculta), terrain and tree textures (tools/textures),
map props (tools/map_props.py), trees (tools/trees.py), garrison (tools/garrison.py).

## Sandbags (game/assets/props/sandbags*)

"Sandbags - Defense line" (https://skfb.ly/opKFn) by Evan is licensed under Creative Commons Attribution-ShareAlike (http://creativecommons.org/licenses/by-sa/4.0/).
Changes: one wall piece taken from the set, scaled to half, fewer triangles, smaller textures, bent into a ring in the game. The changed model and its textures are shared under the same CC BY-SA 4.0 licence.

## Castle (game/assets/props/castle_*)

"Medieval Castle" (https://skfb.ly/oHnHB) by Uğur Yakışık is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).
Changes: a tower, the keep and the gatehouse cut out by tools/props/castle.gd, resized to the game's castle, smaller textures.

## Squad (game/assets/characters/squad)

Gunner, Scout, Medic, Engineer and Commander figures, supplied by the project owner (NightArtillery_Squad.zip).
TODO owner: write down where they came from (made yourself, generated, bought, free download) and under which licence.
