// SPDX-License-Identifier: GPL-3.0-only
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// NPC invaders that a seed replaces with a regular enemy, like Swordhand of Night Anna in Metyr's cathedral.
//
// The game's invader event (common_func 90005790) places a summon sign for the NPC, so the game treats it as an
// invading phantom and gives it a phantom's name and health bar. A regular enemy also has its own bar, so two show.
// For those, this swaps that line for an event that waits for the same things and then only sets the invader's
// "summoned" flag. The game's own events (90005791 and 90005792) do the rest from there: they enable the enemy and
// note its death. The line that sends the phantom home (90005793) goes, and the enemy joins the regular enemies'
// team instead of the hostile NPCs'.
//
// A patch set turns this on with an npc_invaders.txt file (its contents don't matter).
public static class NpcInvaders
{
    public const string MarkerFile = "npc_invaders.txt";

    private const int PlaceSignEvent = 90005790;
    private const int SendHomeEvent = 90005793;
    private const int TeamTypeEvent = 9005892;          // the randomizer's: (enemy, team type)
    private const long FirstEventId = 11107980;         // in the invader's own map file; one per invader

    private const string HumanModel = "c0000";
    private const uint Player = 10000;
    private const uint FlagNoInvaders = 9000;           // the game's own event waits for this one to be off
    private const int EnemyTeam = 6;

    // Where each argument sits in its InitializeCommonEvent line; the slot and the event ID take the first 8 bytes
    private const int NeverFlag = 8, DoneFlag = 12, SummonedFlag = 16, GoneFlag = 20, Npc = 24, Area = 36, StartFlag = 44;
    private const int PlaceSignLength = 56;
    private const int SendHomeNpc = 20;
    private const int TeamTypeNpc = 8, TeamTypeTeam = 12;

    public static string Apply(string packageDir)
    {
        string eventDir = Path.Combine(packageDir, "event");
        string mapDir = Path.Combine(packageDir, "map", "MapStudio");
        var changed = new List<string>();
        if (Directory.Exists(eventDir) && Directory.Exists(mapDir))
        {
            foreach (string path in Directory.GetFiles(eventDir, "m*.emevd.dcx"))
            {
                string map = Path.GetFileName(path).Replace(".emevd.dcx", "", StringComparison.OrdinalIgnoreCase);
                string msbPath = Path.Combine(mapDir, map + ".msb.dcx");
                if (File.Exists(msbPath))
                {
                    changed.AddRange(ApplyMap(path, msbPath, map));
                }
            }
        }
        return changed.Count == 0
            ? "NPC invaders: none replaced with a regular enemy"
            : $"NPC invaders: {string.Join(", ", changed)} without the invader's second health bar";
    }

    private static List<string> ApplyMap(string eventPath, string msbPath, string map)
    {
        var changed = new List<string>();
        EMEVD emevd = EMEVD.Read(File.ReadAllBytes(eventPath));
        EMEVD.Event? zero = emevd.Events.Find(e => e.ID == 0);
        if (zero == null || !zero.Instructions.Any(line => Calls(line, PlaceSignEvent)))
        {
            return changed;
        }

        List<MSBE.Part.Enemy> enemies = MSBE.Read(File.ReadAllBytes(msbPath)).Parts.Enemies;
        long nextId = FirstEventId;
        for (int i = 0; i < zero.Instructions.Count; i++)
        {
            EMEVD.Instruction sign = zero.Instructions[i];
            if (!Calls(sign, PlaceSignEvent) || sign.ArgData.Length < PlaceSignLength)
            {
                continue;
            }
            uint npc = Arg(sign, Npc);
            string? model = enemies.FirstOrDefault(part => part.EntityID == npc)?.ModelName;
            if (model == null || model.Equals(HumanModel, StringComparison.OrdinalIgnoreCase))
            {
                continue; // still a human NPC, so the summon sign is right
            }

            while (emevd.Events.Any(e => e.ID == nextId))
            {
                nextId++;
            }
            emevd.Events.Add(StartEvent(nextId, sign));
            zero.Instructions[i] = new EMEVD.Instruction(2000, 0, new object[] { 0, (uint)nextId, 0 });

            foreach (EMEVD.Instruction line in zero.Instructions)
            {
                if (Calls(line, SendHomeEvent) && line.ArgData.Length >= SendHomeNpc + 4 && Arg(line, SendHomeNpc) == npc)
                {
                    // In place, so no other line moves: turning the "sent home" flag off, which it already is
                    line.Bank = 2003;
                    line.ID = 66;
                    line.ArgData = SetFlag(Arg(sign, GoneFlag), on: false).ArgData;
                }
                else if (Calls(line, TeamTypeEvent) && line.ArgData.Length > TeamTypeTeam && Arg(line, TeamTypeNpc) == npc)
                {
                    line.ArgData[TeamTypeTeam] = EnemyTeam;
                }
            }
            changed.Add($"{npc} in {map} ({model})");
        }

        if (changed.Count > 0)
        {
            File.WriteAllBytes(eventPath, emevd.Write());
        }
        return changed;
    }

    // The invader event's own conditions, up to the summon sign
    private static EMEVD.Event StartEvent(long id, EMEVD.Instruction sign)
    {
        var start = new EMEVD.Event(id);
        start.Instructions.Add(new EMEVD.Instruction(1003, 14, new object[] { (byte)0, (byte)1 }));  // end in another player's world
        foreach (int flag in new[] { NeverFlag, DoneFlag })
        {
            if (Arg(sign, flag) != 0)
            {
                start.Instructions.Add(new EMEVD.Instruction(1003, 2, new object[] { (byte)0, (byte)1, (byte)0, Arg(sign, flag) })); // end if on
            }
        }

        // AND_01: the start flag is on, the player is in the invasion area, and invasions aren't blocked
        if (Arg(sign, StartFlag) != 0)
        {
            start.Instructions.Add(IfFlag(Arg(sign, StartFlag), on: true));
        }
        start.Instructions.Add(new EMEVD.Instruction(3, 2, new object[] { (sbyte)1, (byte)1, Player, Arg(sign, Area), 1 }));
        start.Instructions.Add(IfFlag(FlagNoInvaders, on: false));
        start.Instructions.Add(new EMEVD.Instruction(0, 0, new object[] { (sbyte)0, (byte)1, (sbyte)1 }));   // wait for AND_01

        start.Instructions.Add(SetFlag(Arg(sign, SummonedFlag), on: true));
        return start;
    }

    private static EMEVD.Instruction IfFlag(uint flag, bool on) =>
        new(3, 0, new object[] { (sbyte)1, (byte)(on ? 1 : 0), (byte)0, flag });

    private static EMEVD.Instruction SetFlag(uint flag, bool on) =>
        new(2003, 66, new object[] { (byte)0, flag, (byte)(on ? 1 : 0) });

    // InitializeCommonEvent(slot, eventId, ...)
    private static bool Calls(EMEVD.Instruction line, int eventId) =>
        line.Bank == 2000 && line.ID == 6 && line.ArgData.Length >= 8 && BitConverter.ToInt32(line.ArgData, 4) == eventId;

    private static uint Arg(EMEVD.Instruction line, int offset) => BitConverter.ToUInt32(line.ArgData, offset);
}
