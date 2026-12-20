// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;
using Dionysus.Core.Overlay;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Randomization;

namespace Dionysus.Core.Modules;

// A format's changes as one set: params in Resources/ParamPatches/<name>.csv,
// text and events in Resources/PatchSets/<name>/. Add a line here and an option for each new set.
// A set with a shuffle_checks.csv also deals out the race's special items (SpecialItemShuffle), and tells the
// HFaM overlay where the shards went (SeedDataFile).
public sealed class PatchSetModule : IModule
{
    private const string HfamOverlayFolder = "HfamOverlay";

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
                SeedDataFile.Write(overlayDir, $"{name} {context.Randomizer.GetBaseSeed()}",
                    result.ShardCheckFlags.Select(flag => checked((int)flag)), checked((int)result.OMotherCheckFlag));
                result.Report.Add($"Shard locations written to {HfamOverlayFolder}/{SeedDataFile.FileName}");
                context.Report[$"Special items ({name})"] = result.Report;
            }
        }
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
}