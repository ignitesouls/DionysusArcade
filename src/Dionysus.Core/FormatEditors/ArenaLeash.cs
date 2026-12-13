// SPDX-License-Identifier: GPL-3.0-only
namespace Dionysus.Core.FormatEditors;

// One arena of a patch set's arena_leash.csv. ArenaId is the arena's ID in BAR (its vanilla boss's entity ID).
// BossIds lists the boss characters to keep in, separated by ';'. The leash region is a Cylinder (Width = radius),
// Box or Sphere (Width = radius); the centre is a point the boss is put back on.
public sealed record ArenaLeashRow(
    string ArenaId, string Arena, string Map, string BossIds,
    uint LeashId, string Shape, float X, float Y, float Z, float RotX, float RotY, float RotZ,
    float Width, float Depth, float Height,
    uint CenterId, float CenterX, float CenterY, float CenterZ, float CenterRotY);

public static class ArenaLeash
{
    // The map an entity ID belongs to. Overworld IDs are 1LXXYY.... (m60) or 2LXXYY.... (m61), where XX_YY is the
    // small tile and L the map level: 0 is that _00 tile, 1 the _01 tile holding it (XX/2, YY/2), 2 the _02 tile (XX/4, YY/4).
    // Every other ID is AABB...., which is mAA_BB_00_00.
    public static string? MapOf(uint entityId)
    {
        string s = entityId.ToString();
        if (s.Length == 10 && (s[0] == '1' || s[0] == '2') && s[1] is >= '0' and <= '2')
        {
            int level = s[1] - '0';
            int xx = int.Parse(s[2..4]) >> level, yy = int.Parse(s[4..6]) >> level;
            return $"m{(s[0] == '1' ? 60 : 61)}_{xx:D2}_{yy:D2}_{level:D2}";
        }
        return s.Length == 8 ? $"m{s[..2]}_{s[2..4]}_00_00" : null;
    }

    // Where an arena's leash region IDs start: the region block (..2xxx) of its boss's own ID range, from ..2900
    public static uint FirstRegionId(uint bossId) => bossId / 10000 * 10000 + 2900;
}