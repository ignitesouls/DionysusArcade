// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;

namespace Dionysus.Core.Modules;

// Player preferences from the app's Settings window, not part of any mode.
// The app fills these in for every build, so they never appear in mode files or the Custom tab.
public sealed class PreferencesModule : IModule
{
    public string Id => "preferences";
    public string DisplayName => "Preferences";
    public string Category => "Preferences";
    public bool ShowInCustom => false;

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption("preferences.boss_hp_overlay", "Boss HP bar overlay", true,
            "Include the boss HP bar overlay (menu/01_000_fe.gfx) from packs."),
        new BoolOption("preferences.battleship_theme", "Battleship theme", false,
            "Include the Battleship theme music (the sd folder) from packs."),
    };

    // Only needed when something is switched off
    public bool IsActive(OptionSet options) =>
        !options.GetBool("preferences.boss_hp_overlay") || !options.GetBool("preferences.battleship_theme");

    public void Apply(BuildContext context) { }

    public IEnumerable<string> ExcludedFiles(OptionSet options)
    {
        if (!options.GetBool("preferences.boss_hp_overlay"))
        {
            yield return "menu/01_000_fe.gfx";
        }
        if (!options.GetBool("preferences.battleship_theme"))
        {
            yield return "sd/"; // the trailing slash leaves out the whole folder
        }
    }
}