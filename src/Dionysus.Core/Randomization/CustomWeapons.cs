// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;
using System.Globalization;

namespace Dionysus.Core.Randomization;

// The game has two ways to hand out a weapon: by its EquipParamWeapon ID, or as a custom weapon, an EquipParamCustomWeapon
// row that says which weapon it is, its upgrade level and the ash of war on it. Weapons that come with an ash in vanilla
// (Iron Ball, for one) are custom weapons, so anything that looks for a weapon has to look there too.
public static class CustomWeapons
{
    // Where a weapon can be handed out: the field with its ID, the field that says which kind of ID it is, and what that
    // field holds for a weapon and for a custom weapon
    public sealed record Slot(string Id, string Type, int Weapon, int Custom);

    public static readonly Slot Shop = new("equipId", "equipType", 0, 5);

    public static readonly Slot[] ItemLot = Enumerable.Range(1, 8)
        .Select(slot => new Slot($"lotItemId0{slot}", $"lotItemCategory0{slot}", 2, 6)).ToArray();

    public static readonly Slot[] StartingClass = new[]
    {
        ("equip_Wep_Right", "wepParamType_Right1"), ("equip_Subwep_Right", "wepParamType_Right2"),
        ("equip_Subwep_Right3", "wepParamType_Right3"), ("equip_Wep_Left", "wepParamType_Left1"),
        ("equip_Subwep_Left", "wepParamType_Left2"), ("equip_Subwep_Left3", "wepParamType_Left3"),
    }.Select(fields => new Slot(fields.Item1, fields.Item2, 0, 1)).ToArray();

    // The weapon in a slot, with its affinity and upgrade level (a custom weapon's too), or null if there is none
    public static int? WeaponIn(Param param, Param.Row row, Slot slot, Param customs)
    {
        int id = Int(param, row, slot.Id), type = Int(param, row, slot.Type);
        if (id <= 0)
        {
            return null;
        }
        if (type == slot.Weapon)
        {
            return id;
        }
        return type == slot.Custom && customs[id] is { } custom
            ? Int(customs, custom, "baseWepId") + Int(customs, custom, "reinforceLv")
            : null;
    }

    public static void PutWeapon(Param param, Param.Row row, Slot slot, int weapon) => Put(param, row, slot, weapon, slot.Weapon);

    // Turns the weapons a patch set gives an ash of war ("ash of war" lines in weapon_buffs.csv) into custom weapons with
    // that ash on them, in every item lot, shop and starting class. The affinity and upgrade level stay the same. It runs
    // after everything else that hands out weapons.
    public static List<string> AddAshes(BuildContext context, string setDir)
    {
        var report = new List<string>();
        Dictionary<int, int> ashes = WeaponBuffs.Ashes(setDir, context.Resource("GameData", "AllWeapons.csv"));
        if (ashes.Count == 0)
        {
            return report;
        }

        Param customs = context.Params.EquipCustomWeapon;
        var made = new Dictionary<int, int>(); // weapon ID with affinity and level -> its custom weapon

        int lots = Swap(context.Params.ItemLotMap, ItemLot) + Swap(context.Params.ItemLotEnemy, ItemLot);
        int shops = Swap(context.Params.ShopLineup, new[] { Shop });
        int classes = Swap(context.Params.CharaInit, StartingClass, StartingWeapons.IsStartingClass);
        report.Add($"{ashes.Count} weapons come with an ash of war: replaced in {lots} item lots, {shops} shop lines and "
            + $"{classes} starting class slots ({made.Count} custom weapons)");
        return report;

        int Swap(Param param, Slot[] slots, Func<int, bool>? only = null)
        {
            int count = 0;
            foreach (Param.Row row in param.Rows.Where(row => only == null || only(row.ID)).ToList())
            {
                foreach (Slot slot in slots)
                {
                    if (WeaponIn(param, row, slot, customs) is { } weapon
                        && ashes.TryGetValue(weapon / 10000 * 10000, out int ash))
                    {
                        Put(param, row, slot, CustomWeapon(weapon, ash), slot.Custom);
                        count++;
                    }
                }
            }
            return count;
        }

        int CustomWeapon(int weapon, int ash)
        {
            if (made.TryGetValue(weapon, out int id))
            {
                return id;
            }
            return made[weapon] = AddCustomWeapon(customs, weapon, ash);
        }
    }

    // A new custom weapon: this weapon, with its affinity and upgrade level, with this ash of war on it. Returns its ID.
    public static int AddCustomWeapon(Param customs, int weapon, int ash)
    {
        int id = FirstNewRow;
        while (customs[id] != null)
        {
            id++;
        }
        Param.Row row = ParamPatcher.AddRow(customs, id, $"{weapon} with ash of war {ash}");
        Set(customs, row, "baseWepId", weapon / 100 * 100);
        Set(customs, row, "reinforceLv", weapon % 100);
        Set(customs, row, "gemId", ash);
        return id;
    }

    private const int FirstNewRow = 8700000; // vanilla's go up to 4.8 million, and the randomizer adds its own at 8.1 million

    private static void Put(Param param, Param.Row row, Slot slot, int id, int type)
    {
        Set(param, row, slot.Id, id);
        Set(param, row, slot.Type, type);
    }

    internal static int Int(Param param, Param.Row row, string field) =>
        Convert.ToInt32(Column(param, field).GetValue(row), CultureInfo.InvariantCulture);

    internal static void Set(Param param, Param.Row row, string field, int value)
    {
        Param.Column column = Column(param, field);
        column.SetValue(row, ParamPatcher.ParseValue(column, value.ToString(CultureInfo.InvariantCulture)));
    }

    private static Param.Column Column(Param param, string field) =>
        param[field] ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");
}
