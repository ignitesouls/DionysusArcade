// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Options;

namespace Dionysus.Core.Modules;

public interface IModule
{
    string Id { get; }
    string DisplayName { get; }
    string Category { get; }
    IReadOnlyList<OptionDefinition> Options { get; }
    bool IsActive(OptionSet options);
    void Apply(BuildContext context);

    // Folders under Resources/Packs that this module adds to the game while active.
    // Most modules add none, so this has a default and they don't need to mention it.
    IEnumerable<string> Packs(OptionSet options) => Array.Empty<string>();


    // Patch files under Resources/ParamPatches that this module applies while active.
    IEnumerable<string> ParamPatches(OptionSet options) => Array.Empty<string>();


    // Patch files under Resources/TextPatches that this module applies while active.
    IEnumerable<string> TextPatches(OptionSet options) => Array.Empty<string>();


    // Native DLLs, relative to the Mod Engine 3 folder, that this module loads while active.
    IEnumerable<string> Natives(OptionSet options) => Array.Empty<string>();


    // Folders in Resources/ExtraMods that load next to the package while this module is active, each as a Mod Engine
    // package of its own. Nothing depends on them, so players can delete their folder.
    IEnumerable<string> ExtraMods(OptionSet options) => Array.Empty<string>();


    // Game paths (e.g. "map/mapstudio/m60_50_56_00.msb.dcx") that must not be copied from any pack
    // while this module is active, for example files that break another tool.
    IEnumerable<string> ExcludedFiles(OptionSet options) => Array.Empty<string>();


    // Folders in Resources/PatchSets whose text and events are applied to the finished package
    IEnumerable<string> PatchSets(OptionSet options) => Array.Empty<string>();


    // Folders in Resources/PatchSets whose weapon buffs (weapon_buffs.csv, weapon_files/) are on for this build
    IEnumerable<string> WeaponBuffSets(OptionSet options) => Array.Empty<string>();


    // After the package and the Mod Engine profile are written, before the extra mods copy what they need from the package
    void Finish(BuildContext context) { }


    // The build's last step: no file changes after this, so it's the place to record what the files are
    void Record(BuildContext context) { }


    // Whether the Custom tab offers this module's options. Hidden modules still work:
    // their values come from the chosen mode or profile.
    bool ShowInCustom => true;
}