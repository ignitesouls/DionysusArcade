// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Dionysus.Core.Overlay;

// Writes seed_data.bin into the HFaM overlay's folder (the one that holds hfam_overlay.dll). It tells the overlay
// which checks hold Messmer's Kindling Shards, and which holds O Mother, encrypted so players can't open it and read
// where the shards are. The overlay decrypts it with the same key, built in at compile time; the format is in the
// overlay's README, "Shard locations (seed_data.bin)".
//
// PatchSetModule calls Write once per build, right after the special item shuffle. The key comes from the
// HFAM_SEED_KEY environment variable (64 hex characters), never from the repository.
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
    public static void Write(string overlayFolder, string seedName, IEnumerable<int> shardCheckFlags, int? oMotherCheckFlag)
    {
        byte[] key = LoadKey();
        List<int> shards = shardCheckFlags.Distinct().OrderBy(flag => flag).ToList();
        CheckAgainstChecksList(overlayFolder, shards, oMotherCheckFlag);

        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?>
        {
            ["version"] = 1,
            ["seed"] = seedName,
            ["shard_checks"] = shards,
            ["o_mother_check"] = oMotherCheckFlag,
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
