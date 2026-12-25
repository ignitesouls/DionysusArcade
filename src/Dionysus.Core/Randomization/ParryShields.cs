// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;

namespace Dionysus.Core.Randomization;

// One row of a patch set's parry_shields.csv.
// List "parry": a shield that is sold by itself. Its own skill is a parry, except for the Great Turtle Shell, which
// needs an ash the player finds. List "no parry": a small or medium shield without a parry, which is sold together with
// an ash of war. Id is the weapon's ID. List "ash": an ash of war with a parry, by its EquipParamGem ID.
public sealed record ParryShieldRow(string List, int Id, string Name);

// Sells a parry shield in Roundtable Hold in every seed: one random shield from the list, plus a random parrying ash of
// war for a shield from the "no parry" list. Each is a new line in a random one of the two shops, always for sale and at
// a random price, so nothing the randomizer put there is replaced.
public static class ParryShields
{
    public const string ListFile = "parry_shields.csv";

    private const int WeaponEquipType = 0;  // ShopLineupParam equipType for weapons
    private const int AshEquipType = 4;     // ShopLineupParam equipType for ashes of war
    private const int LowestPrice = 300;    // each item's price is random, in steps of 100
    private const int HighestPrice = 5000;

    // The ShopLineupParam rows each shop shows, from the talk scripts that open them
    private static readonly (string Name, int From, int To)[] Shops =
    {
        ("Brother Corhyn", 100350, 100399),
        ("Twin Maiden Husks", 101800, 101897),
    };

    public static List<string> Apply(BuildContext context, string setDir, string setName)
    {
        List<ParryShieldRow> rows = CsvReaderUtils.Read<ParryShieldRow>(Path.Combine(setDir, ListFile));
        List<ParryShieldRow> parry = InList(rows, "parry");
        List<ParryShieldRow> plain = InList(rows, "no parry");
        List<ParryShieldRow> ashes = InList(rows, "ash");
        List<ParryShieldRow> shields = parry.Concat(plain).ToList();
        if (shields.Count == 0 || (plain.Count > 0 && ashes.Count == 0))
        {
            throw new InvalidDataException($"{ListFile} needs shields, and an ash for the ones that can't parry.");
        }

        Random rng = context.Rng(setName + "_parry_shield");
        var report = new List<string>();

        ParryShieldRow shield = shields[rng.Next(shields.Count)];
        if (context.Params.EquipWeapon[shield.Id] == null)
        {
            throw new InvalidDataException($"{ListFile}: {shield.Name} ({shield.Id}) isn't in EquipParamWeapon.");
        }
        Sell(shield, WeaponEquipType);
        if (plain.Contains(shield))
        {
            Sell(ashes[rng.Next(ashes.Count)], AshEquipType);
        }
        return report;

        void Sell(ParryShieldRow item, int equipType)
        {
            int price = rng.Next(LowestPrice / 100, HighestPrice / 100 + 1) * 100;
            Param shopLineup = context.Params.ShopLineup;
            int first = rng.Next(Shops.Length);
            for (int i = 0; i < Shops.Length; i++)
            {
                // The other shop, if the first one has no line left
                var (shopName, from, to) = Shops[(first + i) % Shops.Length];
                int id = Enumerable.Range(from, to - from + 1).FirstOrDefault(free => shopLineup[free] == null);
                if (id == 0)
                {
                    continue;
                }

                string label = equipType == AshEquipType ? "Ash of War: " + item.Name : item.Name;
                Param.Row row = ParamPatcher.AddRow(shopLineup, id, $"[{setName}] {label}");
                Set(shopLineup, row, "equipId", item.Id);
                Set(shopLineup, row, "equipType", equipType);
                Set(shopLineup, row, "value", price);
                report.Add($"{label}: {shopName}, {price} runes (shop row {id})");
                return;
            }
            throw new InvalidDataException($"No free line left in a Roundtable Hold shop for {item.Name}.");
        }
    }

    private static List<ParryShieldRow> InList(List<ParryShieldRow> rows, string list) =>
        rows.Where(r => r.List.Equals(list, StringComparison.OrdinalIgnoreCase)).ToList();

    private static void Set(Param param, Param.Row row, string field, int value)
    {
        Param.Column column = param[field] ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");
        column.SetValue(row, ParamPatcher.ParseValue(column, value.ToString()));
    }
}
