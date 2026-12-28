# Extra mods

Each folder here is a mod that loads next to a seed's package, as its own Mod Engine package. A build puts it in `mods/<name>` next to `dionysus.me3`.

Nothing depends on these mods. Mod Engine skips a package whose folder is missing, so anyone (the website too) can turn one off by deleting its folder from the seed. If a mod is switched on but its files aren't here, the build leaves it out and says so in the report.

- `<name>/files` is copied as it is.
- `<name>/changes` is for files a seed has too: `params.csv`, `text.csv` (and `text.fr.csv`), `pickup_glow.csv` and `event/`. Mod Engine loads only one copy of a file, and an extra mod's copy wins over the package's. So the build takes the seed's finished file, makes the changes, and puts the result in the mod. The package keeps its own. See `ExtraModChanges.cs`.

Two things follow from that. A mod's folder only fits the seed it was built with, so it can't be moved to another one. And the race overlay checks the files in `package` only, not the ones in `mods`.

## winter

Everything that only changes how the event looks. The option is "Winter look" (`me3.winter`), on in Ignite 2v2. Without the folder, a seed plays the same and looks like the game.

### Snow in dungeons (`files/material`, `files/asset`)

SpeedFog's winter look, made by rbignon, GPL-3.0: https://github.com/rbignon/speedfog

It only covers dungeons and the arenas in them. The game's surfaces are described in two material files, sorted into folders by the map they were made for. The folders of dungeons have SpeedFog's snow; all others are the game's own, so the open world stays as it is:

- Snow: `m10_00`, `m11_00`, `m11_70`, `m12_00`, `m12_04` to `m12_06`, `m13_00`, `m14_00`, `m15_00`, `m16_00`, `m18_00`, `m34_00`, `m35_00`, `m39_10` to `m39_12` (catacombs, caves and tunnels), `m39_20`, and in the DLC `m20_00`, `m21_00`, `m22_00`, `m25_00`, `m41_00`
- The game's own: `m60_*`, `m61_*`, `Map_Preset`, `Map_LOD`, `Map_Public`, the colosseums (`m45_*`) and the rest

The frosted textures in `asset` are those that only these dungeons use. SpeedFog's others (grass, bushes, the plants of Rauh) are left out. So is its Torrent, which is a skin from another mod.

After a game update that changes the materials, both files have to be made again, from SpeedFog's new ones and the game's own (`material/allmaterial.matbinbnd.dcx` and `allmaterial_dlc02.matbinbnd.dcx`).

### Items on the floor (`files/sfx`, `changes/pickup_glow.csv`)

The game adds light for its own colors, which is lost on snow. `sfxbnd_c0000` has ours: 6104 red, 6105 pink and 6106 orange (6204 to 6206 and 6304 to 6306 are copies, as the game has each of its own three times).

Red and pink are made from the game's purple one (6102), with a solid halo and solid beams (blend mode Normal). Red, for basic items, only has the thinnest of the three beams, so it is a line. Orange plays two effects at once: 6109, an orange the game has but no item uses, and behind it 961060, which is the halo and the beams of 6102 in black.

The file also has everything in the package's `sfxbnd_c0000`, the wind of the Serpent-Hunter's skill. If that changes, it has to change here too.

### Torrent (`files/chr`, `changes/event`)

`c8004` (`_h` and `_l`) is the game's Carian Silver skin with an Ignite banner. Only textures: the model is the game's. The cloth (`c8004_Surcoat_a`, `_n`, `_m`) is at twice the game's size; every other texture is the game's own data. `_l` is the small version, for a Torrent far away. Common event 11107976 makes this the skin everyone starts with, and sites of grace can change it back.

Tree Sentinel and Funereal Night skins with the Ignite logo (`c8003`, `c8005`) were made too, but aren't used for now.

### Candy Corn Fragment (`files/menu`, `changes/params.csv`, `changes/text.csv`)

Art by Sparklemouse. `05_dummy.tpf.dcx` has the game's pictures and two more: `MENU_ItemIcon_60816` (the small one) and `MENU_Knowledge_60816` (the large one). `params.csv` gives the Scadutree Fragment icon number 60816, which no icon of the game has. The game looks an icon up in its layout files first, and takes a picture with that name if none has it. So nothing of `01_common` has to be here. Don't use Incursion's `01_common.sblytbnd.dcx`: the title picture is taken out of it.

### Sites of grace (`changes/text.csv`)

The message at a new one says IGNITE instead of LOST GRACE DISCOVERED.
