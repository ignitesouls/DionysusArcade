// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Options;
using Dionysus.Core.Randomization;
using Dionysus.Core.Workspace;
using EldenRingParamsEditor;
using UniversalReplacementRandomizer;

namespace Dionysus.Core;

public sealed class BuildContext
{
    public required GameFiles Files { get; init; }
    public required OptimizedReplacementRandomizer Randomizer { get; init; }
    public required OptionSet Options { get; init; }
    public required string ResourcesRoot { get; init; }

    public Dictionary<string, List<string>> Report { get; } = new();

    // Files a build produces for the player, e.g. "randomizeopt" -> its path
    public Dictionary<string, string> Outputs { get; } = new();

    // Where a patch set's special item shuffle put the shards, kept for the overlay's seed data at the end of the build
    public (string Set, SpecialItemResult Result)? SpecialItems { get; set; }

    // The names of the seed's two featured classes, once they are picked (FeaturedClasses)
    public string[]? FeaturedClasses { get; set; }

    // Shortcuts for the most used files. Each opens on first use.
    public ParamsEditor Params => Files.Params;
    public MenuBndEditorService MenuText => Files.MenuText;

    public Random Rng(string key) => Randomizer.GetSeedManager().GetRandomByKey(key);
    public string Resource(params string[] parts) => Path.Combine(ResourcesRoot, Path.Combine(parts));
}