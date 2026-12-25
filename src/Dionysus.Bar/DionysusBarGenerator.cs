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
        bool npcFights, DionysusBarSettings settings, IReadOnlyList<BossLimit> limits, IReadOnlyList<BarMood> moods,
        List<string> notes)
    {
        SelectedPairingGraph graph = BuildGraph(arenas, bosses, arenaIds, bossIds, pairingPresetPath);
        List<AssignmentPair> pairs = Assign(graph, arenas, bosses, seed, settings, limits, moods, notes, useBarEngine: false);
        if (npcFights)
        {
            pairs.AddRange(PlaceNpcFights(seed, arenaIds, clearArenas, notes));
        }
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

    // BAR's "Randomize Regular Enemies to certain NPC fights", from BAR's Data\NpcFightEnemies.json. BAR gives
    // these their own random numbers, so turning it on never changes which boss goes where.
    public static List<AssignmentPair> PlaceNpcFights(int seed, IEnumerable<string> arenaIds, bool clearArenas,
        List<string> notes)
    {
        NpcFightEnemies npcFights = NpcFightEnemies.Load();
        var taken = arenaIds.ToList();
        if (clearArenas)
        {
            taken.AddRange(ClearArenaIds.Load());
        }

        string error = npcFights.Check(taken);
        if (error.Length > 0)
        {
            throw new InvalidDataException(error);
        }

        List<AssignmentPair> pairs = npcFights.Place(seed);
        notes.AddRange(pairs.Select(p => "NPC fight: " + NpcFightEnemies.DisplayLine(p)));
        return pairs;
    }

    // One seed's boss for every arena. useBarEngine runs BAR's own algorithm instead, for comparing the two.
    public static List<AssignmentPair> Assign(
        SelectedPairingGraph graph, Dictionary<string, ArenaInfo> arenas, Dictionary<string, BossInfo> bosses,
        int seed, DionysusBarSettings settings, IReadOnlyList<BossLimit> limits, IReadOnlyList<BarMood> moods,
        List<string> notes, bool useBarEngine)
    {
        var rng = new Random(seed);
        if (!useBarEngine && graph.ArenaIds.Length <= graph.BossIds.Length)
        {
            return DionysusAssigner.Assign(graph, arenas, bosses, settings, limits, moods, rng, notes);
        }

        // BAR's own placement; also used when there are more arenas than bosses, since that needs repeats
        if (!ArenaBossAssigner.TryAssign(graph, 1500, rng, limits, out ArenaBossAssigner.AssignResult? result) || result == null)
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