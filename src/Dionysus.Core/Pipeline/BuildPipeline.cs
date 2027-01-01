// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Modules;
using Dionysus.Core.Options;
using Dionysus.Core.Workspace;
using UniversalReplacementRandomizer;
using System.Text;

namespace Dionysus.Core.Pipeline;

public sealed record BuildResult(int Seed, Dictionary<string, List<string>> Report, Dictionary<string, string> Outputs);

public static class BuildPipeline
{
    // The same seed with the same settings gives the same result within one app version.
    // Update this with each release.
    public const string SeedPrefix = "dionysus-v" + AppInfo.Version;


    public const string Me3Folder = "me3-v0.8.0";
    public const string ProfileFile = "dionysus.me3";
    private const string PackageFolder = "package";
    private const string ExtraModsFolder = "mods";
    private const string ExtraModFilesFolder = "files";
    private const string ExtraModChangesFolder = "changes";

    public static BuildResult Run(string resourcesRoot, int? seed, IReadOnlyDictionary<string, object?> overrides)
    {
        string me3Dir = Path.Combine(resourcesRoot, Me3Folder);
        string packageDir = Path.Combine(me3Dir, PackageFolder);

        var options = new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), overrides);
        List<IModule> active = ModuleRegistry.All.Where(m => m.IsActive(options)).ToList();

        // Packs requested by the active modules, in module order.
        // When two packs contain the same file, the later one wins.
        List<string> packs = active
            .SelectMany(m => m.Packs(options))
            .Select(name => Path.Combine(resourcesRoot, "Packs", name))
            .ToList();

        // Pack files the active modules want left out, e.g. ones that break Matt's randomizer
        var excludedFiles = new HashSet<string>(
            active.SelectMany(m => m.ExcludedFiles(options)).Select(NormalizeGamePath),
            StringComparer.OrdinalIgnoreCase);

        // Param patch files requested by the active modules, applied in module order
        List<string> paramPatches = active
            .SelectMany(m => m.ParamPatches(options))
            .Select(name => Path.Combine(resourcesRoot, "ParamPatches", name))
            .ToList();

        // Text patch files requested by the active modules, applied in module order
        List<string> textPatches = active
            .SelectMany(m => m.TextPatches(options))
            .Select(name => Path.Combine(resourcesRoot, "TextPatches", name))
            .ToList();

        // Patch sets whose weapon buffs are on, and what the buffs changed (filled in when the regulation opens)
        string defsFolder = Path.Combine(resourcesRoot, "Defs");
        List<string> weaponBuffSets = active
            .SelectMany(m => m.WeaponBuffSets(options))
            .Select(name => Path.Combine(resourcesRoot, "PatchSets", name))
            .ToList();
        var weaponBuffReport = new List<string>();

        // Patch sets with a list of enemies that never have golden eyes, and how many that was
        List<string> goldenEyesLists = active
            .SelectMany(m => m.PatchSets(options))
            .Select(name => Path.Combine(resourcesRoot, "PatchSets", name, GoldenEyes.ListFile))
            .Where(File.Exists)
            .ToList();
        var goldenEyesReport = new List<string>();

        // Weapon scaling as a letter and a number: a new table in the menu params
        bool scalingNumbers = options.GetBool(ScalingNumbersModule.Enabled);

        // Native DLLs requested by the active modules
        List<string> natives = active.SelectMany(m => m.Natives(options)).Distinct().ToList();

        // Extra mods requested by the active modules
        List<string> extraMods = active.SelectMany(m => m.ExtraMods(options)).Distinct().ToList();

        // File sources, highest priority first: packs (last one first), then the bundled vanilla files
        var sources = new List<string>();
        for (int i = packs.Count - 1; i >= 0; i--)
        {
            sources.Add(packs[i]);
        }
        sources.Add(Path.Combine(resourcesRoot, "Vanilla"));

        var context = new BuildContext
        {
            Files = new GameFiles(sources, paramPatches, textPatches, defsFolder, regulation =>
            {
                foreach (string list in goldenEyesLists)
                {
                    goldenEyesReport.AddRange(GoldenEyes.Remove(regulation, list, defsFolder));
                }
                foreach (string setDir in weaponBuffSets)
                {
                    weaponBuffReport.AddRange(WeaponBuffs.Apply(regulation, setDir,
                        Path.Combine(resourcesRoot, "GameData", "AllWeapons.csv"), defsFolder));
                }
                if (scalingNumbers)
                {
                    ScalingNumbers.AddTable(regulation, defsFolder);
                }
            }),
            Randomizer = new OptimizedReplacementRandomizer(SeedPrefix, seed),
            Options = options,
            ResourcesRoot = resourcesRoot
        };

        // Open the regulation now if there are patches, so they reach the package even when no module edits params
        if (paramPatches.Count > 0 || weaponBuffSets.Count > 0 || goldenEyesLists.Count > 0 || scalingNumbers)
        {
            _ = context.Params;
        }
        if (goldenEyesReport.Count > 0)
        {
            context.Report["Golden eyes"] = goldenEyesReport;
        }
        if (weaponBuffReport.Count > 0)
        {
            context.Report["Weapon buffs"] = weaponBuffReport;
        }

        if (textPatches.Count > 0)
        {
            _ = context.MenuText;
        }

        foreach (IModule module in active)
        {
            module.Apply(context);
        }

        // Output: clear the package, copy the packs, then write the edited files on top
        ClearFolder(packageDir);
        foreach (string pack in packs)
        {
            CopyFolder(pack, packageDir, excludedFiles);
        }
        context.Files.WriteAll(packageDir);

        // Patch sets: text and events applied to the finished package
        foreach (string set in active.SelectMany(m => m.PatchSets(options)))
        {
            context.Report[$"Patch set {set}"] = PackagePatcher.Apply(packageDir,
                Path.Combine(resourcesRoot, "Vanilla"), Path.Combine(resourcesRoot, "PatchSets", set),
                gamePath => IsExcluded(NormalizeGamePath(gamePath), excludedFiles));
        }

        // Weapon changes that need more than params: models, animations, scripts
        foreach (string setDir in weaponBuffSets)
        {
            List<string> files = WeaponFiles.Apply(packageDir, setDir);
            if (files.Count > 0)
            {
                context.Report["Weapon files"] = files;
            }
        }

        List<string> extraReport = CopyExtraMods(resourcesRoot, me3Dir, extraMods, out List<string> extraCopied);
        if (extraReport.Count > 0)
        {
            context.Report["Extra mods"] = extraReport;
        }

        foreach (IModule module in active)
        {
            module.Finish(context);
        }

        // The last step that changes files: extra mods that change files the seed has too start from the seed's
        // finished ones
        foreach (string mod in extraCopied)
        {
            List<string> changes = ExtraModChanges.Apply(resourcesRoot, packageDir,
                Path.Combine(resourcesRoot, "ExtraMods", mod, ExtraModChangesFolder),
                Path.Combine(me3Dir, ExtraModsFolder, mod));
            if (changes.Count > 0)
            {
                context.Report[$"Extra mod {mod}"] = changes;
            }
        }

        // The scaling numbers start from the finished texts of the seed or of the winter mod, and load last
        string modsDir = Path.Combine(me3Dir, ExtraModsFolder);
        if (extraCopied.Remove(ScalingNumbers.ModFolder))
        {
            string folder = ScalingNumbers.AddNumbers(packageDir, modsDir, extraCopied);
            extraCopied.Add(folder);
            context.Report["Scaling numbers"] = new List<string> { $"In {ExtraModsFolder}/{folder}" };
        }

        // The boss HP bars, out of the package into a folder of their own. Matt's randomizer only knows the package, so in a
        // build that it finishes they stay there.
        string hpOverlay = Path.Combine(packageDir, PreferencesModule.HpOverlayFile);
        if (File.Exists(hpOverlay) && !options.GetBool("randomizer.enabled"))
        {
            string target = Path.Combine(modsDir, PreferencesModule.HpOverlayFolder, PreferencesModule.HpOverlayFile);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(hpOverlay, target);
            extraCopied.Add(PreferencesModule.HpOverlayFolder);
            context.Report["Health bar markers"] = new List<string> { $"In {ExtraModsFolder}/{PreferencesModule.HpOverlayFolder}" };
        }

        WriteMe3Profile(me3Dir, natives, extraCopied, options.GetBool(ModEngineModule.OwnSave) ? SaveFileName(context) : null);

        foreach (IModule module in active)
        {
            module.Record(context);
        }

        // Paths the randomizer panel shows: the mod folder, and the overlay DLL if this build loads one
        context.Outputs["modfolder"] = packageDir;
        string? overlay = natives.FirstOrDefault(n =>
            Path.GetFileName(n).Equals("er_overlay.dll", StringComparison.OrdinalIgnoreCase));
        if (overlay != null)
        {
            context.Outputs["overlay"] = Path.GetFullPath(Path.Combine(me3Dir, overlay));
        }

        return new BuildResult(context.Randomizer.GetBaseSeed(), context.Report, context.Outputs);
    }

    // Copies Resources/ExtraMods/<name>/files to mods/<name> in the Mod Engine folder. A mod whose files aren't there is
    // left out of the build instead of failing it. Its changes to the seed's own files come later (ExtraModChanges).
    private static List<string> CopyExtraMods(string resourcesRoot, string me3Dir, IReadOnlyList<string> names,
        out List<string> copied)
    {
        string packageDir = Path.Combine(me3Dir, PackageFolder);
        string modsDir = Path.Combine(me3Dir, ExtraModsFolder);
        ClearFolder(modsDir);

        copied = new List<string>();
        var report = new List<string>();
        foreach (string name in names)
        {
            string source = Path.Combine(resourcesRoot, "ExtraMods", name, ExtraModFilesFolder);
            string target = Path.Combine(modsDir, name);
            if (Directory.Exists(source))
            {
                CopyFolder(source, target, new HashSet<string>());
            }
            List<string> files = Directory.Exists(target)
                ? Directory.GetFiles(target, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(target, f)).ToList()
                : new List<string>();
            if (files.Count == 0)
            {
                report.Add($"{name}: left out, there are no files in Resources/ExtraMods/{name}/{ExtraModFilesFolder} (see ExtraMods/README.md)");
                continue;
            }

            copied.Add(name);
            report.Add($"{name}: {files.Count} files in {ExtraModsFolder}/{name}");
            List<string> shared = files.Where(f => File.Exists(Path.Combine(packageDir, f))).ToList();
            if (shared.Count > 0)
            {
                report.Add($"{name}: these files are in the package too, and the game loads this mod's: {string.Join(", ", shared)}");
            }
        }
        return report;
    }

    // The save file of this build's seed, named after the build seed and the randomizer seed if there is one, so building
    // the same seed again keeps its characters. bin/prepare-save.ps1 makes the file, and finds old ones by "dionysus-".
    private static string SaveFileName(BuildContext context)
    {
        string name = $"dionysus-{context.Randomizer.GetBaseSeed()}";
        if (context.Outputs.TryGetValue("rando_seed", out string? randoSeed) && randoSeed.Length > 0)
        {
            name += "-" + string.Concat(randoSeed.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_'));
        }
        return name + ".sl2";
    }

    // Writes the Mod Engine 3 profile for this build: the package folder, the extra mods and the requested natives.
    // Mod Engine skips a package whose folder is missing, so an extra mod can be deleted without touching the profile.
    // When two packages have the same file, the later one's is loaded, so the extra mods come after the package.
    private static void WriteMe3Profile(string me3Dir, IReadOnlyList<string> natives, IReadOnlyList<string> extraMods,
        string? saveFile)
    {
        var profile = new StringBuilder();
        profile.AppendLine("profileVersion = \"v1\"");
        if (saveFile != null)
        {
            profile.AppendLine($"savefile = \"{saveFile}\"");
        }
        profile.AppendLine();
        profile.AppendLine("[[supports]]");
        profile.AppendLine("game = \"eldenring\"");
        profile.AppendLine();
        profile.AppendLine("[[package]]");
        profile.AppendLine("id = \"dionysus\"");
        profile.AppendLine($"path = \"{PackageFolder}\"");

        foreach (string mod in extraMods)
        {
            profile.AppendLine();
            profile.AppendLine("[[package]]");
            profile.AppendLine($"id = \"{mod}\"");
            profile.AppendLine($"path = \"{ExtraModsFolder}/{mod}\"");
        }

        foreach (string native in natives)
        {
            profile.AppendLine();
            profile.AppendLine("[[natives]]");
            profile.AppendLine($"path = '{native}'");
        }

        File.WriteAllText(Path.Combine(me3Dir, ProfileFile), profile.ToString());
    }

    private static void ClearFolder(string folder)
    {
        Directory.CreateDirectory(folder);

        foreach (string file in Directory.GetFiles(folder))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }

        foreach (string dir in Directory.GetDirectories(folder))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void CopyFolder(string source, string target, IReadOnlySet<string> excludedFiles)
    {
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException($"Resource pack not found: {source}");
        }

        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string relativePath = Path.GetRelativePath(source, file);
            if (IsEditorFile(relativePath) || IsExcluded(NormalizeGamePath(relativePath), excludedFiles))
            {
                continue;
            }

            string destination = Path.Combine(target, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    // Editor leftovers in a pack never go into the package: Smithbox's .smithbox, recovery and project.json,
    // backups (.bak, .prev) and DarkScript sources (.js)
    private static readonly string[] EditorTopLevel = { "recovery", "project.json" };
    private static readonly string[] EditorExtensions = { ".bak", ".prev", ".js" };

    private static bool IsEditorFile(string relativePath)
    {
        string[] parts = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(part => part.StartsWith('.'))
            || EditorTopLevel.Contains(parts[0], StringComparer.OrdinalIgnoreCase)
            || EditorExtensions.Contains(Path.GetExtension(relativePath), StringComparer.OrdinalIgnoreCase);
    }

    // An entry ending in "/" excludes a whole folder; anything else excludes one file
    private static bool IsExcluded(string gamePath, IReadOnlySet<string> excluded) =>
        excluded.Contains(gamePath)
        || excluded.Any(entry => entry.EndsWith('/') && gamePath.StartsWith(entry, StringComparison.OrdinalIgnoreCase));

    // "map\MapStudio\x.msb.dcx" and "map/mapstudio/x.msb.dcx" should count as the same file
    private static string NormalizeGamePath(string path) => path.Replace('\\', '/').TrimStart('/');
}