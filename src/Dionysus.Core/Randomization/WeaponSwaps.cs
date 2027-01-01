// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Modules;

namespace Dionysus.Core.Randomization;

// The weapons a seed swaps in for the ones that are kept out of a race: StartingWeapons takes them for the starting
// classes, then RoundtableWeapons for Roundtable Hold. In Ignite 2v2, classes and shops get the buffed weapons.
// Classes and shops never have the same buffed weapon twice because of a swap. Each one is given out once, and not at all
// if the randomizer already put it in a class or any shop, or if one of the seed's featured classes has it. Should there
// be none left, weapons from the "pool" list take over.
// The options file puts every buffed weapon in the DLC, so a swapped-in one is out there too. WeaponCopies takes care of that.
public sealed class WeaponSwaps
{
    private readonly List<int> _buffed;
    private readonly Queue<int> _others;

    public WeaponSwapLists Lists { get; }

    private WeaponSwaps(WeaponSwapLists lists, List<int> buffed, Queue<int> others)
    {
        Lists = lists;
        _buffed = buffed;
        _others = others;
    }

    public static WeaponSwaps Load(BuildContext context, string setDir, string setName)
    {
        WeaponSwapLists lists = WeaponSwapLists.Load(setDir, context.Params.EquipWeapon);
        HashSet<int> taken = InClasses(context)
            .Concat(InShops(context).Where(id => !lists.BaseOnly.Contains(id))) // those are swapped for others
            .Concat(FeaturedClassesModule.PickedWeapons(context)).ToHashSet();

        Random rng = context.Rng(setName + "_weapon_swaps");
        List<int> buffed = WeaponSwapLists.Shuffled(lists.ClassPool.Where(id => !taken.Contains(id)), rng);
        List<int> others = lists.Pool.Where(id => !lists.BaseOnly.Contains(id)).ToList();
        if (others.Except(lists.ClassPool).Any())
        {
            others = others.Except(lists.ClassPool).ToList();
        }
        return new WeaponSwaps(lists, buffed, new Queue<int>(WeaponSwapLists.Shuffled(others, rng)));
    }

    // For a starting class: any buffed weapon, also the ones that only classes get ("base only")
    public int ForClass() => Buffed(_ => true);

    // For a shop in Roundtable Hold
    public int ForShop() => Buffed(id => !Lists.BaseOnly.Contains(id));

    // For what lies around or is given to the player in Roundtable Hold. None comes up twice until all have
    public int ForAnythingElse()
    {
        int pick = _others.Dequeue();
        _others.Enqueue(pick);
        return pick;
    }

    private int Buffed(Predicate<int> allowed)
    {
        int index = _buffed.FindIndex(allowed);
        if (index < 0)
        {
            return ForAnythingElse();
        }
        int pick = _buffed[index];
        _buffed.RemoveAt(index);
        return pick;
    }

    internal static IEnumerable<int> InClasses(BuildContext context) =>
        context.Params.CharaInit.Rows.Where(row => StartingWeapons.IsStartingClass(row.ID))
            .SelectMany(row => CustomWeapons.StartingClass
                .Select(slot => CustomWeapons.WeaponIn(context.Params.CharaInit, row, slot, context.Params.EquipCustomWeapon)))
            .OfType<int>().Select(BaseId);

    private static IEnumerable<int> InShops(BuildContext context) =>
        context.Params.ShopLineup.Rows
            .Select(row => CustomWeapons.WeaponIn(context.Params.ShopLineup, row, CustomWeapons.Shop, context.Params.EquipCustomWeapon))
            .OfType<int>().Select(BaseId);

    internal static int BaseId(int weapon) => weapon / 10000 * 10000;
}
