// SPDX-License-Identifier: GPL-3.0-only
using BossArenaRandomizer.Core;

namespace Dionysus.Bar;

// Dionysus's own fields in a BAR configuration file, next to BAR's (ArenaPreset and so on). All are optional.
// A configuration without "Engine": "Dionysus" keeps running BAR's own algorithm.
public sealed class DionysusBarSettings
{
    public string Engine { get; set; } = "BAR";

    // Random trades after the first placement. More steps lean harder on the seed score.
    public int WalkSteps { get; set; } = 50000;

    // How strongly the seed score and mood steer the walk. 0 = every legal seed equally likely.
    public double ScoreStrength { get; set; } = 1.0;

    // The seed score: each part is 0-1, times its weight
    public double TypeSpreadWeight { get; set; } = 1.0;      // a spread of boss types across the seed
    public double RegionVarietyWeight { get; set; } = 1.0;   // no region dominated by one boss type
    public double EarlyScalingWeight { get; set; } = 1.0;    // bosses not far above their arena's own scaling
    public int ScalingTolerance { get; set; } = 8;           // how far above before it counts against the seed
    public double DlcMixWeight { get; set; } = 1.0;          // the seed's DLC share close to the boss pool's

    // Mood files in Resources/BAR/Moods (names without .json). Each seed rolls one. Empty = no moods.
    public List<string> Moods { get; set; } = new();
    public double MoodWeight { get; set; } = 1.5;

    // Boss IDs that count as majors. Empty = every Achievement boss (BAR type 2) in the boss preset.
    public List<string> MajorBosses { get; set; } = new();

    // After the walk, this percentage of the majors left unplaced are swapped in
    public int MajorInsertPercent { get; set; } = 0;

    // Exclusion files in Resources/BAR/Exclusions (names without .json): boss-arena pairs that are never made.
    // These apply to BAR's own engine too.
    public List<string> Exclusions { get; set; } = new();

    // Regular enemies put in extra spots, such as where an NPC stands. Each group's targets get enemies from its pool.
    public List<EnemyPlacement> EnemyPlacements { get; set; } = new();
}

// An exclusion file: none of these bosses goes in any of these arenas. Entries are entity IDs or names from
// BAR's database (AllArenaBossesDatabase.json).
public sealed class BarExclusion
{
    public string Name { get; set; } = "";
    public List<string> Arenas { get; set; } = new();
    public List<string> Bosses { get; set; } = new();
}

// One group of extra spots. Targets are the entity IDs of the spots (the NPCs to replace); Pool is the entity IDs
// of the enemies that may go there. Unique keeps any enemy from appearing twice in the group.
public sealed class EnemyPlacement
{
    public string Name { get; set; } = "";
    public List<string> Targets { get; set; } = new();
    public List<string> Pool { get; set; } = new();
    public bool Unique { get; set; }
}

// A mood file. A boss fits the mood if its ID is in Ids, or if it matches every filter that's set.
public sealed class BarMood
{
    public string Name { get; set; } = "";
    public List<string>? Ids { get; set; }
    public List<int>? Types { get; set; }
    public bool? Night { get; set; }
    public bool? Dlc { get; set; }

    public bool Fits(BossInfo boss)
    {
        if (Ids != null && Ids.Contains(boss.id))
        {
            return true;
        }
        if (Types == null && Night == null && Dlc == null)
        {
            return false;
        }
        return (Types == null || Types.Contains(boss.type))
            && (Night == null || Night == (boss.nightBoss != 0))
            && (Dlc == null || Dlc == boss.dlc);
    }
}