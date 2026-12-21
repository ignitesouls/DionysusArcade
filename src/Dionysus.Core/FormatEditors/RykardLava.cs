// SPDX-License-Identifier: GPL-3.0-only
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// Rykard's lava waves. In Volcano Manor, map event 16002830 waits for Rykard's lava attack (SpEffect 11942), sets
// SpEffect 11947, then fires four bullets from an emitter in his arena (asset 16001800). When Matt's randomizer
// moves Rykard, it copies that event to his new arena but drops the four ShootBullet lines, since no other arena
// has the emitter. This puts them back in every copy, fired from Rykard himself.
// A patch set turns this on with a rykard_lava.txt file (its contents don't matter).
public static class RykardLava
{
    public const string MarkerFile = "rykard_lava.txt";

    private const int LavaAttackSpEffect = 11947;
    private const int DummyPoly = 100;
    private static readonly int[] Bullets = { 247100510, 247100810, 247100820, 247100830 };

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

        var restored = new List<string>();
        var skipped = new List<string>();
        foreach (string path in Directory.GetFiles(eventDir, "m*.emevd.dcx"))
        {
            EMEVD emevd = EMEVD.Read(File.ReadAllBytes(path));
            bool changed = false;
            foreach (EMEVD.Event ev in emevd.Events)
            {
                int index = ev.Instructions.FindIndex(IsLavaAttackStart);
                if (index < 0 || ev.Instructions.Any(IsLavaBullet))
                {
                    continue; // not Rykard's lava event, or it still fires its bullets (his own arena)
                }
                if (ev.Instructions.Take(index + 1).Any(i => Skips.Contains((i.Bank, i.ID))))
                {
                    skipped.Add($"{Path.GetFileName(path)} event {ev.ID}");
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

                restored.Add($"{Path.GetFileName(path)} event {ev.ID} (Rykard {rykard})");
                changed = true;
            }

            if (changed)
            {
                File.WriteAllBytes(path, emevd.Write());
            }
        }

        string result = restored.Count == 0
            ? "Rykard's lava: Rykard isn't moved in this seed"
            : $"Rykard's lava waves restored in {string.Join(", ", restored)}";
        if (skipped.Count > 0)
        {
            result += $"; left alone (they skip lines): {string.Join(", ", skipped)}";
        }
        return result;
    }

    // SetSpEffect(<Rykard>, 11947): the lava attack has started
    private static bool IsLavaAttackStart(EMEVD.Instruction instruction) =>
        instruction.Bank == 2004 && instruction.ID == 8 && instruction.ArgData.Length >= 8
        && BitConverter.ToInt32(instruction.ArgData, 4) == LavaAttackSpEffect;

    private static bool IsLavaBullet(EMEVD.Instruction instruction) =>
        instruction.Bank == 2003 && instruction.ID == 5 && instruction.ArgData.Length >= 16
        && BitConverter.ToInt32(instruction.ArgData, 12) == Bullets[0];
}
