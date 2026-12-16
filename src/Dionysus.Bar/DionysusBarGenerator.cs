// SPDX-License-Identifier: GPL-3.0-only
using BossArenaRandomizer.Core;
using BossArenaRandomizer.Services;

namespace Dionysus.Bar;

// Makes BAR seeds with Dionysus's algorithm. BAR's own pieces still check the pairing preset and write the file,
// so the output is the same format Matt's randomizer already reads.
public static class DionysusBarGenerator
{
    // One options file
    public static string Generate(
        Dictionary<string, ArenaInfo> arenas, Dictionary<string, BossInfo> bosses,
        List<string> arenaIds, List<string> bossIds,
        string pairingPresetPath, string templatePath, string outputPath, int seed,
        bool clearArenas, string clearArenaReplacementId,
        DionysusBarSettings settings, IReadOnlyList<BarMood> moods, List<string> notes)
    {
        SelectedPairingGraph graph = BuildGraph(arenas, bosses, arenaIds, bossIds, pairingPresetPath);
        List<AssignmentPair> pairs = Assign(graph, arenas, bosses, seed, settings, moods, notes, useBarEngine: false);
        pairs.AddRange(PlaceEnemies(settings, seed, pairs, clearArenas, notes));
        new RandomizeOptionsAssignmentWriter().Write(pairs, outputPath, templatePath, seed, clearArenas, clearArenaReplacementId);
        return outputPath;
    }

    // Which bosses each arena allows, after checking the pairing preset. Build once, then Assign many seeds.
    public static SelectedPairingGraph BuildGraph(
        Dictionary<string, ArenaInfo> arenas, Dictionary<string, BossInfo> bosses,
        List<string> arenaIds, List<string> bossIds, string pairingPresetPath)
    {
        PairingPresetValidator validator = new PairingPresetFileLoader().Load(pairingPresetPath);
        var cache = IndexedPairingCache.Build(arenas, bosses, validator);
        var graph = SelectedPairingGraph.Build(cache, arenaIds, bossIds);
        PairingValidationResult validation = validator.ValidatePreset(cache, graph, arenaIds, bossIds);
        if (!validation.IsValid)
        {
            string errors = string.Join(" ", validation.Issues
                .Where(i => i.Severity.Equals("Error", StringComparison.OrdinalIgnoreCase)).Take(3).Select(i => i.Message));
            throw new InvalidOperationException($"The BAR pairing preset check failed: {errors}");
        }
        return graph;
    }

    // The configuration's enemy placements, as more "target: source" lines in the options file's Enemies block.
    // They use their own random numbers, so adding or changing them never changes which boss goes where.
    public static List<AssignmentPair> PlaceEnemies(DionysusBarSettings settings, int seed,
        IReadOnlyCollection<AssignmentPair> bosses, bool clearArenas, List<string> notes)
    {
        var placed = new List<AssignmentPair>();
        if (settings.EnemyPlacements.Count == 0)
        {
            return placed;
        }

        var rng = new Random(unchecked(seed * 31 + 17));
        var taken = bosses.Select(p => p.ArenaId.Value).ToHashSet();
        if (clearArenas)
        {
            taken.UnionWith(ClearArenaIds.Load());
        }

        foreach (EnemyPlacement group in settings.EnemyPlacements)
        {
            if (group.Pool.Count == 0 || (group.Unique && group.Pool.Count < group.Targets.Count))
            {
                throw new InvalidDataException(
                    $"Enemy placement '{group.Name}' needs {(group.Unique ? "at least as many enemies as targets" : "an enemy pool")}.");
            }

            var pool = group.Pool.ToList();
            foreach (string target in group.Targets)
            {
                if (!taken.Add(target))
                {
                    throw new InvalidDataException($"Enemy placement '{group.Name}': {target} is already replaced by something else.");
                }
                int pick = rng.Next(pool.Count);
                string source = pool[pick];
                if (group.Unique)
                {
                    pool.RemoveAt(pick);
                }
                placed.Add(new AssignmentPair
                {
                    ArenaId = new ArenaId(target),
                    ArenaName = group.Name,
                    ArenaRegion = 0,
                    BossId = new BossId(source),
                    BossName = source,
                });
            }
            notes.Add($"Enemy placements ({group.Name}): {group.Targets.Count}");
        }
        return placed;
    }

    // One seed's boss for every arena. useBarEngine runs BAR's own algorithm instead, for comparing the two.
    public static List<AssignmentPair> Assign(
        SelectedPairingGraph graph, Dictionary<string, ArenaInfo> arenas, Dictionary<string, BossInfo> bosses,
        int seed, DionysusBarSettings settings, IReadOnlyList<BarMood> moods, List<string> notes, bool useBarEngine)
    {
        var rng = new Random(seed);
        if (!useBarEngine && graph.ArenaIds.Length <= graph.BossIds.Length)
        {
            return DionysusAssigner.Assign(graph, arenas, bosses, settings, moods, rng, notes);
        }

        // BAR's own placement; also used when there are more arenas than bosses, since that needs repeats
        if (!ArenaBossAssigner.TryAssign(graph, 1500, rng, out ArenaBossAssigner.AssignResult? result) || result == null)
        {
            throw new InvalidOperationException("The Boss Arena Randomizer couldn't place the bosses.");
        }
        if (!useBarEngine)
        {
            notes.Add("More arenas than bosses, so BAR's own placement (with repeats) was used");
        }
        return result.AssignmentPairs.ToList();
    }
}