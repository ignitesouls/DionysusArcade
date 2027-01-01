// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Options;

namespace Dionysus.Core.Modules;

// The scaling of weapons as a letter and a number (ScalingNumbers). The params are changed when the regulation opens, and the
// numbers go into folders of their own in mods at the end of the build (both in BuildPipeline).
public sealed class ScalingNumbersModule : IModule
{
    public const string Enabled = "menus.scaling_numbers";

    public string Id => "menus";
    public string DisplayName => "Menus";
    public string Category => "Tweaks";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption(Enabled, "Scaling as letters and numbers", false,
            "Weapons show their scaling like this: B (101). Only for players with the game in English, or in French if the "
            + "build has French texts. In other languages the scaling has no text. To take the numbers out of a finished seed, "
            + "delete every folder in mods that ends in scaling_numbers."),
    };

    public bool IsActive(OptionSet options) => options.GetBool(Enabled);

    public IEnumerable<string> ExtraMods(OptionSet options) => new[] { ScalingNumbers.ModFolder };

    public void Apply(BuildContext context)
    {
        ScalingNumbers.AddLetters(context.MenuText);
        foreach (string language in context.Files.Translations)
        {
            ScalingNumbers.AddLetters(context.Files.MenuTextIn(language));
        }
    }
}
