Weapon changes that need more than params go here, one folder per weapon. Every Ignite 2v2 seed uses them. See
WeaponFiles.cs.

  <name>/package/...     copied into the package as is, e.g. serpent_hunter/package/sfx/sfxbnd_c0000.ffxbnd.dcx
  <name>/tae/a271.tae    added to the player's animations (chr/c0000.anibnd.dcx) as TAE 271

A new TAE number also has to be registered in chr/c0000.behbnd.dcx (ERClipGeneratorTool: File, Import From Anibnd).
That file goes in one folder's package/chr, shared by every weapon. Params for the same weapon go in weapon_buffs.csv.

ignite_animations/tae
  The vanilla TAEs, with only these changes. Nothing else in them is different.

  a24    twinblades        64 animations: SpEffect 87000071 around the hits, about as long as colossal weapons have it
  a121   twinblades' own   10 animations: the same (Black Steel Twinblade and Godskin Peeler)
  a812   Marais' skill     2 animations: SpEffect 87000076, over the hyperarmor the skill already has, and free turning
                           until the last hit (action flag 7 removed there, SetTurnSpeed made longer). The Regalia of
                           Eochaid uses these too, so it gets the turning, and is kept out of the DLC
  a710   Hoarfrost Stomp   2 animations: the 11 action flags that let something else start (4, 11, 16, 22, 26, 29, 31, 32, 103,
                           104, 107) a second time, for the Icerind Hatchet only. Patch 1.02's timing: the next stomp can
                           start 41 frames after the first (now 56). Vanilla slows frames 23 to 27 to 40% (event 608),
                           which takes 6 frames more, so ours start 6 frames before 1.02's. Any other weapon's stomp
                           stays as it is, unless the Hatchet is in the other hand
  a834   Mohgwyn's skill   3 animations: action flag 24 (Lion's Claw's super armor), over the same window. Where vanilla
                           applies 1626 and 1628 (+30 fire, right and left hand), it applies 87000120 to 87000130 and
                           87000140 to 87000150, one for each upgrade level
  a836   Black Knife's     a836_040000: SpEffects 87000020 and 87000022 (Black Flame Blade, right and left hand), when
         skill             the blade of light is fired
  a788   Serpent-Hunter's  a788_040000 and 040010: SpEffect 87000200 or 87000201, which sets state 187 for as long as the
         skill             wind lasts. Vanilla's wind hits, sounds and visuals in there need that state, and get it in
                           Rykard's fight. The visuals are in serpent_hunter/package. The wind's two hits (5900 and
                           5901) come 3 frames after the spear's: a target only takes the first of the two, and up close
                           that should be the spear's, with its higher stance damage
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
  a819   Sword of Night    8 events next to those of Rellana's Cameo (20382201, 20382205 and 20382206), with our own effects:
         and Flame's       87000340 while the stance is held, 87000341 once it has been held for a second (a819_040050,
         stance            frames 26 to 30) and 87000345 during the attacks from it. The game's need the talisman (state
                           503); these need nothing, as only this sword plays a819

Other weapons use most of these animations too. An animation can't check which weapon is held, but an effect can: the
buffed weapon has a passive effect that does nothing except set a state, and the effect in the animation needs that
state (invocationConditionsStateChange1). Without the passive it does nothing. If an effect has two such conditions, one
of them is enough, so "this level and this hand" takes two effects in a row (87000120 to 87000130, then 87000400 to
87000410). Action flags (event 0) and attacks (event 1) can need a state too: it's the 16-bit number at byte 14 of their
parameters. The states are 180 (twinblade), 181 (Marais), 185 (Icerind Hatchet) and one per upgrade level of Mohgwyn's
Sacred Spear (190, 191, 201, 202, 207, 213, 221 to 224, 237). Vanilla works this way too: 102360 sets state 499, and
102368, which the player's animations apply, needs it. All of these effects are in weapon_effects.csv. The states are
ones vanilla has numbers for but never uses. More of those: 253, 269, 286, 287, 291, 294, 296, 321, 333. States 179 and
182 are the Sword of Night and Flame's.

A skill can't have a number of its own (swordArtsTypeNew) that vanilla doesn't use. The game's script (action/script/
c0000.hks) looks the number up in a table, SwordArtPutOppositeWeapon, when the skill ends and when the player walks out of
it. If it isn't in there, the script stops at that point and the player stands still until a roll or an attack. 180 and 181
are the only numbers with animations registered that no skill uses, and neither is in the table.

serpent_hunter/package/sfx
  The wind of the Serpent-Hunter's skill (effects 450643 to 450659, 450675, 450676, and the one model of their own they
  use). Vanilla only has them in sfxbnd_c4710, the effects of Rykard's model, which the game loads when he is on the map.
  Each character loads sfxbnd_c<its model number>, so the same small bundle is here for the player (c0000) and for
  Torrent (c8000). Vanilla has neither file
  The winter mod has its own copy of the player's file, with the colors of items on the floor (ExtraMods/README.md)
