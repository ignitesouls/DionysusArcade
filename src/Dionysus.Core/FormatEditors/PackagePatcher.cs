// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using SoulsFormats;
using System.Numerics;
using System.Reflection;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's text.csv: which text file, which entry, and its new text
public sealed record PackageTextRow(string File, int Id, string Value);

// One row of a patch set's text_replace.csv: words to replace wherever they appear in the package's text.
// text_replace.fr.csv is for the French text, where From is the game's French word.
public sealed record PackageTextReplaceRow(string From, string To);

// One row of a patch set's map_patches.csv. PartType is a part type (Collision) or a region type (HorseRideOverride).
// Name is "*" for every entry of that type in the map, "#<entity ID>", or the entry's exact name.
// Field "Remove" (Value left empty) deletes the matching entries instead of changing them.
public sealed record MapPatchRow(string Map, string PartType, string Name, string Field, string Value);

// One row of a patch set's torrent_areas.csv: an area where Torrent can be called and ridden, also where the map's ground
// forbids it. The place, turn and size are in the same columns as a leash in arena_leash.csv, so they can be copied.
// EntityId is for events: common.emevd has one that turns on the overlay's Torrent icon in these areas.
public sealed record TorrentAreaRow(string Area, string Map, uint EntityId, string Shape, float X, float Y, float Z,
    float RotX, float RotY, float RotZ, float Width, float Depth, float Height);

// Applies a patch set's text, events and map changes to a finished package. ExtraModChanges uses parts of it on a mod's folder.
public static class PackagePatcher
{
    // Regions and parts in a patch set's donor maps (map/*.msb.dcx) are copied only if their name starts with this
    public const string DonorPrefix = "DIO_";

    internal static readonly string[] TextArchives = { "menu_dlc02.msgbnd.dcx", "item_dlc02.msgbnd.dcx" };

    // isExcluded says whether a game path is left out of this build (the player's preferences, for example)
    public static List<string> Apply(string packageDir, string vanillaDir, string setDir, Func<string, bool>? isExcluded = null)
    {
        var report = new List<string>();

        string packFolders = Path.Combine(setDir, "pack_folders.txt");
        if (File.Exists(packFolders))
        {
            report.AddRange(CopyPackFolders(packageDir, setDir, packFolders, isExcluded ?? (_ => false)));
        }

        string textCsv = Path.Combine(setDir, "text.csv");
        if (File.Exists(textCsv))
        {
            report.AddRange(ApplyTextList(packageDir, vanillaDir, textCsv));
        }

        string replaceCsv = Path.Combine(setDir, "text_replace.csv");
        if (File.Exists(replaceCsv))
        {
            List<PackageTextReplaceRow> replacements = CsvReaderUtils.Read<PackageTextReplaceRow>(replaceCsv);
            report.AddRange(GameLanguages.In(packageDir).Select(language => ReplaceInText(packageDir, language,
                GameLanguages.Translated<PackageTextReplaceRow>(replaceCsv, language) ?? replacements)));
        }

        // An empty list leaves the game's own loading screen tips alone
        string tipsCsv = Path.Combine(setDir, LoadingTips.ListFile);
        List<LoadingTipRow> tips = File.Exists(tipsCsv) ? CsvReaderUtils.Read<LoadingTipRow>(tipsCsv) : new List<LoadingTipRow>();
        if (tips.Count > 0)
        {
            foreach (string language in GameLanguages.In(packageDir))
            {
                report.Add(LoadingTips.Apply(packageDir, vanillaDir, language,
                    GameLanguages.Translated<LoadingTipRow>(tipsCsv, language) ?? tips));
            }
        }

        string eventDir = Path.Combine(setDir, "event");
        if (Directory.Exists(eventDir))
        {
            foreach (string donor in Directory.GetFiles(eventDir, "*.emevd.dcx"))
            {
                report.Add(MergeEvents(packageDir, donor));
            }
        }

        if (File.Exists(Path.Combine(setDir, RykardLava.MarkerFile)))
        {
            report.Add(RykardLava.Restore(packageDir));
        }

        if (File.Exists(Path.Combine(setDir, NpcInvaders.MarkerFile)))
        {
            report.Add(NpcInvaders.Apply(packageDir));
        }

        string talkDir = Path.Combine(setDir, "talk");
        if (Directory.Exists(talkDir))
        {
            report.AddRange(Directory.GetDirectories(talkDir).Select(mapTalk => ReplaceTalk(packageDir, mapTalk)));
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
        report.AddRange(PatchMaps(packageDir, vanillaDir, mapRows, donors));

        string leashCsv = Path.Combine(setDir, "arena_leash.csv");
        if (File.Exists(leashCsv))
        {
            report.AddRange(ApplyLeash(packageDir, vanillaDir, CsvReaderUtils.Read<ArenaLeashRow>(leashCsv)));
        }

        string torrentCsv = Path.Combine(setDir, "torrent_areas.csv");
        if (File.Exists(torrentCsv))
        {
            report.AddRange(AddTorrentAreas(packageDir, vanillaDir, CsvReaderUtils.Read<TorrentAreaRow>(torrentCsv)));
        }

        // Last, so the set's own events and the lines added above are converted too
        if (File.Exists(Path.Combine(setDir, "blinking_messages.txt")))
        {
            report.Add(ConvertMessageBoxes(packageDir, vanillaDir));
        }
        return report;
    }

    // talk/<map>/<script>.esd: each dialogue script replaces the one with the same name in the package's
    // script/talk/<map>.talkesdbnd.dcx. The archive's other scripts keep the randomizer's changes.
    private static string ReplaceTalk(string packageDir, string mapTalk)
    {
        string name = Path.GetFileName(mapTalk) + ".talkesdbnd.dcx";
        string target = Path.Combine(packageDir, "script", "talk", name);
        List<string> scripts = Directory.GetFiles(mapTalk, "*.esd").ToList();
        string list = string.Join(", ", scripts.Select(path => Path.GetFileName(path)));
        if (!File.Exists(target))
        {
            return $"{name}: not in the package, so {list} wasn't put in";
        }

        BND4 archive = BND4.Read(File.ReadAllBytes(target));
        foreach (string script in scripts)
        {
            string scriptName = Path.GetFileName(script);
            BinderFile file = archive.Files.FirstOrDefault(f =>
                Path.GetFileName(f.Name).Equals(scriptName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"{name} has no script called {scriptName}.");
            file.Bytes = File.ReadAllBytes(script);
        }
        File.WriteAllBytes(target, archive.Write());
        return $"{name}: {list} replaced";
    }

    // blinking_messages.txt (its contents don't matter): every plain message box (DisplayGenericDialog, OK/Cancel
    // with one or no buttons) in the package's event files and common_func becomes a blinking message, which
    // needs no button. Dialogs that set flags for the answer are left alone, since their events wait for those flags.
    // Each instruction is swapped in place, so no other instruction moves and no other file needs changing.
    private static string ConvertMessageBoxes(string packageDir, string vanillaDir)
    {
        string eventDir = Path.Combine(packageDir, "event");
        string commonFunc = Path.Combine(eventDir, "common_func.emevd.dcx");
        if (!File.Exists(commonFunc))
        {
            string vanilla = Path.Combine(vanillaDir, "event", "common_func.emevd.dcx");
            if (!File.Exists(vanilla))
            {
                throw new FileNotFoundException("common_func.emevd.dcx is in neither the package nor Resources/Vanilla/event.");
            }
            Directory.CreateDirectory(eventDir);
            File.Copy(vanilla, commonFunc);
        }

        int converted = 0, files = 0;
        foreach (string path in Directory.GetFiles(eventDir, "*.emevd.dcx"))
        {
            EMEVD emevd = EMEVD.Read(File.ReadAllBytes(path));
            int before = converted;
            foreach (EMEVD.Event ev in emevd.Events)
            {
                for (int i = 0; i < ev.Instructions.Count; i++)
                {
                    if (ToBlinkingMessage(ev, i))
                    {
                        converted++;
                    }
                }
            }
            if (converted > before)
            {
                File.WriteAllBytes(path, emevd.Write());
                files++;
            }
        }
        return $"Message boxes: {converted} made blinking messages, in {files} event files";
    }

    // DisplayGenericDialog (2007[01]: message, prompt type, buttons, entity, distance) becomes
    // DisplayBlinkingMessageWithPriority (2007[12]: message, priority 1, don't interrupt)
    private static bool ToBlinkingMessage(EMEVD.Event ev, int index)
    {
        EMEVD.Instruction instruction = ev.Instructions[index];
        if (instruction.Bank != 2007 || instruction.ID != 1 || instruction.ArgData.Length < 8)
        {
            return false;
        }

        // The prompt type and button count have to be written in the instruction, not passed in by a caller
        if (ev.Parameters.Any(p => p.InstructionIndex == index && p.TargetStartByte < 8 && p.TargetStartByte + p.ByteCount > 4))
        {
            return false;
        }
        short promptType = BitConverter.ToInt16(instruction.ArgData, 4);
        short buttons = BitConverter.ToInt16(instruction.ArgData, 6);
        if (promptType != 1 || (buttons != 1 && buttons != 6))   // OKCANCEL; OneButton or NoButtons
        {
            return false;
        }

        var data = new byte[8];
        Array.Copy(instruction.ArgData, 0, data, 0, 4);       // message ID
        BitConverter.GetBytes((short)1).CopyTo(data, 4);       // priority 1; byte 6 (shouldInterrupt) stays false
        instruction.ID = 12;
        instruction.ArgData = data;

        // A message ID passed in by a caller still lands at byte 0; parameters for the removed fields go
        ev.Parameters.RemoveAll(p => p.InstructionIndex == index && p.TargetStartByte >= 4);
        return true;
    }

    // pack_folders.txt: one "Pack/folder" or "Pack/file" per line (# starts a comment). Each is copied from
    // Resources/Packs into the same place in the package, over any file already there: Incursion/chr goes to chr,
    // Incursion/menu/01_000_fe.gfx to menu/01_000_fe.gfx. Files the build leaves out are skipped.
    private static List<string> CopyPackFolders(string packageDir, string setDir, string listPath, Func<string, bool> isExcluded)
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
            string relative = line[(slash + 1)..];
            IEnumerable<(string File, string GamePath)> files =
                File.Exists(source) ? new[] { (source, relative) }
                : Directory.Exists(source) ? Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                    .Select(file => (file, Path.Combine(relative, Path.GetRelativePath(source, file))))
                : throw new FileNotFoundException($"pack_folders.txt: {line} isn't in Resources/Packs.");

            int copied = 0, skipped = 0;
            foreach ((string file, string gamePath) in files)
            {
                if (isExcluded(gamePath))
                {
                    skipped++;
                    continue;
                }
                string target = Path.Combine(packageDir, gamePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
                copied++;
            }
            report.Add($"{line}: {copied} files copied" + (skipped > 0 ? $", {skipped} left out" : ""));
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
                string slug = Slug(row.Arena);
                AddRegion(msb, fileName, new MSBE.Region.Other(), $"DIO_Leash_{slug}", row.LeashId,
                    ShapeOf(row.Shape, row.Width, row.Depth, row.Height, $"arena_leash.csv: {row.Arena}"),
                    new Vector3(row.X, row.Y, row.Z), new Vector3(row.RotX, row.RotY, row.RotZ));
                AddRegion(msb, fileName, new MSBE.Region.Other(), $"DIO_LeashCenter_{slug}", row.CenterId, new MSB.Shape.Point(),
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

    // Adds the areas of torrent_areas.csv to their maps
    private static List<string> AddTorrentAreas(string packageDir, string vanillaDir, List<TorrentAreaRow> rows)
    {
        const uint ridingAllowed = 2; // 1 forbids it
        var report = new List<string>();
        foreach (var map in rows.GroupBy(r => r.Map, StringComparer.OrdinalIgnoreCase))
        {
            string fileName = map.Key + ".msb.dcx";
            MSBE msb = ReadMap(packageDir, vanillaDir, fileName, out string target);
            foreach (TorrentAreaRow row in map)
            {
                AddRegion(msb, fileName, new MSBE.Region.HorseRideOverride { OverrideType = ridingAllowed },
                    $"DIO_Torrent_{Slug(row.Area)}", row.EntityId,
                    ShapeOf(row.Shape, row.Width, row.Depth, row.Height, $"torrent_areas.csv: {row.Area}"),
                    new Vector3(row.X, row.Y, row.Z), new Vector3(row.RotX, row.RotY, row.RotZ));
            }
            WriteMap(msb, target);
            report.Add($"{fileName}: Torrent can be ridden at {string.Join(", ", map.Select(r => r.Area))}");
        }
        return report;
    }

    private static string Slug(string name) => new(name.Where(char.IsLetterOrDigit).ToArray());

    private static MSB.Shape ShapeOf(string shape, float width, float depth, float height, string where) => shape switch
    {
        "Cylinder" => new MSB.Shape.Cylinder(width, height),
        "Box" => new MSB.Shape.Box(width, depth, height),
        "Sphere" => new MSB.Shape.Sphere(width),
        _ => throw new InvalidDataException($"{where} has shape '{shape}'."),
    };

    // Fills in a new region and adds it, with the map's usual values for the fields Smithbox doesn't show
    private static void AddRegion(MSBE msb, string fileName, MSBE.Region region, string name, uint entityId, MSB.Shape shape,
        Vector3 position, Vector3 rotation)
    {
        List<MSBE.Region> regions = msb.Regions.GetEntries();
        if (msb.Parts.GetEntries().Any(p => p.EntityID == entityId) || regions.Any(r => r.EntityID == entityId))
        {
            throw new InvalidDataException($"{fileName} already uses entity ID {entityId}; pick another in Smithbox and export again.");
        }
        MSBE.Region? like = regions.OfType<MSBE.Region.Other>().FirstOrDefault() ?? regions.FirstOrDefault();
        region.Name = name;
        region.EntityID = entityId;
        region.Shape = shape;
        region.Position = position;
        region.Rotation = rotation;
        region.RegionID = regions.Count == 0 ? 0 : regions.Max(r => r.RegionID) + 1;
        region.MapID = like?.MapID ?? -1;
        region.Unk40 = like?.Unk40 ?? 0;
        region.UnkE08 = like?.UnkE08 ?? 0;
        region.UnkS04 = like?.UnkS04 ?? 0;
        region.UnkS0C = like?.UnkS0C ?? 0;
        msb.Regions.Add(region);
    }

    // A text.csv, in every language the package has
    internal static List<string> ApplyTextList(string packageDir, string vanillaDir, string textCsv)
    {
        var report = new List<string>();
        List<PackageTextRow> english = CsvReaderUtils.Read<PackageTextRow>(textCsv);
        foreach (string language in GameLanguages.In(packageDir))
        {
            // Lines without a translation stay English. That beats the game's own text, which says something else.
            List<PackageTextRow> translated = GameLanguages.Translated<PackageTextRow>(textCsv, language) ?? new();
            report.Add(ApplyText(packageDir, vanillaDir, language, english
                .Select(row => translated.FirstOrDefault(t => t.Id == row.Id
                    && t.File.Equals(row.File, StringComparison.OrdinalIgnoreCase)) ?? row).ToList()));
        }
        return report;
    }

    // For words that are part of longer texts, like the equipment the randomizer lists under each starting class
    private static string ReplaceInText(string packageDir, string language, List<PackageTextReplaceRow> rows)
    {
        int changed = 0;
        foreach (string path in TextArchives.Select(name => Path.Combine(packageDir, "msg", language, name)).Where(File.Exists))
        {
            BND4 archive = BND4.Read(File.ReadAllBytes(path));
            int before = changed;
            foreach (BinderFile file in archive.Files.Where(f => f.Name.EndsWith(".fmg", StringComparison.OrdinalIgnoreCase)))
            {
                FMG fmg = FMG.Read(file.Bytes);
                int inFile = 0;
                foreach (FMG.Entry entry in fmg.Entries.Where(e => !string.IsNullOrEmpty(e.Text)))
                {
                    string text = rows.Aggregate(entry.Text, (t, row) => t.Replace(row.From, row.To));
                    if (text != entry.Text)
                    {
                        entry.Text = text;
                        inFile++;
                    }
                }
                if (inFile > 0)
                {
                    file.Bytes = fmg.Write();
                    changed += inFile;
                }
            }
            if (changed > before)
            {
                File.WriteAllBytes(path, archive.Write());
            }
        }
        return $"{language}: {string.Join(", ", rows.Select(row => $"{row.From} to {row.To}"))}: in {changed} texts";
    }

    // Each row goes to whichever archive (menu or item text) contains its text file.
    // The package's archive is used if it has one, otherwise the vanilla copy in Resources/Vanilla.
    private static string ApplyText(string packageDir, string vanillaDir, string language, List<PackageTextRow> rows)
    {
        var archives = new List<(string Name, BND4 Bnd)>();
        foreach (string name in TextArchives)
        {
            string packaged = Path.Combine(packageDir, "msg", language, name);
            string vanilla = Path.Combine(vanillaDir, "msg", language, name);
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
            if (match.File == null && language != GameLanguages.English)
            {
                continue; // the package may have only some of a language's text
            }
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
            string target = Path.Combine(packageDir, "msg", language, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bnd.Write());
        }
        return $"{language}: {rows.Count} text entries ({string.Join(", ", changed)})";
    }

    // Adds or replaces events by ID, and adds the donor's event 0 lines to the real event 0
    internal static string MergeEvents(string packageDir, string donorPath)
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

    // Every map named in map_patches.csv or with a donor, and every other version of it. A map can have versions
    // the game swaps between, like m61_44_45_00 and m61_44_45_10 (Romina's church after a reload): same first three
    // numbers, different last one. Each version gets the _00 version's rows and donor as well as its own, so a fix
    // made once holds in every version. A version with its own donor uses that instead. Rows that come from the _00
    // version may match nothing in another version; those are skipped instead of failing.
    private static List<string> PatchMaps(string packageDir, string vanillaDir, List<MapPatchRow> mapRows,
        Dictionary<string, string> donors)
    {
        var report = new List<string>();
        List<string> named = mapRows.Select(r => r.Map).Concat(donors.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string mapFolder = Path.Combine(packageDir, "map", "MapStudio");

        foreach (IGrouping<string, string> family in named.GroupBy(MapFamily, StringComparer.OrdinalIgnoreCase))
        {
            string baseMap = family.Key + "00";
            List<MapPatchRow> baseRows = RowsFor(mapRows, baseMap);
            string? baseDonor = donors.GetValueOrDefault(baseMap);

            // The named versions, plus any other version of the map the package has
            IEnumerable<string> inPackage = Directory.Exists(mapFolder)
                ? Directory.GetFiles(mapFolder, family.Key + "??.msb.dcx")
                    .Select(path => Path.GetFileName(path))
                    .Where(name => name.EndsWith(".msb.dcx", StringComparison.OrdinalIgnoreCase))
                    .Select(name => name[..^".msb.dcx".Length])
                : Enumerable.Empty<string>();
            List<string> versions = family.Concat(inPackage).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(map => map, StringComparer.OrdinalIgnoreCase).ToList();

            foreach (string map in versions)
            {
                bool isBase = map.Equals(baseMap, StringComparison.OrdinalIgnoreCase);
                List<MapPatchRow> ownRows = RowsFor(mapRows, map);
                List<MapPatchRow> inherited = isBase ? new List<MapPatchRow>() : baseRows;
                string? donor = donors.GetValueOrDefault(map) ?? (isBase ? null : baseDonor);
                if (ownRows.Count == 0 && inherited.Count == 0 && donor == null)
                {
                    continue;
                }
                report.Add(PatchMap(packageDir, vanillaDir, map, ownRows, inherited, donor)
                    + (isBase || donors.ContainsKey(map) || baseDonor == null ? "" : $" (with {baseMap}'s donor)"));
            }
        }
        return report;
    }

    // "m61_44_45_10" -> "m61_44_45_"
    private static string MapFamily(string map) => map.Length > 2 ? map[..^2] : map;

    private static List<MapPatchRow> RowsFor(List<MapPatchRow> rows, string map) =>
        rows.Where(r => r.Map.Equals(map, StringComparison.OrdinalIgnoreCase)).ToList();

    // One map, in three passes: "Remove" rows delete entries, then the donor's DIO_ entries are added (so a
    // "*" removal never takes them), then the other rows change fields. Edits the package's copy of the map,
    // so the randomizer's changes survive. Inherited rows (from the map's _00 version) may match nothing.
    private static string PatchMap(string packageDir, string vanillaDir, string map, List<MapPatchRow> ownRows,
        List<MapPatchRow> inheritedRows, string? donorPath)
    {
        var rows = ownRows.Select(row => (Row: row, Strict: true))
            .Concat(inheritedRows.Select(row => (Row: row, Strict: false))).ToList();
        string fileName = map + ".msb.dcx";
        MSBE msb = ReadMap(packageDir, vanillaDir, fileName, out string target);
        var done = new List<string>();

        int removed = 0;
        foreach (var (row, strict) in rows.Where(r => IsRemove(r.Row)))
        {
            foreach (MSBE.Entry entry in Find(msb, map, row, strict))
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
        foreach (var (row, strict) in rows.Where(r => !IsRemove(r.Row)))
        {
            foreach (MSBE.Entry entry in Find(msb, map, row, strict))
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

    // The parts and regions a row means. A row of the map's own that matches nothing is an error, so typos don't
    // pass silently; a row inherited from the _00 version just matches nothing.
    private static List<MSBE.Entry> Find(MSBE msb, string map, MapPatchRow row, bool strict = true)
    {
        List<MSBE.Entry> matches = msb.Parts.GetEntries().Cast<MSBE.Entry>().Concat(msb.Regions.GetEntries())
            .Where(e => e.GetType().Name.Equals(row.PartType, StringComparison.OrdinalIgnoreCase) && Matches(e, row.Name))
            .ToList();
        if (matches.Count == 0 && strict)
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