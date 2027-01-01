// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dionysus.Core.Pipeline;

public sealed record ExportResult(string ZipPath, string PackageHash, int FileCount);

// Zips the current build so it can be played without Dionysus: Mod Engine 3, the package,
// and the folders of the DLLs the profile loads. Tokens are blanked; logs and other files players don't need are
// left out. Everything sits at the top of the zip, so "Extract All" gives one folder named after the zip.
public static class PackageExporter
{
    // The game languages that get text files (package/msg/<language>); the rest of the game uses vanilla text
    internal static readonly HashSet<string> MsgLanguages = new(StringComparer.OrdinalIgnoreCase) { "engus", "frafr" };

    public const string DefaultLauncher = "launch-dionysus.bat";
    public const string HashesFile = "bin/hashes.json";

    // launcher: the launcher's name in the zip (a mode's "launcher"); Dionysus's own copy keeps its name
    public static ExportResult Export(string me3Dir, string zipPath, string launcher = DefaultLauncher)
    {
        if (!launcher.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)
            || launcher.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidDataException($"The launcher name '{launcher}' should be a plain .bat file name.");
        }

        SortedDictionary<string, string> files = PlayerFiles(me3Dir, launcher);

        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var packageHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var fileHashes = new Dictionary<string, string>();
        int count = 0;

        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var (entryName, fullPath) in files)
            {
                string fileName = Path.GetFileName(entryName);

                // Overlay configs go out without anyone's token
                byte[] bytes = fileName.Equals("overlay_config.toml", StringComparison.OrdinalIgnoreCase)
                    ? Encoding.UTF8.GetBytes(Regex.Replace(File.ReadAllText(fullPath),
                        @"(?m)^(\s*token\s*=\s*)""[^""]*""", "$1\"\""))
                    : File.ReadAllBytes(fullPath);

                // The package hash covers each file's path and exact contents
                string fileHash = Convert.ToHexString(SHA256.HashData(bytes));
                packageHash.AppendData(Encoding.UTF8.GetBytes(entryName.ToLowerInvariant() + "\n" + fileHash + "\n"));
                fileHashes[entryName] = fileHash;

                // Game files (.dcx) are compressed already, so only the others (Mod Engine, DLLs, menus) get the strong setting
                ZipArchiveEntry entry = zip.CreateEntry(entryName, entryName.EndsWith(".dcx", StringComparison.OrdinalIgnoreCase)
                    ? CompressionLevel.Fastest : CompressionLevel.SmallestSize);
                using (Stream stream = entry.Open())
                {
                    stream.Write(bytes);
                }
                count++;
            }

            // A hash for the package, the profile and each folder in mods, for the website. Not part of the package hash
            using (Stream stream = zip.CreateEntry(HashesFile, CompressionLevel.SmallestSize).Open())
            {
                JsonSerializer.Serialize(stream, SeedHashes.From(fileHashes).ToJson(), new JsonSerializerOptions { WriteIndented = true });
            }
            count++;

            string hex = Convert.ToHexString(packageHash.GetHashAndReset());
            string hash = $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
            return new ExportResult(zipPath, hash, count);
        }
    }

    // Every file a player's zip holds, by its path in the zip, to its full path here: the launcher and profile, Mod
    // Engine's bin folder, the package, the extra mods, and the folder of each DLL the profile loads, minus what
    // LeftOut drops.
    // Tokens are blanked later, when the zip is written.
    public static SortedDictionary<string, string> PlayerFiles(string me3Dir, string launcher = DefaultLauncher)
    {
        string profilePath = Path.Combine(me3Dir, BuildPipeline.ProfileFile);
        if (!File.Exists(profilePath))
        {
            throw new FileNotFoundException("No Mod Engine profile found. Assemble first.");
        }

        // The folders the profile refers to: the package, the extra mods' folder, and each DLL's folder
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bin" };
        foreach (string path in ProfilePaths(profilePath))
        {
            if (Path.IsPathRooted(path))
            {
                throw new InvalidDataException(
                    $"The Mod Engine profile uses a full path ({path}), which wouldn't work on another computer.");
            }
            folders.Add(path.Split('/')[0]);
        }

        // Every file to include, by its path inside the zip
        var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // At the top: only the launcher and the profile
        files[launcher] = Path.Combine(me3Dir, DefaultLauncher);
        files[BuildPipeline.ProfileFile] = profilePath;
        // Mod Engine 3 is MIT or Apache-2.0; shipping me3.exe means shipping one of its licenses, so MIT goes in bin
        files["bin/LICENSE-MIT"] = Path.Combine(me3Dir, "LICENSE-MIT");
        foreach (string folder in folders)
        {
            string dir = Path.Combine(me3Dir, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                files[Path.GetRelativePath(me3Dir, file).Replace('\\', '/')] = file;
            }
        }

        foreach (string entryName in files.Keys.ToList())
        {
            if (!File.Exists(files[entryName]) || LeftOut(entryName))
            {
                files.Remove(entryName);
            }
        }
        return files;
    }

    // Everything a Mod Engine profile loads, in its order: "package", "mods/winter", "HfamOverlay/hfam_overlay.dll"
    public static List<string> ProfilePaths(string profilePath) =>
        Regex.Matches(File.ReadAllText(profilePath), @"path\s*=\s*(?:""([^""]+)""|'([^']+)')")
            .Select(match => (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).Replace('\\', '/'))
            .ToList();

    // Deletes the package files a player's zip leaves out (text for other languages, logs and so on), so the build
    // in Dionysus is exactly what players get. Returns how many it deleted.
    public static int PruneForPlayers(string me3Dir)
    {
        string packageDir = Path.Combine(me3Dir, "package");
        if (!Directory.Exists(packageDir))
        {
            return 0;
        }
        int deleted = 0;
        foreach (string file in Directory.GetFiles(packageDir, "*", SearchOption.AllDirectories))
        {
            if (LeftOut(Path.GetRelativePath(me3Dir, file).Replace('\\', '/')))
            {
                File.Delete(file);
                deleted++;
            }
        }
        return deleted;
    }

    // Files players don't need: logs, backups, examples, editor leftovers, and text for other languages
    private static bool LeftOut(string entryName)
    {
        string[] parts = entryName.Split('/');
        string fileName = parts[^1];

        if (parts.Any(part => part.StartsWith('.'))) // .smithbox, .git and other hidden folders and files
        {
            return true;
        }
        if (parts.Length >= 3 && parts[0].Equals("package", StringComparison.OrdinalIgnoreCase)
            && parts[1].Equals("msg", StringComparison.OrdinalIgnoreCase) && !MsgLanguages.Contains(parts[2]))
        {
            return true;
        }

        string[] leftOutEndings = { "_log.txt", ".log", ".bak", ".prev", ".pdb", ".tmp" };
        return leftOutEndings.Any(ending => fileName.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            || fileName.Contains(".example.", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);
    }
}