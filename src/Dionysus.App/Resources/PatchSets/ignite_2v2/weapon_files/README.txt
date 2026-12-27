Weapon changes that need more than params go here, one folder per weapon. Every Ignite 2v2 seed uses them. See
WeaponFiles.cs.

  <name>/package/...     copied into the package as is, e.g. hoslow_whips/package/parts/wp_a_1206.partsbnd.dcx
  <name>/tae/a271.tae    added to the player's animations (chr/c0000.anibnd.dcx) as TAE 271

A new TAE number also has to be registered in chr/c0000.behbnd.dcx (ERClipGeneratorTool: File, Import From Anibnd).
That file goes in one folder's package/chr, shared by every weapon. Params for the same weapon go in weapon_buffs.csv.

ignite_animations/tae
  The vanilla TAEs, with only these changes. Nothing else in them is different.

  a34    flails            71 animations: a second attack event over every sweet spot (action flag 42), with attack number
                           5100 + the first one's. Only Golden Order Flail has attacks under those numbers ("extra hit"
                           in weapon_buffs.csv), so for other flails nothing happens. The second event has an attack
                           index of its own and -1 where many attacks have 0 (DirectionType). In vanilla that is how
                           events look when both are meant to hit, like the two weapons of a power stance attack. With 0
                           on both, as in Corpse Piler and Dane's Footwork, only one of them seems to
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
  a914   Twin Axes' skill  a914_040010 and 040015 (heavy follow-up): action flag 24 (Lion's Claw's super armor), from the
                           start until 5 frames after the last hit, as Lion's Claw has it
  a777   Rivers of         a777_040000, 040010 and 040020: attacks 3920 to 3925 removed. Patch 1.06 added them for the
         Blood's skill     blood; before it, one hit covered blade and blood, as it does again with the 1.03 values in
                           ParamPatches/ignite_2v2.csv
  a918   Rellana's skill   a918_040050: SpEffects 87000080 and 87000082 one second into the stance, and event 330, which
                           charges the stance's FP. Their look: Messmerfire Grease on the second blade and Royal Magic
                           Grease on the first. Only one weapon enchant (SpEffectVfxParam effectType 1 or 2) seems to
                           show per hand, so the fire row is that hand's enchant, and also gives the first blade the
                           magic grease's glow (soulParamIdForWepEnchant 27). The magic row is the other hand's enchant
                           when the weapon is in the right hand (effectType 2 with 10xxx points), and a character effect
                           (effectType 0) when it is in the left. Both show in game

Other weapons use most of these animations too. An animation can't check which weapon is held, but an effect can: the
buffed weapon has a passive effect that does nothing except set a state, and the effect in the animation needs that state
(invocationConditionsStateChange1). Without the passive it does nothing. If an effect has two such conditions, one of them
is enough, so "this level and this hand" takes two effects in a row (87000120 to 87000130, then 87000400 to 87000410).
The states are 180 (twinblade), 181 (Marais) and one per upgrade level of Mohgwyn's Sacred Spear (190, 191, 201, 202, 207,
213, 221 to 224, 237). Vanilla works this way too: 102360 sets state 499, and 102368, which the player's animations apply, needs it.
All of these effects are in weapon_effects.csv. The states are ones vanilla has numbers for but never uses. More of those:
179, 182, 185, 253, 269, 286, 287, 291, 294, 296, 321, 333.

hoslow_whips/package/parts
  wp_a_1206 (and _l, the low detail one) is Hoslow's Petal Whip from the game, with two additions:

  WP_A_1206_1.flver        the second whip, a copy of the first without the straight chain. The game uses _1 for a paired
                           weapon's other half, and never animates it, so it always looks as it was modelled: the coil
                           in the hand, plus the chain laid out straight that attacks normally move. The coil stays
                           during attacks too; its hits don't depend on it
  WP_A_1206.anibnd         a whip has animations of its own, found by the number of the attack being played, so the 38
                           used by a256 are in there again as a256_032000 and so on, for the right whip. The ones with a
                           4 (a256_432000, a999_400000) were meant for the second whip, and do nothing in game

serpent_hunter/package/sfx
  The wind of the Serpent-Hunter's skill (effects 450643 to 450659, 450675, 450676, and the one model of their own they
  use). Vanilla only has them in sfxbnd_c4710, the effects of Rykard's model, which the game loads when he is on the map.
  Each character loads sfxbnd_c<its model number>, so the same small bundle is here for the player (c0000) and for
  Torrent (c8000). Vanilla has neither file
  The player's file also holds the colors of items on the floor (pickup_glow.csv): effects 6104 red, 6105 pink and 6106
  orange, made from the game's purple one (6102). The game adds light for its own, which is lost on snow. In ours, the
  halo and the streaks are solid, and one layer takes the other colors out of what is behind it. 6204 to 6206 and 6304 to
  6306 are copies, as the game has each of its own three times
