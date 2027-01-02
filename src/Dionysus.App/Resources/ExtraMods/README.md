# Extra mods

Each folder here is a mod that loads next to a seed's package, as its own Mod Engine package. A build puts it in `mods/<name>` next to `dionysus.me3`.

Nothing depends on these mods. Mod Engine skips a package whose folder is missing, so anyone (the website too) can turn one off by deleting its folder from the seed. If a mod is switched on but its files aren't here, the build leaves it out and says so in the report.

- `<name>/files` is copied as it is.
- `<name>/changes` is for files a seed has too: `params.csv`, `text.csv` (and `text.fr.csv`), `names.csv` (and `names.fr.csv`), `loading_tips.csv` (and `loading_tips.fr.csv`), `pickup_glow.csv` and `event/`. Mod Engine loads only one copy of a file, and an extra mod's copy wins over the package's. So the build takes the seed's finished file, makes the changes, and puts the result in the mod. The package keeps its own. See `ExtraModChanges.cs`.

Two things follow from that. A mod's folder only fits the seed it was built with, so it can't be moved to another one. And since a mod's copy of `regulation.bin` is the one the game uses, a build also records the hashes of everything in `mods` in the overlay's `seed_data.bin` (`SeedDataFile.cs`), so the race overlay can tell when a player changed something there.

## What can be deleted from a seed

Everything a player may want to leave out has one folder in `mods`. Deleting it is all there is to do:

| To leave out | Delete from `mods` | In |
|---|---|---|
| the scaling numbers (letters only, as in the game) | `hfam_scaling_numbers` | seeds with the winter look |
| the same | `scaling_numbers` | every other seed |
| the winter look | `winter` | HFaM |
| the boss HP bars with markers | `health_bar_markers` | every mode that has them |
| the event's logo and music on the title screen | `title-screen` | HFaM |

Delete whole folders only, and leave `dionysus.me3` as it is: Mod Engine skips folders that aren't there, and the overlay checks that file.

Every folder has a hash of its own, next to one for the package and one for `dionysus.me3`, so deleting one changes none of the others. The overlay gets them in `seed_data.bin` (`package_sha256`, `profile_sha256`, `mod_sha256`), and a zip has the same three in `bin/hashes.json` for the website. `SeedHashes.cs` says how a folder's hash is made.

## scaling_numbers

The numbers in "B (101)", the way weapons show their scaling (the option "Scaling as letters and numbers"). `files/menu` has three menu files with wider text fields; the build adds the texts (`ScalingNumbers.cs`).

The texts are in the same file as the winter look's menu texts, and the game loads only one copy of it. So a seed with the winter look has the numbers in `hfam_scaling_numbers`, with the winter look's texts in the same file. Without `winter` but with `hfam_scaling_numbers`, three of those stay: the message IGNITE, the loading screen tips, and the new weapon names on the class screen.

## health_bar_markers

Has no folder here: the file, `menu/01_000_fe.gfx`, comes from a mode's packs. The build moves it from the package to `mods/health_bar_markers`.

## title-screen

The event's own logo and music on the title screen. The option is "Title screen" (`me3.title_screen`), on in Ignite 2v2. It needs these seven files, and nothing else:

- `files/menu/hi/02_title.tpf.dcx` and `files/menu/low/02_title.tpf.dcx`: the logo is `MENU_Title_EldenRing_01`, 2532 x 1532, BC7 (DXGI format 98), without mipmaps and without transparency. Both files are the same.
- `files/menu/05_001_title_logo.gfx`: shows the logo. It's Battleship's, unchanged.
- `files/menu/hi/01_common.sblytbnd.dcx` and `files/menu/low/01_common.sblytbnd.dcx`: the game's lists of where each icon is. They are the seed's own, from `Packs/Ignite2v2/menu`, without the line of `MENU_Title_EldenRing_01` in `SB_Title_01`, because the game takes a picture from a list first. Don't use Battleship's: they win over the seed's, and the arrows on the buffed weapons disappear. When the seed's lists change, make these two again. The build report says that these two are in the package too, which is right.
- `files/sd/wem/48/485927883.wem` and `files/sd/cs_smain.bnk`: the music. `python tools/title_music.py song.wem` makes both. The bank has the song's size, its length and a copy of it, so the `.wem` can't be replaced on its own.

The rest starts from the same files in `Packs/Incursion`. The one other menu file there, the boss HP bars, has its own folder.

## winter

Everything that only changes how the event looks. The option is "Winter look" (`me3.winter`), on in Ignite 2v2. Without the folder, a seed plays the same and looks like the game.

### Snow (`files/material`, `files/asset`)

SpeedFog's winter look, made by Wospins, GPL-3.0: https://github.com/rbignon/speedfog

The game's surfaces are described in two material files, sorted into folders by the map they were made for. Each surface has one of four versions:

- **Dungeons and the arenas in them: all of SpeedFog's snow** (except the two materials the bonfire uses, see below). Folders `m10_00`, `m11_00`, `m11_70`, `m12_00`, `m12_04` to `m12_06`, `m13_00`, `m14_00`, `m15_00`, `m16_00`, `m18_00`, `m34_00`, `m35_00`, `m39_10` to `m39_12` (catacombs, caves and tunnels), `m39_20`, and in the DLC `m20_00`, `m21_00`, `m22_00`, `m25_00`, `m41_00`.
- **Buildings, ruins, forts and other things that were built in the open world: SpeedFog's snow too**, 2,245 materials, most of them from `m60_00`, `m60_fort`, `m61_*` and `Map_Preset`. These use the game's own snow shaders, which only cover what faces up: roofs, ledges, steps and floors, not walls. They need no new textures.
- **The DLC's ground and roads: snow with soil and grass showing through.** The ground materials of the map pieces (`m61_00_9xx`, `m61_00_314` for roads) blend up to four pictures. They now use four snowy ones: `AET051_162` (dark soil), `AET051_164` (brown grass), `AET055_132` (moss) and `AET055_315` (gravel), made from the game's own pictures and its snow (`AET000_081`). Past 80 to 200 meters the game shows one gray picture instead, with a tint for each layer (`color_5` to `color_8`), and those are brown, yellow and green. Here they are light gray with the picture of the game's own snowfield (`field_05_snow`, `AET099_986`). Full white was too bright: the pictures up close reflect 35% less light than the snow they are made from, and the tints (0.67 to 0.69) match that. The tints are gamma values: for half the light, multiply by 0.73.
- **The DLC's cliffs and rocks: the game's own.** Snow on them covered the edges that players have to see. Only loose rubble around churches has a little, and the land outside the map has it on flat parts.
- **The DLC's distant pictures (`m61_02_*`):** each shows a whole area from far away. Those of buildings have full snow. Those of land have a thin layer, only on flat parts, so cliffs stay bare there too.
- **Everything else is the game's own**: the base game's ground, roads, cliffs, rocks and trees, rare grass and plants, glowing plants, water, the sky, the low-detail versions for the distance (`Map_LOD` and the `Far` shaders), the colosseums (`m45_*`) and the rest.

What counts as built: SpeedFog gives it one of the snow shaders (`[Snow]`), and it uses none of the pictures that the open world's ground and cliff shaders use, and none from the rock and plant groups `AET001`, `AET002`, `AET005`, `AET040`, `AET050` and `AET051`. Trees (`AEG80x`), ivy and skin are left out as well. In the DLC, 167 more materials have snow since Step 131. They share a picture with the ground or the cliffs, but `tools/Dionysus.AssetMaterials` and the map files show that they are on buildings, ruins and the Finger Ruins: the cloth over Scorched Ruins, for example.

The snow shader's amount is `float3_0` (direction and strength) times where the surface faces, plus a bias (`float_0`, or `float_9` with two layers). Full snow is strength 2 and bias 0, rubble 1.35 and -0.7, distant land 3 and -2.1: nothing below a slope of about 45 degrees, nearly full on flat ground.

**The 41 assets that matter for skips look like in the game.** Most are cliffs, which have no snow anyway. Where a surface of one is on few other models, its material is the game's own for all of them. The others have a changed model in `asset/aeg` that names its own copies of the materials: `AEG050_000`, `AEG050_002`, `AEG050_551`, `AEG050_552`, `AEG410_156`, `AEG410_158`, `AEG410_371`, `AEG411_004` and `AEG490_057`. The same goes for the two ground squares `m55454550` and `m07483950`: their seven map pieces are in `map/m61`. New names would need new entries in the material files, so the copies use names of materials that no asset or map piece uses. The snowy ground uses names of unused pictures in the same way, and the grass on the cliffs uses untouched pictures under `AET995_036` to `AET995_038`, which only leftovers of cutscenes use.

SpeedFog leaves some materials alone because the models they are on have too few UV sets for a snow shader, or move with bones: the game wouldn't draw them at all. `m61_05_017` and `m61_05_115`, on pieces of ruins, have one UV set on some models and no bones, so they use the snow shader with one layer.

The leaves of the DLC's trees and bushes (`AET490`) are frosted versions of the game's pictures. The pine that `AEG490_057` belongs to (`AET490_050`) keeps its needles. Grass and plants that grow on at least 20 map pieces or stand in at least 50 places are frosted too (`AET066`), at half size. Grasses are nearly as white as the snow; on cliffs and walls they still grow. Pictures used fewer than 5 times, or only in places a seed never visits, are left out to keep the pack small. SpeedFog's frosted textures are those that only the dungeons use. SpeedFog's others (grass, bushes, the plants of Rauh) are left out. So is its Torrent, which is a skin from another mod.

A material has no list of the buildings it is on. `tools/Dionysus.AssetMaterials` makes one from an unpacked game: every asset and map piece with its materials. Buildings keep their snow from far away: the distant models use the same materials, except for 16 that are on no building with snow.

After a game update that changes the materials, both files have to be made again, from SpeedFog's new ones and the game's own (`material/allmaterial.matbinbnd.dcx` and `allmaterial_dlc02.matbinbnd.dcx`).

### Grass (`changes/params.csv`, `files/asset/aet/aet066`)

The game only draws grass nearby, so dark grass on white ground looked like snow that melts when you walk towards it. Three things made it dark: a tint in `GrassTypeParam`, flat cards in the distance with pictures of their own, and pictures without frost. So the DLC's open world has:

- Only grass whose pictures are frosted, near and far. The other kinds, and one plant at Cerulean Coast (row 2072, `AEG460_062`), are gone. That takes two changes: row 3 of `GrassLodRangeParam`, where every distance is 0, removes the plant nearby, and `lod1ClusterType` and `lod2ClusterType` 0 with an empty `model1Name` remove it farther away. With only the first one, plants vanish when you walk towards them. Row 2072 had the snow for buildings, which only covers what faces up, so its stalks were half gray and half green.
- Row 2040 uses the models of row 2016. Its own share a material with grass on cliffs that matter for skips, which has no frost.
- White tints (`colorShade1_*`), and less of it (`baseDensity`): 30% of the game's dense grass and 50% of its tall grass.
- Another far version in Gravesite Plain and Scadu Altus. Short grass there (rows 2000, 2020, 2220) turns into flat cards with a dark picture of their own (`AEG461_001`). It uses the frosted cards of row 2016 now (`AEG461_007`), and so the pictures of the old ones (`AET066_018`, `_021`, and `_076` of Scadu Altus' yellow stalks) are invisible. Rows 2220 and 2221 use the near models of 2020 and 2021, which have frosted pictures.
- A softer edge, farther away. Short grass is drawn up to 110 m, or 150 m at higher graphics settings, and fades over 20 m (rows 21 and 413 of `GrassLodRangeParam`). In the normal game it ends at 60 m, or 80 to 90 m, and fades over 3 to 6 m. With 30% of the grass, that is about the same amount to draw. Rows 2016, 2026, 2100 and 2101 do the same. Tall grass (2021 and 2221) has no far version, in the normal game either, and fades out between 30 and 40 m, or 50 and 65 m (rows 20 and 99).

The game doesn't use rows 3, 20, 21, 99 and 413 of `GrassLodRangeParam`. `GrassTypeParam_Lv1` and `_Lv2` are the same table for higher graphics settings, so a change has to go into all of them that have the row. To remove a kind of grass, make both changes of the first point.

Glowing flowers, like the blue ones at Cerulean Coast, the flowers of the Hinterlands (rows 2102 to 2106), the ghostly gravestones and small stones are the game's own.

### Items on the floor (`files/sfx`, `changes/pickup_glow.csv`)

The game adds light for its own colors, which is lost on snow. `sfxbnd_c0000` has ours: 6104 red, 6105 pink and 6106 orange (6204 to 6206 and 6304 to 6306 look the same, as the game has each of its own three times).

Red and pink are made from the game's purple one (6102), with a solid halo and solid beams (blend mode Normal). Red, for basic items, only has the thinnest of the three beams, so it is a line. Orange plays two effects at once: 6109, an orange the game has but no item uses, and behind it 961060, which is the halo and the beams of 6102 in black.

The file also has everything in the package's `sfxbnd_c0000`, the wind of the Serpent-Hunter's skill. If that changes, it has to change here too.

### Torrent (`files/chr`, `changes/event`)

`c8004` (`_h` and `_l`) is the game's Carian Silver skin with an Ignite banner. Only textures: the model is the game's. The cloth (`c8004_Surcoat_a`, `_n`, `_m`) is at twice the game's size; every other texture is the game's own data. `_l` is the small version, for a Torrent far away. Common event 11107976 makes this the skin everyone starts with, and sites of grace can change it back.

Tree Sentinel and Funereal Night skins with the Ignite logo (`c8003`, `c8005`) were made too, but aren't used for now.

### Candy Corn Fragment (`changes/params.csv`)

Art by Sparklemouse. `params.csv` gives the Scadutree Fragment icon number 60816, which no icon of the game has. Its two pictures are in the main package, in `Packs/Ignite2v2/menu`, because the arrows on the buffed weapons' icons need the same file. Its name, Candy Corn Fragment, is in `changes/text.csv`.

### Loading screen tips (`changes/loading_tips.csv`)

One tip per line, with a title and a text; `\n` starts a new line. They replace every tip of the game. An empty list keeps the game's tips. They are in English in a French game too.

### Names (`changes/names.csv`, `changes/text.csv`)

New names for weapons and skills, by their ID. The build puts them into the weapons' names, with every affinity, and into the lines on the class screen (`ItemNames.cs`). Without the mod, everything has the game's name. French names go into `names.fr.csv`; without that file, the game's French names stay.

Texts a seed needs to be understood are not here but in the main package (`PatchSets/ignite_2v2/text.csv`): the messages about Midra's Manse and Metyr, the dagger's effects, boss names.

### Snowflake seed (`changes/params.csv`)

The game's Golden Seed picture with snowflakes on it. It works like the candy corn: `params.csv` gives the Golden Seed icon number 60383 (the game's is 383), and the two pictures are in `Packs/Ignite2v2/menu`. The item is still called Golden Seed.

### Sites of grace (`files/asset/aeg/aeg099`, `files/sfx`)

Bonfires. The message at a new one, IGNITE instead of LOST GRACE DISCOVERED, is in `changes/text.csv`.

`aeg099_060` is the grace of every map. Nothing in it is from another game:

- The model is an ash heap made for this, with the game's ash material (`m34_00_051`), and pieces of the game's own assets: bones of `aeg020_900` and the sword `aeg024_565`. The bones use `m95_71_004`, which is their own material (`m39_10_091`) under a name that has no snow. The sword's and the ash's materials are left without snow in `allmaterial.matbinbnd.dcx`.
- The marks effects start from (dummy polygons) are the grace's, plus one: 210, upright and just above the ash. The grace's own (201) lies on its side.
- Its animations are the grace's. Only the effects they play are different: 961101 instead of 1010, 1150 and 1151 (not found yet, or can't be used right now), 961102 instead of 1011 (found), 961100 instead of 1000 (the moment it is found).

The effects are in `sfxbnd_c0000`. 961112 (found) comes from the fire on the burning piles of bodies in Castle Morne (800290), smaller and with an orange light that reaches 8 m and has a strength of 3.8; the game's has 16, made for daylight. 961111 (not found yet) has no flames: small embers that glow and fade in seven places in the ash, a spark now and then, and three orange lights. One reaches 6 m with a strength of 1.5. The other two are 14 cm from the flat sides of the blade and reach 1 m, so the sword glows. Both have a thin column of gray smoke, about 3 m high. It is the game's plain smoke (the second part of 800271), which has no noise pictures: with those, a strong color only shows as thin bright lines. Within 5 m of the camera it fades out. 961101 and 961102 only play those two, the way the grace's do. 961100 is the grace's own burst of light in orange.
