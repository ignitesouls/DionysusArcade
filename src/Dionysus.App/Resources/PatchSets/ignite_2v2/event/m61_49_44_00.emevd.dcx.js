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
// Here he stays until his fight is won (2049440800) or vanilla's "fight done" flag (eventFlagId5, 2049442703) is set.
// Parameters as event 0 passes them: 2049440700, 4560, 4563, 4565, 90100, 4909, 2049442703, 2049442700, 2049442810
$Event(2049440701, Restart, function(chrEntityId, eventFlagId, eventFlagId2, eventFlagId3, animationId, eventFlagId4, eventFlagId5, eventFlagId6, eventFlagId7) {
    DisableNetworkSync();
    WaitFixedTimeFrames(1);
    WaitFixedTimeFrames(1);
    DisableCharacter(chrEntityId);
    SetCharacterBackreadState(chrEntityId, true);
    EndIf(EventFlag(2049440800) || EventFlag(eventFlagId5));
    if (!EventFlag(eventFlagId7) && !EventFlag(eventFlagId6)) {
        // Standing at Moorth Ruins until the fight starts (eventFlagId7) or he turns hostile (eventFlagId6)
        EnableCharacter(chrEntityId);
        SetCharacterBackreadState(chrEntityId, false);
        WaitFor(CharacterBackreadStatus(chrEntityId));
        ResetCharacterPosition(chrEntityId);
        SetCharacterTeamType(chrEntityId, TeamType.Disabled);
        ForceAnimationPlayback(chrEntityId, animationId, true, false, false);
        WaitFor(EventFlag(2049440800) || EventFlag(eventFlagId5) || EventFlag(eventFlagId7) || EventFlag(eventFlagId6));
        RestartEvent();
    }
    // Hidden while the fight is on; back if it ends without a win (a death or leaving)
    WaitFor(EventFlag(2049440800) || EventFlag(eventFlagId5) || (!EventFlag(eventFlagId7) && !EventFlag(eventFlagId6)));
    RestartEvent();
});
