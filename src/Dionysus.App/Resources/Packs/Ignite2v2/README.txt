Files of Ignite 2v2 that go into the package as they are (PatchSets/ignite_2v2/pack_folders.txt lists the folders).

chr/c5220.chrbnd.dcx   Promised Consort Radahn, from the game, without Miquella's hair: the triangles of the five meshes
                       with display masks 12 and 13 are emptied (all their corners are point 0). Everything else in the
                       file is unchanged. Masks 12 and 13 are also off in ParamPatches/ignite_2v2.csv, but the hair still
                       showed with only that.
                       Whoever repacks this or any other file: the game unpacks a .dcx in blocks of 256 KB, each on its
                       own, so Oodle has to be told to start every block afresh (seekChunkReset, which SoulsFormats
                       sets). Without it, this file filled the screen with flickering shapes, whatever was in it

The Ignite Torrent and the candy corn icon are in ExtraMods/winter, with everything else that only changes how the event
looks.
