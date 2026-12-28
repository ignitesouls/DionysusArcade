// ==EMEVD==
// @docs    er-common.emedf.json
// @compress    DCX_DFLT_11000_44_9
// @game    Sekiro
// @string    "倀潲畤散⁤祢䔠摬湥删湩⁧慒摮浯穩牥瘠⸰㈱㈮戠⁹桴晥晩桴慭瑴‮潄渠瑯搠獩牴扩瑵⹥传瑰潩獮愠摮猠敥㩤愠汬牣晡⁴污浬灡⁳潢獳杢⁭潣祰牤灯⁳牣獡晨硩挠獵潴敭敮祭挠獵潴業整⁭汤⁣汤扣敬獳湩⁧汤正祥楳潬搠捬潲湵瑤扡敬攠牡祬牤条湯慢牲睯攠牡祬敭慤⁬湥浥⁹瑩浥洠瑡⁳慭扸⁢慭晸慬歳洠硡敭獭潬⁴慭灸畯档洠硡桷瑥汢摡⁥敭獳敭獲慨摲ㄺ‷敮晲慧杲祯敬⁳敮晲慬瑮牥⁮楮桧摴祡渠捯慲汷渠摯慥桴敬獳渠桯湡⁤潮楬牵楮条瑡⁥潮慲摮浯湡慩瀠慨敳灨瀠慬敹汲癥汥㘺‰慲散潭敤桟慥瑬⁨慲散潭敤歟祥爠捡浥摯彥捳摡⁵慲散潭敤畟杰慲敤⁳畲敮彳敬湹敤汬〺猠慣敬猠慨摲敲㩱‷湳睯慦瑳猠浯敢浲摯⁥慴湲獩敨⁤ㅶ‶潷摯晳獡⁴楢獡〺猠敥㩤㔱㐷㘳㜳ㄱ"
// @linked    []
// @version    3.6.3
// ==/EMEVD==

$Event(0, Default, function() {
    $InitializeEvent(0, 11107976);
});

// Ignite 2v2: Torrent starts out in Carian Silver, which has the Ignite banner. Sites of grace can change it back:
// the game's own menu there offers the original look and every regalia the player has. Once per character
$Event(11107976, Default, function() {
    EndIf(!PlayerIsInOwnWorld());
    EndIf(EventFlag(11107976));      // done before
    WaitFor(EventFlag(50));          // the character is in the world
    DirectlyGivePlayerItem(ItemType.Goods, 2009610, 6001, 1);   // Spectral Steed Regalia: Carian Silver
    SetEventFlagID(69560, ON);       // "The spectral steed's appearance can now be changed" counts as already shown
    SetEventFlagID(6700, OFF);       // the original look, which common event 780 turns on for a new character
    SetEventFlagID(6702, ON);        // Carian Silver
});
