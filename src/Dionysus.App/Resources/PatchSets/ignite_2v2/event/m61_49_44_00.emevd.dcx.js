// ==EMEVD==
// @docs    er-common.emedf.json
// @compress    DCX_KRAK
// @game    Sekiro
// @string    "N:\\GR\\data\\Param\\event\\common_func.emevd\u0000N:\\GR\\data\\Param\\event\\common_macro.emevd\u0000\u0000\u0000\u0000\u0000\u0000"
// @linked    [0,82]
// @version    3.6.3
// ==/EMEVD==

// Ignite 2v2 donor for Moorth Ruins (m61_49_44_00). Dionysus replaces the seed's event 2049440701 with this one.
// Keep only this event in the file: every event here replaces the seed's copy of it.

$Event(0, Default, function() {
});

// Dryleaf Dane (the NPC, 2049440700) waiting at Moorth Ruins. In vanilla he only shows while his quest says he's
// there (4565 on, 4909 off); going to Enir-Ilim moves his quest on and he's gone, so his fight is lost.
// Here he stays until his fight is won (2049440800) or vanilla's "fight done" flag (2049442703) is set.
// The IDs are written in, not passed in: the seed's event 0 still starts this event with its vanilla arguments,
// which this version doesn't need.
$Event(2049440701, Restart, function() {
    DisableNetworkSync();
    WaitFixedTimeFrames(1);
    WaitFixedTimeFrames(1);
    DisableCharacter(2049440700);
    SetCharacterBackreadState(2049440700, true);
    EndIf(EventFlag(2049440800) || EventFlag(2049442703));
    if (!EventFlag(2049442810) && !EventFlag(2049442700)) {
        // Standing at Moorth Ruins until the fight starts (2049442810) or he turns hostile (2049442700)
        EnableCharacter(2049440700);
        SetCharacterBackreadState(2049440700, false);
        WaitFor(CharacterBackreadStatus(2049440700));
        ResetCharacterPosition(2049440700);
        SetCharacterTeamType(2049440700, TeamType.Disabled);
        ForceAnimationPlayback(2049440700, 90100, true, false, false);
        WaitFor(EventFlag(2049440800) || EventFlag(2049442703) || EventFlag(2049442810) || EventFlag(2049442700));
        RestartEvent();
    }
    // Hidden while the fight is on; back if it ends without a win (a death or leaving)
    WaitFor(EventFlag(2049440800) || EventFlag(2049442703) || (!EventFlag(2049442810) && !EventFlag(2049442700)));
    RestartEvent();
});
