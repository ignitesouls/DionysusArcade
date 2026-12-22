Weapon changes that need more than params go here, one folder per weapon. They are used only when "Ignite 2v2 buffed
weapons" is on. See WeaponFiles.cs.

  <name>/package/...     copied into the package as is, e.g. hoslow_whips/package/parts/wp_a_1206.partsbnd.dcx
  <name>/tae/a271.tae    added to the player's animations (chr/c0000.anibnd.dcx) as TAE 271

A new TAE number also has to be registered in chr/c0000.behbnd.dcx (ERClipGeneratorTool: File, Import From Anibnd).
That file goes in one folder's package/chr, shared by every weapon. Params for the same weapon go in weapon_buffs.csv.
