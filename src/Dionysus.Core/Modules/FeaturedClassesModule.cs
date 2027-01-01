// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;
using Dionysus.Core.Randomization;

namespace Dionysus.Core.Modules;

// Practice seeds for the featured weapons: the same seed, but with only two starting classes, picked from the ones in
// PatchSets/ignite_2v2/featured_classes.csv (FeaturedClasses).
public sealed class FeaturedClassesModule : IModule
{
    private const string PatchSet = "ignite_2v2";

    public string Id => "featured_classes";
    public string DisplayName => "Featured Weapon Practice";
    public string Category => "Starting Classes";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption("featured_classes.enabled", "Featured weapon practice seed", false,
            "The seed only has two starting classes: the two below."),
        new ChoiceOption("featured_classes.first", "First class", FeaturedClasses.RandomPick, new[] { FeaturedClasses.RandomPick },
            "The classes are in PatchSets/ignite_2v2/featured_classes.csv, one column for each. Random: every seed gets its own.", FeaturedClasses.Names),
        new ChoiceOption("featured_classes.second", "Second class", FeaturedClasses.RandomPick, new[] { FeaturedClasses.RandomPick },
            "The classes are in PatchSets/ignite_2v2/featured_classes.csv, one column for each. Random: every seed gets its own.", FeaturedClasses.Names),
    };

    public bool IsActive(OptionSet options) => options.GetBool("featured_classes.enabled");

    // Shortens the game's two class lists
    public IEnumerable<string> ParamPatches(OptionSet options) => new[] { FeaturedClasses.ParamPatchFile };

    // What the two classes will hold, for the steps before this one. Nothing in a seed without them
    public static IEnumerable<int> PickedWeapons(BuildContext context) =>
        context.Options.GetBool("featured_classes.enabled")
            ? FeaturedClasses.WeaponsOf(context, context.Resource("PatchSets", PatchSet),
                context.Options.GetChoice("featured_classes.first"), context.Options.GetChoice("featured_classes.second"))
            : Enumerable.Empty<int>();

    public void Apply(BuildContext context) =>
        context.Report["Featured classes"] = FeaturedClasses.Apply(context, context.Resource("PatchSets", PatchSet),
            context.Options.GetChoice("featured_classes.first"), context.Options.GetChoice("featured_classes.second"));
}
