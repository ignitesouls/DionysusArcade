// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;
using System.Globalization;

namespace Dionysus.Core.Randomization;

// The two shops in Roundtable Hold that are there from the start: Brother Corhyn's and the Twin Maiden Husks'
public static class RoundtableShops
{
    public const int WeaponEquipType = 0;  // ShopLineupParam equipType for weapons
    public const int AshEquipType = 4;     // ShopLineupParam equipType for ashes of war

    // The ShopLineupParam rows each shop shows, from the talk scripts that open them
    private static readonly (string Name, int From, int To)[] Shops =
    {
        ("Brother Corhyn", 100350, 100399),
        ("Twin Maiden Husks", 101800, 101897),
    };

    public static int Count => Shops.Length;

    // Whether a ShopLineupParam row belongs to one of them
    public static bool Has(int row) => Shops.Any(shop => row >= shop.From && row <= shop.To);

    // The lines a player can buy right away. The others wait for a bell bearing.
    public static IEnumerable<(string Shop, Param.Row Row)> OnSaleFromTheStart(BuildContext context)
    {
        Param shopLineup = context.Params.ShopLineup;
        Param.Column release = Column(shopLineup, "eventFlag_forRelease");
        return Shops.SelectMany(shop => shopLineup.Rows
            .Where(row => row.ID >= shop.From && row.ID <= shop.To
                && Convert.ToInt64(release.GetValue(row), CultureInfo.InvariantCulture) == 0)
            .Select(row => (shop.Name, row)));
    }

    // Adds a line that is always for sale to a shop, or to the other one if it has no line left. Nothing the randomizer
    // put there is replaced. Returns the build report's line.
    public static string Sell(BuildContext context, int shop, string setName, string label, int equipId, int equipType, int price)
    {
        Param shopLineup = context.Params.ShopLineup;
        for (int i = 0; i < Shops.Length; i++)
        {
            var (shopName, from, to) = Shops[(shop + i) % Shops.Length];
            int id = Enumerable.Range(from, to - from + 1).FirstOrDefault(free => shopLineup[free] == null);
            if (id == 0)
            {
                continue;
            }

            Param.Row row = ParamPatcher.AddRow(shopLineup, id, $"[{setName}] {label}");
            Set(shopLineup, row, "equipId", equipId);
            Set(shopLineup, row, "equipType", equipType);
            Set(shopLineup, row, "value", price);
            return $"{label}: {shopName}, {price} runes (shop row {id})";
        }
        throw new InvalidDataException($"No free line left in a Roundtable Hold shop for {label}.");
    }

    private static void Set(Param param, Param.Row row, string field, int value)
    {
        Param.Column column = Column(param, field);
        column.SetValue(row, ParamPatcher.ParseValue(column, value.ToString(CultureInfo.InvariantCulture)));
    }

    private static Param.Column Column(Param param, string field) =>
        param[field] ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");
}
