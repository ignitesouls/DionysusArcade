// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using System.Globalization;

namespace Dionysus.Core.Randomization;

// One row of a patch set's parry_shields.csv.
// List "parry": a shield that is sold by itself. Its own skill is a parry, except for the Great Turtle Shell, which
// needs an ash the player finds. List "no parry": a small or medium shield without a parry, which is sold together with
// an ash of war. Id is the weapon's ID. List "ash": an ash of war with a parry, by its EquipParamGem ID.
public sealed record ParryShieldRow(string List, int Id, string Name);

// Makes sure Roundtable Hold sells a way to parry. If the randomizer already put one in Corhyn's or the Twin Maidens'
// shop, nothing changes. If not, it adds one random shield from the list, plus a random parrying ash of war for a shield
// from the "no parry" list. Each is a new line in a random one of the two shops, always for sale and at a random price.
public static class ParryShields
{
    public const string ListFile = "parry_shields.csv";

    private const int LowestPrice = 300;    // each item's price is random, in steps of 100
    private const int HighestPrice = 5000;

    private const int BucklerParry = 303;   // the Buckler's own skill, which no ash of war has
    private const int SmallShield = 65;     // EquipParamWeapon wepType
    private const int MediumShield = 67;
    private const int AnyAsh = 2;           // EquipParamWeapon gemMountType: ashes of war can be put on it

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

        if (AlreadySold(context, ashes) is { } sold)
        {
            return new List<string> { $"Nothing added, the shops already have one: {sold}" };
        }

        Random rng = context.Rng(setName + "_parry_shield");
        ParryShieldRow shield = shields[rng.Next(shields.Count)];
        if (context.Params.EquipWeapon[shield.Id] == null)
        {
            throw new InvalidDataException($"{ListFile}: {shield.Name} ({shield.Id}) isn't in EquipParamWeapon.");
        }

        var report = new List<string> { Sell(shield.Name, shield.Id, RoundtableShops.WeaponEquipType) };
        if (plain.Contains(shield))
        {
            ParryShieldRow ash = ashes[rng.Next(ashes.Count)];
            report.Add(Sell("Ash of War: " + ash.Name, ash.Id, RoundtableShops.AshEquipType));
        }
        return report;

        string Sell(string label, int id, int equipType)
        {
            int price = rng.Next(LowestPrice / 100, HighestPrice / 100 + 1) * 100;
            return RoundtableShops.Sell(context, rng.Next(RoundtableShops.Count), setName, label, id, equipType, price);
        }
    }

    // The way to parry that can be bought from the start, or null if there is none: a weapon whose skill is a parry
    // (shields, the Parrying Dagger, the Main-gauche), or a parrying ash together with a small or medium shield it can go
    // on. A line that waits for a bell bearing doesn't count, nor does an ash without a shield for it.
    private static string? AlreadySold(BuildContext context, List<ParryShieldRow> ashes)
    {
        Dictionary<int, string> names = CsvReaderUtils.Read<GameItemModel>(context.Resource("GameData", "AllWeapons.csv"))
            .DistinctBy(item => item.ID).ToDictionary(item => item.ID, item => item.Name);
        Param shopLineup = context.Params.ShopLineup;
        Param weapons = context.Params.EquipWeapon;
        Param customs = context.Params.EquipCustomWeapon;
        Param gems = context.Files.ReadParam("EquipParamGem");
        HashSet<int> skills = ashes.Select(ash => gems[ash.Id]).OfType<Param.Row>()
            .Select(gem => Int(gems, gem, "swordArtsParamId")).Append(BucklerParry).ToHashSet();

        string? shieldForAsh = null, ashOnSale = null;
        foreach (var (shop, row) in RoundtableShops.OnSaleFromTheStart(context))
        {
            int id = Int(shopLineup, row, "equipId");
            if (Int(shopLineup, row, "equipType") == RoundtableShops.AshEquipType)
            {
                if (ashes.FirstOrDefault(ash => ash.Id == id) is { } ash)
                {
                    ashOnSale ??= $"Ash of War: {ash.Name} ({shop}, shop row {row.ID})";
                }
                continue;
            }

            if (CustomWeapons.WeaponIn(shopLineup, row, CustomWeapons.Shop, customs) is not { } sold
                || weapons[sold / 10000 * 10000] is not { } weapon)
            {
                continue;
            }
            string name = $"{names.GetValueOrDefault(weapon.ID, $"Weapon {weapon.ID}")} ({shop}, shop row {row.ID})";

            // A custom weapon can come with an ash of war, which takes the place of its own skill
            int gem = Int(shopLineup, row, "equipType") == CustomWeapons.Shop.Custom && customs[id] is { } custom
                ? Int(customs, custom, "gemId") : 0;
            int skill = gem > 0 && gems[gem] is { } onIt
                ? Int(gems, onIt, "swordArtsParamId") : Int(weapons, weapon, "swordArtsParamId");
            if (skills.Contains(skill))
            {
                return name;
            }
            if (Int(weapons, weapon, "wepType") is SmallShield or MediumShield && Int(weapons, weapon, "gemMountType") == AnyAsh)
            {
                shieldForAsh ??= name;
            }
        }
        return shieldForAsh != null && ashOnSale != null ? $"{shieldForAsh} and {ashOnSale}" : null;
    }

    private static List<ParryShieldRow> InList(List<ParryShieldRow> rows, string list) =>
        rows.Where(r => r.List.Equals(list, StringComparison.OrdinalIgnoreCase)).ToList();

    private static int Int(Param param, Param.Row row, string field) =>
        Convert.ToInt32((param[field] ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'."))
            .GetValue(row), CultureInfo.InvariantCulture);
}
