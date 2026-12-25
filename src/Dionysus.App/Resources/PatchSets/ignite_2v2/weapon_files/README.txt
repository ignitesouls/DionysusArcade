Weapon changes that need more than params go here, one folder per weapon. They are used only when "Ignite 2v2 buffed
weapons" is on. See WeaponFiles.cs.

  <name>/package/...     copied into the package as is, e.g. hoslow_whips/package/parts/wp_a_1206.partsbnd.dcx
  <name>/tae/a271.tae    added to the player's animations (chr/c0000.anibnd.dcx) as TAE 271

A new TAE number also has to be registered in chr/c0000.behbnd.dcx (ERClipGeneratorTool: File, Import From Anibnd).
That file goes in one folder's package/chr, shared by every weapon. Params for the same weapon go in weapon_buffs.csv.

ignite_animations/tae
  The vanilla TAEs, with only these changes. Nothing else in them is different.

  a34    flails            71 animations: SpEffect 87000061 during every sweet spot (where action flag 42 is on)
  a24    twinblades        64 animations: SpEffect 87000071 around the hits, about as long as colossal weapons have it
  a121   twinblades' own   10 animations: the same (Black Steel Twinblade and Godskin Peeler)
  a812   Marais' skill     2 animations: SpEffect 87000076, over the hyperarmor the skill already has, and free turning
                           until the last hit (action flag 7 removed there, SetTurnSpeed made longer). The Regalia of
                           Eochaid uses these too, so it gets the turning, and is kept out of the DLC
  a781   Hatchet's skill   a copy of a710 (Hoarfrost Stomp) on a skill number vanilla doesn't use. Skill 1181 plays it
  a834   Mohgwyn's skill   3 animations: action flag 24 (Lion's Claw's super armor), over the same window
  a918   Rellana's skill   a918_040050: SpEffects 87000080 and 87000082, one second into the stance

Other weapons use most of these animations too. An animation can't check which weapon is held, but an effect can: the
buffed weapon has a passive effect that does nothing except set a state (59901 flail, 59902 twinblade, 59903 Marais), and
the effect in the animation needs that state (invocationConditionsStateChange1). Without the passive it does nothing.
Vanilla works this way too: 102360 sets state 499, and 102368, which the player's animations apply, needs it.
All of these effects are in weapon_effects.csv. For another weapon, use the next free state (59904).
