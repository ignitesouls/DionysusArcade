// SPDX-License-Identifier: GPL-3.0-only
// Generates thousands of BAR seeds for one configuration (nothing is written but the report) and measures them:
// how often each boss lands in each arena, how often each boss is used, moods, seed scores, majors, and how much
// one seed resembles the next. Run it twice (say, BAR's engine and Dionysus's) and compare the summaries.
// When the configuration has "Randomize Regular Enemies to certain NPC fights" on, it also measures how often each
// regular enemy lands in each NPC fight (npc_fights.csv).
//
// "Seeds in a row" in the summary answers whether seeds numbered one after another, as in a batch, repeat each other more
// than chance: it compares them with the same seeds in random order. To look at a real batch, give the batch_....csv from its
// folder (--batch <file>) instead of --start and --seeds. Up to 200 seeds, repeats.csv lists every boss that an arena got more than once,
// with the seed numbers.
//
// Use absolute paths:
//   Dionysus.BarStats --resources <repo>\src\Dionysus.App\Resources
//                     --bar <repo>\dependencies\BossArenaRandomizer\BossArenaRandomizer
//                     --config Ignite_2v2 [--seeds 2000] [--start 1] [--batch <csv>] [--engine config|bar|dionysus]
//                     [--out <report folder>] [--set ScoreStrength=0 --set MajorInsertPercent=50 ...]
//
// --engine config uses whatever the configuration says. --set changes a Dionysus setting for this run only.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using BossArenaRandomizer.Core;
using Dionysus.Bar;
using Dionysus.Core.Rando;

try
{
    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    var overrides = new List<string>();
    for (int i = 0; i + 1 < args.Length; i += 2)
    {
        if (!args[i].StartsWith("--"))
        {
            throw new ArgumentException($"Expected an --option, got '{args[i]}'.");
        }
        if (args[i].Equals("--set", StringComparison.OrdinalIgnoreCase))
        {
            overrides.Add(args[i + 1]);
        }
        else
        {
            options[args[i][2..]] = args[i + 1];
        }
    }

    string configName = Required("config");
    int seedCount = int.Parse(options.GetValueOrDefault("seeds", "2000"));
    int start = int.Parse(options.GetValueOrDefault("start", "1"));
    int[]? batch = options.TryGetValue("batch", out string? batchCsv)
        ? File.ReadAllLines(batchCsv).Skip(1).Where(line => line.EndsWith(",ok")).Select(line => int.Parse(line.Split(',')[0])).Distinct().ToArray()
        : null;
    if (batch != null)
    {
        seedCount = batch.Length;
    }
    string engine = options.GetValueOrDefault("engine", "config").ToLowerInvariant();

    BarRunner.BarSetup setup = BarRunner.Load(Required("resources"), Required("bar"), configName);
    DionysusBarSettings settings = setup.Settings;
    foreach (string change in overrides)
    {
        Apply(settings, change);
    }
    List<BarMood> moods = setup.Moods;
    if (overrides.Any(o => o.TrimStart().StartsWith("Moods", StringComparison.OrdinalIgnoreCase)))
    {
        // Mood files are loaded with the configuration, so --set can only turn them off
        if (settings.Moods.Count > 0)
        {
            throw new ArgumentException("--set Moods= only turns moods off; list mood files in the configuration instead.");
        }
        moods = new List<BarMood>();
    }
    bool useBar = engine switch
    {
        "bar" => true,
        "dionysus" => false,
        "config" => !setup.UsesDionysusEngine,
        _ => throw new ArgumentException("--engine must be config, bar or dionysus."),
    };

    // NPC fights, from the same BAR data folder
    NpcFightEnemies? npcFights = setup.Config.RandomizeRegularEnemiesToNpcFights
        ? JsonSerializer.Deserialize<NpcFightEnemies>(File.ReadAllText(Path.Combine(Required("bar"), "Data", NpcFightEnemies.FileName)))
        : null;
    string[] fightIds = npcFights?.NpcFights.Keys.ToArray() ?? Array.Empty<string>();

    SelectedPairingGraph graph = DionysusBarGenerator.BuildGraph(setup.Arenas, setup.Bosses, setup.ArenaIds, setup.BossIds,
        setup.PairingPresetPath);
    int arenaCount = graph.ArenaIds.Length, bossCount = graph.BossIds.Length;
    Dictionary<string, BossInfo> bossById = setup.Bosses.Values.GroupBy(b => b.id).ToDictionary(g => g.Key, g => g.First());
    var majorIds = settings.MajorBosses.Count > 0
        ? settings.MajorBosses.ToHashSet()
        : graph.BossIds.Where(id => bossById[id].type == 2).ToHashSet();
    var arenaIndex = graph.ArenaIds.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
    var bossIndex = graph.BossIds.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);

    string label = useBar ? "BAR" : "Dionysus";
    Console.WriteLine($"{configName}: {arenaCount} arenas, {bossCount} bosses, {seedCount} seeds with {label}'s engine...");

    // Every seed is independent, so they run in parallel
    var seeds = new SeedResult[seedCount];
    var failures = new ConcurrentBag<string>();
    var clock = Stopwatch.StartNew();
    Parallel.For(0, seedCount, i =>
    {
        int seed = batch?[i] ?? start + i;
        var notes = new List<string>();
        try
        {
            List<AssignmentPair> pairs = DionysusBarGenerator.Assign(graph, setup.Arenas, setup.Bosses, seed, settings,
                setup.Limits, moods, notes, useBar);
            var bossAt = new int[arenaCount];
            foreach (AssignmentPair pair in pairs)
            {
                bossAt[arenaIndex[pair.ArenaId.Value]] = bossIndex[pair.BossId.Value];
            }
            // The same call a build makes; it has its own random numbers, so it never changes the bosses
            string[] npcEnemyAt = npcFights == null ? Array.Empty<string>()
                : npcFights.Place(seed).Select(p => p.BossId.Value).ToArray();
            seeds[i] = new SeedResult(seed, bossAt,
                Note(notes, "Mood: ") ?? "",
                double.TryParse(Note(notes, "Seed score: "), NumberStyles.Float, CultureInfo.InvariantCulture, out double s) ? s : double.NaN,
                npcEnemyAt);
        }
        catch (Exception ex)
        {
            failures.Add($"seed {seed}: {ex.Message}");
        }
    });
    clock.Stop();
    SeedResult[] done = seeds.Where(s => s != null).ToArray();
    if (done.Length == 0)
    {
        throw new InvalidOperationException($"Every seed failed. First error: {failures.FirstOrDefault()}");
    }

    // Counts
    var pairCounts = new int[arenaCount, bossCount];
    var bossUsed = new int[bossCount];
    foreach (SeedResult seed in done)
    {
        for (int a = 0; a < arenaCount; a++)
        {
            pairCounts[a, seed.BossAt[a]]++;
            bossUsed[seed.BossAt[a]]++;
        }
    }

    // Arena variety: the effective number of different bosses an arena gets (from the entropy of its counts),
    // as a share of the bosses it allows. 100% means every allowed boss comes up equally often.
    double varietySum = 0;
    for (int a = 0; a < arenaCount; a++)
    {
        double entropy = 0;
        for (int b = 0; b < bossCount; b++)
        {
            if (pairCounts[a, b] > 0)
            {
                double p = pairCounts[a, b] / (double)done.Length;
                entropy -= p * Math.Log(p);
            }
        }
        int allowed = graph.BossIndexesByArena[a].Length;
        varietySum += allowed <= 1 ? 1 : Math.Exp(entropy) / allowed;
    }

    SeedResult[] ordered = done.OrderBy(s => s.Seed).ToArray();

    // Two unrelated seeds have the same boss in an arena this often: the chance that two of its seeds, drawn at random, do
    double[] repeatChance = Enumerable.Range(0, arenaCount)
        .Select(a => SameByChance(Enumerable.Range(0, bossCount).Select(b => pairCounts[a, b]))).ToArray();
    double byChance = repeatChance.Sum();

    double[] usage = bossUsed.Select(u => u / (double)done.Length).OrderBy(u => u).ToArray();
    double Average(Func<SeedResult, double> f) => done.Average(f);

    var summary = new List<string>
    {
        $"Configuration: {configName}   Engine: {label}   Seeds: {done.Length} ({(batch != null ? "from the batch file" : $"from {start}")})   Time: {clock.Elapsed.TotalSeconds:0.0}s",
        $"Arenas: {arenaCount}   Bosses in the pool: {bossCount}   Majors in the pool: {majorIds.Count}",
        overrides.Count > 0 ? $"Overrides: {string.Join(", ", overrides)}" : "Overrides: none",
        "",
        $"Arena variety: {varietySum / arenaCount:P1} (100% = every allowed boss equally often in every arena)",
        $"Boss usage per seed: lowest {usage[0]:P1}, median {usage[usage.Length / 2]:P1}, highest {usage[^1]:P1}; never used: {bossUsed.Count(u => u == 0)}",
        $"Average per seed: majors {Average(s => s.BossAt.Count(b => majorIds.Contains(graph.BossIds[b]))):0.0}, "
            + $"DLC bosses {Average(s => s.BossAt.Count(b => bossById[graph.BossIds[b]].dlc)):0.0}, "
            + $"boss types {Average(s => s.BossAt.Select(b => bossById[graph.BossIds[b]].type).Distinct().Count()):0.0}",
    };
    if (!useBar)
    {
        summary.Add($"Seed score: average {done.Where(s => !double.IsNaN(s.Score)).DefaultIfEmpty().Average(s => s?.Score ?? 0):0.000}");
        summary.Add("Moods: " + string.Join(", ", done.GroupBy(s => s.Mood).OrderByDescending(g => g.Count())
            .Select(g => $"{(g.Key.Length > 0 ? g.Key : "none")} {g.Count() / (double)done.Length:P0}")));
    }
    foreach (BossLimit limit in setup.Limits)
    {
        int[] perSeed = done.Select(s => s.BossAt.Count(b => limit.BossIds.Contains(graph.BossIds[b]))).ToArray();
        summary.Add($"Limit '{limit.Name}': at most {limit.Max} per seed; average {perSeed.Average():0.00}, most {perSeed.Max()}");
    }
    summary.Add("");
    if (batch == null) summary.AddRange(SeedsInARow(ordered, fightIds.Select(id => npcFights!.NpcFights[id]).ToArray(), byChance));
    summary.Add("  Arenas that repeat a boss most, because few are legal there or the rules leave few free:");
    foreach (int a in Enumerable.Range(0, arenaCount).OrderByDescending(a => repeatChance[a]).Take(6))
    {
        summary.Add($"    {repeatChance[a],6:P1} of seed pairs  {graph.ArenaNames[a]} ({graph.BossIndexesByArena[a].Length} legal bosses)");
    }
    summary.Add("");
    summary.Add("Most frequent pairings:");
    var topPairs = from a in Enumerable.Range(0, arenaCount)
                   from b in Enumerable.Range(0, bossCount)
                   where pairCounts[a, b] > 0
                   orderby pairCounts[a, b] descending
                   select (a, b);
    foreach (var (a, b) in topPairs.Take(15))
    {
        summary.Add($"  {pairCounts[a, b] / (double)done.Length,6:P1}  {graph.BossNames[b]} in {graph.ArenaNames[a]}");
    }
    // NPC fights: every regular enemy should come up about equally often in every fight
    var npcRows = new List<string>();
    if (npcFights != null)
    {
        int enemyCount = npcFights.RegularEnemies.Count;
        double even = 1.0 / enemyCount;
        summary.Add("");
        summary.Add($"NPC fights: {fightIds.Length} fights, {enemyCount} regular enemies (even would be {even:P2} each)");
        for (int f = 0; f < fightIds.Length; f++)
        {
            Dictionary<string, int> placed = npcFights.RegularEnemies.Keys.ToDictionary(id => id, _ => 0);
            foreach (SeedResult seed in done)
            {
                placed[seed.NpcEnemyAt[f]]++;
            }
            double[] shares = placed.Values.Select(c => c / (double)done.Length).OrderBy(x => x).ToArray();
            summary.Add($"  {npcFights.NpcFights[fightIds[f]]}: lowest {shares[0]:P2}, median {shares[shares.Length / 2]:P2}, "
                + $"highest {shares[^1]:P2}; never placed: {placed.Values.Count(c => c == 0)}");
            npcRows.AddRange(placed.OrderByDescending(kv => kv.Value).Select(kv =>
                $"{Q(npcFights.NpcFights[fightIds[f]])},{Q(npcFights.RegularEnemies[kv.Key])},{kv.Key},{kv.Value},"
                + (kv.Value / (double)done.Length).ToString("0.0000", CultureInfo.InvariantCulture)));
        }
        summary.Add($"  With {done.Length} seeds, a share within about {2 * Math.Sqrt(even * (1 - even) / done.Length):P2} of even is normal");
    }

    if (!failures.IsEmpty)
    {
        summary.Add("");
        summary.Add($"Failed seeds: {failures.Count}, e.g. {failures.First()}");
    }

    // Report files
    string outDir = options.GetValueOrDefault("out", Path.Combine(Environment.CurrentDirectory,
        $"barstats_{configName}_{label}_{DateTime.Now:yyyyMMdd_HHmmss}"));
    Directory.CreateDirectory(outDir);
    File.WriteAllLines(Path.Combine(outDir, "summary.txt"), summary);
    File.WriteAllLines(Path.Combine(outDir, "seeds.csv"), done.OrderBy(s => s.Seed).Select(s =>
        $"{s.Seed},{Q(s.Mood)},{(double.IsNaN(s.Score) ? "" : s.Score.ToString("0.0000", CultureInfo.InvariantCulture))},"
        + $"{s.BossAt.Count(b => majorIds.Contains(graph.BossIds[b]))},{s.BossAt.Count(b => bossById[graph.BossIds[b]].dlc)}")
        .Prepend("Seed,Mood,Score,Majors,DlcBosses"));
    File.WriteAllLines(Path.Combine(outDir, "pairs.csv"), topPairs.Select(p =>
        $"{Q(graph.ArenaNames[p.a])},{Q(graph.BossNames[p.b])},{pairCounts[p.a, p.b]},"
        + (pairCounts[p.a, p.b] / (double)done.Length).ToString("0.0000", CultureInfo.InvariantCulture))
        .Prepend("Arena,Boss,Count,Share"));
    File.WriteAllLines(Path.Combine(outDir, "bosses.csv"), Enumerable.Range(0, bossCount)
        .OrderByDescending(b => bossUsed[b]).Select(b =>
            $"{Q(graph.BossNames[b])},{bossUsed[b]},{(bossUsed[b] / (double)done.Length).ToString("0.0000", CultureInfo.InvariantCulture)},"
            + $"{majorIds.Contains(graph.BossIds[b])},{bossById[graph.BossIds[b]].dlc},{bossById[graph.BossIds[b]].type}")
        .Prepend("Boss,Placed,PerSeed,Major,Dlc,Type"));
    // Every pair the rules allow, placed or not. For finding pairs to ban (BAR's Data/PairingRules/Banned pairs.json).
    File.WriteAllLines(Path.Combine(outDir, "legal_bosses.txt"), LegalBossList.Lines(graph));
    File.WriteAllLines(Path.Combine(outDir, "legal_bosses.csv"), LegalBossList.Csv(graph));
    if (npcRows.Count > 0)
    {
        File.WriteAllLines(Path.Combine(outDir, "npc_fights.csv"), npcRows.Prepend("Fight,Enemy,EnemyId,Count,Share"));
    }

    if (ordered.Length <= 200)
    {
        // Every boss that an arena got more than once, and the same for the NPC fights
        var placed = ordered.SelectMany(s => s.BossAt.Select((b, a) => (Place: graph.ArenaNames[a], Who: graph.BossNames[b], s.Seed))
            .Concat(s.NpcEnemyAt.Select((id, f) => (Place: npcFights!.NpcFights[fightIds[f]], Who: npcFights.RegularEnemies[id], s.Seed))));
        File.WriteAllLines(Path.Combine(outDir, "repeats.csv"), placed.GroupBy(p => (p.Place, p.Who)).Where(g => g.Count() > 1)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Place, StringComparer.Ordinal)
            .Select(g => $"{Q(g.Key.Place)},{Q(g.Key.Who)},{g.Count()},{string.Join(" ", g.Select(p => p.Seed))}")
            .Prepend("Arena,Boss,Times,Seeds"));
    }

    summary.ForEach(Console.WriteLine);
    Console.WriteLine($"\nReport written to {outDir}");
    return 0;

    string Required(string name) =>
        options.TryGetValue(name, out string? value) ? value : throw new ArgumentException($"--{name} is required.");
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ERROR {ex.Message}");
    return 1;
}

// The chance that two seeds, drawn at random, got the same thing. counts: how many seeds got each
static double SameByChance(IEnumerable<int> counts)
{
    double total = 0, same = 0;
    foreach (int count in counts)
    {
        total += count;
        same += count * (count - 1.0);
    }
    return total > 1 ? same / (total * (total - 1)) : 0;
}

// Whether seeds with neighboring numbers are more alike than chance makes them
static List<string> SeedsInARow(SeedResult[] ordered, string[] fights, double byChance)
{
    var lines = new List<string> { "Seeds in a row (as in a batch), compared with chance:" };
    Dictionary<int, SeedResult> bySeed = ordered.ToDictionary(s => s.Seed);
    List<(SeedResult First, SeedResult Second)> Apart(int distance) => ordered
        .Where(s => bySeed.ContainsKey(s.Seed + distance)).Select(s => (s, bySeed[s.Seed + distance])).ToList();

    // Boss arenas: how many have the same boss in two seeds
    var tooMany = new List<string>();
    var shares = new List<string>();
    foreach (int distance in new[] { 1, 2, 3, 5, 10 })
    {
        var pairs = Apart(distance);
        if (pairs.Count == 0)
        {
            continue;
        }
        double same = pairs.Average(p => p.First.BossAt.Zip(p.Second.BossAt).Count(x => x.First == x.Second));
        shares.Add($"{same:0.00} ({distance} apart)");
        if (same > byChance + 3 * Math.Sqrt(byChance / pairs.Count))
        {
            tooMany.Add($"{distance} apart");
        }
    }
    lines.Add($"  Arenas with the same boss in two seeds: {string.Join(", ", shares)}; by chance {byChance:0.00}");
    lines.Add(tooMany.Count == 0
        ? "  -> No more than chance. The seed numbers don't make bosses repeat."
        : $"  -> MORE THAN CHANCE for seeds {string.Join(", ", tooMany)}. The seed numbers make bosses repeat.");

    // NPC fights: one enemy each, so look for the distance where a fight repeats most
    for (int f = 0; f < fights.Length; f++)
    {
        double chance = SameByChance(ordered.GroupBy(s => s.NpcEnemyAt[f]).Select(g => g.Count()));
        var worst = Enumerable.Range(1, 12).Select(Apart).Select((pairs, i) => (Distance: i + 1, pairs.Count,
                Same: pairs.Count == 0 ? 0 : pairs.Count(p => p.First.NpcEnemyAt[f] == p.Second.NpcEnemyAt[f]) / (double)pairs.Count))
            .OrderByDescending(x => x.Same).First();
        bool related = worst.Same > chance + 4 * Math.Sqrt(chance / Math.Max(1, worst.Count)); // the worst of 12, so 4 and not 3
        lines.Add($"  NPC fight {fights[f]}: at most {worst.Same:P1} the same ({worst.Distance} apart); by chance {chance:P1}"
            + (related ? "  -> MORE THAN CHANCE" : ""));
    }

    // What a batch looks like: how often an arena gets a boss it already had in the same batch
    SeedResult[] mixed = ordered.ToArray();
    new Random(1).Shuffle(mixed);
    foreach (int size in new[] { 5, 10, 20, 50 }.Where(size => size <= ordered.Length))
    {
        lines.Add($"  A batch of {size}: {Repeats(ordered, size):0.0} times an arena gets a boss it had before; "
            + $"the same seeds in random order: {Repeats(mixed, size):0.0}");
    }
    double shared = Apart(1).Select(p => p.First.BossAt.Intersect(p.Second.BossAt).Count()).DefaultIfEmpty().Average();
    lines.Add($"  Bosses that two seeds have in common, wherever they are: {shared:0.0} of {ordered[0].BossAt.Length}");
    return lines;

    static double Repeats(SeedResult[] seeds, int size) => seeds.Chunk(size).Where(batch => batch.Length == size)
        .Average(batch => Enumerable.Range(0, batch[0].BossAt.Length)
            .Sum(a => size - batch.Select(s => s.BossAt[a]).Distinct().Count()));
}

static string? Note(List<string> notes, string prefix) =>
    notes.FirstOrDefault(n => n.StartsWith(prefix))?[prefix.Length..];

static string Q(string text) => text.Contains(',') || text.Contains('"') ? $"\"{text.Replace("\"", "\"\"")}\"" : text;

// --set Name=Value on a Dionysus BAR setting
static void Apply(DionysusBarSettings settings, string change)
{
    string[] parts = change.Split('=', 2);
    PropertyInfo property = typeof(DionysusBarSettings).GetProperty(parts[0].Trim(),
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
        ?? throw new ArgumentException($"--set: there's no setting called '{parts[0]}'.");
    string value = parts.Length > 1 ? parts[1].Trim() : "";
    object converted = property.PropertyType == typeof(List<string>)
        ? value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
        : Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture);
    property.SetValue(settings, converted);
}

sealed record SeedResult(int Seed, int[] BossAt, string Mood, double Score, string[] NpcEnemyAt);
