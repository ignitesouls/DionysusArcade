// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.Modules;
using System.Globalization;

namespace Dionysus.Core.Randomization;

// One row of a patch set's copy_replacements.csv: an item (its EquipParamGoods ID) and how many of it
public sealed record CopyReplacementRow(int Id, string Item, int Count);

// One row of a patch set's player_shops.csv: the ShopLineupParam rows From to To are a shop that players can get to in
// the race. LockedLines says whether its lines that wait for something (a bell bearing, for one) count too.
public sealed record PlayerShopRow(int From, int To, bool LockedLines, string Note);

// A buffed weapon (the "class pool" list in starting_weapons.csv) that a starting class has or a shop sells is not out in
// the world as well: every copy in an item lot, enemy drops included, becomes an item from copy_replacements.csv, the same
// one for all copies of a weapon. It runs after the swaps that hand out weapons to classes and shops (WeaponSwaps).
// Only shops in player_shops.csv count. RoundtableWeapons also puts buffed weapons in the base game merchants' lines, which
// wait for bell bearings that aren't in the DLC. If those counted, a weapon could be nowhere at all.
public static class WeaponCopies
{
    public const string ListFile = "copy_replacements.csv";
    private const string ShopsFile = "player_shops.csv";
    private const int GoodsCategory = 1; // ItemLotParam lotItemCategory for goods

    public static List<string> Apply(BuildContext context, string setDir, string setName, WeaponSwapLists lists)
    {
        List<CopyReplacementRow> items = CsvReaderUtils.Read<CopyReplacementRow>(Path.Combine(setDir, ListFile));
        if (items.Count == 0)
        {
            return new List<string> { $"None: {ListFile} is empty" };
        }
        foreach (CopyReplacementRow item in items)
        {
            if (context.Params.EquipGoods[item.Id] == null || item.Count is < 1 or > 99)
            {
                throw new InvalidDataException($"{ListFile}: {item.Item} needs an ID from EquipParamGoods and a count from 1 to 99.");
            }
        }

        // Where players can get each weapon without finding it
        var owners = new Dictionary<int, SortedSet<string>>();
        void Owned(int weapon, string place)
        {
            if (!owners.TryGetValue(weapon, out SortedSet<string>? places))
            {
                owners[weapon] = places = new SortedSet<string>(StringComparer.Ordinal);
            }
            places.Add(place);
        }

        // A featured weapon practice seed only has its two own classes
        List<int> featured = FeaturedClassesModule.PickedWeapons(context).ToList();
        foreach (int weapon in featured.Count > 0 ? featured : WeaponSwaps.InClasses(context))
        {
            Owned(weapon, "starting class");
        }

        Param shops = context.Params.ShopLineup, customs = context.Params.EquipCustomWeapon;
        Param.Column release = shops["eventFlag_forRelease"] // the flag a line waits for; 0 for none
            ?? throw new InvalidDataException("ShopLineupParam has no field 'eventFlag_forRelease'.");
        foreach (PlayerShopRow shop in CsvReaderUtils.Read<PlayerShopRow>(Path.Combine(setDir, ShopsFile)))
        {
            foreach (Param.Row row in shops.Rows.Where(row => row.ID >= shop.From && row.ID <= shop.To))
            {
                if (CustomWeapons.WeaponIn(shops, row, CustomWeapons.Shop, customs) is { } weapon
                    && (shop.LockedLines || Convert.ToInt64(release.GetValue(row), CultureInfo.InvariantCulture) == 0))
                {
                    Owned(WeaponSwaps.BaseId(weapon), shop.Note);
                }
            }
        }

        // One roll for each of those weapons, in the order of the list
        Random rng = context.Rng(setName + "_weapon_copies");
        Dictionary<int, CopyReplacementRow> picks = lists.ClassPool.Where(owners.ContainsKey)
            .ToDictionary(weapon => weapon, _ => items[rng.Next(items.Count)]);

        Dictionary<int, int> pickups = Replace(context.Params.ItemLotMap), drops = Replace(context.Params.ItemLotEnemy);
        var report = new List<string>();
        foreach (var (weapon, item) in picks)
        {
            string who = $"{lists.Name(weapon)} ({string.Join(", ", owners[weapon])})";
            int lying = pickups.GetValueOrDefault(weapon), dropped = drops.GetValueOrDefault(weapon);
            report.Add(lying + dropped == 0
                ? $"{who}: no copy in the world"
                : $"{who}: {lying} pickups and {dropped} enemy drops -> {item.Item}{(item.Count > 1 ? $" x{item.Count}" : "")}");
        }
        if (report.Count == 0)
        {
            report.Add("No starting class or shop has a buffed weapon");
        }
        return report;

        // Returns how many copies of each weapon it replaced
        Dictionary<int, int> Replace(Param lots)
        {
            var replaced = new Dictionary<int, int>();
            foreach (Param.Row row in lots.Rows)
            {
                for (int i = 0; i < CustomWeapons.ItemLot.Length; i++)
                {
                    CustomWeapons.Slot slot = CustomWeapons.ItemLot[i];
                    if (CustomWeapons.WeaponIn(lots, row, slot, customs) is not { } id
                        || !picks.TryGetValue(WeaponSwaps.BaseId(id), out CopyReplacementRow? item))
                    {
                        continue;
                    }
                    CustomWeapons.Set(lots, row, slot.Id, item.Id);
                    CustomWeapons.Set(lots, row, slot.Type, GoodsCategory);
                    CustomWeapons.Set(lots, row, $"lotItemNum0{i + 1}", item.Count);
                    int weapon = WeaponSwaps.BaseId(id);
                    replaced[weapon] = replaced.GetValueOrDefault(weapon) + 1;
                }
            }
            return replaced;
        }
    }
}
