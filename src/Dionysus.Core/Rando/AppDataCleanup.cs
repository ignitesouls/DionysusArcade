// SPDX-License-Identifier: GPL-3.0-only
namespace Dionysus.Core.Rando;

public sealed record CleanupResult(int SeedsRemoved, long BytesFreed);

// Clears out %AppData%\DionysusArcade:
//   - seeds beyond the newest `keep` (and any named in `protect`). Each one's small records (spoiler logs, the
//     Dionysus spoiler, BAR notes, the options file) are kept first in SeedRecords\<seed>, so nothing to settle
//     a race dispute is lost; only the game files go.
//   - randomizer runs left behind by a crash, once they're a day old
//   - unpacked copies of Matt's randomizer zips that Settings no longer points to
// Files that are in use are skipped rather than failing.
public static class AppDataCleanup
{
    private static readonly string[] RecordFolders = { "spoiler", "dionysus", "bar", "options" };

    public static string RecordsFolder =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(RandomizerSeeds.Folder))!, "SeedRecords");

    public static CleanupResult Run(int keep, IEnumerable<string?> protect, string? randomizerSource)
    {
        int removed = 0;
        long freed = 0;
        var protectedNames = new HashSet<string>(protect.OfType<string>().Where(n => n.Length > 0),
            StringComparer.OrdinalIgnoreCase);

        // Old seeds, newest first
        if (Directory.Exists(RandomizerSeeds.Folder))
        {
            IEnumerable<string> old = Directory.GetDirectories(RandomizerSeeds.Folder)
                .OrderByDescending(Directory.GetCreationTimeUtc)
                .Skip(Math.Max(0, keep))
                .Where(dir => !protectedNames.Contains(Path.GetFileName(dir)));
            foreach (string seed in old)
            {
                CopyRecords(seed, Path.Combine(RecordsFolder, Path.GetFileName(seed)));
                long size = Size(seed);
                if (TryDelete(seed))
                {
                    removed++;
                    freed += size;
                }
            }
        }

        if (Directory.Exists(MattRandomizer.WorkFolder))
        {
            // Runs are deleted when they finish, so any still here crashed. A day's wait keeps a running batch safe.
            string runs = Path.Combine(MattRandomizer.WorkFolder, "runs");
            if (Directory.Exists(runs))
            {
                foreach (string run in Directory.GetDirectories(runs)
                    .Where(dir => Directory.GetCreationTimeUtc(dir) < DateTime.UtcNow.AddDays(-1)))
                {
                    long size = Size(run);
                    if (TryDelete(run))
                    {
                        freed += size;
                    }
                }
            }

            // Unpacked zips: the same name MattRandomizer.Prepare gives the one Settings points to is kept
            string? current = null;
            if (randomizerSource != null && File.Exists(randomizerSource)
                && randomizerSource.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var info = new FileInfo(randomizerSource);
                current = $"{Path.GetFileNameWithoutExtension(randomizerSource)}_{info.Length}_{info.LastWriteTimeUtc.Ticks}";
            }
            foreach (string copy in Directory.GetDirectories(MattRandomizer.WorkFolder)
                .Where(dir => !Path.GetFileName(dir).Equals("runs", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(dir).Equals(current, StringComparison.OrdinalIgnoreCase)))
            {
                long size = Size(copy);
                if (TryDelete(copy))
                {
                    freed += size;
                }
            }
        }

        return new CleanupResult(removed, freed);
    }

    // How much the seeds take up now
    public static long SeedsSize() => Directory.Exists(RandomizerSeeds.Folder) ? Size(RandomizerSeeds.Folder) : 0;

    private static void CopyRecords(string seed, string target)
    {
        foreach (string folder in RecordFolders)
        {
            string source = Path.Combine(seed, folder);
            if (!Directory.Exists(source))
            {
                continue;
            }
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string to = Path.Combine(target, folder, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to, overwrite: true);
            }
        }
    }

    private static long Size(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);

    private static bool TryDelete(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}