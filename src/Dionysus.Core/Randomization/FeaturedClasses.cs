// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using CsvHelper;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Pipeline;
using EldenRingParamsEditor;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Dionysus.Core.Randomization;

// One line of a name list in GameData. Its other columns, if it has any, don't matter here.
public sealed record NamedItem(int ID, string Name);

// Featured weapon practice: a seed with only two starting classes. featured_classes.csv has every class there is to pick
// from: one column for each, as many as needed, and one line for each of these fields:
//
//   Name, Description      on the character creation screen, and Name is also what Dionysus lists. No name: the top of the
//                          column. No description: a list of the class's equipment
//   Name (fr),             the same in French. No name: the English one. No description: a list of the equipment, with the
//   Description (fr)       game's French names
//   Vigor to Arcane        all eight, or none to keep what the seed gives the class. The level follows from them.
//   Right hand 1 to 3,     a weapon, as "Lordsworn's Greatsword", or with any of: an affinity in front, a level and an
//   Left hand 1 to 3       ash of war, as "Heavy Lordsworn's Greatsword +10 (Square Off)". Without a level it has the
//                          one the seed gives that class's weapons.
//   Head, Chest, Arms,     armor
//   Legs
//   Arrows 1 and 2,        ammunition and how much of it, as "Bloodbone Arrow x40"
//   Bolts 1 and 2
//   Talisman 1 to 4,       talismans and spells
//   Spell 1 to 7
//
// Names are the game's own, from the lists in Resources/GameData. An empty cell means nothing in that place. Everything
// else about a class, its items and runes for example, stays as the seed has it.
//
// The game takes the classes from two lists: the first screen's, and the one under "Origin" in the character creator.
// ParamPatches/featured_classes.csv shortens both to their first two lines, Vagabond and Warrior. The classes behind the
// other ten get the same two loadouts, so there is nothing else to pick however the game reads those lists.
public static class FeaturedClasses
{
    public const string ListFile = "featured_classes.csv";
    public const string ParamPatchFile = "featured_classes.csv";

    // Instead of a class: the seed picks one from the whole list
    public const string RandomPick = "Random";

    private const int DefaultAmmunition = 99;

    private static readonly (string Name, string Field)[] Stats =
    {
        ("Vigor", "baseVit"), ("Mind", "baseWil"), ("Endurance", "baseEnd"), ("Strength", "baseStr"),
        ("Dexterity", "baseDex"), ("Intelligence", "baseMag"), ("Faith", "baseFai"), ("Arcane", "baseLuc"),
    };
    private const int StatsAtLevelZero = 79; // a level is the eight stats together minus this

    // In the order of CustomWeapons.StartingClass
    private static readonly string[] Hands =
    {
        "Right hand 1", "Right hand 2", "Right hand 3", "Left hand 1", "Left hand 2", "Left hand 3",
    };

    private static readonly (string Name, string Field)[] Armor =
    {
        ("Head", "equip_Helm"), ("Chest", "equip_Armer"), ("Arms", "equip_Gaunt"), ("Legs", "equip_Leg"),
    };

    private static readonly (string Name, string Field, string Amount)[] Ammunition =
    {
        ("Arrows 1", "equip_Arrow", "arrowNum"), ("Arrows 2", "equip_SubArrow", "subArrowNum"),
        ("Bolts 1", "equip_Bolt", "boltNum"), ("Bolts 2", "equip_SubBolt", "subBoltNum"),
    };

    private static readonly Regex WeaponText = new(@"^(?<name>.+?)(?:\s*\+(?<level>\d+))?(?:\s*\((?<ash>[^()]+)\))?$");
    private static readonly Regex AmmunitionText = new(@"^(?<name>.+?)(?:\s+x(?<amount>\d+))?$");

    // What goes into one CharaInitParam field
    private sealed record Setting(string Field, int Value);

    // Translated: name and description in the build's other languages
    private sealed record Class(string Name, string Description, List<Setting> Settings,
        Dictionary<string, (string Name, string Description)> Translated);

    // One piece of a class's equipment for its description: as the list has it, and in another language (null: no name there)
    private sealed record Piece(string Text, Func<string, string?> In);

    // One column of the list: what the class has in each field
    private sealed record Entry(string Name, Dictionary<string, string> Cells);

    // Where the list is, for the app's dropdowns. Set by the app at startup
    public static string ListPath { get; set; } = "";

    // What there is to pick from: Random, then the classes. Only Random if the list can't be read: a build then says
    // what's wrong with it
    public static IReadOnlyList<string> Names()
    {
        var names = new List<string> { RandomPick };
        try
        {
            if (File.Exists(ListPath))
            {
                names.AddRange(ReadList(ListPath).Select(entry => entry.Name).Distinct());
            }
        }
        catch (Exception)
        {
        }
        return names;
    }

    // setDir: the patch set's folder. first and second: names from the list, or RandomPick.
    // It runs after everything else that changes starting classes.
    public static List<string> Apply(BuildContext context, string setDir, string first, string second)
    {
        List<Entry> list = ReadList(Path.Combine(setDir, ListFile));
        Entry[] picked = Picked(context, list, first, second);
        if (ReferenceEquals(picked[0], picked[1]))
        {
            throw new InvalidDataException($"Both featured classes are {picked[0].Name}. Pick two different ones.");
        }
        Class[] classes = picked.Select((entry, index) => Read(context, setDir, entry, index)).ToArray();
        context.Outputs[OutputKey] = string.Join("_", classes.Select(c => c.Name)); // for the exported zip's name

        Param chara = context.Params.CharaInit;
        for (int i = 0; i < ParamsEditor.TotalStartingClasses; i++)
        {
            Class featured = classes[i % classes.Length];
            // The class itself, and what the character creator shows of it: one row per body type
            foreach (int id in new[] { ParamsEditor.VagabondCharaInitId + i, FirstPreview + 2 * i, FirstPreview + 2 * i + 1 })
            {
                Param.Row row = chara[id] ?? throw new InvalidDataException($"CharaInitParam has no row {id}.");
                foreach (Setting setting in featured.Settings)
                {
                    CustomWeapons.Set(chara, row, setting.Field, setting.Value);
                }
            }
            context.MenuText.SetClassName(i, featured.Name);
            context.MenuText.SetClassDescription(i, featured.Description);
            foreach (var (language, (name, description)) in featured.Translated)
            {
                context.Files.MenuTextIn(language).SetClassName(i, name);
                context.Files.MenuTextIn(language).SetClassDescription(i, description);
            }
        }
        return classes.Select(c => $"{c.Name}: {c.Description.Replace("\n", " ")}").ToList();
    }

    public const string OutputKey = "featured_classes";
    private const int FirstPreview = 3100;

    // The character the creation screen shows for a class: one row per body type
    internal static IEnumerable<Param.Row> PreviewsOf(Param chara, int classIndex) =>
        new[] { FirstPreview + 2 * classIndex, FirstPreview + 2 * classIndex + 1 }.Select(id => chara[id]).OfType<Param.Row>();

    // The weapons the seed's two featured classes have, by base ID
    public static List<int> WeaponsOf(BuildContext context, string setDir, string first, string second)
    {
        Dictionary<string, int> weaponIds = Names(context, "AllWeapons.csv");
        return Picked(context, ReadList(Path.Combine(setDir, ListFile)), first, second)
            .SelectMany(entry => Hands.Select(hand => entry.Cells.GetValueOrDefault(hand, "")))
            .Select(text => WeaponNamed(WeaponText.Match(text).Groups["name"].Value, weaponIds)?.Id)
            .OfType<int>().Distinct().ToList();
    }

    // Decided once per build, because a random pick can't be repeated
    private static Entry[] Picked(BuildContext context, List<Entry> list, string first, string second)
    {
        context.FeaturedClasses ??= Pick(list, new[] { first, second }, context.Rng("featured_classes"))
            .Select(entry => entry.Name).ToArray();
        return context.FeaturedClasses.Select(name => Find(list, name)).ToArray();
    }

    // The random picks are the same every time the same seed is built, and never the class that is picked already
    private static Entry[] Pick(List<Entry> list, string[] names, Random random)
    {
        Entry?[] picked = names.Select(name => name == RandomPick ? null : Find(list, name)).ToArray();
        for (int i = 0; i < picked.Length; i++)
        {
            if (picked[i] != null)
            {
                continue;
            }
            List<Entry> left = list.Where(entry => !picked.Contains(entry)).ToList();
            if (left.Count == 0)
            {
                throw new InvalidDataException($"{ListFile} needs at least two classes.");
            }
            picked[i] = left[random.Next(left.Count)];
        }
        return picked.Select(entry => entry!).ToArray();
    }

    private static Entry Find(List<Entry> list, string name)
    {
        List<Entry> matches = list.Where(entry => entry.Name == name).ToList();
        return matches.Count == 1 ? matches[0]
            : throw new InvalidDataException($"{ListFile} has {matches.Count} classes called '{name}'.");
    }

    // The number of columns isn't fixed, so this reads the file cell by cell
    private static List<Entry> ReadList(string path)
    {
        HashSet<string> known = new[] { "Name", "Description" }
            .Concat(Stats.Select(s => s.Name)).Concat(Hands).Concat(Armor.Select(a => a.Name)).Concat(Ammunition.Select(a => a.Name))
            .Concat(Numbered("Talisman", 4)).Concat(Numbered("Spell", 7))
            .Concat(PackageExporter.MsgLanguages.Where(language => language != GameLanguages.English)
                .SelectMany(language => new[] { FieldIn("Name", language), FieldIn("Description", language) }))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); // Excel may have it open
        using var reader = new StreamReader(file);
        using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
        csv.Read();
        csv.ReadHeader();
        string[] top = csv.HeaderRecord ?? Array.Empty<string>();
        List<Dictionary<string, string>> columns = top.Skip(1)
            .Select(_ => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)).ToList();
        while (csv.Read())
        {
            string field = csv.TryGetField(0, out string? text) ? text?.Trim() ?? "" : "";
            if (field.Length == 0)
            {
                continue;
            }
            if (!known.Remove(field))
            {
                throw new InvalidDataException($"{ListFile}: '{field}' isn't a field, or it's there twice.");
            }
            for (int i = 0; i < columns.Count; i++)
            {
                columns[i][field] = csv.TryGetField(i + 1, out string? cell) ? cell?.Trim() ?? "" : "";
            }
        }

        // A column with nothing in it is a leftover from a spreadsheet
        return columns
            .Select((cells, i) => new Entry(cells.GetValueOrDefault("Name") is { Length: > 0 } name ? name : top[i + 1].Trim(), cells))
            .Where(entry => entry.Name.Length > 0 && entry.Cells.Values.Any(cell => cell.Length > 0)).ToList();
    }

    // "Name (fr)" for frafr
    private static string FieldIn(string field, string language) => $"{field} ({language[..2]})";

    private static IEnumerable<string> Numbered(string name, int count) => Enumerable.Range(1, count).Select(n => $"{name} {n}");

    private static Class Read(BuildContext context, string setDir, Entry entry, int index)
    {
        Param chara = context.Params.CharaInit;
        Param weapons = context.Params.EquipWeapon;
        Param customs = context.Params.EquipCustomWeapon;
        Param.Row seedRow = chara[ParamsEditor.VagabondCharaInitId + index]
            ?? throw new InvalidDataException("CharaInitParam has no starting classes.");

        var settings = new List<Setting>();
        var equipment = new List<Piece>(); // for the description
        string Cell(string field) => entry.Cells.GetValueOrDefault(field, "");
        InvalidDataException Wrong(string field, string message) => new($"{ListFile}, {entry.Name}, {field}: {message}");

        // Stats
        int given = Stats.Count(stat => Cell(stat.Name).Length > 0);
        if (given > 0)
        {
            int total = 0;
            foreach (var (name, field) in Stats)
            {
                if (!int.TryParse(Cell(name), NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value is < 1 or > 99)
                {
                    throw Wrong(name, "fill in all eight stats with a number from 1 to 99, or none of them.");
                }
                settings.Add(new Setting(field, value));
                total += value;
            }
            settings.Add(new Setting("soulLv", Math.Max(1, total - StatsAtLevelZero)));
        }
        else
        {
            settings.AddRange(Stats.Select(stat => stat.Field).Append("soulLv")
                .Select(field => new Setting(field, CustomWeapons.Int(chara, seedRow, field))));
        }

        // Weapons
        Dictionary<string, int> weaponIds = Names(context, "AllWeapons.csv");
        Dictionary<string, int> ashIds = Names(context, "AllAshes.csv");
        Dictionary<int, int> setAshes = WeaponBuffs.Ashes(setDir, context.Resource("GameData", "AllWeapons.csv"));
        int seedLevel = CustomWeapons.StartingClass
            .Max(slot => (CustomWeapons.WeaponIn(chara, seedRow, slot, customs) ?? 0) % 100);
        for (int hand = 0; hand < Hands.Length; hand++)
        {
            CustomWeapons.Slot slot = CustomWeapons.StartingClass[hand];
            string text = Cell(Hands[hand]);
            if (text.Length == 0)
            {
                settings.Add(new Setting(slot.Id, -1));
                settings.Add(new Setting(slot.Type, slot.Weapon));
                continue;
            }

            Match match = WeaponText.Match(text);
            string name = match.Groups["name"].Value;
            var (baseId, affinity) = WeaponNamed(name, weaponIds)
                ?? throw Wrong(Hands[hand], $"there is no weapon called '{name}'. The names are in GameData/AllWeapons.csv.");
            if (weapons[baseId + affinity * 100] == null)
            {
                throw Wrong(Hands[hand], $"that weapon can't be {WeaponBuffs.Affinities[affinity]}.");
            }

            int highest = WeaponSwapLists.AtLevelOf(weapons, 25, baseId) - baseId;
            int level = match.Groups["level"].Success
                ? int.Parse(match.Groups["level"].Value, CultureInfo.InvariantCulture)
                : Math.Min(seedLevel, highest);
            if (level > highest)
            {
                throw Wrong(Hands[hand], $"that weapon only goes up to +{highest}.");
            }

            int weapon = baseId + affinity * 100 + level;
            int ash = setAshes.GetValueOrDefault(baseId);
            if (match.Groups["ash"].Success)
            {
                string ashName = match.Groups["ash"].Value.Trim();
                if (!ashIds.TryGetValue(ashName, out ash))
                {
                    throw Wrong(Hands[hand], $"there is no ash of war called '{ashName}'. The names are in GameData/AllAshes.csv.");
                }
                if (CustomWeapons.Int(weapons, weapons[baseId]!, "gemMountType") != TakesAshes)
                {
                    throw Wrong(Hands[hand], "that weapon can't have an ash of war.");
                }
            }
            bool custom = ash > 0;
            settings.Add(new Setting(slot.Id, custom ? CustomWeapons.AddCustomWeapon(customs, weapon, ash) : weapon));
            settings.Add(new Setting(slot.Type, custom ? slot.Custom : slot.Weapon));

            int shownWeapon = baseId + affinity * 100, shownAsh = match.Groups["ash"].Success ? ash : 0;
            string shownLevel = match.Groups["level"].Success ? $" +{level}" : "";
            equipment.Add(new Piece(text, language => context.Files.ItemName(language, "WeaponName", shownWeapon) is { } weaponName
                ? weaponName + shownLevel + (shownAsh > 0 ? $" ({AshName(language, shownAsh) ?? match.Groups["ash"].Value.Trim()})" : "")
                : null));
        }

        // Armor, talismans and spells
        Dictionary<string, int> armorIds = Names(context, "AllArmor.csv");
        foreach (var (name, field) in Armor)
        {
            settings.Add(new Setting(field, Find(armorIds, name, "AllArmor.csv")));
        }
        Dictionary<string, int> talismanIds = Names(context, "AllTalismans.csv");
        AddItems("Talisman", 4, "equip_Accessory0", talismanIds, "AllTalismans.csv", "AccessoryName");
        Dictionary<string, int> spellIds = Names(context, "AllSpells.csv");
        AddItems("Spell", 7, "equip_Spell_0", spellIds, "AllSpells.csv", "GoodsName");

        // Ammunition
        foreach (var (name, field, amountField) in Ammunition)
        {
            Match match = AmmunitionText.Match(Cell(name));
            int amount = match.Groups["amount"].Success
                ? int.Parse(match.Groups["amount"].Value, CultureInfo.InvariantCulture)
                : DefaultAmmunition;
            int id = -1;
            if (match.Success && !weaponIds.TryGetValue(match.Groups["name"].Value, out id))
            {
                throw Wrong(name, $"there is no ammunition called '{match.Groups["name"].Value}'. The names are in GameData/AllWeapons.csv.");
            }
            settings.Add(new Setting(field, id));
            settings.Add(new Setting(amountField, id > 0 ? amount : 0));
        }

        if (equipment.Count == 0)
        {
            throw new InvalidDataException($"{ListFile}: {entry.Name} has no weapon, talisman or spell. Fill it in first.");
        }
        return new Class(entry.Name, Description("Description", piece => piece.Text), settings,
            context.Files.Translations.ToDictionary(language => language, language => (
                Cell(FieldIn("Name", language)) is { Length: > 0 } translated ? translated : entry.Name,
                Description(FieldIn("Description", language), piece => piece.In(language) ?? piece.Text))));

        string Description(string field, Func<Piece, string> show) => Cell(field) is { Length: > 0 } own
            ? own.Replace("\\n", "\n") : string.Join(", ", equipment.Select(show));

        // Talismans or spells, which have a field for each place and count in the description
        void AddItems(string name, int count, string field, Dictionary<string, int> ids, string list, string names)
        {
            for (int n = 1; n <= count; n++)
            {
                int id = Find(ids, $"{name} {n}", list);
                settings.Add(new Setting($"{field}{n}", id));
                if (id > 0)
                {
                    equipment.Add(new Piece(Cell($"{name} {n}"), language => context.Files.ItemName(language, names, id)));
                }
            }
        }

        // The game calls them "Ash of War: Square Off", in every language with a colon
        string? AshName(string language, int id) => context.Files.ItemName(language, "GemName", id) is { } full
            ? full[(full.IndexOf(':') + 1)..].Trim() : null;

        int Find(Dictionary<string, int> ids, string field, string list)
        {
            string text = Cell(field);
            return text.Length == 0 ? -1
                : ids.TryGetValue(text, out int id) ? id
                : throw Wrong(field, $"'{text}' isn't in GameData/{list}.");
        }
    }

    private const int TakesAshes = 2; // EquipParamWeapon.gemMountType

    // A weapon by its name in the list, with or without an affinity in front ("Heavy Milady"). Null if there is none
    private static (int Id, int Affinity)? WeaponNamed(string name, Dictionary<string, int> weaponIds)
    {
        if (weaponIds.TryGetValue(name, out int id))
        {
            return (id, 0);
        }
        int affinity = Array.FindIndex(WeaponBuffs.Affinities, a => name.StartsWith(a + " ", StringComparison.OrdinalIgnoreCase));
        return affinity >= 0 && weaponIds.TryGetValue(name[(WeaponBuffs.Affinities[affinity].Length + 1)..], out id)
            ? (id, affinity)
            : null;
    }

    private static Dictionary<string, int> Names(BuildContext context, string list)
    {
        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (NamedItem item in CsvReaderUtils.Read<NamedItem>(context.Resource("GameData", list)))
        {
            ids.TryAdd(item.Name.Trim(), item.ID);
        }
        return ids;
    }
}
