// SPDX-License-Identifier: GPL-3.0-only
using BossArenaRandomizer.Core;

namespace Dionysus.Bar;

// Dionysus's boss-to-arena algorithm, for one boss per arena:
//   1. Place: arenas with the fewest legal bosses go first, each taking a random legal boss nobody has yet
//      (restarting on a dead end, with BAR's own matching as the last resort).
//   2. Walk: many random trades. Two arenas swap bosses, or an arena takes a boss that isn't placed. A trade is
//      only made if every boss stays legal. With ScoreStrength 0 the walk ends on any legal seed with equal
//      chance; above 0, trades that raise the seed score (and the mood) are favoured.
//   3. Majors: MajorInsertPercent of the majors left unplaced are swapped into arenas where they're legal,
//      each replacing a boss that isn't a major.
// Every step also keeps to the limits per seed from BAR's pairing rules ("at most 2 of these bosses").
public sealed class DionysusAssigner
{
    private readonly SelectedPairingGraph _graph;
    private readonly DionysusBarSettings _settings;
    private readonly Random _rng;
    private readonly int _arenaCount;
    private readonly int _bossCount;
    private readonly bool[,] _allowed;          // [arena, boss], local indexes in the graph
    private readonly BossInfo[] _bosses;
    private readonly ArenaInfo[] _arenas;
    private readonly bool[] _fitsMood;
    private readonly bool _hasMood;
    private readonly double _maxTypeEntropy;
    private readonly double _poolDlcShare;
    private readonly int[] _typeCounts = new int[64];
    private readonly Dictionary<int, int[]> _arenasByRegion;
    private readonly IReadOnlyList<BossLimit> _limits;
    private readonly int[][] _limitsOf;         // the limits each boss counts towards

    private DionysusAssigner(SelectedPairingGraph graph, Dictionary<string, ArenaInfo> arenas,
        Dictionary<string, BossInfo> bosses, DionysusBarSettings settings, IReadOnlyList<BossLimit> limits,
        BarMood? mood, Random rng)
    {
        _graph = graph;
        _limits = limits;
        _limitsOf = graph.BossIds
            .Select(id => Enumerable.Range(0, limits.Count).Where(l => limits[l].BossIds.Contains(id)).ToArray())
            .ToArray();
        _settings = settings;
        _rng = rng;
        _arenaCount = graph.ArenaIds.Length;
        _bossCount = graph.BossIds.Length;

        _allowed = new bool[_arenaCount, _bossCount];
        for (int a = 0; a < _arenaCount; a++)
        {
            foreach (int b in graph.BossIndexesByArena[a])
            {
                _allowed[a, b] = true;
            }
        }

        Dictionary<string, BossInfo> bossById = bosses.Values.GroupBy(b => b.id).ToDictionary(g => g.Key, g => g.First());
        Dictionary<string, ArenaInfo> arenaById = arenas.Values.GroupBy(a => a.id).ToDictionary(g => g.Key, g => g.First());
        _bosses = graph.BossIds.Select(id => bossById[id]).ToArray();
        _arenas = graph.ArenaIds.Select(id => arenaById[id]).ToArray();

        _hasMood = mood != null;
        _fitsMood = _bosses.Select(b => mood?.Fits(b) ?? false).ToArray();
        int typesInPool = _bosses.Select(b => b.type).Distinct().Count();
        _maxTypeEntropy = Math.Log(Math.Min(_arenaCount, typesInPool));
        _poolDlcShare = _bosses.Count(b => b.dlc) / (double)_bossCount;
        _arenasByRegion = Enumerable.Range(0, _arenaCount)
            .GroupBy(a => graph.ArenaRegions[a])
            .Where(g => g.Count() >= 2)
            .ToDictionary(g => g.Key, g => g.ToArray());
    }

    public static List<AssignmentPair> Assign(SelectedPairingGraph graph, Dictionary<string, ArenaInfo> arenas,
        Dictionary<string, BossInfo> bosses, DionysusBarSettings settings, IReadOnlyList<BossLimit> limits,
        IReadOnlyList<BarMood> moods, Random rng, List<string> notes)
    {
        BarMood? mood = moods.Count == 0 ? null : moods[rng.Next(moods.Count)];
        var assigner = new DionysusAssigner(graph, arenas, bosses, settings, limits, mood, rng);

        int[] bossAt = assigner.Place() ?? assigner.FromBarMatching()
            ?? throw new InvalidOperationException("No legal seed exists for these arenas, bosses, pairing preset and limits.");
        assigner.Walk(bossAt);
        int inserted = assigner.InsertMajors(bossAt);

        notes.Add(mood == null ? "Mood: none" : $"Mood: {mood.Name}");
        if (settings.MajorInsertPercent > 0)
        {
            notes.Add($"Major bosses swapped in: {inserted}");
        }
        notes.Add($"Seed score: {assigner.Score(bossAt):0.000}");
        return Enumerable.Range(0, assigner._arenaCount).Select(a => assigner.Pair(a, bossAt[a])).ToList();
    }

    // Most constrained arena first, random legal boss each time
    private int[]? Place()
    {
        for (int attempt = 0; attempt < 200; attempt++)
        {
            int[] order = Enumerable.Range(0, _arenaCount)
                .Select(a => (Arena: a, Tie: _rng.Next()))
                .OrderBy(x => _graph.BossIndexesByArena[x.Arena].Length).ThenBy(x => x.Tie)
                .Select(x => x.Arena).ToArray();
            var used = new bool[_bossCount];
            var bossAt = new int[_arenaCount];
            var counts = new int[_limits.Count];
            bool complete = true;
            foreach (int a in order)
            {
                int[] options = _graph.BossIndexesByArena[a].Where(b => !used[b] && Fits(counts, b)).ToArray();
                if (options.Length == 0)
                {
                    complete = false;
                    break;
                }
                bossAt[a] = options[_rng.Next(options.Length)];
                used[bossAt[a]] = true;
                Count(counts, bossAt[a], 1);
            }
            if (complete)
            {
                return bossAt;
            }
        }
        return null;
    }

    // Whether the limits still hold if this boss comes in, and `outgoing` (-1 for none) leaves for it
    private bool Fits(int[] counts, int incoming, int outgoing = -1)
    {
        foreach (int l in _limitsOf[incoming])
        {
            int leaving = outgoing >= 0 && _limitsOf[outgoing].Contains(l) ? 1 : 0;
            if (counts[l] - leaving + 1 > _limits[l].Max)
            {
                return false;
            }
        }
        return true;
    }

    private void Count(int[] counts, int boss, int change)
    {
        foreach (int l in _limitsOf[boss])
        {
            counts[l] += change;
        }
    }

    private int[] CountAll(int[] bossAt)
    {
        var counts = new int[_limits.Count];
        foreach (int b in bossAt)
        {
            Count(counts, b, 1);
        }
        return counts;
    }

    // BAR's matching, for when random placing keeps running into dead ends
    private int[]? FromBarMatching()
    {
        if (!ArenaBossAssigner.TryAssign(_graph, 1500, _rng, _limits, out ArenaBossAssigner.AssignResult? result) || result == null)
        {
            return null;
        }
        var arenaIndex = _graph.ArenaIds.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var bossIndex = _graph.BossIds.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var bossAt = new int[_arenaCount];
        foreach (AssignmentPair pair in result.AssignmentPairs)
        {
            bossAt[arenaIndex[pair.ArenaId.Value]] = bossIndex[pair.BossId.Value];
        }
        return bossAt;
    }

    private void Walk(int[] bossAt)
    {
        var placed = new bool[_bossCount];
        foreach (int b in bossAt)
        {
            placed[b] = true;
        }
        int[] unplaced = Enumerable.Range(0, _bossCount).Where(b => !placed[b]).ToArray();
        int[] counts = CountAll(bossAt);

        bool scoring = _settings.ScoreStrength > 0;
        double current = scoring ? Score(bossAt) : 0;
        for (int step = 0; step < _settings.WalkSteps; step++)
        {
            if (unplaced.Length > 0 && _rng.Next(2) == 0)
            {
                // An arena takes a boss that isn't placed
                int a = _rng.Next(_arenaCount);
                int slot = _rng.Next(unplaced.Length);
                int incoming = unplaced[slot], outgoing = bossAt[a];
                if (!_allowed[a, incoming] || !Fits(counts, incoming, outgoing))
                {
                    continue;
                }
                bossAt[a] = incoming;
                if (scoring && !Keep(bossAt, ref current))
                {
                    bossAt[a] = outgoing;
                    continue;
                }
                unplaced[slot] = outgoing;
                Count(counts, outgoing, -1);
                Count(counts, incoming, 1);
            }
            else
            {
                // Two arenas swap bosses
                int a = _rng.Next(_arenaCount), b = _rng.Next(_arenaCount);
                if (a == b || !_allowed[a, bossAt[b]] || !_allowed[b, bossAt[a]])
                {
                    continue;
                }
                (bossAt[a], bossAt[b]) = (bossAt[b], bossAt[a]);
                if (scoring && !Keep(bossAt, ref current))
                {
                    (bossAt[a], bossAt[b]) = (bossAt[b], bossAt[a]);
                }
            }
        }
    }

    // Metropolis: a better seed is always kept, a worse one sometimes, less often the worse it is
    private bool Keep(int[] bossAt, ref double current)
    {
        double next = Score(bossAt);
        double delta = next - current;
        if (delta >= 0 || _rng.NextDouble() < Math.Exp(_settings.ScoreStrength * _arenaCount * delta))
        {
            current = next;
            return true;
        }
        return false;
    }

    private int InsertMajors(int[] bossAt)
    {
        if (_settings.MajorInsertPercent <= 0)
        {
            return 0;
        }

        var majorIds = _settings.MajorBosses.ToHashSet();
        bool[] major = Enumerable.Range(0, _bossCount)
            .Select(b => majorIds.Count > 0 ? majorIds.Contains(_graph.BossIds[b]) : _bosses[b].type == 2)
            .ToArray();
        var placed = bossAt.ToHashSet();
        List<int> waiting = Enumerable.Range(0, _bossCount)
            .Where(b => major[b] && !placed.Contains(b))
            .Select(b => (Boss: b, Tie: _rng.Next())).OrderBy(x => x.Tie).Select(x => x.Boss).ToList();
        int target = (int)Math.Round(waiting.Count * Math.Clamp(_settings.MajorInsertPercent, 0, 100) / 100.0);

        int[] counts = CountAll(bossAt);
        int inserted = 0;
        foreach (int m in waiting)
        {
            if (inserted == target)
            {
                break;
            }
            int[] spots = Enumerable.Range(0, _arenaCount)
                .Where(a => _allowed[a, m] && !major[bossAt[a]] && Fits(counts, m, bossAt[a])).ToArray();
            if (spots.Length == 0)
            {
                continue;
            }
            int spot = spots[_rng.Next(spots.Length)];
            Count(counts, bossAt[spot], -1);
            Count(counts, m, 1);
            bossAt[spot] = m;
            inserted++;
        }
        return inserted;
    }

    // The seed score: each part is 0-1, times its weight
    private double Score(int[] bossAt)
    {
        double score = 0;

        if (_settings.TypeSpreadWeight != 0 && _maxTypeEntropy > 0)
        {
            Array.Clear(_typeCounts);
            foreach (int b in bossAt)
            {
                _typeCounts[Math.Clamp(_bosses[b].type, 0, 63)]++;
            }
            double entropy = 0;
            foreach (int count in _typeCounts)
            {
                if (count > 0)
                {
                    double p = count / (double)_arenaCount;
                    entropy -= p * Math.Log(p);
                }
            }
            score += _settings.TypeSpreadWeight * entropy / _maxTypeEntropy;
        }

        if (_settings.RegionVarietyWeight != 0 && _arenasByRegion.Count > 0)
        {
            double dominated = 0;
            int arenasCounted = 0;
            foreach (int[] region in _arenasByRegion.Values)
            {
                Array.Clear(_typeCounts);
                int most = 0;
                foreach (int a in region)
                {
                    most = Math.Max(most, ++_typeCounts[Math.Clamp(_bosses[bossAt[a]].type, 0, 63)]);
                }
                dominated += most;
                arenasCounted += region.Length;
            }
            score += _settings.RegionVarietyWeight * (1 - dominated / arenasCounted);
        }

        if (_settings.EarlyScalingWeight != 0)
        {
            double excess = 0;
            for (int a = 0; a < _arenaCount; a++)
            {
                excess += Math.Max(0, _bosses[bossAt[a]].scaling - _arenas[a].scaling - _settings.ScalingTolerance);
            }
            score += _settings.EarlyScalingWeight * (1 - excess / (_arenaCount * 35.0));
        }

        if (_settings.DlcMixWeight != 0)
        {
            double dlcShare = bossAt.Count(b => _bosses[b].dlc) / (double)_arenaCount;
            score += _settings.DlcMixWeight * (1 - Math.Abs(dlcShare - _poolDlcShare));
        }

        if (_hasMood)
        {
            score += _settings.MoodWeight * bossAt.Count(b => _fitsMood[b]) / (double)_arenaCount;
        }
        return score;
    }

    private AssignmentPair Pair(int a, int b) => new()
    {
        ArenaId = new ArenaId(_graph.ArenaIds[a]),
        ArenaName = _graph.ArenaNames[a],
        ArenaRegion = _graph.ArenaRegions[a],
        BossId = new BossId(_graph.BossIds[b]),
        BossName = _graph.BossNames[b],
    };
}
