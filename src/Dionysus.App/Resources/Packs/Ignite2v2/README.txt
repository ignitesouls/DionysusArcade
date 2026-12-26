Files of Ignite 2v2 that go into the package as they are (PatchSets/ignite_2v2/pack_folders.txt lists the folders).

chr/c5220.chrbnd.dcx   Promised Consort Radahn, from the game, without Miquella's hair (the five meshes with display masks
                       12 and 13). Their triangles all point at one corner now, so there is nothing to draw, and their
                       three materials use display mask 20, which is off in all of his NpcParam rows. The points of the
                       meshes have to stay as they were: with the points emptied, big flat shapes flickered over the
                       whole screen. Everything else in the file is unchanged. Masks 12 and 13 are also off in
                       ParamPatches/ignite_2v2.csv, but in game the hair still showed with only that
