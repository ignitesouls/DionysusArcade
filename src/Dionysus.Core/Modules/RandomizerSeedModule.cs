// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Rando;

namespace Dionysus.Core.Modules;

// Uses an imported output of Matt's randomizer as the base game. Patches and other modules then edit
// the randomized files, and the game launches through Dionysus with RandomizerHelper loaded.
public sealed class RandomizerSeedModule : IModule
{
    // Where this build's RandomizerHelper goes, inside the Mod Engine 3 folder
    private const string HelperFolder = "SeedHelper";

    public string Id => "rando_seed";
    public string DisplayName => "Randomizer Seed";
    public string Category => "Randomizer";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption("rando_seed.enabled", "Build on a randomizer seed", false,
            "Uses an imported output of Matt's Item and Enemy Randomizer as the base game instead of vanilla."),
        new ChoiceOption("rando_seed.name", "Seed", "", new[] { "" },
            "A seed imported with \"Import randomizer output...\".", RandomizerSeeds.Names),
    };

    public bool IsActive(OptionSet options) => options.GetBool("rando_seed.enabled");

    // An absolute path: Path.Combine keeps it as it is, so the seed works like a pack
    public IEnumerable<string> Packs(OptionSet options) =>
        new[] { RandomizerSeeds.GameFiles(options.GetChoice("rando_seed.name")) };

    public IEnumerable<string> Natives(OptionSet options) => new[] { $"{HelperFolder}/RandomizerHelper.dll" };

    public void Apply(BuildContext context)
    {
        string name = context.Options.GetChoice("rando_seed.name");
        if (name.Length == 0 || !Directory.Exists(RandomizerSeeds.GameFiles(name)))
        {
            throw new InvalidOperationException("Pick an imported randomizer seed first.");
        }

        // RandomizerHelper exactly as this seed's randomizer had it, or Dionysus's bundled copy if the seed has none
        string target = context.Resource(BuildPipeline.Me3Folder, HelperFolder);
        Directory.CreateDirectory(target);
        foreach (string file in new[] { "RandomizerHelper.dll", "RandomizerHelper_config.ini" })
        {
            string fromSeed = Path.Combine(RandomizerSeeds.HelperFiles(name), file);
            string bundled = context.Resource(BuildPipeline.Me3Folder, "RandomizerHelper", file);
            File.Copy(File.Exists(fromSeed) ? fromSeed : bundled, Path.Combine(target, file), overwrite: true);
        }

        context.Report["Randomizer seed"] = new List<string> { name };
    }
}