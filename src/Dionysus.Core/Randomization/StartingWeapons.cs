// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Modules;
using EldenRingParamsEditor;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Dionysus.Core.Randomization;

// One row of a patch set's starting_weapons.csv. Id is the weapon's base ID (no upgrade level or affinity).
// List "replace": a starting class holding this weapon gets another one instead.
// List "class pool": what the starting classes get, and what Brother Corhyn and the Twin Maiden Husks sell instead of a
// "replace" weapon (RoundtableWeapons). Without any, they get "pool" weapons.
// List "pool": what the rest of Roundtable Hold gets.
// List "base only": like "replace", but only for Roundtable Hold; starting classes may have it.
public sealed record StartingWeaponRow(int Id, string Name, string List);

// starting_weapons.csv, sorted into its lists. Pool and ClassPool never hold a weapon from Replace.
public sealed record WeaponSwapLists(Dictionary<int, string> Names, HashSet<int> Replace, HashSet<int> BaseOnly, List<int> Pool,
    List<int> ClassPool)
{
    // weapons: EquipParamWeapon, to check that every replacement exists
    public static WeaponSwapLists Load(string setDir, Param weapons)
    {
        List<StartingWeaponRow> rows = CsvReaderUtils.Read<StartingWeaponRow>(Path.Combine(setDir, StartingWeapons.ListFile));
        var names = new Dictionary<int, string>();
        foreach (StartingWeaponRow row in rows)
        {
            names.TryAdd(row.Id, row.Name);
        }
        List<int> Ids(string list) =>
            rows.Where(r => r.List.Equals(list, StringComparison.OrdinalIgnoreCase)).Select(r => r.Id).Distinct().ToList();

        HashSet<int> replace = Ids("replace").ToHashSet();
        List<int> pool = Ids("pool").Where(id => !replace.Contains(id)).ToList();
        if (pool.Count == 0)
        {
            throw new InvalidDataException($"{StartingWeapons.ListFile} has no pool weapons to swap in.");
        }
        List<int> classPool = Ids("class pool").Where(id => !replace.Contains(id)).ToList();
        if (classPool.Count == 0)
        {
            classPool = pool;
        }
        List<int> missing = pool.Concat(classPool).Distinct().Where(id => weapons[id] == null).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidDataException(
                $"{StartingWeapons.ListFile}: these pool weapons aren't in EquipParamWeapon: {string.Join(", ", missing)}");
        }
        return new WeaponSwapLists(names, replace, Ids("base only").ToHashSet(), pool, classPool);
    }

    public string Name(int id) => Names.TryGetValue(id, out string? name) ? name : id.ToString(CultureInfo.InvariantCulture);

    // A list in random order. Taking weapons from it one by one gives no weapon twice until all of them are used.
    public static List<int> Shuffled(IEnumerable<int> ids, Random rng)
    {
        List<int> deck = ids.ToList();
        for (int i = deck.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        return deck;
    }

    // The replacement at the old weapon's upgrade level, capped at +10 if it's a somber weapon
    public static int AtLevelOf(Param weapons, int oldWeapon, int newBaseId)
    {
        Param.Column lastSomberLevel = weapons.Columns.First(c => c.Def.InternalName == "originEquipWep11"); // -1 past +10
        bool somber = Convert.ToInt32(lastSomberLevel.GetValue(weapons[newBaseId]!), CultureInfo.InvariantCulture) == -1;
        return newBaseId + Math.Min(oldWeapon % 100, somber ? 10 : 25);
    }
}

// Matt's randomizer picks every starting class's weapons. This swaps out the ones the format keeps out of a race's
// opening (the "replace" list) for random weapons from the "class pool" list, after the randomizer has run. In Ignite 2v2
// that is the buffed weapons (weapon_buffs.csv). The randomizer gives weapons that come with an ash of war (like Iron
// Ball) as custom weapons, so those are looked up too.
// The upgrade level stays the same, capped at +10 for a somber weapon; the affinity goes back to standard.
// The character creation screen changes with it: the character it shows holds the new weapon, and the class's line has its
// name, in every language players get, with how many stat points the class is short of it, worked out the way Dionysus' own
// starting classes do.
public static class StartingWeapons
{
    public const string ListFile = "starting_weapons.csv";

    // The 12 starting classes. Other CharaInitParam rows set up NPCs, so they're left alone.
    private const int FirstClass = ParamsEditor.VagabondCharaInitId;
    internal static bool IsStartingClass(int id) => id >= FirstClass && id < FirstClass + ParamsEditor.TotalStartingClasses;

    public static List<string> Apply(BuildContext context, string setDir, string setName)
    {
        Param chara = context.Params.CharaInit;
        Param weapons = context.Params.EquipWeapon;
        Param customs = context.Params.EquipCustomWeapon;
        WeaponSwapLists lists = WeaponSwapLists.Load(setDir, weapons);
        List<int> deck = WeaponSwapLists.Shuffled(lists.ClassPool, context.Rng(setName + "_starting_weapons"));
        var report = new List<string>();
        foreach (Param.Row row in chara.Rows.Where(r => IsStartingClass(r.ID)).ToList())
        {
            int classIndex = row.ID - FirstClass;
            var swapped = new Dictionary<int, int>(); // this class's old weapons -> the last weapon each was swapped for
            foreach (CustomWeapons.Slot slot in CustomWeapons.StartingClass)
            {
                if (CustomWeapons.WeaponIn(chara, row, slot, customs) is not { } weapon)
                {
                    continue;
                }
                int baseId = weapon / 10000 * 10000;
                if (!lists.Replace.Contains(baseId))
                {
                    continue;
                }

                int pick = deck[report.Count % deck.Count];
                int upgraded = WeaponSwapLists.AtLevelOf(weapons, weapon, pick);
                int level = upgraded - pick;
                CustomWeapons.PutWeapon(chara, row, slot, upgraded);
                foreach (Param.Row preview in FeaturedClasses.PreviewsOf(chara, classIndex))
                {
                    CustomWeapons.PutWeapon(chara, preview, slot, upgraded);
                }
                int deficit = StartingClassGenerator.WeaponStatDeficit(context.Params, pick,
                    StartingClassGenerator.ClassRequirementStats(context.Params, row.ID));
                RenameInDescriptions(context, classIndex, lists, baseId, pick, deficit,
                    swapped.TryGetValue(baseId, out int earlier) ? earlier : null);
                swapped[baseId] = pick;
                report.Add($"Class {row.ID}, {slot.Id}: {lists.Name(baseId)} -> {lists.Name(pick)}{(level > 0 ? $" +{level}" : "")}");
            }
        }

        if (report.Count == 0)
        {
            report.Add("No starting class had a weapon from the replace list");
        }
        return report;
    }

    // The randomizer lists each class's gear under it, like "Hookclaws (-1), Lordsworn's Shield (-2)", where the
    // number is how many stat points the class is short. It does so in every language, with that language's names.
    // It names a weapon once even if the class has one in each hand, as Warrior does. After the swap those are two different
    // weapons, so the second one goes next to the first (earlierWeapon).
    private static void RenameInDescriptions(BuildContext context, int classIndex, WeaponSwapLists lists, int oldWeapon,
        int newWeapon, int deficit, int? earlierWeapon)
    {
        string missingPoints = deficit > 0 ? $" (-{deficit})" : "";
        RenameInDescription(context.MenuText, classIndex, lists.Name(oldWeapon), lists.Name(newWeapon) + missingPoints,
            earlierWeapon is { } earlier ? lists.Name(earlier) : null);
        foreach (string language in context.Files.Translations)
        {
            if (context.Files.ItemName(language, "WeaponName", oldWeapon) is { } oldName
                && context.Files.ItemName(language, "WeaponName", newWeapon) is { } newName)
            {
                RenameInDescription(context.Files.MenuTextIn(language), classIndex, oldName, newName + missingPoints,
                    earlierWeapon is { } id ? context.Files.ItemName(language, "WeaponName", id) : null);
            }
        }
    }

    // Swaps the first mention of the old weapon for the new one. Without one, the new weapon goes after the earlier one, or at
    // the end of the line.
    private static void RenameInDescription(MenuBndEditorService menuText, int classIndex, string oldName, string newName,
        string? earlierName)
    {
        string? text = menuText.GetClassDescription(classIndex);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        Regex old = Mention(oldName);
        string renamed;
        if (old.IsMatch(text))
        {
            renamed = old.Replace(text, _ => newName, 1);
        }
        else if (earlierName != null && Mention(earlierName) is var earlier && earlier.IsMatch(text))
        {
            renamed = earlier.Replace(text, m => $"{m.Value}, {newName}", 1);
        }
        else
        {
            renamed = $"{text}, {newName}";
        }
        menuText.SetClassDescription(classIndex, renamed);
    }

    // A whole item of the line, with its missing points if it has any. The randomizer wraps the line itself, so a name can be
    // split over two rows.
    private static Regex Mention(string name) => new(@"(?<=(^|[,，])\s*)"
        + string.Join(@"\s+", name.Split(' ').Select(Regex.Escape)) + @"(\s*[(（]-?\d+[)）])?(?=\s*([,，]|$))");
}
