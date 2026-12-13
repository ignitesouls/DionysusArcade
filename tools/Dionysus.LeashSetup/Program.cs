// SPDX-License-Identifier: GPL-3.0-only
// Sets up the arena leash regions for Smithbox, then reads them back into arena_leash.csv.
//
//   add     For every arena, puts a DIO_Leash_ cylinder and a DIO_LeashCenter_ point (entity IDs filled in) at the
//           boss's spawn, in a copy of its map in your Smithbox project, and adds the arena to arena_leash.csv.
//           Arenas already in the CSV are skipped, so it can be run again with a bigger arena preset.
//   export  Reads where you moved and resized those regions in Smithbox and writes it into arena_leash.csv.
//
// Use absolute paths:
//   Dionysus.LeashSetup add --db <AllArenaBossesDatabase.json> --vanilla <vanilla map/MapStudio folder>
//                           --project <Smithbox project's map/MapStudio folder> --csv <arena_leash.csv>
//                           [--arenas "<BAR name or ID>,<BAR name or ID>,..."] or [--preset <arena preset .json>]
//   With neither, every arena in BAR's database is set up.
//   Dionysus.LeashSetup export --project <Smithbox project's map/MapStudio folder> --csv <arena_leash.csv>
using CsvHelper;
using Dionysus.Core.Data;
using Dionysus.Core.FormatEditors;
using SoulsFormats;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

const string MapSuffix = ".msb.dcx";

// SoulsFormats looks for oo2core_6_win64.dll in the working directory, so work from the tool's own folder
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

try
{
    if (args.Length == 0 || args[0] is not ("add" or "export"))
    {
        Console.Error.WriteLine("Usage: Dionysus.LeashSetup add|export --option value ... (see the top of Program.cs)");
        return 1;
    }
    Dictionary<string, string> options = ParseOptions(args[1..]);
    return args[0] == "add" ? Add(options) : Export(options);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ERROR {ex.Message}");
    return 1;
}

int Add(Dictionary<string, string> o)
{
    string project = Required(o, "project"), vanilla = Required(o, "vanilla"), csvPath = Required(o, "csv");
    var db = JsonSerializer.Deserialize<Dictionary<string, BarEntry>>(File.ReadAllText(Required(o, "db")))!;
    Dictionary<string, string> names = db.ToDictionary(kv => kv.Value.id, kv => kv.Key);
    List<string> arenaIds = o.TryGetValue("arenas", out string? list) ? Pick(list, db)
        : o.TryGetValue("preset", out string? preset) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(preset))!
        : db.Values.Select(e => e.id).ToList();

    List<ArenaLeashRow> rows = File.Exists(csvPath) ? CsvReaderUtils.Read<ArenaLeashRow>(csvPath) : new();
    var known = rows.Select(r => r.ArenaId).ToHashSet();
    var maps = new Dictionary<string, MSBE>();
    var changed = new HashSet<string>();
    Dictionary<uint, string>? index = null;
    var problems = new List<string>();

    foreach (string arenaId in arenaIds.Distinct().Where(id => !known.Contains(id)))
    {
        string name = names.GetValueOrDefault(arenaId, arenaId);
        if (!uint.TryParse(arenaId, out uint bossId))
        {
            problems.Add($"{name}: '{arenaId}' isn't an entity ID");
            continue;
        }

        // The boss's map, from its ID; failing that, by looking through every map once
        string? map = ArenaLeash.MapOf(bossId);
        MSBE.Part? boss = FindPart(map == null ? null : Open(map), bossId);
        if (boss == null)
        {
            index ??= BuildIndex();
            map = index.GetValueOrDefault(bossId);
            boss = FindPart(map == null ? null : Open(map), bossId);
        }
        if (map == null || boss == null)
        {
            problems.Add($"{name}: no part with entity ID {bossId} in any map");
            continue;
        }

        MSBE msb = maps[map];   // opened by FindPart's lookup above
        string slug = new string(name.Where(char.IsLetterOrDigit).ToArray());
        MSBE.Region leash = AddRegion(msb, bossId, $"DIO_Leash_{slug}", new MSB.Shape.Cylinder(40, 60),
            boss.Position - new Vector3(0, 15, 0), Vector3.Zero);
        MSBE.Region center = AddRegion(msb, bossId, $"DIO_LeashCenter_{slug}", new MSB.Shape.Point(), boss.Position, boss.Rotation);
        changed.Add(map);
        rows.Add(Describe(new ArenaLeashRow(arenaId, name, map, arenaId, leash.EntityID, "", 0, 0, 0, 0, 0, 0, 0, 0, 0,
            center.EntityID, 0, 0, 0, 0), leash, center));
        Console.WriteLine($"{name}: {map}, leash {leash.EntityID}, centre {center.EntityID}");
    }

    Directory.CreateDirectory(project);
    foreach (string map in changed)
    {
        File.WriteAllBytes(Path.Combine(project, map + MapSuffix), maps[map].Write());
    }
    WriteCsv(csvPath, rows);
    Console.WriteLine($"{changed.Count} maps written to {project}; {rows.Count} arenas in {csvPath}");
    problems.ForEach(p => Console.WriteLine($"SKIPPED {p}"));
    return 0;

    // The project's copy if you've already edited the map, otherwise the vanilla one; null if neither exists
    MSBE? Open(string map)
    {
        if (!maps.TryGetValue(map, out MSBE? msb))
        {
            string edited = Path.Combine(project, map + MapSuffix), original = Path.Combine(vanilla, map + MapSuffix);
            string? source = File.Exists(edited) ? edited : File.Exists(original) ? original : null;
            if (source == null)
            {
                return null;
            }
            maps[map] = msb = MSBE.Read(File.ReadAllBytes(source));
        }
        return msb;
    }

    // Entity ID to map, for bosses whose ID doesn't name their map
    Dictionary<uint, string> BuildIndex()
    {
        Console.WriteLine("Some bosses aren't where their IDs say; looking through every map (takes a few minutes)...");
        var found = new Dictionary<uint, string>();
        foreach (string file in Directory.GetFiles(vanilla, "*" + MapSuffix))
        {
            string map = Path.GetFileName(file)[..^MapSuffix.Length];
            foreach (MSBE.Part part in MSBE.Read(File.ReadAllBytes(file)).Parts.GetEntries().Where(p => p.EntityID != 0))
            {
                found.TryAdd(part.EntityID, map);
            }
        }
        return found;
    }
}

int Export(Dictionary<string, string> o)
{
    string project = Required(o, "project"), csvPath = Required(o, "csv");
    List<ArenaLeashRow> rows = CsvReaderUtils.Read<ArenaLeashRow>(csvPath);
    var maps = new Dictionary<string, MSBE>();
    var problems = new List<string>();

    for (int i = 0; i < rows.Count; i++)
    {
        ArenaLeashRow row = rows[i];
        string path = Path.Combine(project, row.Map + MapSuffix);
        if (!File.Exists(path))
        {
            problems.Add($"{row.Arena}: {row.Map}{MapSuffix} isn't in the project");
            continue;
        }
        if (!maps.TryGetValue(row.Map, out MSBE? msb))
        {
            maps[row.Map] = msb = MSBE.Read(File.ReadAllBytes(path));
        }

        List<MSBE.Region> regions = msb.Regions.GetEntries();
        MSBE.Region? leash = regions.FirstOrDefault(r => r.EntityID == row.LeashId);
        MSBE.Region? center = regions.FirstOrDefault(r => r.EntityID == row.CenterId);
        if (leash == null || center == null)
        {
            problems.Add($"{row.Arena}: region {(leash == null ? row.LeashId : row.CenterId)} isn't in {row.Map}");
            continue;
        }
        rows[i] = Describe(row, leash, center);
    }

    WriteCsv(csvPath, rows);
    Console.WriteLine($"{rows.Count - problems.Count} arenas read back into {csvPath}");
    problems.ForEach(p => Console.WriteLine($"SKIPPED {p}"));
    return 0;
}

// A new Other region with an unused entity ID from the boss's own range (..2900 up). If one with this name is already
// there (from an earlier run), that one is used instead.
static MSBE.Region AddRegion(MSBE msb, uint bossId, string name, MSB.Shape shape, Vector3 position, Vector3 rotation)
{
    List<MSBE.Region> regions = msb.Regions.GetEntries();
    MSBE.Region? existing = regions.FirstOrDefault(r => r.Name == name);
    if (existing != null)
    {
        return existing;
    }

    var used = msb.Parts.GetEntries().Select(p => p.EntityID).Concat(regions.Select(r => r.EntityID)).ToHashSet();
    uint entityId = ArenaLeash.FirstRegionId(bossId);
    while (used.Contains(entityId))
    {
        entityId++;
    }

    MSBE.Region? like = regions.OfType<MSBE.Region.Other>().FirstOrDefault() ?? regions.FirstOrDefault();
    var region = new MSBE.Region.Other
    {
        Name = name,
        EntityID = entityId,
        Shape = shape,
        Position = position,
        Rotation = rotation,
        RegionID = regions.Count == 0 ? 0 : regions.Max(r => r.RegionID) + 1,
        MapID = like?.MapID ?? -1,
        Unk40 = like?.Unk40 ?? 0,
        UnkE08 = like?.UnkE08 ?? 0,
        UnkS04 = like?.UnkS04 ?? 0,
        UnkS0C = like?.UnkS0C ?? 0,
    };
    msb.Regions.Add(region);
    return region;
}

// --arenas: BAR names (as in AllArenaBossesDatabase.json, any case) or entity IDs, separated by commas
static List<string> Pick(string list, Dictionary<string, BarEntry> db)
{
    var byName = new Dictionary<string, string>(db.Select(kv => KeyValuePair.Create(kv.Key, kv.Value.id)),
        StringComparer.OrdinalIgnoreCase);
    var ids = new List<string>();
    foreach (string item in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        ids.Add(item.All(char.IsDigit) ? item
            : byName.GetValueOrDefault(item) ?? throw new ArgumentException($"'{item}' isn't a name in BAR's database."));
    }
    return ids;
}

static MSBE.Part? FindPart(MSBE? msb, uint entityId) =>
    msb?.Parts.GetEntries().FirstOrDefault(p => p.EntityID == entityId);

// Copies a leash region's and centre's placement into the row
static ArenaLeashRow Describe(ArenaLeashRow row, MSBE.Region leash, MSBE.Region center)
{
    (string shape, float width, float depth, float height) = leash.Shape switch
    {
        MSB.Shape.Cylinder c => ("Cylinder", c.Radius, 0f, c.Height),
        MSB.Shape.Box b => ("Box", b.Width, b.Depth, b.Height),
        MSB.Shape.Sphere s => ("Sphere", s.Radius, 0f, 0f),
        _ => throw new InvalidDataException($"{row.Arena}: {leash.Name} must be a cylinder, box or sphere."),
    };
    return row with
    {
        Shape = shape,
        X = R(leash.Position.X),
        Y = R(leash.Position.Y),
        Z = R(leash.Position.Z),
        RotX = R(leash.Rotation.X),
        RotY = R(leash.Rotation.Y),
        RotZ = R(leash.Rotation.Z),
        Width = R(width),
        Depth = R(depth),
        Height = R(height),
        CenterX = R(center.Position.X),
        CenterY = R(center.Position.Y),
        CenterZ = R(center.Position.Z),
        CenterRotY = R(center.Rotation.Y),
    };
}

static float R(float value) => MathF.Round(value, 3);

static void WriteCsv(string path, List<ArenaLeashRow> rows)
{
    using var writer = new StreamWriter(path);
    using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
    csv.WriteRecords(rows.OrderBy(r => r.Map).ThenBy(r => r.Arena));
}

static Dictionary<string, string> ParseOptions(string[] args)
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
    return options;
}

static string Required(Dictionary<string, string> options, string name) =>
    options.TryGetValue(name, out string? value) ? value : throw new ArgumentException($"--{name} is required.");

// One entry of BAR's AllArenaBossesDatabase.json; only the ID is used here
sealed record BarEntry(string id);