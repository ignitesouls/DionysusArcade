// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Data;
using Dionysus.Core.Options;
using Dionysus.Core.Rando;
using SoulsFormats;
using System.Globalization;

namespace Dionysus.Core.Randomization;

// One row of a patch set's shuffle_checks.csv. Scaling is the check's [n] value; key-item checks leave it empty.
// What the shuffle did: its report lines, and the flags of the checks holding a Kindling Shard and O Mother
// (for the overlay's seed_data.bin)
public sealed record SpecialItemResult(List<string> Report, List<uint> ShardCheckFlags, uint OMotherCheckFlag);

// Where the shuffle put things: per check (in shuffle_checks.csv order), how many of each item; and O Mother's check
public sealed record SpecialItemDeal(List<Dictionary<int, int>> Counts, int OMother);

public sealed record ShuffleCheck(string Id, string Check, string Region, uint Flag, int? Scaling,
    bool KeyItem, bool OMother, bool Kindling, string? Note);

// The race's special items. Every Ymir's Bell Bearing, O Mother, Kindling Shard, Scadutree Fragment and Golden Seed is
// taken out of the randomizer's lots (the slot is left empty) and shops (the row is hidden), then dealt to the checks.
// Ymir's Bell Bearing is only taken out: the patch set's start event opens Ymir's wares at the Twin Maiden Husks.
//   a. one O Mother, at a check that may hold it
//   b. Kindling Shards: at most one per check, never at the O Mother check
//   c. Scadutree Fragments: one at every check, the rest leaning toward key items and early checks, at most 3 per check
//   d. Golden Seeds: leaning toward key items and early checks, at most 3 per check
// A check that is itself a pickup (Well-Depths Key, O Mother, Imbued Sword Key, Ymir's necklace gift) gets its items
// in the slots that were emptied there, so the pickup is never empty and they arrive with it.
// Everything else becomes a new lot chain per check. Event 11107970 (in the patch set's common.emevd) awards it once,
// two seconds after the check's own flag is set. This class adds one $InitializeEvent line per check for it.
public static class SpecialItemShuffle
{
    public const string ChecksFile = "shuffle_checks.csv";
    public const uint AwardEventId = 11107970;

    public const int YmirsBellBearing = 2008901;    // taken out, never dealt
    public const int OMother = 2009004;
    public const int KindlingShard = 2008021;       // Matt's shards reuse Messmer's Kindling's ID
    public const int ScadutreeFragment = 2010000;
    public const int GoldenSeed = 10010;

    private const int GoodsCategory = 1;            // ItemLotParam lotItemCategory for goods
    private const int GoodsEquipType = 3;           // ShopLineupParam equipType for goods

    private const int FirstLotId = 2100000000;      // above every existing lot, so the param stays in ID order
    private const int LotIdStep = 10;               // each check's chain has room to itself, so chains never touch
    private const uint FirstLotFlag = 1056458000;
    private const uint NeverSetFlag = 1056458999;   // a shop row released by this flag never shows

    private const int KeyItemScaling = 20;          // key-item checks count as the earliest checks
    private const int MaxFragments = 3;
    private const int MaxSeeds = 3;

    public const uint OMotherEventId = 11107973;        // in the patch set's common.emevd
    private const uint FirstOMotherLocationFlag = 1056458100;

    // Also the order each check's chain lists them in
    public static readonly int[] Items = { YmirsBellBearing, OMother, KindlingShard, ScadutreeFragment, GoldenSeed };

    // The random numbers the build deals with, for a set and a build seed's random numbers
    public static string RngKey(string setName) => setName + "_special_items";

    public static string NameOf(int item) => item switch
    {
        YmirsBellBearing => "Ymir's Bell Bearing",
        OMother => "O Mother",
        KindlingShard => "Kindling Shard",
        ScadutreeFragment => "Scadutree Fragment",
        _ => "Golden Seed",
    };

    // A patch set's checks. A check with no Scaling and no KeyItem fails here, whatever the seed.
    public static List<ShuffleCheck> LoadChecks(string setDir)
    {
        List<ShuffleCheck> checks = CsvReaderUtils.Read<ShuffleCheck>(Path.Combine(setDir, ChecksFile));
        foreach (ShuffleCheck check in checks)
        {
            _ = Weight(check);
        }
        return checks;
    }

    public static SpecialItemResult Apply(BuildContext context, string setDir, string setName)
    {
        List<ShuffleCheck> checks = LoadChecks(setDir);
        RequireAwardEvent(setDir);



        // 1. Take the special items out of the randomizer's lots and shops, counting them
        var taken = Items.ToDictionary(item => item, item => 0);
        Param map = context.Params.ItemLotMap;
        List<(Param.Row Row, int Slot)> emptied = RemoveFromLots(map, taken);
        if (emptied.Count == 0)
        {
            throw new InvalidDataException(
                "The map item lots hold none of the special items. Is this build using a randomizer seed?");
        }
        Param.Row template = emptied[0].Row;
        RemoveFromLots(context.Params.ItemLotEnemy, taken);
        RemoveFromShops(context.Params.ShopLineup, taken);

        // 2. Deal them out
        SpecialItemDeal deal = Deal(checks, taken, context.Rng(RngKey(setName)));
        List<Dictionary<int, int>> counts = deal.Counts;
        int oMother = deal.OMother;
        List<int> all = Enumerable.Range(0, checks.Count).ToList();

        // 3. One lot chain and one event line per check
        int highest = map.Rows.Max(r => r.ID);
        if (highest >= FirstLotId)
        {
            throw new InvalidDataException($"Item lot {highest} is in the range kept for the shuffle ({FirstLotId} and up).");
        }
        EMEVD.Event zero = context.Files.CommonEvents.Events.Find(e => e.ID == 0)
            ?? throw new InvalidDataException("common.emevd.dcx has no event 0.");

        Param.Column lotFlagColumn = Column(map, "getItemFlagId");
        var placements = new List<string>();
        for (int i = 0; i < checks.Count; i++)
        {
            List<int> items = Items.Where(item => counts[i][item] > 0).ToList();
            if (items.Count == 0)
            {
                continue;
            }
            placements.Add($"{checks[i].Id} {checks[i].Check} ({checks[i].Region}): "
                + string.Join(", ", items.Select(item => $"{NameOf(item)} x{counts[i][item]}")));

            // A pickup check refills the slots emptied in its own lot first
            List<(Param.Row Row, int Slot)> pickup = emptied
                .Where(e => Convert.ToUInt32(lotFlagColumn.GetValue(e.Row)) == checks[i].Flag)
                .OrderBy(e => e.Row.ID).ThenBy(e => e.Slot).ToList();
            int filled = Math.Min(pickup.Count, items.Count);
            for (int k = 0; k < filled; k++)
            {
                SetSlot(map, pickup[k].Row, pickup[k].Slot, items[k], counts[i][items[k]]);
            }
            List<int> rest = items.Skip(filled).ToList();
            if (rest.Count == 0)
            {
                continue;
            }

            int lotId = FirstLotId + i * LotIdStep;
            uint lotFlag = FirstLotFlag + (uint)i;
            for (int k = 0; k < rest.Count; k++)
            {
                AddLot(map, template, lotId + k, lotFlag, rest[k], counts[i][rest[k]],
                    $"[{setName}] {checks[i].Id} {checks[i].Check}: {NameOf(rest[k])}");
            }

            // $InitializeEvent(slot, 11107970, checkFlag, lotId, lotFlag)
            zero.Instructions.Add(new EMEVD.Instruction(2000, 0,
                new object[] { i, AwardEventId, checks[i].Flag, lotId, lotFlag }));
        }

        // For the overlay: 1056458100 + the check's row marks where O Mother is; event 11107973 sets 1056458991 once it drops
        zero.Instructions.Add(new EMEVD.Instruction(2000, 0,
            new object[] { 0, OMotherEventId, FirstOMotherLocationFlag + (uint)oMother, checks[oMother].Flag }));

        string summary = string.Join(", ", Items.Select(item => $"{NameOf(item)} x{taken[item]}"));
        var spoiler = new List<string>
        {
            $"{setName} special items, build seed {context.Randomizer.GetBaseSeed()}",
            $"Taken out of the randomizer's lots and shops: {summary}",
            "",
        };
        spoiler.AddRange(placements);
        string? spoilerPath = WriteSpoiler(context, setName, spoiler);

        var report = new List<string>
        {
            $"Took {summary}",
            $"Dealt them to {placements.Count} checks",
            spoilerPath != null ? $"Spoiler: {spoilerPath}" : "Spoiler not saved: this build isn't on a randomizer seed",
        };
        List<uint> shardFlags = all.Where(i => counts[i][KindlingShard] > 0).Select(i => checks[i].Flag).ToList();
        return new SpecialItemResult(report, shardFlags, checks[oMother].Flag);
    }

    // Step 2 on its own, so the stats tool can run it for thousands of seeds. taken: how many of each item the seed
    // had. The order the random numbers are drawn in decides every seed's result, so keep it as it is.
    public static SpecialItemDeal Deal(IReadOnlyList<ShuffleCheck> checks, IReadOnlyDictionary<int, int> taken, Random rng)
    {
        List<Dictionary<int, int>> counts = checks.Select(check => Items.ToDictionary(item => item, item => 0)).ToList();
        List<int> all = Enumerable.Range(0, checks.Count).ToList();
        int Taken(int item) => taken.TryGetValue(item, out int n) ? n : 0;

        // a. O Mother: exactly one, however many copies the seed had
        List<int> oMotherChecks = all.Where(i => checks[i].OMother).ToList();
        if (oMotherChecks.Count == 0)
        {
            throw new InvalidDataException($"No check in {ChecksFile} may hold O Mother.");
        }
        int oMother = oMotherChecks[rng.Next(oMotherChecks.Count)];
        counts[oMother][OMother] = 1;

        // b. Kindling Shards: at most one per check, never at the O Mother check
        List<int> shardChecks = all.Where(i => checks[i].Kindling && i != oMother).ToList();
        if (Taken(KindlingShard) > shardChecks.Count)
        {
            throw new InvalidDataException(
                $"The seed has {Taken(KindlingShard)} Kindling Shards, but only {shardChecks.Count} checks can hold one.");
        }
        foreach (int i in RandomPick.From(shardChecks, Taken(KindlingShard), rng))
        {
            counts[i][KindlingShard] = 1;
        }

        // c. Scadutree Fragments: one at every check, the rest by weight
        if (Taken(ScadutreeFragment) < checks.Count)
        {
            throw new InvalidDataException(
                $"The seed has {Taken(ScadutreeFragment)} Scadutree Fragments, but every one of the {checks.Count} checks needs one.");
        }
        foreach (int i in all)
        {
            counts[i][ScadutreeFragment] = 1;
        }
        DealByWeight(ScadutreeFragment, Taken(ScadutreeFragment) - checks.Count, MaxFragments);

        // d. Golden Seeds, by weight
        DealByWeight(GoldenSeed, Taken(GoldenSeed), MaxSeeds);

        return new SpecialItemDeal(counts, oMother);

        // Adds `count` of an item one at a time, each to a check picked by weight among those with fewer than `max`
        void DealByWeight(int item, int count, int max)
        {
            for (int n = 0; n < count; n++)
            {
                List<int> open = all.Where(i => counts[i][item] < max).ToList();
                if (open.Count == 0)
                {
                    throw new InvalidDataException($"No room for another {NameOf(item)}: every check has {max}.");
                }

                int roll = rng.Next(open.Sum(i => Weight(checks[i])));
                foreach (int i in open)
                {
                    roll -= Weight(checks[i]);
                    if (roll < 0)
                    {
                        counts[i][item]++;
                        break;
                    }
                }
            }
        }
    }

    // Earlier checks weigh more: scaling 21 weighs 14, 28 weighs 7, 34 weighs 1. Key-item checks weigh 15.
    private static int Weight(ShuffleCheck check) =>
        Math.Max(1, 35 - (check.KeyItem
            ? KeyItemScaling
            : check.Scaling ?? throw new InvalidDataException(
                $"{ChecksFile}: {check.Id} {check.Check} needs a Scaling value, or KeyItem set to true.")));

    // Empties every slot holding a special item and counts it. The slot's base point stays, so in an
    // enemy lot the item's drop chance becomes a chance of nothing. Returns the slots it emptied.
    private static List<(Param.Row Row, int Slot)> RemoveFromLots(Param lots, Dictionary<int, int> taken)
    {
        var emptied = new List<(Param.Row Row, int Slot)>();
        for (int slot = 1; slot <= 8; slot++)
        {
            Param.Column id = Column(lots, $"lotItemId0{slot}");
            Param.Column category = Column(lots, $"lotItemCategory0{slot}");
            Param.Column num = Column(lots, $"lotItemNum0{slot}");
            foreach (Param.Row row in lots.Rows)
            {
                int item = Convert.ToInt32(id.GetValue(row));
                if (Convert.ToInt32(category.GetValue(row)) != GoodsCategory || !taken.ContainsKey(item))
                {
                    continue;
                }

                taken[item] += Math.Max(1, Convert.ToInt32(num.GetValue(row)));
                Set(id, row, 0);
                Set(category, row, 0);
                Set(num, row, 0);
                emptied.Add((row, slot));
            }
        }
        return emptied;
    }

    // Same for shops: the row is hidden behind a flag that's never set. A row that sells without limit counts as one.
    private static void RemoveFromShops(Param shops, Dictionary<int, int> taken)
    {
        Param.Column id = Column(shops, "equipId");
        Param.Column type = Column(shops, "equipType");
        Param.Column quantity = Column(shops, "sellQuantity");
        Param.Column release = Column(shops, "eventFlag_forRelease");
        foreach (Param.Row row in shops.Rows)
        {
            int item = Convert.ToInt32(id.GetValue(row));
            if (Convert.ToInt32(type.GetValue(row)) != GoodsEquipType || !taken.ContainsKey(item))
            {
                continue;
            }

            taken[item] += Math.Max(1, Convert.ToInt32(quantity.GetValue(row)));
            Set(release, row, NeverSetFlag);
        }
    }

    // Puts an item back into a slot RemoveFromLots emptied
    private static void SetSlot(Param map, Param.Row row, int slot, int item, int count)
    {
        Set(Column(map, $"lotItemId0{slot}"), row, item);
        Set(Column(map, $"lotItemCategory0{slot}"), row, GoodsCategory);
        Set(Column(map, $"lotItemNum0{slot}"), row, count);
    }

    // A one-item lot row, copied from one of the randomizer's rows so every other field is a known-good value
    private static void AddLot(Param map, Param.Row template, int id, uint flag, int item, int count, string name)
    {
        var row = new Param.Row(template) { ID = id, Name = name };
        for (int slot = 1; slot <= 8; slot++)
        {
            bool used = slot == 1;
            Set(Column(map, $"lotItemId0{slot}"), row, used ? item : 0);
            Set(Column(map, $"lotItemCategory0{slot}"), row, used ? GoodsCategory : 0);
            Set(Column(map, $"lotItemNum0{slot}"), row, used ? count : 0);
            Set(Column(map, $"lotItemBasePoint0{slot}"), row, used ? 1000 : 0);
            Set(Column(map, $"getItemFlagId0{slot}"), row, 0);
        }
        Set(Column(map, "getItemFlagId"), row, flag);
        map.AddRow(row);


    }

    // The patch set's own common.emevd must define the award event, or the lines added here would start nothing
    private static void RequireAwardEvent(string setDir)
    {
        string donor = Path.Combine(setDir, "event", "common.emevd.dcx");
        if (!File.Exists(donor) || !EMEVD.Read(File.ReadAllBytes(donor)).Events.Any(e => e.ID == AwardEventId))
        {
            throw new InvalidDataException(
                $"Event {AwardEventId} isn't in {donor}. It awards each check's special items: add it in DarkScript3 first.");
        }
    }

    // Next to the seed's own spoiler log, never in the package
    private static string? WriteSpoiler(BuildContext context, string setName, List<string> lines)
    {
        OptionSet o = context.Options;
        if (!o.GetBool("rando_seed.enabled") && !o.GetBool("rando_seed.generate"))
        {
            return null;
        }

        string seedName = o.GetChoice("rando_seed.name");
        string seedDir = Path.Combine(RandomizerSeeds.Folder, seedName);
        if (string.IsNullOrWhiteSpace(seedName) || !Directory.Exists(seedDir))
        {
            return null;
        }

        string dir = Path.Combine(seedDir, "dionysus");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, setName + "_spoiler.txt");
        File.WriteAllLines(path, lines);
        return path;
    }

    private static Param.Column Column(Param param, string field) =>
        param.Columns.FirstOrDefault(c => c.Def.InternalName == field)
        ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");

    // Param cells only take their exact type (a byte for u8 and so on), so convert first
    private static void Set(Param.Column column, Param.Row row, object value) =>
        column.SetValue(row, Convert.ChangeType(value, column.ValueType, CultureInfo.InvariantCulture));
}