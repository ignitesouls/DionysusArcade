Weapon changes that need more than params go here, one folder per weapon. Every Ignite 2v2 seed uses them. See
WeaponFiles.cs.

  <name>/package/...     copied into the package as is, e.g. hoslow_whips/package/parts/wp_a_1206.partsbnd.dcx
  <name>/tae/a271.tae    added to the player's animations (chr/c0000.anibnd.dcx) as TAE 271

A new TAE number also has to be registered in chr/c0000.behbnd.dcx (ERClipGeneratorTool: File, Import From Anibnd).
That file goes in one folder's package/chr, shared by every weapon. Params for the same weapon go in weapon_buffs.csv.

ignite_animations/tae
  The vanilla TAEs, with only these changes. Nothing else in them is different.

  a34    flails            71 animations: SpEffect 87000061, put on 2 frames before every sweet spot (action flag 42). It
                           lasts 4 frames by itself, until the sweet spot ends. As in vanilla, where no damage bonus
                           from an animation relies on being put on again every frame
  a24    twinblades        64 animations: SpEffect 87000071 around the hits, about as long as colossal weapons have it
  a121   twinblades' own   10 animations: the same (Black Steel Twinblade and Godskin Peeler)
  a812   Marais' skill     2 animations: SpEffect 87000076, over the hyperarmor the skill already has, and free turning
                           until the last hit (action flag 7 removed there, SetTurnSpeed made longer). The Regalia of
                           Eochaid uses these too, so it gets the turning, and is kept out of the DLC
  a781   Hatchet's skill   a copy of a710 (Hoarfrost Stomp) on a skill number vanilla doesn't use. Skill 1181 plays it.
                           It has patch 1.02's timing: the next stomp can start on frame 41 (now 50), and the frames
                           after the hit aren't slowed (event 608 removed). The hit itself is on frame 21 in both
  a256   paired whips      the whip powerstance attacks (a43, 34000 to 34582) as a paired weapon's two-handed moves.
                           a256 is a finished moveset number no weapon uses. Made the way a258 (Death Knight's Twin
                           Axes) is made from the axes' a30: own attack IDs (200 to 355 instead of 800 to 895), R1
                           where L1 was, and one weapon trail per whip
  a834   Mohgwyn's skill   3 animations: action flag 24 (Lion's Claw's super armor), over the same window. Where vanilla
                           applies 1626 and 1628 (+30 fire, right and left hand), it applies 87000120 to 87000130 and
                           87000140 to 87000150, one for each upgrade level
  a836   Black Knife's     a836_040000: SpEffects 87000020 and 87000022 (Black Flame Blade, right and left hand), when
         skill             the blade of light is fired
  a788   Serpent-Hunter's  a788_040000 and 040010: SpEffect 87000200 or 87000201, which sets state 187 for as long as the
         skill             wind lasts. Vanilla's wind hits, sounds and visuals in there need that state, and get it in
                           Rykard's fight. The visuals are in serpent_hunter/package
  a918   Rellana's skill   a918_040050: SpEffects 87000080 and 87000082 one second into the stance, and event 330, which
                           charges the stance's FP

Other weapons use most of these animations too. An animation can't check which weapon is held, but an effect can: the
buffed weapon has a passive effect that does nothing except set a state, and the effect in the animation needs that state
(invocationConditionsStateChange1). Without the passive it does nothing. The states are 179 (flail), 180 (twinblade),
181 (Marais) and one per upgrade level of Mohgwyn's Sacred Spear (190, 191, 201, 202, 207, 213, 221 to 224, 237).
Vanilla works this way too: 102360 sets state 499, and 102368, which the player's animations apply, needs it.
All of these effects are in weapon_effects.csv. The states are ones vanilla has numbers for but never uses. More of those:
182, 185, 253, 269, 286, 287, 291, 294, 296, 321, 333.

hoslow_whips/package/parts
  wp_a_1206 (and _l, the low detail one) is Hoslow's Petal Whip from the game, with two additions:

  WP_A_1206_1.flver        the second whip, a copy of the first. The game uses _1 for a paired weapon's other half
  WP_A_1206.anibnd         a whip has animations of its own, found by the number of the attack being played, so the 38
                           used by a256 are in there again as a256_032000 and so on. a256_432000 and the others with a
                           4 are the off-hand whip's, as a043_434000 is in vanilla. a999_000000 is the coiled whip at
                           rest, so a999_400000 is a copy of it for the off-hand whip, and skeleton.hkx has the same pose
                           for when no animation plays (it was the whip laid out straight)

serpent_hunter/package/sfx
  The wind of the Serpent-Hunter's skill (effects 450643 to 450659, 450675, 450676, and the one model of their own they
  use). Vanilla only has them in sfxbnd_c4710, the effects of Rykard's model, which the game loads when he is on the map.
  Each character loads sfxbnd_c<its model number>, so the same small bundle is here for the player (c0000) and for
  Torrent (c8000). Vanilla has neither file
