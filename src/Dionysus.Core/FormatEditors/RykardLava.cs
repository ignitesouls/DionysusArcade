// SPDX-License-Identifier: GPL-3.0-only
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// Rykard's lava, when Matt's randomizer moves him or the God-Devouring Serpent. Two things go missing:
//
// The lava pool around the God-Devouring Serpent. Its NPC row has SpEffects 11943 (every second, behavior 1070: the
// lava pool, 16 m in every direction, which puts SpEffect 11954 on anyone in it) and 11948 (every 2 s, behavior 1071:
// fire damage). The randomizer clears both in a moved fight, for the Serpent when the arena is set up and for Rykard
// when his phase starts. This turns those clears back into SetSpEffect, and sets both again when the boss's AI is
// switched on. The Serpent's clears when it dies at the phase change stay, as in Volcano Manor.
//
// The pool itself (Bullet 4710600) starts at a point of the Serpent's body, drops, and spreads where it lands. On
// ground that isn't flat, that point can be under the ground, and the pool then spreads far below the arena. In
// ParamPatches\ignite_2v2.csv, 4710600 first rises about 5 m through anything, and the new Bullet 4710603 drops.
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
    private static readonly string[] OwnBosses = { "16000800", "16000801" };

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
        var starts = new List<string>();
        var skipped = new List<string>();
        foreach (string path in Directory.GetFiles(eventDir, "m*.emevd.dcx"))
        {
            string file = Path.GetFileName(path);
            EMEVD emevd = EMEVD.Read(File.ReadAllBytes(path));
            bool changed = false;
            var lavaBosses = new HashSet<uint>();
            foreach (EMEVD.Event ev in emevd.Events)
            {
                foreach (string entity in KeepPool(ev))
                {
                    pools.Add($"{file} event {ev.ID} ({entity})");
                    changed = true;
                    if (uint.TryParse(entity, out uint id))
                    {
                        lavaBosses.Add(id);
                    }
                }
            }
            foreach (EMEVD.Event ev in emevd.Events)
            {
                foreach (uint boss in SetPoolAtStart(ev, lavaBosses))
                {
                    starts.Add($"{file} event {ev.ID} ({boss})");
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

                // If Rykard's ID is an event argument, the new lines take it too
                var passedIn = ev.Parameters.Where(p => p.InstructionIndex == index && p.TargetStartByte == 0).ToList();
                InsertAfter(ev, index, bullets);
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
            parts.Add($"Rykard's lava pool kept in {string.Join(", ", pools)}"
                + (starts.Count > 0 ? $", and set again at the start of the fight in {string.Join(", ", starts)}" : ""));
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

    // ClearSpEffect(X, 11943 or 11948) becomes SetSpEffect(X, ...), unless X is about to die or be disabled (the
    // Serpent's phase change). In Volcano Manor the phase change plays a cutscene first, so for its own two bosses the
    // event must also have enabled X before. Same arguments, same line count, so nothing else in the event moves.
    // Returns the entities changed.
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
            bool fightStarts = !OwnBosses.Contains(who) || Enumerable.Range(0, i)
                .Any(j => Enables(ev.Instructions[j]) && EntityKey(ev, j) == who);
            bool removedAfter = Enumerable.Range(i + 1, Math.Min(3, ev.Instructions.Count - i - 1))
                .Any(j => Removes(ev.Instructions[j]) && EntityKey(ev, j) == who);
            if (!fightStarts || removedAfter)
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

    // Right after a kept boss's AI is switched on: SetSpEffect for both pool effects. Setting one that is still on
    // does nothing. Returns the bosses found.
    private static List<uint> SetPoolAtStart(EMEVD.Event ev, HashSet<uint> bosses)
    {
        var found = new List<uint>();
        for (int i = ev.Instructions.Count - 1; i >= 0; i--)
        {
            EMEVD.Instruction line = ev.Instructions[i];
            if (line.Bank != 2004 || line.ID != 1 || line.ArgData.Length < 5 || line.ArgData[4] != 1
                || !uint.TryParse(EntityKey(ev, i), out uint boss) || !bosses.Contains(boss)
                || ev.Instructions.Take(i + 1).Any(earlier => Skips.Contains((earlier.Bank, earlier.ID))))
            {
                continue;
            }
            InsertAfter(ev, i, PoolSpEffects
                .Select(effect => new EMEVD.Instruction(2004, 8, new object[] { boss, effect })).ToList());
            found.Add(boss);
        }
        return found;
    }

    // Adds lines after one line. The event arguments of later lines move down with them.
    private static void InsertAfter(EMEVD.Event ev, int index, List<EMEVD.Instruction> lines)
    {
        ev.Instructions.InsertRange(index + 1, lines);
        foreach (EMEVD.Parameter parameter in ev.Parameters.Where(p => p.InstructionIndex > index))
        {
            parameter.InstructionIndex += lines.Count;
        }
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
