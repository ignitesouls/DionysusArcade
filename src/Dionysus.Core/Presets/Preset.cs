// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Serialization;
using Dionysus.Core.Pipeline;

namespace Dionysus.Core.Presets;

// A named set of option values: a built-in mode, or a profile the player saved
public sealed class Preset
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Order { get; set; } = 100;
    public Dictionary<string, object?> Options { get; set; } = new();

    // What the launcher is called in zips exported for players
    public string Launcher { get; set; } = PackageExporter.DefaultLauncher;

    // For a built-in mode that is another one with a few differences: that mode's file name, without .json. The mode has
    // its options too, and its own options win.
    public string BasedOn { get; set; } = "";

    // For a built-in mode: dropdown options (their keys) that the Modes tab shows on the mode's page
    public List<string> Ask { get; set; } = new();

    // Not saved in the file; filled in when loading
    [JsonIgnore] public bool IsBuiltIn { get; set; }
    [JsonIgnore] public string FilePath { get; set; } = "";
    [JsonIgnore] public string DisplayName => IsBuiltIn ? Name : $"{Name} (profile)";
}