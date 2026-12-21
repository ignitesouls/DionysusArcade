// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.Modules;
using EldenRingParamsEditor;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Dionysus.Core.Randomization;

// One row of a patch set's starting_weapons.csv. Id is the weapon's base ID (no upgrade level or affinity).
// List "replace": a starting class holding this weapon gets a pool weapon instead. List "pool": a replacement.
public sealed record StartingWeaponRow(int Id, string Name, string List);

// Matt's randomizer picks every starting class's weapons. This swaps out the ones the format keeps out of a race's
// opening (the "replace" list) for random weapons from the "pool" list, after the randomizer has run.
// The upgrade level stays the same, capped at +10 for a somber weapon; the affinity goes back to standard.
// The class's line on the character creation screen (English) gets the new weapon's name too, with how many
// stat points the class is short of it, worked out the way Dionysus' own starting classes do.
public static class StartingWeapons
{
    public const string ListFile = "starting_weapons.csv";

    // Each weapon slot, and the field saying whether it holds a custom weapon (EquipParamCustomWeapon) instead
    private static readonly (string Slot, string Type)[] Slots =
    {
        ("equip_Wep_Right", "wepParamType_Right1"),
        ("equip_Subwep_Right", "wepParamType_Right2"),
        ("equip_Subwep_Right3", "wepParamType_Right3"),
        ("equip_Wep_Left", "wepParamType_Left1"),
        ("equip_Subwep_Left", "wepParamType_Left2"),
        ("equip_Subwep_Left3", "wepParamType_Left3"),
    };

    // The 12 starting classes. Other CharaInitParam rows set up NPCs, so they're left alone.
    private const int FirstClass = ParamsEditor.VagabondCharaInitId;
    private static bool IsStartingClass(int id) => id >= FirstClass && id < FirstClass + ParamsEditor.TotalStartingClasses;

    public static List<string> Apply(BuildContext context, string setDir, string setName)
    {
        List<StartingWeaponRow> rows = CsvReaderUtils.Read<StartingWeaponRow>(Path.Combine(setDir, ListFile));
        var names = new Dictionary<int, string>();
        foreach (StartingWeaponRow row in rows)
        {
            names.TryAdd(row.Id, row.Name);
        }
        HashSet<int> replace = rows.Where(r => r.List.Equals("replace", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Id).ToHashSet();
        List<int> pool = rows.Where(r => r.List.Equals("pool", StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Id).Where(id => !replace.Contains(id)).Distinct().ToList();
        if (pool.Count == 0)
        {
            throw new InvalidDataException($"{ListFile} has no pool weapons to swap in.");
        }

        Param chara = context.Params.CharaInit;
        Param weapons = context.Params.EquipWeapon;
        List<int> missing = pool.Where(id => weapons[id] == null).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidDataException($"{ListFile}: these pool weapons aren't in EquipParamWeapon: {string.Join(", ", missing)}");
        }
        Param.Column lastSomberLevel = Column(weapons, "originEquipWep11"); // -1 for weapons that stop at +10

        Random rng = context.Rng(setName + "_starting_weapons");
        var report = new List<string>();
        foreach (Param.Row row in chara.Rows.Where(r => IsStartingClass(r.ID)).ToList())
        {
            foreach (var (slot, type) in Slots)
            {
                Param.Column slotColumn = Column(chara, slot);
                if (Convert.ToInt32(Column(chara, type).GetValue(row), CultureInfo.InvariantCulture) == 1)
                {
                    continue; // a custom weapon ID, not a weapon ID
                }
                int weapon = Convert.ToInt32(slotColumn.GetValue(row), CultureInfo.InvariantCulture);
                int baseId = weapon / 10000 * 10000;
                if (weapon <= 0 || !replace.Contains(baseId))
                {
                    continue;
                }

                int pick = pool[rng.Next(pool.Count)];
                bool somber = Convert.ToInt32(lastSomberLevel.GetValue(weapons[pick]!), CultureInfo.InvariantCulture) == -1;
                int level = Math.Min(weapon % 100, somber ? 10 : 25);
                slotColumn.SetValue(row, pick + level);
                int deficit = StartingClassGenerator.WeaponStatDeficit(context.Params, pick,
                    StartingClassGenerator.ClassRequirementStats(context.Params, row.ID));
                RenameInDescription(context, row.ID - FirstClass, Name(names, baseId),
                    deficit > 0 ? $"{Name(names, pick)} (-{deficit})" : Name(names, pick));
                report.Add($"Class {row.ID}, {slot}: {Name(names, baseId)} -> {Name(names, pick)}{(level > 0 ? $" +{level}" : "")}");
            }
        }

        if (report.Count == 0)
        {
            report.Add("No starting class had a weapon from the replace list");
        }
        return report;
    }

    // The randomizer lists each class's gear under it, like "Hookclaws (-1), Lordsworn's Shield (-2)", where the
    // number is how many stat points the class is short. Swaps the first mention of the old weapon for the new one.
    private static void RenameInDescription(BuildContext context, int classIndex, string oldName, string newName)
    {
        string? text = context.MenuText.GetClassDescription(classIndex);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }
        var mention = new Regex(Regex.Escape(oldName) + @"(\s*\(-?\d+\))?");
        string renamed = mention.Replace(text, newName, 1);
        if (renamed != text)
        {
            context.MenuText.SetClassDescription(classIndex, renamed);
        }
    }

    private static string Name(Dictionary<int, string> names, int id) =>
        names.TryGetValue(id, out string? name) ? name : id.ToString(CultureInfo.InvariantCulture);

    private static Param.Column Column(Param param, string field) =>
        param.Columns.FirstOrDefault(c => c.Def.InternalName == field)
        ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");
}
