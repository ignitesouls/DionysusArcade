// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using Andre.Formats;
using Dionysus.Core.Data;
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's boss_slots.csv: a boss or NPC fight, by its map and the entity ID of its enemy
public sealed record BossSlotRow(string Map, uint EntityId, string Name);

// Regular enemies sometimes spawn with golden eyes and are worth five times the runes. Their NPC row gives them that
// chance through one of its SpEffect slots. This takes it away from whatever enemy a seed puts in the fights in
// boss_slots.csv. The randomizer's maps say which NPC row each fight uses. Other enemies sharing that row lose the
// chance too.
public static class GoldenEyes
{
    public const string ListFile = "boss_slots.csv";

    private const int FirstSpEffect = 5261;
    private const int LastSpEffect = 5269;

    // sources: the folders game files come from, highest priority first
    public static List<string> Remove(BND4 regulation, string listPath, IReadOnlyList<string> sources, string defsFolder)
    {
        List<BossSlotRow> slots = CsvReaderUtils.Read<BossSlotRow>(listPath);
        var fightsByNpcRow = new SortedDictionary<int, HashSet<string>>();
        var found = new HashSet<uint>();
        foreach (IGrouping<string, BossSlotRow> map in slots.GroupBy(slot => slot.Map, StringComparer.OrdinalIgnoreCase))
        {
            foreach (string path in Versions(map.Key, sources))
            {
                MSBE msb = MSBE.Read(File.ReadAllBytes(path));
                foreach (BossSlotRow slot in map)
                {
                    MSBE.Part.Enemy? enemy = msb.Parts.Enemies.FirstOrDefault(part => part.EntityID == slot.EntityId);
                    if (enemy == null)
                    {
                        continue;
                    }
                    found.Add(slot.EntityId);
                    if (!fightsByNpcRow.TryGetValue(enemy.NPCParamID, out HashSet<string>? fights))
                    {
                        fightsByNpcRow[enemy.NPCParamID] = fights = new HashSet<string>();
                    }
                    fights.Add(slot.Name);
                }
            }
        }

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

        var report = new List<string>();
        foreach (var (id, fights) in fightsByNpcRow)
        {
            Param.Row? row = npcs[id];
            if (row == null)
            {
                continue;
            }
            bool removed = false;
            foreach (Param.Column effect in effects)
            {
                int spEffect = Convert.ToInt32(effect.GetValue(row), CultureInfo.InvariantCulture);
                if (spEffect >= FirstSpEffect && spEffect <= LastSpEffect)
                {
                    effect.SetValue(row, -1);
                    removed = true;
                }
            }
            if (removed)
            {
                report.Add($"{string.Join(", ", fights)}: no golden eyes (NPC row {id})");
            }
        }
        if (report.Count > 0)
        {
            file.Bytes = npcs.Write();
        }

        List<string> missing = slots.Where(slot => !found.Contains(slot.EntityId)).Select(slot => slot.Name).ToList();
        report.Insert(0, $"{found.Count} of {slots.Count} fights checked, {report.Count} NPC rows changed"
            + (missing.Count > 0 ? $"; not in the seed's maps: {string.Join(", ", missing)}" : ""));
        return report;
    }

    // Every version of a map (m61_44_45_00, m61_44_45_10), from the first source that has any
    private static List<string> Versions(string map, IReadOnlyList<string> sources)
    {
        foreach (string folder in sources.Select(source => Path.Combine(source, "map", "MapStudio")).Where(Directory.Exists))
        {
            List<string> paths = Directory.GetFiles(folder, map[..^2] + "??.msb.dcx")
                .Where(path => path.EndsWith(".msb.dcx", StringComparison.OrdinalIgnoreCase)).ToList();
            if (paths.Count > 0)
            {
                return paths;
            }
        }
        return new List<string>();
    }
}
