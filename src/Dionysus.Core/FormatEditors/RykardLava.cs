// SPDX-License-Identifier: GPL-3.0-only
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// Rykard's lava, when Matt's randomizer moves him or the God-Devouring Serpent. Two things go missing:
//
// The lava pool around him. His NPC row gives him SpEffects 11943 (every second, behavior 1070: a lava pool about
// 16 m across centred on him, which puts SpEffect 11954 on anyone in it) and 11948 (every 2 s, behavior 1071: fire
// damage around him). The randomizer clears both as soon as the moved fight starts. This turns those clears back
// into SetSpEffect. The Serpent's clears when it dies at the phase change stay, as in Volcano Manor.
//
// The lava waves. In Volcano Manor, map event 16002830 waits for his big lava attack (SpEffect 11942), sets
// SpEffect 11947, then fires four bullets from an emitter in his arena (asset 16001800). The randomizer copies that
// event to his new arena without the four ShootBullet lines, since no other arena has the emitter. This puts them
// back, fired from Rykard himself.
//
// A patch set turns this on with a rykard_lava.txt file (its contents don't matter).
public static class RykardLava
{
    public const string MarkerFile = "rykard_lava.txt";

    private const int LavaAttackSpEffect = 11947;
    private const int DummyPoly = 100;
    private static readonly int[] Bullets = { 247100510, 247100810, 247100820, 247100830 };
    private static readonly int[] PoolSpEffects = { 11943, 11948 };

    // Instructions that skip a number of lines: inserting lines after one would change where it lands
    private static readonly HashSet<(int Bank, int Id)> Skips = new()
    {
        (1000, 1), (1000, 3), (1000, 5), (1000, 7), (1000, 10), (1000, 109),
        (1003, 1), (1003, 3), (1003, 5), (1003, 7), (1003, 9), (1003, 12), (1003, 202), (1003, 203), (1003, 206), (1003, 212),
        (1004, 0), (1004, 3), (1005, 1),
    };

    public static string Restore(string packageDir)
    {
        string eventDir = Path.Combine(packageDir, "event");
        if (!Directory.Exists(eventDir))
        {
            return "Rykard's lava: no event files in the package";
        }

        var waves = new List<string>();
        var pools = new List<string>();
        var skipped = new List<string>();
        foreach (string path in Directory.GetFiles(eventDir, "m*.emevd.dcx"))
        {
            string file = Path.GetFileName(path);
            EMEVD emevd = EMEVD.Read(File.ReadAllBytes(path));
            bool changed = false;
            foreach (EMEVD.Event ev in emevd.Events)
            {
                foreach (string entity in KeepPool(ev))
                {
                    pools.Add($"{file} event {ev.ID} ({entity})");
                    changed = true;
                }

                int index = ev.Instructions.FindIndex(IsLavaAttackStart);
                if (index < 0 || ev.Instructions.Any(IsLavaBullet))
                {
                    continue; // not Rykard's lava event, or it still fires its bullets (his own arena)
                }
                if (ev.Instructions.Take(index + 1).Any(i => Skips.Contains((i.Bank, i.ID))))
                {
                    skipped.Add($"{file} event {ev.ID}");
                    continue;
                }

                EMEVD.Instruction start = ev.Instructions[index];
                uint rykard = BitConverter.ToUInt32(start.ArgData, 0);
                var bullets = Bullets.Select(bullet =>
                    new EMEVD.Instruction(2003, 5, new object[] { rykard, rykard, DummyPoly, bullet, 0, 0, 0 })).ToList();
                ev.Instructions.InsertRange(index + 1, bullets);

                // Later lines moved down; and if Rykard's ID is an event argument, the new lines take it too
                var passedIn = ev.Parameters.Where(p => p.InstructionIndex == index && p.TargetStartByte == 0).ToList();
                foreach (EMEVD.Parameter parameter in ev.Parameters.Where(p => p.InstructionIndex > index))
                {
                    parameter.InstructionIndex += bullets.Count;
                }
                foreach (EMEVD.Parameter parameter in passedIn)
                {
                    for (int i = 1; i <= bullets.Count; i++)
                    {
                        ev.Parameters.Add(new EMEVD.Parameter(index + i, 0, parameter.SourceStartByte, parameter.ByteCount));
                        ev.Parameters.Add(new EMEVD.Parameter(index + i, 4, parameter.SourceStartByte, parameter.ByteCount));
                    }
                }

                waves.Add($"{file} event {ev.ID} (Rykard {rykard})");
                changed = true;
            }

            if (changed)
            {
                File.WriteAllBytes(path, emevd.Write());
            }
        }

        if (waves.Count == 0 && pools.Count == 0)
        {
            return "Rykard's lava: Rykard isn't moved in this seed";
        }
        var parts = new List<string>();
        if (pools.Count > 0)
        {
            parts.Add($"Rykard's lava pool kept in {string.Join(", ", pools)}");
        }
        if (waves.Count > 0)
        {
            parts.Add($"Rykard's lava waves restored in {string.Join(", ", waves)}");
        }
        if (skipped.Count > 0)
        {
            parts.Add($"lava waves left alone (they skip lines): {string.Join(", ", skipped)}");
        }
        return string.Join("; ", parts);
    }

    // ClearSpEffect(X, 11943 or 11948) becomes SetSpEffect(X, ...) when the same event has already enabled X (the
    // fight setup or start), unless X is about to die or be disabled (the Serpent's phase change). Same arguments,
    // same line count, so nothing else in the event moves. Returns the entities changed.
    private static List<string> KeepPool(EMEVD.Event ev)
    {
        var changed = new List<string>();
        for (int i = 0; i < ev.Instructions.Count; i++)
        {
            if (!IsPoolClear(ev.Instructions[i]))
            {
                continue;
            }
            string who = EntityKey(ev, i);
            bool enabledBefore = Enumerable.Range(0, i)
                .Any(j => Enables(ev.Instructions[j]) && EntityKey(ev, j) == who);
            bool removedAfter = Enumerable.Range(i + 1, Math.Min(3, ev.Instructions.Count - i - 1))
                .Any(j => Removes(ev.Instructions[j]) && EntityKey(ev, j) == who);
            if (!enabledBefore || removedAfter)
            {
                continue;
            }
            ev.Instructions[i].ID = 8; // 2004[21] ClearSpEffect -> 2004[08] SetSpEffect, same arguments
            if (!changed.Contains(who))
            {
                changed.Add(who);
            }
        }
        return changed;
    }

    // The entity an instruction's first argument names: the literal ID, or which event argument fills it
    private static string EntityKey(EMEVD.Event ev, int index)
    {
        EMEVD.Parameter? passed = ev.Parameters.FirstOrDefault(p => p.InstructionIndex == index && p.TargetStartByte == 0);
        return passed != null
            ? $"event argument at byte {passed.SourceStartByte}"
            : BitConverter.ToUInt32(ev.Instructions[index].ArgData, 0).ToString();
    }

    private static bool IsPoolClear(EMEVD.Instruction instruction) =>
        instruction.Bank == 2004 && instruction.ID == 21 && instruction.ArgData.Length >= 8
        && PoolSpEffects.Contains(BitConverter.ToInt32(instruction.ArgData, 4));

    // ChangeCharacterEnableState(X, Enabled) or SetCharacterAIState(X, Enabled)
    private static bool Enables(EMEVD.Instruction instruction) =>
        instruction.Bank == 2004 && (instruction.ID == 5 || instruction.ID == 1)
        && instruction.ArgData.Length >= 5 && instruction.ArgData[4] == 1;

    // ForceCharacterDeath(X) or ChangeCharacterEnableState(X, Disabled)
    private static bool Removes(EMEVD.Instruction instruction) =>
        instruction.Bank == 2004 && instruction.ArgData.Length >= 5
        && (instruction.ID == 4 || (instruction.ID == 5 && instruction.ArgData[4] == 0));

    // SetSpEffect(<Rykard>, 11947): the lava attack has started
    private static bool IsLavaAttackStart(EMEVD.Instruction instruction) =>
        instruction.Bank == 2004 && instruction.ID == 8 && instruction.ArgData.Length >= 8
        && BitConverter.ToInt32(instruction.ArgData, 4) == LavaAttackSpEffect;

    private static bool IsLavaBullet(EMEVD.Instruction instruction) =>
        instruction.Bank == 2003 && instruction.ID == 5 && instruction.ArgData.Length >= 16
        && BitConverter.ToInt32(instruction.ArgData, 12) == Bullets[0];
}
