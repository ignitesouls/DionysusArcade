// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using Andre.Formats;
using Dionysus.Core.Data;
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's no_golden_eyes.csv: an enemy, by its row in NpcParam. Name is only there to read.
public sealed record NoGoldenEyesRow(int NpcRow, string Name);

// Regular enemies sometimes spawn with golden eyes and are worth five times the runes. Their NPC row gives them that
// chance through one of its SpEffect slots. This takes it away from every enemy in no_golden_eyes.csv, wherever the
// seed puts it. The list holds the enemies that can turn up in a boss or NPC fight (BossArenaRandomizer's boss pool and
// NpcFightEnemies.json) and have the chance to begin with, so an enemy added to those has to be added here too.
public static class GoldenEyes
{
    public const string ListFile = "no_golden_eyes.csv";

    private const int FirstSpEffect = 5261;
    private const int LastSpEffect = 5269;

    public static List<string> Remove(BND4 regulation, string listPath, string defsFolder)
    {
        List<NoGoldenEyesRow> enemies = CsvReaderUtils.Read<NoGoldenEyesRow>(listPath);

        BinderFile file = regulation.Files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f.Name) == "NpcParam")
            ?? throw new InvalidDataException("The regulation has no NpcParam.");
        Param npcs = Param.Read(file.Bytes);
        if (npcs.ParamType == null || !ParamPatcher.LoadDefs(defsFolder).TryGetValue(npcs.ParamType, out PARAMDEF? def))
        {
            throw new InvalidDataException($"No definition for NpcParam ({npcs.ParamType}) in {defsFolder}.");
        }
        npcs.ApplyParamdef(def);
        List<Param.Column> effects = npcs.Columns
            .Where(c => c.Def.InternalName.StartsWith("spEffectID", StringComparison.OrdinalIgnoreCase)).ToList();

        int rows = 0;
        var changed = new HashSet<int>();
        var missing = new List<string>();
        foreach (NoGoldenEyesRow enemy in enemies)
        {
            if (npcs[enemy.NpcRow] == null)
            {
                missing.Add($"{enemy.Name} ({enemy.NpcRow})");
                continue;
            }

            // The randomizer scales an enemy by copying its row to the next free ID after it, so the copies follow on
            for (int id = enemy.NpcRow; npcs[id] is { } row; id++)
            {
                foreach (Param.Column effect in effects)
                {
                    int spEffect = Convert.ToInt32(effect.GetValue(row), CultureInfo.InvariantCulture);
                    if (spEffect >= FirstSpEffect && spEffect <= LastSpEffect)
                    {
                        effect.SetValue(row, -1);
                        rows += changed.Add(id) ? 1 : 0;
                    }
                }
            }
        }
        if (rows > 0)
        {
            file.Bytes = npcs.Write();
        }

        var report = new List<string> { $"Turned off for {enemies.Count - missing.Count} enemies ({rows} NPC rows)" };
        if (missing.Count > 0)
        {
            report.Add($"Not in this seed: {string.Join(", ", missing)}");
        }
        return report;
    }
}
