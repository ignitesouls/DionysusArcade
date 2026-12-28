// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Workspace;
using System.Globalization;

namespace Dionysus.Core.Randomization;

// One row of an extra mod's pickup_glow.csv: items on the floor that glow in the From color get the To color.
public sealed record PickupGlowRow(string From, string To);

// Changes the color of items lying on the floor. The game picks it by the item's rarity, unless the item lot has a
// rarity of its own (lotItem_Rarity), so this gives the lots one. The items themselves don't change. Winter needs it:
// the game's own colors are only light, and can't be seen on snow. So it belongs to the winter mod (ExtraModChanges):
// a seed without that mod has the game's colors.
public static class PickupGlow
{
    public const string ListFile = "pickup_glow.csv";

    // The rarity that gives each color. The game shows effect 6100 + rarity, and takes a rarity up to 10. Rarity 0 is a
    // smaller white glow. Red, pink and orange are effects of our own that show on snow, in the winter mod's sfxbnd_c0000.
    // The game has an orange that no item uses: ours is that one with black around it.
    private static readonly Dictionary<string, int> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["white"] = 1, ["purple"] = 2, ["gold"] = 3,
        ["red"] = 4, ["pink"] = 5, ["orange"] = 6,
        ["game's orange"] = 9,
    };

    public static List<string> Apply(GameFiles files, string setDir)
    {
        Dictionary<int, int> changes = CsvReaderUtils.Read<PickupGlowRow>(Path.Combine(setDir, ListFile))
            .ToDictionary(row => Color(row.From), row => Color(row.To));
        if (changes.Count == 0)
        {
            return new List<string> { "No change" };
        }

        Param customs = files.Params.EquipCustomWeapon;
        Param weapons = files.Params.EquipWeapon;
        Param goods = files.Params.EquipGoods;
        Param armor = files.Params.EquipProtector;
        Param talismans = files.ReadParam("EquipParamAccessory");
        Param ashes = files.ReadParam("EquipParamGem");

        // Map lots without a flag of their own are plants and other things that grow back. They don't glow like this.
        int floor = Change(files.Params.ItemLotMap, onlyWithFlag: true);
        int dropped = Change(files.Params.ItemLotEnemy, onlyWithFlag: false);
        return new List<string>
        {
            string.Join(", ", changes.Select(c => $"{Name(c.Key)} to {Name(c.Value)}"))
                + $": {floor} items on the floor, {dropped} enemy drops",
        };

        int Change(Param lots, bool onlyWithFlag)
        {
            Param.Column own = Column(lots, "lotItem_Rarity");
            Param.Column flag = Column(lots, "getItemFlagId");
            (Param.Column Id, Param.Column Type)[] slots = CustomWeapons.ItemLot
                .Select(slot => (Column(lots, slot.Id), Column(lots, slot.Type))).ToArray();

            int count = 0;
            foreach (Param.Row lot in lots.Rows)
            {
                if (Int(own, lot) >= 0 || (onlyWithFlag && Convert.ToInt64(flag.GetValue(lot), CultureInfo.InvariantCulture) == 0))
                {
                    continue;
                }

                // Only if everything in the lot has the same color
                List<int?> colors = slots.Select(slot => (Id: Int(slot.Id, lot), Type: Int(slot.Type, lot)))
                    .Where(item => item.Id > 0 && item.Type > 0)
                    .Select(item => Rarity(item.Id, item.Type)).Distinct().ToList();
                if (colors.Count == 1 && colors[0] is { } color && changes.TryGetValue(color, out int to))
                {
                    own.SetValue(lot, ParamPatcher.ParseValue(own, to.ToString(CultureInfo.InvariantCulture)));
                    count++;
                }
            }
            return count;
        }

        // An item's own color, or null if the game has no such item
        int? Rarity(int id, int type)
        {
            if (type == CustomWeapons.ItemLot[0].Custom)
            {
                if (customs[id] is not { } custom)
                {
                    return null;
                }
                id = Int(Column(customs, "baseWepId"), custom);
            }
            Param? items = type switch
            {
                1 => goods,
                2 or 6 => weapons,
                3 => armor,
                4 => talismans,
                5 => ashes,
                _ => null,
            };
            // A weapon's ID can have its upgrade level in the last two digits
            Param.Row? item = items?[id] ?? (items == weapons ? weapons[id / 100 * 100] : null);
            return item == null ? null : Math.Max(Colors["white"], Int(Column(items!, "rarity"), item));
        }
    }

    private static int Color(string name) => Colors.TryGetValue(name.Trim(), out int color)
        ? color
        : throw new InvalidDataException($"{ListFile}: '{name}' isn't a color. Write {string.Join(", ", Colors.Keys)}.");

    private static string Name(int color) => Colors.First(c => c.Value == color).Key;

    private static int Int(Param.Column column, Param.Row row) =>
        Convert.ToInt32(column.GetValue(row), CultureInfo.InvariantCulture);

    private static Param.Column Column(Param param, string field) =>
        param[field] ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");
}
