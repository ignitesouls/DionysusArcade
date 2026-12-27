Files of Ignite 2v2 that go into the package as they are (PatchSets/ignite_2v2/pack_folders.txt lists the folders).

chr/c5220.chrbnd.dcx   Promised Consort Radahn, from the game, without Miquella's hair: the triangles of the five meshes
                       with display masks 12 and 13 are emptied (all their corners are point 0). Everything else in the
                       file is unchanged. Masks 12 and 13 are also off in ParamPatches/ignite_2v2.csv, but the hair still
                       showed with only that.
                       Whoever repacks this or any other file: the game unpacks a .dcx in blocks of 256 KB, each on its
                       own, so Oodle has to be told to start every block afresh (seekChunkReset, which SoulsFormats
                       sets). Without it, this file filled the screen with flickering shapes, whatever was in it

chr/c8003, c8004, c8005 (_h and _l .texbnd.dcx)
                       Torrent's Tree Sentinel, Carian Silver and Funereal Night skins with the Ignite logo. Only
                       textures: the models are the game's. Carian Silver's cloth is an Ignite banner (c8004_Surcoat_a,
                       _n, _m, at twice the game's size), Tree Sentinel has the logo on the saddle flap (c8003_Body_a,
                       _n) and Funereal Night on the cloth over the hips (c8005_Robe_a, _n). Every other texture, and
                       every part of these that isn't painted, is the game's own data. _l is the small version, for a
                       Torrent far away

menu/hi, menu/low      Candy corn Scadutree Fragment. Art by Sparklemouse.
                       05_dummy.tpf.dcx has the game's pictures and two more: MENU_Knowledge_03816 (the large one) and
                       SB_Dionysus (the small one). 01_common.sblytbnd.dcx tells the menus where each small icon is:
                       MENU_ItemIcon_03816 moved from SB_Icon_07_dlc.layout to a layout of our own, SB_Dionysus.layout,
                       so none of the game's large icon sheets has to be in the package
