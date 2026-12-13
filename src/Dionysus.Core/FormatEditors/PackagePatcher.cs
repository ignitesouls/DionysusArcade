// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using SoulsFormats;
using System.Numerics;
using System.Reflection;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's text.csv: which text file, which entry, and its new text
public sealed record PackageTextRow(string File, int Id, string Value);

// One row of a patch set's map_patches.csv. PartType is a part type (Collision) or a region type (HorseRideOverride).
// Name is "*" for every entry of that type in the map, "#<entity ID>", or the entry's exact name.
// Field "Remove" (Value left empty) deletes the matching entries instead of changing them.
public sealed record MapPatchRow(string Map, string PartType, string Name, string Field, string Value);

// Applies a patch set's text, events and map changes to a finished package
public static class PackagePatcher
{
    // Regions and parts in a patch set's donor maps (map/*.msb.dcx) are copied only if their name starts with this
    public const string DonorPrefix = "DIO_";

    private static readonly string[] TextArchives = { "menu_dlc02.msgbnd.dcx", "item_dlc02.msgbnd.dcx" };

    public static List<string> Apply(string packageDir, string vanillaDir, string setDir)
    {
        var report = new List<string>();

        string packFolders = Path.Combine(setDir, "pack_folders.txt");
        if (File.Exists(packFolders))
        {
            report.AddRange(CopyPackFolders(packageDir, setDir, packFolders));
        }

        string textCsv = Path.Combine(setDir, "text.csv");
        if (File.Exists(textCsv))
        {
            report.Add(ApplyText(packageDir, vanillaDir, CsvReaderUtils.Read<PackageTextRow>(textCsv)));
        }

        string eventDir = Path.Combine(setDir, "event");
        if (Directory.Exists(eventDir))
        {
            foreach (string donor in Directory.GetFiles(eventDir, "*.emevd.dcx"))
            {
                report.Add(MergeEvents(packageDir, donor));
            }
        }
        // Every map named in map_patches.csv or with a donor in map/
        string mapCsv = Path.Combine(setDir, "map_patches.csv");
        List<MapPatchRow> mapRows = File.Exists(mapCsv) ? CsvReaderUtils.Read<MapPatchRow>(mapCsv) : new List<MapPatchRow>();
        string mapDir = Path.Combine(setDir, "map");
        var donors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(mapDir))
        {
            foreach (string donor in Directory.GetFiles(mapDir, "*.msb.dcx"))
            {
                donors[Path.GetFileName(donor).Replace(".msb.dcx", "", StringComparison.OrdinalIgnoreCase)] = donor;
            }
        }
        foreach (string map in mapRows.Select(r => r.Map).Concat(donors.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            List<MapPatchRow> rows = mapRows.Where(r => r.Map.Equals(map, StringComparison.OrdinalIgnoreCase)).ToList();
            report.Add(PatchMap(packageDir, vanillaDir, map, rows, donors.GetValueOrDefault(map)));
        }

        string leashCsv = Path.Combine(setDir, "arena_leash.csv");
        if (File.Exists(leashCsv))
        {
            report.AddRange(ApplyLeash(packageDir, vanillaDir, CsvReaderUtils.Read<ArenaLeashRow>(leashCsv)));
        }
        return report;
    }

    // pack_folders.txt: one "Pack/folder" per line (# starts a comment). Each folder is copied from Resources/Packs
    // into the same place in the package, e.g. Incursion/chr goes to chr, over any file already there.
    private static List<string> CopyPackFolders(string packageDir, string setDir, string listPath)
    {
        var report = new List<string>();
        string packsRoot = Path.GetFullPath(Path.Combine(setDir, "..", "..", "Packs"));
        foreach (string line in File.ReadAllLines(listPath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            int slash = line.IndexOfAny(new[] { '/', '\\' });
            if (slash < 0)
            {
                throw new InvalidDataException($"pack_folders.txt: write '{line}' as Pack/folder, e.g. Incursion/chr.");
            }
            string source = Path.Combine(packsRoot, line);
            if (!Directory.Exists(source))
            {
                throw new DirectoryNotFoundException($"pack_folders.txt: {line} isn't in Resources/Packs.");
            }

            string relative = line[(slash + 1)..];
            int copied = 0;
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(packageDir, relative, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
                copied++;
            }
            report.Add($"{line}: {copied} files copied");
        }
        return report;
    }

    // The leash event in the patch set's common.emevd; one copy is started for every boss in arena_leash.csv
    public const uint LeashEventId = 11107972;

    // Adds each arena's leash and centre regions to its map, then starts the leash event for every boss in it
    private static List<string> ApplyLeash(string packageDir, string vanillaDir, List<ArenaLeashRow> rows)
    {
        var report = new List<string>();
        foreach (var map in rows.GroupBy(r => r.Map, StringComparer.OrdinalIgnoreCase))
        {
            string fileName = map.Key + ".msb.dcx";
            MSBE msb = ReadMap(packageDir, vanillaDir, fileName, out string target);
            foreach (ArenaLeashRow row in map)
            {
                string slug = new string(row.Arena.Where(char.IsLetterOrDigit).ToArray());
                MSB.Shape shape = row.Shape switch
                {
                    "Cylinder" => new MSB.Shape.Cylinder(row.Width, row.Height),
                    "Box" => new MSB.Shape.Box(row.Width, row.Depth, row.Height),
                    "Sphere" => new MSB.Shape.Sphere(row.Width),
                    _ => throw new InvalidDataException($"arena_leash.csv: {row.Arena} has shape '{row.Shape}'."),
                };
                AddRegion(msb, fileName, $"DIO_Leash_{slug}", row.LeashId, shape,
                    new Vector3(row.X, row.Y, row.Z), new Vector3(row.RotX, row.RotY, row.RotZ));
                AddRegion(msb, fileName, $"DIO_LeashCenter_{slug}", row.CenterId, new MSB.Shape.Point(),
                    new Vector3(row.CenterX, row.CenterY, row.CenterZ), new Vector3(0, row.CenterRotY, 0));
            }
            WriteMap(msb, target);
            report.Add($"{fileName}: {map.Count()} arena leashes added");
        }

        string commonPath = Path.Combine(packageDir, "event", "common.emevd.dcx");
        EMEVD common = EMEVD.Read(File.ReadAllBytes(commonPath));
        if (!common.Events.Any(e => e.ID == LeashEventId))
        {
            throw new InvalidDataException(
                $"Event {LeashEventId} isn't in common.emevd. Add it to the patch set's event/common.emevd.dcx.js in DarkScript3.");
        }
        EMEVD.Event zero = common.Events.First(e => e.ID == 0);
        int slot = 0;
        foreach (ArenaLeashRow row in rows)
        {
            foreach (string boss in row.BossIds.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                // $InitializeEvent(slot, 11107972, bossId, leashRegionId, centerRegionId)
                zero.Instructions.Add(new EMEVD.Instruction(2000, 0,
                    new object[] { slot++, LeashEventId, uint.Parse(boss), row.LeashId, row.CenterId }));
            }
        }
        File.WriteAllBytes(commonPath, common.Write());
        report.Add($"common.emevd.dcx: leash started for {slot} bosses");
        return report;
    }

    // A region of type Other, with the map's usual values for the fields Smithbox doesn't show
    private static void AddRegion(MSBE msb, string fileName, string name, uint entityId, MSB.Shape shape,
        Vector3 position, Vector3 rotation)
    {
        List<MSBE.Region> regions = msb.Regions.GetEntries();
        if (msb.Parts.GetEntries().Any(p => p.EntityID == entityId) || regions.Any(r => r.EntityID == entityId))
        {
            throw new InvalidDataException($"{fileName} already uses entity ID {entityId}; pick another in Smithbox and export again.");
        }
        MSBE.Region? like = regions.OfType<MSBE.Region.Other>().FirstOrDefault() ?? regions.FirstOrDefault();
        msb.Regions.Add(new MSBE.Region.Other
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
        });
    }

    // Each row goes to whichever archive (menu or item text) contains its text file.
    // The package's archive is used if it has one, otherwise the vanilla copy in Resources/Vanilla.
    private static string ApplyText(string packageDir, string vanillaDir, List<PackageTextRow> rows)
    {
        var archives = new List<(string Name, BND4 Bnd)>();
        foreach (string name in TextArchives)
        {
            string packaged = Path.Combine(packageDir, "msg", "engus", name);
            string vanilla = Path.Combine(vanillaDir, "msg", "engus", name);
            string? source = File.Exists(packaged) ? packaged : File.Exists(vanilla) ? vanilla : null;
            if (source != null)
            {
                archives.Add((name, BND4.Read(File.ReadAllBytes(source))));
            }
        }

        var changed = new HashSet<string>();
        foreach (var group in rows.GroupBy(r => r.File, StringComparer.OrdinalIgnoreCase))
        {
            var match = archives
                .SelectMany(a => a.Bnd.Files.Select(f => (Archive: a.Name, File: f)))
                .FirstOrDefault(x => Path.GetFileName(x.File.Name).Equals(group.Key, StringComparison.OrdinalIgnoreCase));
            if (match.File == null)
            {
                string available = string.Join(", ", archives
                    .SelectMany(a => a.Bnd.Files.Select(f => Path.GetFileName(f.Name)))
                    .Order(StringComparer.OrdinalIgnoreCase));
                throw new InvalidDataException(
                    $"Text file '{group.Key}' wasn't found in the menu or item text. Available files: {available}");
            }

            FMG fmg = FMG.Read(match.File.Bytes);
            foreach (PackageTextRow row in group)
            {
                fmg[row.Id] = row.Value; // changes the entry, or adds it if it doesn't exist
            }
            fmg.Entries.Sort();
            match.File.Bytes = fmg.Write();
            changed.Add(match.Archive);
        }

        foreach (var (name, bnd) in archives.Where(a => changed.Contains(a.Name)))
        {
            string target = Path.Combine(packageDir, "msg", "engus", name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bnd.Write());
        }
        return $"{rows.Count} text entries ({string.Join(", ", changed)})";
    }

    // Adds or replaces events by ID, and adds the donor's event 0 lines to the real event 0
    private static string MergeEvents(string packageDir, string donorPath)
    {
        string name = Path.GetFileName(donorPath);
        string target = Path.Combine(packageDir, "event", name);
        if (!File.Exists(target))
        {
            throw new FileNotFoundException(
                $"{name} isn't in the package, so there's nothing to merge into. Event patches need a seed or pack that contains it.");
        }

        EMEVD emevd = EMEVD.Read(File.ReadAllBytes(target));
        EMEVD donor = EMEVD.Read(File.ReadAllBytes(donorPath));
        int added = 0, replaced = 0, initialized = 0;

        foreach (EMEVD.Event ev in donor.Events.Where(e => e.ID != 0))
        {
            int index = emevd.Events.FindIndex(e => e.ID == ev.ID);
            if (index >= 0)
            {
                emevd.Events[index] = ev;
                replaced++;
            }
            else
            {
                emevd.Events.Add(ev);
                added++;
            }
        }

        EMEVD.Event? donorZero = donor.Events.Find(e => e.ID == 0);
        if (donorZero != null)
        {
            EMEVD.Event zero = emevd.Events.Find(e => e.ID == 0)
                ?? throw new InvalidDataException($"{name} in the package has no event 0.");
            foreach (EMEVD.Instruction line in donorZero.Instructions)
            {
                bool present = zero.Instructions.Any(x =>
                    x.Bank == line.Bank && x.ID == line.ID && x.ArgData.AsSpan().SequenceEqual(line.ArgData));
                if (!present)
                {
                    zero.Instructions.Add(line);
                    initialized++;
                }
            }
        }

        File.WriteAllBytes(target, emevd.Write());
        return $"{name}: {added} new events, {replaced} replaced, {initialized} lines added to event 0";
    }

    // One map, in three passes: "Remove" rows delete entries, then the donor's DIO_ entries are added (so a
    // "*" removal never takes them), then the other rows change fields. Edits the package's copy of the map,
    // so the randomizer's changes survive.
    private static string PatchMap(string packageDir, string vanillaDir, string map, List<MapPatchRow> rows, string? donorPath)
    {
        string fileName = map + ".msb.dcx";
        MSBE msb = ReadMap(packageDir, vanillaDir, fileName, out string target);
        var done = new List<string>();

        int removed = 0;
        foreach (MapPatchRow row in rows.Where(IsRemove))
        {
            foreach (MSBE.Entry entry in Find(msb, map, row))
            {
                Remove(msb, entry);
                removed++;
            }
        }
        if (removed > 0)
        {
            done.Add($"{removed} removed");
        }

        if (donorPath != null)
        {
            done.Add(MergeDonor(msb, donorPath, fileName));
        }

        int changed = 0;
        foreach (MapPatchRow row in rows.Where(r => !IsRemove(r)))
        {
            foreach (MSBE.Entry entry in Find(msb, map, row))
            {
                PropertyInfo field = entry.GetType().GetProperty(row.Field)
                    ?? throw new InvalidDataException($"{map}: {row.PartType} entries have no field '{row.Field}'.");
                field.SetValue(entry, ConvertValue(row.Value, field.PropertyType));
                changed++;
            }
        }
        if (changed > 0)
        {
            done.Add($"{changed} fields set");
        }

        WriteMap(msb, target);
        return $"{fileName}: {string.Join(", ", done)}";
    }

    private static bool IsRemove(MapPatchRow row) => row.Field.Equals("Remove", StringComparison.OrdinalIgnoreCase);

    // The parts and regions a row means. A row that matches nothing is an error, so typos don't pass silently.
    private static List<MSBE.Entry> Find(MSBE msb, string map, MapPatchRow row)
    {
        List<MSBE.Entry> matches = msb.Parts.GetEntries().Cast<MSBE.Entry>().Concat(msb.Regions.GetEntries())
            .Where(e => e.GetType().Name.Equals(row.PartType, StringComparison.OrdinalIgnoreCase) && Matches(e, row.Name))
            .ToList();
        if (matches.Count == 0)
        {
            throw new InvalidDataException($"{map}: no {row.PartType} named '{row.Name}'.");
        }
        return matches;
    }

    // SoulsFormats keeps each entry type in its own list (Regions.HorseRideOverrides, Parts.Collisions and so on)
    private static void Remove(MSBE msb, MSBE.Entry entry)
    {
        object param = entry is MSBE.Part ? msb.Parts : msb.Regions;
        foreach (PropertyInfo property in param.GetType().GetProperties())
        {
            if (property.GetValue(param) is System.Collections.IList list && list.Contains(entry))
            {
                list.Remove(entry);
                return;
            }
        }
        throw new InvalidDataException($"Couldn't find the list holding {entry.Name}.");
    }

    // Copies every region and part whose name starts with DIO_ from a donor map (a copy of the map edited in
    // Smithbox), with any model those parts use that the map doesn't have yet
    private static string MergeDonor(MSBE msb, string donorPath, string fileName)
    {
        MSBE donor = MSBE.Read(File.ReadAllBytes(donorPath));
        List<MSBE.Region> regions = donor.Regions.GetEntries().Where(r => r.Name.StartsWith(DonorPrefix)).ToList();
        List<MSBE.Part> parts = donor.Parts.GetEntries().Where(p => p.Name.StartsWith(DonorPrefix)).ToList();
        var regionNames = msb.Regions.GetEntries().Select(r => r.Name).ToHashSet();
        var partNames = msb.Parts.GetEntries().Select(p => p.Name).ToHashSet();
        string? clash = regions.Select(r => r.Name).FirstOrDefault(regionNames.Contains)
            ?? parts.Select(p => p.Name).FirstOrDefault(partNames.Contains);
        if (clash != null)
        {
            throw new InvalidDataException($"{fileName} already has an entry named {clash}.");
        }

        int models = 0;
        foreach (MSBE.Part part in parts)
        {
            if (!msb.Models.GetEntries().Any(m => m.Name == part.ModelName))
            {
                msb.Models.Add(donor.Models.GetEntries().First(m => m.Name == part.ModelName));
                models++;
            }
            msb.Parts.Add(part);
        }
        foreach (MSBE.Region region in regions)
        {
            msb.Regions.Add(region);
        }
        return $"{regions.Count} regions, {parts.Count} parts and {models} models added";
    }

    // The package's copy if the randomizer wrote one, otherwise the vanilla copy in Resources/Vanilla
    private static MSBE ReadMap(string packageDir, string vanillaDir, string fileName, out string target)
    {
        target = Path.Combine(packageDir, "map", "MapStudio", fileName);
        string vanilla = Path.Combine(vanillaDir, "map", "MapStudio", fileName);
        string source = File.Exists(target) ? target
            : File.Exists(vanilla) ? vanilla
            : throw new FileNotFoundException($"{fileName} is in neither the package nor Resources/Vanilla/map/MapStudio.");
        return MSBE.Read(File.ReadAllBytes(source));
    }

    private static void WriteMap(MSBE msb, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, msb.Write());
    }

    private static bool Matches(MSBE.Entry entry, string name) =>
        name == "*"
        || (name.StartsWith('#') && EntityId(entry)?.ToString() == name[1..])
        || entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static uint? EntityId(MSBE.Entry entry) => entry switch
    {
        MSBE.Part part => part.EntityID,
        MSBE.Region region => region.EntityID,
        _ => null,
    };

    private static object ConvertValue(string value, Type type) =>
        type.IsEnum
            ? Enum.Parse(type, value, ignoreCase: true)
            : Convert.ChangeType(value, type, System.Globalization.CultureInfo.InvariantCulture);
}