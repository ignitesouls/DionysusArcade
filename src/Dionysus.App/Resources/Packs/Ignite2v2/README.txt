Files of Ignite 2v2 that go into the package as they are (PatchSets/ignite_2v2/pack_folders.txt lists the folders).

chr/c5220.chrbnd.dcx   Promised Consort Radahn, from the game, without Miquella's hair: the triangles of the five meshes
                       with display masks 12 and 13 are emptied (all their corners are point 0). Everything else in the
                       file is unchanged. Masks 12 and 13 are also off in ParamPatches/ignite_2v2.csv, but the hair still
                       showed with only that.
                       Whoever repacks this or any other file: the game unpacks a .dcx in blocks of 256 KB, each on its
                       own, so Oodle has to be told to start every block afresh (seekChunkReset, which SoulsFormats
                       sets). Without it, this file filled the screen with flickering shapes, whatever was in it

menu/hi and menu/low    A green arrow on the icons of the buffed weapons, and the candy corn and snowflake seed
                        pictures of the winter mod.
                        hi and low are the game's two texture settings.

  05_dummy.tpf.dcx          the game's pictures and ours: MENU_ItemIcon_<number>, 160 x 160, one for each buffed weapon
                            (the number is the weapon's iconId), and the winter mod's: 60816, the candy corn, and 60383,
                            the snowflake seed. Those two also have a MENU_Knowledge_<number>, 1024 x 1024, for the
                            item's own page. All are BC7 without mipmaps. Each weapon picture is a piece of the game's icon sheet, copied without a loss;
                            only the 4 x 4 blocks under the arrow are made new (BC7).
  01_common.sblytbnd.dcx    the list that says where each icon is in the game's sheets, without the lines of those
                            weapons. The game looks an icon up here first, and takes a picture with its name if there is
                            no line. Nothing else is different from the game's own list.

  The arrow is go-up.svg from the Tango icon theme, which is in the public domain.
  To add or remove a weapon: add its picture and take its line out of both lists, or the other way round. Then do the
  same in the two lists in ExtraMods/title-screen: that folder wins over this one.
  After a game update that adds icons, both lists have to be made again from the game's new ones, or icons get mixed up.

The Ignite Torrent is in ExtraMods/winter, with everything else that only changes how the event looks.
