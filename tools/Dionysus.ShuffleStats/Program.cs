// SPDX-License-Identifier: GPL-3.0-only
// Deals a patch set's special items for thousands of build seeds, the way a build does (nothing is built), and
// measures how often each check gets a Kindling Shard and O Mother, and how many Scadutree Fragments and Golden Seeds
// it gets on average.
//
// Use absolute paths:
//   Dionysus.ShuffleStats --resources <repo>\src\Dionysus.App\Resources --set ignite_2v2
//                         [--seeds 20000] [--start 1] [--spoiler <a seed's ignite_2v2_spoiler.txt>]
//                         [--shards 17] [--fragments 39] [--goldenseeds 0] [--out <report folder>]
//
// How many of each item a seed has comes from Matt's randomizer. --spoiler reads it from a real seed's spoiler (its
// "Taken out of the randomizer's lots and shops" line); --shards, --fragments and --goldenseeds override it. With
// neither: 17 shards (the HFaM2v2 template's messmershard:17), one Scadutree Fragment per check, no Golden Seeds.
using System.Globalization;
using System.Text.RegularExpressions;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Randomization;
using UniversalReplacementRandomizer;

try
{
    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i + 1 < args.Length; i += 2)
    {
        if (!args[i].StartsWith("--"))
        {
            throw new ArgumentException($"Expected an --option, got '{args[i]}'.");
        }
        options[args[i][2..]] = args[i + 1];
    }

    string setName = Required("set");
    string setDir = Path.Combine(Required("resources"), "PatchSets", setName);
    int seedCount = int.Parse(options.GetValueOrDefault("seeds", "20000"));
    int start = int.Parse(options.GetValueOrDefault("start", "1"));

    List<ShuffleCheck> checks = SpecialItemShuffle.LoadChecks(setDir);
    int n = checks.Count;

    // How many of each item a seed has
    var taken = new Dictionary<int, int>
    {
        [SpecialItemShuffle.KindlingShard] = 17,
        [SpecialItemShuffle.ScadutreeFragment] = n,
        [SpecialItemShuffle.GoldenSeed] = 0,
    };
    if (options.TryGetValue("spoiler", out string? spoiler))
    {
        string line = File.ReadLines(spoiler).FirstOrDefault(l => l.StartsWith("Taken out of"))
            ?? throw new InvalidDataException($"{spoiler} has no 'Taken out of...' line.");
        foreach (int item in SpecialItemShuffle.Items)
        {
            Match m = Regex.Match(line, Regex.Escape(SpecialItemShuffle.NameOf(item)) + @" x(\d+)");
            if (m.Success)
            {
                taken[item] = int.Parse(m.Groups[1].Value);
            }
        }
    }
    Override("shards", SpecialItemShuffle.KindlingShard);
    Override("fragments", SpecialItemShuffle.ScadutreeFragment);
    Override("goldenseeds", SpecialItemShuffle.GoldenSeed);
    int shards = taken[SpecialItemShuffle.KindlingShard];

    Console.WriteLine($"{setName}: {n} checks, {shards} shards, {taken[SpecialItemShuffle.ScadutreeFragment]} fragments, "
        + $"{taken[SpecialItemShuffle.GoldenSeed]} golden seeds; {seedCount} seeds...");

    // Each seed, with the random numbers a build on that seed would use
    var results = new SpecialItemDeal[seedCount];
    Parallel.For(0, seedCount, i =>
    {
        Random rng = new OptimizedReplacementRandomizer(BuildPipeline.SeedPrefix, start + i)
            .GetSeedManager().GetRandomByKey(SpecialItemShuffle.RngKey(setName));
        results[i] = SpecialItemShuffle.Deal(checks, taken, rng);
    });

    // Counts per check
    var shardCount = new int[n];
    var oMotherCount = new int[n];
    var fragmentSum = new long[n];
    var seedSum = new long[n];
    foreach (SpecialItemDeal deal in results)
    {
        oMotherCount[deal.OMother]++;
        for (int c = 0; c < n; c++)
        {
            shardCount[c] += deal.Counts[c][SpecialItemShuffle.KindlingShard];
            fragmentSum[c] += deal.Counts[c][SpecialItemShuffle.ScadutreeFragment];
            seedSum[c] += deal.Counts[c][SpecialItemShuffle.GoldenSeed];
        }
    }

    // What the rules should give: O Mother evenly among the checks that may hold it, then the shards evenly among the
    // shard checks other than O Mother's. So a check that may hold O Mother gets a shard a little less often.
    List<int> oMotherChecks = Enumerable.Range(0, n).Where(c => checks[c].OMother).ToList();
    var shardExpected = new double[n];
    var oMotherExpected = new double[n];
    foreach (int o in oMotherChecks)
    {
        oMotherExpected[o] = 1.0 / oMotherChecks.Count;
        int open = Enumerable.Range(0, n).Count(c => checks[c].Kindling && c != o);
        for (int c = 0; c < n; c++)
        {
            if (checks[c].Kindling && c != o)
            {
                shardExpected[c] += Math.Min(1.0, shards / (double)open) / oMotherChecks.Count;
            }
        }
    }

    // A share more than 4 standard errors from what the rules give is worth a look (by chance, about 1 in 16,000)
    double total = seedCount;
    bool Off(int count, double expected) =>
        Math.Abs(count / total - expected) > 4 * Math.Sqrt(Math.Max(expected * (1 - expected), 1e-12) / total);

    // Consecutive seeds should be unrelated: how many shard checks a seed shares with the one before it
    double shared = 0;
    for (int i = 1; i < seedCount; i++)
    {
        shared += Enumerable.Range(0, n).Count(c =>
            results[i].Counts[c][SpecialItemShuffle.KindlingShard] > 0 && results[i - 1].Counts[c][SpecialItemShuffle.KindlingShard] > 0);
    }
    double sharedExpected = shardExpected.Sum(p => p * p);

    var summary = new List<string>
    {
        $"Patch set: {setName}   Seeds: {seedCount} (from {start})   Build seed prefix: {BuildPipeline.SeedPrefix}",
        $"Checks: {n} ({checks.Count(c => c.Kindling)} may hold a shard, {oMotherChecks.Count} may hold O Mother)",
        $"Per seed: {shards} Kindling Shards, {taken[SpecialItemShuffle.ScadutreeFragment]} Scadutree Fragments, "
            + $"{taken[SpecialItemShuffle.GoldenSeed]} Golden Seeds",
        "",
        "Kindling Shard at a check:",
        $"  checks that can't hold O Mother: expected {ExpectedFor(false)}, seen {SeenRange(c => !checks[c].OMother && checks[c].Kindling)}",
        $"  checks that can hold O Mother:   expected {ExpectedFor(true)}, seen {SeenRange(c => checks[c].OMother && checks[c].Kindling)}",
        $"O Mother at a check that can hold it: expected {1.0 / oMotherChecks.Count:P2}, "
            + $"seen {oMotherChecks.Min(c => oMotherCount[c]) / total:P2} to {oMotherChecks.Max(c => oMotherCount[c]) / total:P2}",
        $"Shard checks shared with the previous seed: {shared / Math.Max(1, seedCount - 1):0.00} on average "
            + $"(about {sharedExpected:0.00} if seeds are unrelated)",
        "",
        "Shards per seed by region:",
    };
    foreach (var region in Enumerable.Range(0, n).GroupBy(c => checks[c].Region).OrderByDescending(g => g.Sum(c => shardCount[c])))
    {
        summary.Add($"  {region.Key}: {region.Sum(c => shardCount[c]) / total:0.00} ({region.Count()} checks)");
    }

    var flagged = Enumerable.Range(0, n)
        .Where(c => Off(shardCount[c], shardExpected[c]) || (checks[c].OMother && Off(oMotherCount[c], oMotherExpected[c])))
        .ToList();
    summary.Add("");
    summary.Add(flagged.Count == 0
        ? "Every check is within 4 standard errors of what the rules give."
        : "Further from the rules than chance explains (see checks.csv): "
            + string.Join(", ", flagged.Select(c => $"{checks[c].Id} {checks[c].Check}")));

    string outDir = options.GetValueOrDefault("out", Path.Combine(Environment.CurrentDirectory,
        $"shufflestats_{setName}_{DateTime.Now:yyyyMMdd_HHmmss}"));
    Directory.CreateDirectory(outDir);
    File.WriteAllLines(Path.Combine(outDir, "summary.txt"), summary);
    File.WriteAllLines(Path.Combine(outDir, "checks.csv"), Enumerable.Range(0, n).Select(c => string.Join(",",
            checks[c].Id, Q(checks[c].Check), Q(checks[c].Region), checks[c].OMother,
            F(shardExpected[c]), F(shardCount[c] / total), F(oMotherExpected[c]), F(oMotherCount[c] / total),
            F(fragmentSum[c] / total), F(seedSum[c] / total), flagged.Contains(c) ? "check" : ""))
        .Prepend("Id,Check,Region,CanHoldOMother,ShardExpected,ShardShare,OMotherExpected,OMotherShare,AvgFragments,AvgGoldenSeeds,Flag"));

    summary.ForEach(Console.WriteLine);
    Console.WriteLine($"\nReport written to {outDir}");
    return 0;

    string Required(string name) =>
        options.TryGetValue(name, out string? value) ? value : throw new ArgumentException($"--{name} is required.");

    void Override(string option, int item)
    {
        if (options.TryGetValue(option, out string? value))
        {
            taken[item] = int.Parse(value);
        }
    }

    string ExpectedFor(bool canHoldOMother)
    {
        double[] values = Enumerable.Range(0, n).Where(c => checks[c].OMother == canHoldOMother && checks[c].Kindling)
            .Select(c => shardExpected[c]).Distinct().ToArray();
        return values.Length == 0 ? "-" : string.Join(" / ", values.Select(v => v.ToString("P2")));
    }

    string SeenRange(Func<int, bool> which)
    {
        int[] picked = Enumerable.Range(0, n).Where(which).ToArray();
        return picked.Length == 0 ? "-" : $"{picked.Min(c => shardCount[c]) / total:P2} to {picked.Max(c => shardCount[c]) / total:P2}";
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ERROR {ex.Message}");
    return 1;
}

static string F(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);

static string Q(string text) => text.Contains(',') || text.Contains('"') ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
