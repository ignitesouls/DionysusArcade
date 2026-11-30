// SPDX-License-Identifier: GPL-3.0-only
namespace Dionysus.Core.Rando;

// Imported copies of Matt's randomizer output. Each seed has its own folder:
//   game/     the randomized game files (regulation.bin, event/, map/, msg/, ...)
//   helper/   RandomizerHelper.dll and its config, as the randomizer had them
//   spoiler/  the spoiler log (never copied into the package)
public static class RandomizerSeeds
{
    // Set by the app at startup
    public static string Folder { get; set; } = "";

    // Top-level folders of a mod package. Everything else in the randomizer's folder is the randomizer itself.
    private static readonly string[] GameFolders =
        { "action", "asset", "chr", "event", "map", "menu", "msg", "other", "parts", "script", "sd", "sfx" };

    public sealed record ImportResult(string Name, int FileCount, bool HelperFound, bool SpoilerFound, List<string> Skipped);

    public static IReadOnlyList<string> Names() =>
        Directory.Exists(Folder)
            ? Directory.GetDirectories(Folder).Select(d => Path.GetFileName(d)!).Order(StringComparer.OrdinalIgnoreCase).ToList()
            : new List<string>();

    public static string GameFiles(string name) => Path.Combine(Folder, name, "game");
    public static string HelperFiles(string name) => Path.Combine(Folder, name, "helper");

    // Set by the app at startup: Resources/BAR/Configurations
    public static string BarConfigFolder { get; set; } = "";

    public static IReadOnlyList<string> BarConfigNames() =>
        Directory.Exists(BarConfigFolder)
            ? Directory.GetFiles(BarConfigFolder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order().ToList()
            : new List<string>();

    public static ImportResult Import(string randomizerDir, string? name = null)
    {
        // Accept the randomizer's own folder, or the folder that contains it
        if (!File.Exists(Path.Combine(randomizerDir, "regulation.bin"))
            && File.Exists(Path.Combine(randomizerDir, "randomizer", "regulation.bin")))
        {
            randomizerDir = Path.Combine(randomizerDir, "randomizer");
        }
        if (!File.Exists(Path.Combine(randomizerDir, "regulation.bin")))
        {
            throw new FileNotFoundException(
                "No regulation.bin found. Pick the randomizer's folder (where EldenRingRandomizer.exe is) after randomizing a seed.");
        }

        name ??= DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
        if (Directory.Exists(Path.Combine(Folder, name))) name += DateTime.Now.ToString("_fff");
        string seedDir = Path.Combine(Folder, name);
        string gameDir = Path.Combine(seedDir, "game");
        Directory.CreateDirectory(gameDir);

        // The game files
        File.Copy(Path.Combine(randomizerDir, "regulation.bin"), Path.Combine(gameDir, "regulation.bin"));
        int count = 1;
        foreach (string folder in GameFolders)
        {
            string source = Path.Combine(randomizerDir, folder);
            if (!Directory.Exists(source)) continue;
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(gameDir, Path.GetRelativePath(randomizerDir, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination);
                count++;
            }
        }

        // Everything left at the top level is the randomizer program; listed so nothing is dropped unnoticed
        List<string> skipped = Directory.GetFileSystemEntries(randomizerDir)
            .Select(entry => Path.GetFileName(entry)!)
            .Where(entry => !entry.Equals("regulation.bin", StringComparison.OrdinalIgnoreCase)
                && !GameFolders.Contains(entry, StringComparer.OrdinalIgnoreCase))
            .ToList();

        // RandomizerHelper and its config, wherever the randomizer keeps them
        string helperDir = Path.Combine(seedDir, "helper");
        Directory.CreateDirectory(helperDir);
        bool helperFound = false;
        foreach (string fileName in new[] { "RandomizerHelper.dll", "RandomizerHelper_config.ini" })
        {
            string? found = FindOutsideGameFolders(randomizerDir, fileName);
            if (found == null) continue;
            File.Copy(found, Path.Combine(helperDir, fileName));
            helperFound |= fileName.EndsWith(".dll");
        }

        // The newest spoiler log
        bool spoilerFound = false;
        string logs = Path.Combine(randomizerDir, "spoiler_logs");
        if (Directory.Exists(logs))
        {
            FileInfo? newest = new DirectoryInfo(logs).GetFiles().OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
            if (newest != null)
            {
                string spoilerDir = Path.Combine(seedDir, "spoiler");
                Directory.CreateDirectory(spoilerDir);
                newest.CopyTo(Path.Combine(spoilerDir, newest.Name));
                spoilerFound = true;
            }
        }

        return new ImportResult(name, count, helperFound, spoilerFound, skipped);
    }

    private static string? FindOutsideGameFolders(string randomizerDir, string fileName)
    {
        string top = Path.Combine(randomizerDir, fileName);
        if (File.Exists(top)) return top;

        return Directory.GetDirectories(randomizerDir)
            .Where(dir => !GameFolders.Contains(Path.GetFileName(dir), StringComparer.OrdinalIgnoreCase)
                && !Path.GetFileName(dir).Equals("spoiler_logs", StringComparison.OrdinalIgnoreCase))
            .SelectMany(dir => Directory.EnumerateFiles(dir, fileName, SearchOption.AllDirectories))
            .FirstOrDefault();
    }
}