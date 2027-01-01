// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Options;

namespace Dionysus.Core.Modules;

// The scaling of weapons as a letter and a number. The params are changed when the regulation opens (BuildPipeline);
// this adds the texts and the menu files.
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
            + "build has French texts. In other languages the scaling has no text."),
    };

    public bool IsActive(OptionSet options) => options.GetBool(Enabled);

    public IEnumerable<string> Packs(OptionSet options) => new[] { "ScalingNumbers" };

    public void Apply(BuildContext context)
    {
        ScalingNumbers.AddTexts(context.MenuText);
        foreach (string language in context.Files.Translations)
        {
            ScalingNumbers.AddTexts(context.Files.MenuTextIn(language));
        }
        context.Report["Scaling numbers"] = new List<string>
        {
            $"Texts added for {string.Join(", ", context.Files.Translations.Prepend(GameLanguages.English))}",
        };
    }
}
