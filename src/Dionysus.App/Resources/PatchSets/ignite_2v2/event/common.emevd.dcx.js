// ==EMEVD==
// @docs    er-common.emedf.json
// @compress    DCX_DFLT_11000_44_9
// @game    Sekiro
// @string    "倀潲畤散⁤祢䔠摬湥删湩⁧慒摮浯穩牥瘠⸰㈱㈮戠⁹桴晥晩桴慭瑴‮潄渠瑯搠獩牴扩瑵⹥传瑰潩獮愠摮猠敥㩤愠汬牣晡⁴污浬灡⁳潢獳杢⁭潣祰牤灯⁳牣獡晨硩挠獵潴敭敮祭挠獵潴業整⁭汤⁣汤扣敬獳湩⁧汤正祥楳潬搠捬潲湵瑤扡敬攠牡祬牤条湯慢牲睯攠牡祬敭慤⁬湥浥⁹瑩浥洠瑡⁳慭扸⁢慭晸慬歳洠硡敭獭潬⁴慭灸畯档洠硡桷瑥汢摡⁥敭獳敭獲慨摲ㄺ‷敮晲慧杲祯敬⁳敮晲慬瑮牥⁮楮桧摴祡渠捯慲汷渠摯慥桴敬獳渠桯湡⁤潮楬牵楮条瑡⁥潮慲摮浯湡慩瀠慨敳灨瀠慬敹汲癥汥㘺‰慲散潭敤桟慥瑬⁨慲散潭敤歟祥爠捡浥摯彥捳摡⁵慲散潭敤畟杰慲敤⁳畲敮彳敬湹敤汬〺猠慣敬猠慨摲敲㩱‷湳睯慦瑳猠浯敢浲摯⁥慴湲獩敨⁤ㅶ‶潷摯晳獡⁴楢獡〺猠敥㩤㔱㐷㘳㜳ㄱ"
// @linked    []
// @version    3.6.3
// ==/EMEVD==

$Event(0, Default, function() {
    //$InitializeEvent(0, 11107950);
    // 11107970 is started by Dionysus, once per check, from shuffle_checks.csv
    $InitializeEvent(0, 11107961);
    $InitializeEvent(0, 11107960);
    $InitializeEvent(0, 11107971);
    $InitializeEvent(0, 11107974);
    $InitializeEvent(0, 11107975);
    $InitializeEvent(0, 11107977);
    $InitializeEvent(0, 11107978);
});

$Event(11107950, Default, function() {
    WaitFixedTimeSeconds(5);
    DisplayBanner(TextBannerType.Commence);
});

// Ignite 2v2: looting the Hole-Laden Necklace location opens Metyr and sends Ymir away from his chair
$Event(11107961, Default, function() {
    WaitFor(EventFlag(400660));          // the Hole-Laden Necklace location was looted
    SetEventFlagID(11109791, ON);        // Ymir's wares at the Twin Maiden Husks
    SetEventFlagID(2050400600, ON);      // the two flags common event 9440 waits for
    SetEventFlagID(2053460600, ON);
    SetEventFlagID(2051459230, ON);      // with both ruins, common event 4859 keeps 2051459217 on at every load
    SetEventFlagID(2051459217, ON);      // Ymir leaves the chair right away (map event 2051450713)
    if (!EventFlag(11109791)) {
        DisplayBlinkingMessageWithPriority(30201, 1, false);  // once: the flag below is still off the first time
    }
});

// Ignite 2v2: Jori's arena unlocks the Manse Hall grace, and says so
$Event(11107960, Default, function() {
    EndIf(EventFlag(72801));
    WaitFor(EventFlag(2052430800));
    SetEventFlagID(72801, ON);
    if (!EventFlag(11107960)) {
        DisplayBlinkingMessageWithPriority(30200, 1, false);
    }
});

// Ignite 2v2 special items: awards one check's items once, after the check's flag is set
$Event(11107970, Default, function(checkFlag, itemLotId, lotFlag) {
    EndIf(!PlayerIsInOwnWorld());
    EndIf(EventFlag(lotFlag));
    WaitFor(EventFlag(checkFlag));
    AwardItemsIncludingClients(itemLotId);
});

// Ignite 2v2: flag 1056458990 is on while the player is where the mod lets Torrent in, for the overlay's icon.
// Whole maps: Stone Coffin Fissure (m22), Metyr's cathedral (m25).
// Regions: Scadutree Avatar 2050482990 (DIO_AvatarTorrent), Romina 2044452990 (DIO_Romina_Arena_Override),
// Bayle's approach 2054392990 and arena 2054392991 (vanilla regions, IDs set in map_patches.csv),
// Promised Consort Radahn 20012990 (torrent_areas.csv)
$Event(11107971, Default, function() {
    SetEventFlagID(1056458990, OFF);
    WaitFor(PlayerInMap(22, 0, 0, 0) || PlayerInMap(25, 0, 0, 0)
        || InArea(10000, 2050482990)
        || InArea(10000, 2044452990)
        || InArea(10000, 2054392990) || InArea(10000, 2054392991)
        || InArea(10000, 20012990));
    SetEventFlagID(1056458990, ON);
    WaitFor(!PlayerInMap(22, 0, 0, 0) && !PlayerInMap(25, 0, 0, 0)
        && !InArea(10000, 2050482990)
        && !InArea(10000, 2044452990)
        && !InArea(10000, 2054392990) && !InArea(10000, 2054392991)
        && !InArea(10000, 20012990));
    RestartEvent();
});

// Keeps a boss in its arena: if it leaves the leash region mid-fight, it is put back at the centre
$Event(11107972, Default, function(bossId, leashRegionId, centerRegionId) {
    EndIf(CharacterDead(bossId));
    WaitFor(CharacterAIState(bossId, AIStateType.Combat) && !InArea(bossId, leashRegionId));
    ForceAnimationPlayback(bossId, 0, false, false, false);   // cancels the attack
    DisableCharacterAI(bossId);
    WarpCharacterAndCopyFloor(bossId, TargetEntityType.Area, centerRegionId, -1, 10000);
    WaitFixedTimeSeconds(1);
    EnableCharacterAI(bossId);
    WaitFixedTimeSeconds(1);                                   // short grace before checking again
    RestartEvent();
});

// Ignite 2v2: marks O Mother's check for the overlay, then flags 1056458991 once that check is done
$Event(11107973, Default, function(locationFlag, checkFlag) {
    SetEventFlagID(locationFlag, ON);
    WaitFor(EventFlag(checkFlag));
    SetEventFlagID(1056458991, ON);
});

// Ignite 2v2: Opening Doors; Disabling Popups
$Event(11107974, Default, function() {
    SetEventFlagID(20000542, ON);   // Belurat Front Door
    SetEventFlagID(2051458560, ON); // Ymir Front Door
    SetEventFlagID(2051438540, ON); // Darklight Catacombs Door
    SetEventFlagID(21028560, ON); // West Rampart
    SetEventFlagID(28008540, ON); // Midra's Manse
    SetEventFlagID(21018540, ON); // Behind Fire Knight Kuud
    SetEventFlagID(21008542, ON); // Church District after Drain
    SetEventFlagID(20018540, ON); // Enir-Ilim
    
    SetEventFlagID(2051459243, ON);  // "Map to Old Ruins" notices (common event 4854) count as already shown
    SetEventFlagID(2051459244, ON);
    SetEventFlagID(2051459245, ON);
    
});

// Ignite 2v2: Ancient Dragon-Man's boss room door opens as soon as the fight is won
$Event(11107975, Default, function() {
    EndIf(EventFlag(43018540));      // already opened: the game shows it open on every load
    WaitFor(EventFlag(43010800));    // the fight is won
    SetEventFlagID(43018540, ON);    // the door's own "opened" flag, so later loads show it open
    DisableAsset(43011540);          // and right now, the door is out of the way at once
});

// Ignite 2v2: the way to Metyr still works after quitting out below the cathedral (11107977 the horn, 11107978 Ymir's
// chair). The cathedral's own events set both up once, in the first frames after loading. If that goes wrong, they stay
// locked until the next rest at a grace. These two do it again whenever the player is near.
//
// The horn (asset 2051451600), usable once both ruins count as done (9440) and the invader before it is dead
// (2051450180). Backup for map event 2051452600: if the player isn't at Metyr 16 seconds after using it, this warps them.
$Event(11107977, Default, function() {
    WaitFor(
        PlayerIsInOwnWorld()
            && EventFlag(9440)
            && EventFlag(2051450180)
            && EntityInRadiusOfEntity(10000, 2051451600, 20, 1));
    WaitFixedTimeSeconds(2);
    EnableObjAct(2051451600, 52407);
    WaitFor(ObjActEventFlag(2051453600) || !EntityInRadiusOfEntity(10000, 2051451600, 30, 1));
    RestartIf(!EntityInRadiusOfEntity(10000, 2051451600, 30, 1));
    WaitFixedTimeSeconds(16);
    if (!PlayerInMap(25, 0, 0, 0)) {
        WarpCharacterAndCopyFloorWithFadeout(10000, TargetEntityType.Area, 25002600, -1, 25000800, false, true);
    }
    WaitFixedTimeSeconds(5);
    RestartEvent();
});

// Ymir's chair (asset 2051451500), from when the way to Metyr is open (2051459217) until her fight was reached
// (2051459725). Backup for map event 2051450715; 2051459213 is the game's "chair is open" flag.
$Event(11107978, Default, function() {
    EndIf(EventFlag(25000800));
    EndIf(EventFlag(2051459725));
    WaitFor(
        PlayerIsInOwnWorld()
            && EventFlag(2051459217)
            && !EventFlag(2051459213)
            && !EventFlag(4506)
            && (EntityInRadiusOfEntity(10000, 2051451500, 40, 1)
                || InArea(10000, 2051452716)
                || InArea(10000, 2051452732)));
    WaitFixedTimeSeconds(2);
    SetEventFlagID(2051452719, ON);      // Ymir is away from his chair
    RestartIf(EventFlag(2051459213));
    if (InArea(10000, 2051452716) || InArea(10000, 2051452732)) {
        // The player is below the cathedral, so the chair has to be open
        ReproduceAssetAnimation(2051451500, 1);
        DisableObjAct(2051451500, 464032);
        SetEventFlagID(2051459213, ON);
        RestartEvent();
    }
    EnableObjAct(2051451500, 464032);
    WaitFor(
        ObjActEventFlag(2051453570)
            || EventFlag(2051459213)
            || !EntityInRadiusOfEntity(10000, 2051451500, 45, 1));
    if (ObjActEventFlag(2051453570)) {
        SetEventFlagID(2051459213, ON);
    }
    RestartEvent();
});

// Change The DLC Great Rune Breaking: both messages blink, no waiting on a dialog
$Event(4852, Restart, function() {
    EndIf(!PlayerIsInOwnWorld());
    EndIf(EventFlag(4927) && EventFlag(4903));
    WaitFor(EventFlag(4927));
    WaitFixedTimeSeconds(6);
    DisplayBlinkingMessageWithPriority(1030040, 1, false);
    WaitFixedTimeSeconds(5.0);
    SetNetworkconnectedEventFlagID(4903, ON);
    DisplayBlinkingMessageWithPriority(1030041, 1, false);
});
