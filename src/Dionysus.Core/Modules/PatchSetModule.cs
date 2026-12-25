// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;
using Dionysus.Core.Overlay;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Randomization;

namespace Dionysus.Core.Modules;

// A format's changes as one set: params in Resources/ParamPatches/<name>.csv,
// text and events in Resources/PatchSets/<name>/. Add a line here and an option for each new set.
// A set with a shuffle_checks.csv also deals out the race's special items (SpecialItemShuffle), and tells the
// HFaM overlay where the shards went and what the seed's files are (SeedDataFile). A set with a
// starting_weapons.csv swaps listed weapons out of the starting classes (StartingWeapons), and one with a
// roundtable_items.csv swaps base-game-only weapons out of Roundtable Hold (RoundtableWeapons).
public sealed class PatchSetModule : IModule
{
    private const string HfamOverlayFolder = "HfamOverlay";
    private const string BuffsKey = "patch_sets.ignite_2v2_buffs";

    private static readonly (string Key, string Name)[] Sets =
    {
        ("patch_sets.ignite_2v2", "ignite_2v2"),
    };

    public string Id => "patch_sets";
    public string DisplayName => "Patch Sets";
    public string Category => "Patches";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption("patch_sets.ignite_2v2", "Ignite 2v2 DLC race", false,
            "The Ignite 2v2 DLC race format's param, text and event changes."),
        new BoolOption(BuffsKey, "Ignite 2v2 buffed weapons", false,
            "Official seeds only: the buffed weapon pool in PatchSets/ignite_2v2/weapon_buffs.csv. Needs the race format on."),
    };

    public bool IsActive(OptionSet options) => Sets.Any(s => options.GetBool(s.Key));

    public void Apply(BuildContext context)
    {
        foreach (var (key, name) in Sets)
        {
            string setDir = context.Resource("PatchSets", name);
            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, SpecialItemShuffle.ChecksFile)))
            {
                // A failed build must never leave the last seed's shard locations behind
                string overlayDir = context.Resource(BuildPipeline.Me3Folder, HfamOverlayFolder);
                File.Delete(Path.Combine(overlayDir, SeedDataFile.FileName));

                SpecialItemResult result = SpecialItemShuffle.Apply(context, setDir, name);
                context.SpecialItems = (name, result); // seed_data.bin is written in Finish, once the package is final
                context.Report[$"Special items ({name})"] = result.Report;
            }

            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, StartingWeapons.ListFile)))
            {
                context.Report[$"Starting weapons ({name})"] = StartingWeapons.Apply(context, setDir, name);
            }

            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, RoundtableWeapons.ListFile)))
            {
                context.Report[$"Roundtable weapons ({name})"] = RoundtableWeapons.Apply(context, setDir, name);
            }
        }
    }

    // The overlay's seed data goes last: it records a hash of every package file and the DLLs a player gets.
    // First the package loses what the player's zip leaves out, so the copy here and the zip match exactly.
    public void Finish(BuildContext context)
    {
        if (context.SpecialItems is not { } special)
        {
            return;
        }
        var (name, result) = special;

        string me3Dir = context.Resource(BuildPipeline.Me3Folder);
        int pruned = PackageExporter.PruneForPlayers(me3Dir);
        SortedDictionary<string, string> playerFiles = PackageExporter.PlayerFiles(me3Dir);
        SeedDataFile.Write(Path.Combine(me3Dir, HfamOverlayFolder), $"{name} {context.Randomizer.GetBaseSeed()}",
            result.ShardCheckFlags.Select(flag => checked((int)flag)), checked((int)result.OMotherCheckFlag), playerFiles);

        int packageFiles = playerFiles.Keys.Count(path => path.StartsWith("package/", StringComparison.OrdinalIgnoreCase));
        int dlls = playerFiles.Keys.Count(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        result.Report.Add($"{HfamOverlayFolder}/{SeedDataFile.FileName}: shard locations, {packageFiles} package file hashes, {dlls} DLLs");
        result.Report.Add($"Removed {pruned} package files players don't get (other languages' text, logs)");
    }

    // Native DLLs, relative to the Mod Engine 3 folder, that come with each set
    public IEnumerable<string> Natives(OptionSet options)
    {
        if (options.GetBool("patch_sets.ignite_2v2")) yield return HfamOverlayFolder + "/hfam_overlay.dll";
    }

    public IEnumerable<string> ParamPatches(OptionSet options) =>
        Sets.Where(s => options.GetBool(s.Key)).Select(s => s.Name + ".csv");

    public IEnumerable<string> PatchSets(OptionSet options) =>
        Sets.Where(s => options.GetBool(s.Key)).Select(s => s.Name);

    // Weapon buffs are part of the Ignite set, on their own option
    public IEnumerable<string> WeaponBuffSets(OptionSet options) =>
        options.GetBool("patch_sets.ignite_2v2") && options.GetBool(BuffsKey) ? new[] { "ignite_2v2" } : Array.Empty<string>();
}