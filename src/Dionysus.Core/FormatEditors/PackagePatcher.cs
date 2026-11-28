// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's text.csv: which text file, which entry, and its new text
public sealed record PackageTextRow(string File, int Id, string Value);

// Applies a patch set's text and events to a finished package
public static class PackagePatcher
{
    private static readonly string[] TextArchives = { "menu_dlc02.msgbnd.dcx", "item_dlc02.msgbnd.dcx" };

    public static List<string> Apply(string packageDir, string vanillaDir, string setDir)
    {
        var report = new List<string>();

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
        return report;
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
}