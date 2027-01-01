// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dionysus.Core.Pipeline;

namespace Dionysus.Core.Overlay;

// Writes seed_data.bin into the HFaM overlay's folder (the one that holds hfam_overlay.dll). It tells the overlay
// which checks hold Messmer's Kindling Shards, and which holds O Mother, encrypted so players can't open it and read
// where the shards are. The overlay decrypts it with the same key, built in at compile time; the format is in the
// overlay's README, "Shard locations (seed_data.bin)".
//
// It also records, for the overlay's tamper check:
//   - the SHA-256 of every file in the seed's package folder, so the overlay can tell organizers if any were
//     changed, removed or added;
//   - the same for every file in its mods folder (mod_files). Players may delete a whole mod there, like mods/winter;
//   - one hash for the whole package (package_sha256) and one for every folder in mods (mod_sha256, by the folder's
//     name). SeedHashes.cs says how they are made. A folder from that list that isn't there is fine;
//   - the SHA-256 of the Mod Engine profile (profile_sha256) and everything it loads (profile_paths), so mods or DLLs
//     added to it stand out;
//   - every DLL the seed ships, so a DLL added to the seed folder stands out.
// They come from the files a player's zip holds (PackageExporter.PlayerFiles), so the copy in Dionysus and the
// exported zip match.
//
// PatchSetModule calls Write as the build's last step, once every file is final.
// The key comes from the HFAM_SEED_KEY environment variable (64 hex characters), never from the repository.
public static class SeedDataFile
{
    public const string FileName = "seed_data.bin";

    // "HFAMSD01": the format's name and version. Also the associated data,
    // so the header can't be swapped without the file failing to decrypt.
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("HFAMSD01");
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const string KeyVariable = "HFAM_SEED_KEY";

    // The overlay's checks list: shard and O Mother checks must be flags from it.
    private const string ChecksListPath = "data/engus/2v2_dlc_checks.json";

    /// <param name="overlayFolder">The seed's overlay folder (holds hfam_overlay.dll).</param>
    /// <param name="seedName">Any name for the seed; stored for organizers, not used by the overlay.</param>
    /// <param name="shardCheckFlags">The flag_id (from the overlay's checks list) of every check that holds a shard.</param>
    /// <param name="oMotherCheckFlag">The flag_id of the check that holds O Mother, or null.</param>
    /// <param name="playerFiles">Every file a player gets, by its path in the seed folder ("package/map/...",
    /// "HfamOverlay/hfam_overlay.dll"), to its full path here.</param>
    public static void Write(string overlayFolder, string seedName, IEnumerable<int> shardCheckFlags, int? oMotherCheckFlag,
        IReadOnlyDictionary<string, string> playerFiles)
    {
        byte[] key = LoadKey();
        List<int> shards = shardCheckFlags.Distinct().OrderBy(flag => flag).ToList();
        CheckAgainstChecksList(overlayFolder, shards, oMotherCheckFlag);

        SortedDictionary<string, string> packageFiles = HashFolder(playerFiles, "package/");
        SortedDictionary<string, string> modFiles = HashFolder(playerFiles, "mods/");
        string profile = playerFiles[BuildPipeline.ProfileFile];
        if (packageFiles.Count == 0)
        {
            throw new InvalidOperationException("The seed has no package files to record.");
        }
        List<string> dllFiles = playerFiles.Keys
            .Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        SeedHashes hashes = SeedHashes.From(packageFiles.Select(file => KeyValuePair.Create($"package/{file.Key}", file.Value))
            .Concat(modFiles.Select(file => KeyValuePair.Create($"mods/{file.Key}", file.Value))));

        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
        {
            ["version"] = 1,
            ["seed"] = seedName,
            ["shard_checks"] = shards,
            ["o_mother_check"] = oMotherCheckFlag,
            ["package_files"] = packageFiles,
            ["dll_files"] = dllFiles,
            ["mod_files"] = modFiles,
            ["package_sha256"] = hashes.Package,
            ["mod_sha256"] = hashes.Mods,
            ["profile_sha256"] = Hash(profile),
            ["profile_paths"] = PackageExporter.ProfilePaths(profile),
        });

        // A new random nonce for every file (never reuse one with the same key).
        byte[] nonce = new byte[NonceLength];
        RandomNumberGenerator.Fill(nonce);
        byte[] cipher = new byte[plain.Length];
        byte[] tag = new byte[TagLength];
        using (var aes = new AesGcm(key, TagLength))
        {
            aes.Encrypt(nonce, plain, cipher, tag, Magic);
        }

        // Layout: magic | nonce | ciphertext | tag
        using FileStream output = File.Create(Path.Combine(overlayFolder, FileName));
        output.Write(Magic, 0, Magic.Length);
        output.Write(nonce, 0, nonce.Length);
        output.Write(cipher, 0, cipher.Length);
        output.Write(tag, 0, tag.Length);
    }

    // Every file in one of the seed's folders ("package/"), by its path in there, to its hash, in ordinal order
    private static SortedDictionary<string, string> HashFolder(IReadOnlyDictionary<string, string> playerFiles, string folder)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, fullPath) in playerFiles)
        {
            if (path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            {
                hashes[path[folder.Length..]] = Hash(fullPath);
            }
        }
        return hashes;
    }

    // SHA-256 in lower-case hex
    private static string Hash(string fullPath)
    {
        using FileStream file = File.OpenRead(fullPath);
        return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
    }

    private static byte[] LoadKey()
    {
        string hex = (Environment.GetEnvironmentVariable(KeyVariable) ?? "").Trim();
        if (hex.Length != 64)
        {
            throw new InvalidOperationException(
                $"{KeyVariable} must be set to the 64-character seed key (the same one the overlay is built with). " +
                "If you just set it with setx, restart Dionysus.");
        }
        try
        {
            return Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{KeyVariable} must contain only hex characters (0-9, a-f).");
        }
    }

    // Stops a seed shipping with flags the overlay doesn't know (e.g. Dionysus'
    // own check IDs instead of the overlay's flag_id), which would count no shards.
    private static void CheckAgainstChecksList(string overlayFolder, List<int> shards, int? oMother)
    {
        string path = Path.Combine(overlayFolder, ChecksListPath);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"The overlay's checks list wasn't found at {path}.", path);
        }

        var known = new HashSet<int>();
        using (JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path)))
        {
            foreach (JsonElement region in document.RootElement.EnumerateArray())
            {
                foreach (JsonElement check in region.GetProperty("bosses").EnumerateArray())
                {
                    known.Add(check.GetProperty("flag_id").GetInt32());
                }
            }
        }

        List<int> unknown = shards.Where(flag => !known.Contains(flag)).ToList();
        if (oMother is int oMotherFlag && !known.Contains(oMotherFlag))
        {
            unknown.Add(oMotherFlag);
        }
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                "These flags aren't checks in the overlay's checks list, so the overlay couldn't use them: " +
                string.Join(", ", unknown));
        }
        if (shards.Count == 0)
        {
            throw new InvalidOperationException("No shard checks were given.");
        }
    }
}
