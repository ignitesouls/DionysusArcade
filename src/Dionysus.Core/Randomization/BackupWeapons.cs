// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;

namespace Dionysus.Core.Randomization;

// One row of a patch set's backup_weapons.csv: a weapon by its name in GameData/AllWeapons.csv.
// Price in runes; empty means a random one. Level is the upgrade level; empty means +0.
public sealed record BackupWeaponRow(string Name, int? Price, int? Level);

// Sells two or three plain weapons from backup_weapons.csv in Roundtable Hold in every seed, so nobody is stuck with
// what their class started with. All of a seed's backup weapons are in the same shop, Corhyn's or the Twin Maidens'.
// They are extra lines, so nothing the randomizer put there is replaced. An empty list sells nothing.
public static class BackupWeapons
{
    public const string ListFile = "backup_weapons.csv";

    private const int Fewest = 2;
    private const int Most = 3;
    private const int LowestPrice = 500;    // a random price is in steps of 100
    private const int HighestPrice = 1000;

    public static List<string> Apply(BuildContext context, string setDir, string setName)
    {
        List<BackupWeaponRow> list = CsvReaderUtils.Read<BackupWeaponRow>(Path.Combine(setDir, ListFile));
        if (list.Count == 0)
        {
            return new List<string> { $"None: {ListFile} has no weapons yet" };
        }

        Dictionary<string, int> ids = WeaponBuffs.WeaponIds(context.Resource("GameData", "AllWeapons.csv"));
        foreach (BackupWeaponRow row in list)
        {
            if (!ids.TryGetValue(row.Name.Trim(), out int id) || context.Params.EquipWeapon[id] == null)
            {
                throw new InvalidDataException($"{ListFile}: no weapon is called '{row.Name}' in AllWeapons.csv.");
            }
            if (row.Level is < 0 or > 25 || row.Price is < 0)
            {
                throw new InvalidDataException($"{ListFile}: {row.Name} needs a level from 0 to 25 and a price of 0 or more.");
            }
        }

        Random rng = context.Rng(setName + "_backup_weapons");
        int shop = rng.Next(RoundtableShops.Count);
        int count = rng.Next(Fewest, Most + 1);
        var report = new List<string>();
        foreach (BackupWeaponRow row in list.OrderBy(_ => rng.Next()).Take(count))
        {
            int level = row.Level ?? 0;
            int price = row.Price ?? rng.Next(LowestPrice / 100, HighestPrice / 100 + 1) * 100;
            string label = level > 0 ? $"{row.Name.Trim()} +{level}" : row.Name.Trim();
            report.Add(RoundtableShops.Sell(context, shop, setName, label, ids[row.Name.Trim()] + level,
                RoundtableShops.WeaponEquipType, price));
        }
        return report;
    }
}
