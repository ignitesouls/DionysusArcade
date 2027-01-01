// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;

namespace Dionysus.Core.Modules;

// Native DLLs and extra mods loaded through Mod Engine 3
public sealed class ModEngineModule : IModule
{
    public const string OwnSave = "me3.own_save";

    public string Id => "me3";
    public string DisplayName => "Mod Engine";
    public string Category => "Setup";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption("me3.stutter_fix", "StutterFix", true,
            "Loads StutterFix (DINPUT8.DLL) through Mod Engine 3."),
        new BoolOption("me3.crash_fix", "RandomizerCrashFix", true,
            "Loads RandomizerCrashFix.dll through Mod Engine 3."),
        new BoolOption("me3.overlay", "EROverlay", true,
            "Loads er_overlay.dll through Mod Engine 3."),
        new BoolOption("me3.winter", "Winter look", false,
            "Everything that only changes how the event looks: snow in dungeons and on buildings, the colors of items on " +
            "the floor, the Ignite Torrent, candy corn Scadutree Fragments, snowflake Golden Seeds, bonfires and the new names " +
            "of some weapons and skills. It's a separate mod (mods/winter), so deleting that folder brings the game's own look " +
            "back. Its files are in Resources/ExtraMods/winter."),
        new BoolOption("me3.title_screen", "Title screen", false,
            "The event's own logo and music on the title screen. It's a separate mod (mods/title-screen), so deleting that " +
            "folder brings the game's own back. Its files are in Resources/ExtraMods/title-screen."),
        new BoolOption(OwnSave, "Own save file for every seed", false,
            "The first launch of a seed makes a save file for it: a copy of the player's normal one, with their settings, " +
            "key bindings and character presets, but none of their characters. The launcher also offers to delete the " +
            "save files of seeds that weren't played for a week. The normal save is never changed."),
    };

    public bool IsActive(OptionSet options) => Options.Any(o => options.GetBool(o.Key));

    public void Apply(BuildContext context) { }

    public IEnumerable<string> Natives(OptionSet options)
    {
        if (options.GetBool("me3.stutter_fix")) yield return "StutterFix/DINPUT8.DLL";
        if (options.GetBool("me3.crash_fix")) yield return "CrashFix/RandomizerCrashFix.dll";
        if (options.GetBool("me3.overlay")) yield return "EROverlay/er_overlay.dll";
    }

    public IEnumerable<string> ExtraMods(OptionSet options)
    {
        if (options.GetBool("me3.winter")) yield return "winter";
        if (options.GetBool("me3.title_screen")) yield return "title-screen";
    }
}