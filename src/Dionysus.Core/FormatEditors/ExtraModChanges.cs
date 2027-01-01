// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using Dionysus.Core.Randomization;
using Dionysus.Core.Workspace;

namespace Dionysus.Core.FormatEditors;

// The changes an extra mod makes to files a seed has too: its params, text and events. Mod Engine loads only one copy of
// a file, and an extra mod's copy wins over the package's. So the mod's copy is made here, from the seed's finished file
// plus the mod's changes. Without the mod's folder, the game loads the package's own file, as if the mod never existed.
//
// Resources/ExtraMods/<name>/changes can hold:
//   params.csv       param changes, as in Resources/ParamPatches
//   pickup_glow.csv  colors of items on the floor (PickupGlow)
//   text.csv         text, as in a patch set (text.fr.csv for French)
//   names.csv        new names for weapons and skills (ItemNames; names.fr.csv for French)
//   loading_tips.csv loading screen tips (LoadingTips; loading_tips.fr.csv for French)
//   event/           events to add or replace, as in a patch set
//
// The files this makes only fit the seed they were made for, so a mod's folder can't be moved to another seed.
public static class ExtraModChanges
{
    // Runs at the very end of a build. targetDir: the mod's folder next to the package.
    public static List<string> Apply(string resourcesRoot, string packageDir, string changesDir, string targetDir)
    {
        var report = new List<string>();
        if (!Directory.Exists(changesDir))
        {
            return report;
        }
        string vanillaDir = Path.Combine(resourcesRoot, "Vanilla");

        string paramCsv = Path.Combine(changesDir, "params.csv");
        bool glow = File.Exists(Path.Combine(changesDir, PickupGlow.ListFile));
        if (File.Exists(paramCsv) || glow)
        {
            var files = new GameFiles(new[] { packageDir, vanillaDir },
                File.Exists(paramCsv) ? new[] { paramCsv } : Array.Empty<string>(), Array.Empty<string>(),
                Path.Combine(resourcesRoot, "Defs"));
            _ = files.Params; // opens the regulation and applies params.csv
            if (glow)
            {
                report.AddRange(PickupGlow.Apply(files, changesDir));
            }
            files.WriteAll(targetDir);

            // Shows which version of the list a build used
            if (File.Exists(paramCsv))
            {
                List<string> lines = File.ReadLines(paramCsv).Skip(1).Where(line => line.Trim().Length > 0).ToList();
                report.Add($"params.csv: {lines.Count} lines, for {string.Join(", ", lines.Select(line => line.Split(',')[0]).Distinct())}");
            }
        }

        string textCsv = Path.Combine(changesDir, "text.csv");
        bool names = File.Exists(Path.Combine(changesDir, ItemNames.ListFile));
        // An empty list leaves the game's own loading screen tips alone
        string tipsCsv = Path.Combine(changesDir, LoadingTips.ListFile);
        List<LoadingTipRow> tips = File.Exists(tipsCsv) ? CsvReaderUtils.Read<LoadingTipRow>(tipsCsv) : new List<LoadingTipRow>();
        if (File.Exists(textCsv) || names || tips.Count > 0)
        {
            List<string> archives = GameLanguages.In(packageDir)
                .SelectMany(language => PackagePatcher.TextArchives.Select(name => Path.Combine("msg", language, name)))
                .Where(gamePath => CopyFromPackage(packageDir, targetDir, gamePath)).ToList();
            if (File.Exists(textCsv))
            {
                report.AddRange(PackagePatcher.ApplyTextList(targetDir, vanillaDir, textCsv, skipMissing: true));
            }
            if (names)
            {
                report.AddRange(ItemNames.Apply(targetDir, changesDir));
            }
            if (tips.Count > 0)
            {
                report.AddRange(GameLanguages.In(targetDir).Select(language => LoadingTips.Apply(targetDir, vanillaDir, language,
                    GameLanguages.Translated<LoadingTipRow>(tipsCsv, language) ?? tips)));
            }

            // Archives none of the changes were in
            foreach (string gamePath in archives)
            {
                string copy = Path.Combine(targetDir, gamePath);
                if (File.ReadAllBytes(copy).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(packageDir, gamePath))))
                {
                    File.Delete(copy);
                }
            }
        }

        string eventDir = Path.Combine(changesDir, "event");
        if (Directory.Exists(eventDir))
        {
            foreach (string events in Directory.GetFiles(eventDir, "*.emevd.dcx"))
            {
                string name = Path.GetFileName(events);
                report.Add(CopyFromPackage(packageDir, targetDir, Path.Combine("event", name))
                    ? PackagePatcher.MergeEvents(targetDir, events)
                    : $"{name}: not in this build's package, so its changes are left out");
            }
        }
        return report;
    }

    // Returns false if the package doesn't have the file
    private static bool CopyFromPackage(string packageDir, string targetDir, string gamePath)
    {
        string source = Path.Combine(packageDir, gamePath);
        if (!File.Exists(source))
        {
            return false;
        }
        string copy = Path.Combine(targetDir, gamePath);
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(source, copy, overwrite: true);
        return true;
    }
}
