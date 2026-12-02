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
    $InitializeEvent(0, 11107961);
    $InitializeEvent(0, 11107960);
    //$InitializeEvent(0, 11107970);
});

$Event(11107950, Default, function() {
    WaitFixedTimeSeconds(5);
    DisplayBanner(TextBannerType.Commence);
});

$Event(11107961, Default, function() {
    WaitFor(EventFlag(400660));          // the Hole-Laden Necklace location was looted
    SetEventFlagID(2050400600, ON);      // the two flags common event 9440 waits for
    SetEventFlagID(2053460600, ON);
    SetEventFlagID(2051459230, ON);      // with both ruins, common event 4859 keeps 2051459217 on at every load
    SetEventFlagID(2051459217, ON);      // Ymir leaves the chair right away (map event 2051450713)
});

$Event(11107960, Default, function() {
    EndIf(EventFlag(72801));
    WaitFor(EventFlag(2052430800));
    SetEventFlagID(72801, ON);
});

// Ignite 2v2 special items: awards one check's items once, 2 seconds after the check's flag is set.
$Event(11107970, Default, function(checkFlag, itemLotId, lotFlag) {
    EndIf(!PlayerIsInOwnWorld());
    EndIf(EventFlag(lotFlag));
    WaitFor(EventFlag(checkFlag));
    AwardItemsIncludingClients(itemLotId);
});
