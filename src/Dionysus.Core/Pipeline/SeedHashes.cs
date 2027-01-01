// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

namespace Dionysus.Core.Pipeline;

// One hash each for the parts of a seed: the package, the Mod Engine profile, and every folder in mods. Players can delete
// whole folders from mods, and the website can do it for them. That changes none of the other hashes.
//
// A folder's hash is the SHA-256 of a text with two lines for each of its files: the file's path in the folder (lower
// case, with /) and the file's SHA-256 (lower-case hex). Each line ends in \n, and the files are in ordinal order of those
// paths. The profile's hash is simply the file's SHA-256.
//
// The overlay gets them in seed_data.bin (SeedDataFile), the website in the zip's bin/hashes.json (PackageExporter).
public sealed record SeedHashes(string Package, string Profile, SortedDictionary<string, string> Mods)
{
    // fileHashes: every file of the seed, by its path in the zip ("mods/winter/regulation.bin"), to its SHA-256
    public static SeedHashes From(IEnumerable<KeyValuePair<string, string>> fileHashes)
    {
        List<(string Path, string Hash)> files = fileHashes
            .Select(file => (file.Key.Replace('\\', '/').ToLowerInvariant(), file.Value.ToLowerInvariant())).ToList();
        var mods = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string folder in files.Select(file => file.Path.Split('/')).Where(parts => parts.Length > 2 && parts[0] == "mods")
            .Select(parts => parts[1]).Distinct())
        {
            mods[folder] = Folder($"mods/{folder}/");
        }
        return new SeedHashes(Folder("package/"), files.FirstOrDefault(file => file.Path == BuildPipeline.ProfileFile).Hash ?? "", mods);

        string Folder(string path)
        {
            IEnumerable<string> lines = files.Where(file => file.Path.StartsWith(path, StringComparison.Ordinal))
                .OrderBy(file => file.Path, StringComparer.Ordinal).Select(file => $"{file.Path[path.Length..]}\n{file.Hash}\n");
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(lines)))).ToLowerInvariant();
        }
    }

    // The names they have in seed_data.bin and hashes.json
    public Dictionary<string, object?> ToJson() => new()
    {
        ["package_sha256"] = Package,
        ["profile_sha256"] = Profile,
        ["mod_sha256"] = Mods,
    };
}
