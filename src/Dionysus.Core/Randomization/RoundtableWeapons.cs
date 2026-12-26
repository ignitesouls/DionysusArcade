// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;

namespace Dionysus.Core.Randomization;

// One row of a patch set's roundtable_items.csv: rows From to To of "shop" (ShopLineupParam) or "lot"
// (ItemLotParam_map) that a player can get to in Roundtable Hold. Note says whose they are.
public sealed record RoundtableItemRow(string Param, int From, int To, string Note);

// The options file keeps some weapons in the base game, so they never turn up in a DLC race. To the randomizer,
// Roundtable Hold is base game too, so they can still be sold or found there. This swaps each of those for a random
// weapon from the starting classes' pool (starting_weapons.csv), at the same upgrade level. A custom weapon counts as the
// weapon it's made from.
public static class RoundtableWeapons
{
    public const string ListFile = "roundtable_items.csv";

    public static List<string> Apply(BuildContext context, string setDir, string setName)
    {
        List<RoundtableItemRow> places = CsvReaderUtils.Read<RoundtableItemRow>(Path.Combine(setDir, ListFile));
        Param weapons = context.Params.EquipWeapon;
        Param customs = context.Params.EquipCustomWeapon;
        WeaponSwapLists lists = WeaponSwapLists.Load(setDir, weapons);

        // Dealt from a shuffled deck, so no replacement comes up twice
        Random rng = context.Rng(setName + "_roundtable_weapons");
        List<int> deck = lists.Pool.Where(id => !lists.BaseOnly.Contains(id)).ToList();
        for (int i = deck.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }

        var report = new List<string>();
        foreach (RoundtableItemRow place in places)
        {
            bool shop = place.Param.Equals("shop", StringComparison.OrdinalIgnoreCase);
            if (!shop && !place.Param.Equals("lot", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"{ListFile}: Param is '{place.Param}'; write shop or lot.");
            }

            Param param = shop ? context.Params.ShopLineup : context.Params.ItemLotMap;
            foreach (Param.Row row in param.Rows.Where(r => r.ID >= place.From && r.ID <= place.To).ToList())
            {
                foreach (CustomWeapons.Slot slot in shop ? new[] { CustomWeapons.Shop } : CustomWeapons.ItemLot)
                {
                    Swap(param, row, slot, place);
                }
            }
        }

        if (report.Count == 0)
        {
            report.Add("No base-game-only weapon was in Roundtable Hold");
        }
        return report;

        void Swap(Param param, Param.Row row, CustomWeapons.Slot slot, RoundtableItemRow place)
        {
            if (CustomWeapons.WeaponIn(param, row, slot, customs) is not { } weapon)
            {
                return;
            }
            int baseId = weapon / 10000 * 10000;
            if (!(lists.Replace.Contains(baseId) || lists.BaseOnly.Contains(baseId)))
            {
                return;
            }

            int pick = deck[report.Count % deck.Count];
            CustomWeapons.PutWeapon(param, row, slot, WeaponSwapLists.AtLevelOf(weapons, weapon, pick));
            report.Add($"{place.Note} ({place.Param} {row.ID}): {lists.Name(baseId)} -> {lists.Name(pick)}");
        }
    }
}
