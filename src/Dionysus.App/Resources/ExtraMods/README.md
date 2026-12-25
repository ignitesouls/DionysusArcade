# Extra mods

Each folder here is a mod that loads next to a seed's package, as its own Mod Engine package. A build copies `ExtraMods/<name>` to `mods/<name>` next to `dionysus.me3`.

Nothing depends on these mods. Mod Engine skips a package whose folder is missing, so anyone (the website too) can turn one off by deleting its folder from the seed. The race overlay doesn't check these files.

If a mod is switched on but its folder isn't here, the build leaves it out and says so in the report.

## winter

SpeedFog's winter look: snow on the ground, roofs, grass and bushes. Made by rbignon, GPL-3.0: https://github.com/rbignon/speedfog

The option is "Winter environments" (`me3.winter`), on in Ignite 2v2. The files aren't in SpeedFog's repository, because they are made from the game's own. Two ways to get them:

1. From any SpeedFog seed that was made with its winter plugin on: they are in the seed's `mods/speedfog-winter` folder.
2. With SpeedFog itself: follow the Installation part of its README. Its setup script puts them in `data/mods/speedfog-winter`. The game has to be unpacked first (with Nuxe or UXM), and it needs the .NET 10 SDK.

Then copy the `material` and `asset` folders into `ExtraMods/winter`:

```
ExtraMods/winter/material/allmaterial.matbinbnd.dcx
ExtraMods/winter/material/allmaterial_dlc02.matbinbnd.dcx
ExtraMods/winter/asset/aet/...
```

Leave out its `chr` folder. That is a skin for Torrent from another mod.

The files are the same for every seed, so this is only needed once, and again after a game update that changes the materials.
