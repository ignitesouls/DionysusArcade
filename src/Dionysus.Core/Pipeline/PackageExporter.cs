// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Dionysus.Core.Pipeline;

public sealed record ExportResult(string ZipPath, string PackageHash, int FileCount);

// Zips the current build so it can be played without Dionysus: Mod Engine 3, the package,
// and the folders of the DLLs the profile loads. Tokens are blanked and logs left out.
public static class PackageExporter
{
    public static ExportResult Export(string me3Dir, string zipPath, string label, string details)
    {
        string profilePath = Path.Combine(me3Dir, BuildPipeline.ProfileFile);
        if (!File.Exists(profilePath))
        {
            throw new FileNotFoundException("No Mod Engine profile found. Assemble first.");
        }

        // The folders the profile refers to: the package, and each DLL's folder
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bin" };
        foreach (Match match in Regex.Matches(File.ReadAllText(profilePath), @"path\s*=\s*(?:""([^""]+)""|'([^']+)')"))
        {
            string path = (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).Replace('\\', '/');
            if (Path.IsPathRooted(path))
            {
                throw new InvalidDataException(
                    $"The Mod Engine profile uses a full path ({path}), which wouldn't work on another computer.");
            }
            folders.Add(path.Split('/')[0]);
        }

        // Every file to include, by its path inside the zip
        var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(me3Dir)) // the launcher, the profile, Mod Engine's licenses
        {
            files[Path.GetFileName(file)] = file;
        }
        foreach (string folder in folders)
        {
            string dir = Path.Combine(me3Dir, folder);
            if (!Directory.Exists(dir)) continue;
            foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                files[Path.GetRelativePath(me3Dir, file).Replace('\\', '/')] = file;
            }
        }

        string root = label + "/";
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using var packageHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int count = 0;

        using (ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (var (entryName, fullPath) in files)
            {
                string fileName = Path.GetFileName(entryName);
                if (fileName.EndsWith("_log.txt", StringComparison.OrdinalIgnoreCase)
                    || fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Overlay configs go out without anyone's token
                byte[] bytes = fileName.Equals("overlay_config.toml", StringComparison.OrdinalIgnoreCase)
                    ? Encoding.UTF8.GetBytes(Regex.Replace(File.ReadAllText(fullPath),
                        @"(?m)^(\s*token\s*=\s*)""[^""]*""", "$1\"\""))
                    : File.ReadAllBytes(fullPath);

                // The package hash covers each file's path and exact contents
                string fileHash = Convert.ToHexString(SHA256.HashData(bytes));
                packageHash.AppendData(Encoding.UTF8.GetBytes(entryName.ToLowerInvariant() + "\n" + fileHash + "\n"));

                ZipArchiveEntry entry = zip.CreateEntry(root + entryName, CompressionLevel.Fastest);
                using (Stream stream = entry.Open())
                {
                    stream.Write(bytes);
                }
                count++;
            }

            string hex = Convert.ToHexString(packageHash.GetHashAndReset());
            string hash = $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}";

            // A readable label for players; not part of the hash
            ZipArchiveEntry info = zip.CreateEntry(root + "build_info.txt");
            using (var writer = new StreamWriter(info.Open()))
            {
                writer.WriteLine($"Dionysus Arcade v{AppInfo.Version}");
                writer.WriteLine(details);
                writer.WriteLine($"Package hash: {hash}");
                writer.WriteLine($"Exported: {DateTime.Now:yyyy-MM-dd HH:mm}");
                writer.WriteLine();
                writer.WriteLine("To play: make sure Steam is running and ELDEN RING is up to date, then run launch-dionysus.bat.");
            }

            return new ExportResult(zipPath, hash, count);
        }
    }
}