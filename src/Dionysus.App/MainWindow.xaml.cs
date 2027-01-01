// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Dionysus.App.Services;
using Dionysus.Core;
using Dionysus.Core.Modules;
using Dionysus.Core.Options;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Presets;
using Dionysus.Core.Rando;
using Microsoft.Win32;

namespace Dionysus.App;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private static readonly string ResourcesRoot = AppPaths.ResourcesRoot;

    private readonly AppSettings _settings = SettingsService.Load();

    // For each option key: a function that reads its control's value, and one that sets it
    private readonly Dictionary<string, Func<object?>> _optionReaders = new();
    private readonly Dictionary<string, Action<object>> _optionWriters = new();
    // Values of options the Custom tab doesn't show, kept from the loaded mode or profile
    private readonly Dictionary<string, object?> _hiddenValues = new();

    private List<Preset> _presets = new();

    // Fingerprint (seed + every option value) of the package on disk, or null if there isn't a usable one
    private string? _lastBuildFingerprint;

    // Files the last build produced, e.g. the randomizer options file
    private Dictionary<string, string> _lastOutputs = new();

    private bool _busy;
    // Set while a batch is running
    private CancellationTokenSource? _batchCancel;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Dionysus Arcade v{AppInfo.Version}";
        MainTitleBar.Title = Title;

        // Keep the overlay's token in sync, e.g. after installing a new version of Dionysus
        try
        {
            OverlayConfigService.WriteToken(_settings.BattleshipToken);
        }
        catch (IOException)
        {
            // Not worth stopping startup over; saving the token in Settings reports any problem
        }

        BuildOptionsPanel(_settings.LastBuiltOptions);
        LoadPresetList();

        // Restore the last build, as long as its package is still on disk
        if (_settings.LastBuiltSeed is int seed
            && File.Exists(Path.Combine(ResourcesRoot, BuildPipeline.Me3Folder, BuildPipeline.ProfileFile)))
        {
            _lastBuildFingerprint = Fingerprint(seed, _settings.LastBuiltOptions);
            _lastOutputs = _settings.LastBuildOutputs;
            SeedBox.Text = seed.ToString();
            ModeSeedBox.Text = seed.ToString();
        }

        SeedBox.TextChanged += (_, _) => UpdateButtons();
        ModeSeedBox.TextChanged += (_, _) => UpdateButtons();
        ModeList.SelectionChanged += (_, _) => ShowSelectedMode();

        // Reselect the mode or profile used last time
        ModeList.SelectedItem = _presets.FirstOrDefault(p => p.DisplayName == _settings.LastMode) ?? _presets.FirstOrDefault();
        ShowSelectedMode();

        ThemeService.Apply(_settings.Theme, this);
    }

    // ---------- Options panel (Custom tab) ----------

    private void BuildOptionsPanel(IReadOnlyDictionary<string, object?> values)
    {
        var current = new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), values);

        foreach (IModule module in ModuleRegistry.All)
        {
            // Hidden modules get no controls, but keep their values for builds and profiles
            if (!module.ShowInCustom)
            {
                foreach (OptionDefinition option in module.Options)
                {
                    _hiddenValues[option.Key] = current.Values[option.Key];
                }
                continue;
            }

            var group = new StackPanel { Margin = new Thickness(8) };

            foreach (OptionDefinition option in module.Options)
            {
                group.Children.Add(CreateControl(option, current.Values[option.Key]));
            }

            OptionsPanel.Children.Add(new GroupBox
            {
                Header = module.DisplayName,
                Content = group,
                Margin = new Thickness(0, 0, 0, 8)
            });
        }
    }

    // Rebuilds every option control, e.g. so a newly imported template appears in its dropdown
    private void RebuildOptionsPanel(IReadOnlyDictionary<string, object?> values)
    {
        OptionsPanel.Children.Clear();
        _optionReaders.Clear();
        _optionWriters.Clear();
        _hiddenValues.Clear();
        BuildOptionsPanel(values);
        UpdateButtons();
    }

    private UIElement CreateControl(OptionDefinition option, object value)
    {
        switch (option)
        {
            case BoolOption:
                {
                    var box = new CheckBox
                    {
                        Content = option.Label,
                        IsChecked = (bool)value,
                        ToolTip = Tip(option),
                        Margin = new Thickness(0, 2, 0, 2)
                    };
                    box.Checked += (_, _) => MarkChanged();
                    box.Unchecked += (_, _) => MarkChanged();
                    _optionReaders[option.Key] = () => box.IsChecked == true;
                    _optionWriters[option.Key] = v => box.IsChecked = (bool)v;
                    return box;
                }
            case IntOption:
                {
                    var box = new TextBox { Text = value.ToString(), Width = 120 };
                    box.TextChanged += (_, _) => MarkChanged();
                    _optionReaders[option.Key] = () => int.TryParse(box.Text, out int n) ? n : (object?)null;
                    _optionWriters[option.Key] = v => box.Text = v.ToString();
                    return Labeled(option, box);
                }
            case ChoiceOption choice:
                {
                    var combo = new ComboBox { ItemsSource = choice.CurrentChoices, SelectedItem = value, Width = 260 };
                    combo.SelectionChanged += (_, _) => MarkChanged();
                    _optionReaders[option.Key] = () => combo.SelectedItem as string;
                    _optionWriters[option.Key] = v => combo.SelectedItem = v;
                    return Labeled(option, combo);
                }
            default:
                throw new NotSupportedException($"No control for option type {option.GetType().Name}");
        }
    }

    private static UIElement Labeled(OptionDefinition option, Control control)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 2, 0, 2),
            ToolTip = Tip(option)
        };
        row.Children.Add(new TextBlock { Text = option.Label + ":", Width = 180, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(control);
        return row;
    }

    private static object? Tip(OptionDefinition option) =>
        string.IsNullOrEmpty(option.Description) ? null : option.Description;

    // Everything the Custom tab would build: the visible controls plus the hidden modules' values
    private Dictionary<string, object?> CurrentCustomOptions()
    {
        Dictionary<string, object?> values = _optionReaders.ToDictionary(kv => kv.Key, kv => kv.Value());
        foreach (var (key, value) in _hiddenValues)
        {
            values[key] = value;
        }
        return values;
    }

    // Puts a full set of option values into the controls (or, for hidden modules, into the kept values).
    // Anything not listed gets its default.
    private void ApplyOptions(IReadOnlyDictionary<string, object?> values)
    {
        var resolved = new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), values);
        foreach (var (key, value) in resolved.Values)
        {
            if (_optionWriters.TryGetValue(key, out Action<object>? write))
            {
                write(value);
            }
            else
            {
                _hiddenValues[key] = value;
            }
        }
        UpdateButtons();
    }

    private void ImportTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import a template saved in Matt's randomizer",
            Filter = "Randomizer options (*.randomizeopt)|*.randomizeopt"
        };
        if (dialog.ShowDialog() != true) return;

        string name = RandomizerTemplates.Import(dialog.FileName);

        // Rebuild the options so the new template is listed, and select it
        Dictionary<string, object?> values = CurrentCustomOptions();
        values["randomizer.template"] = name;
        RebuildOptionsPanel(values);
        StatusText.Text = $"Imported template \"{name}\".";
    }

    private async void BatchButton_Click(object sender, RoutedEventArgs e)
    {
        // While a batch runs, the same button stops it after the current seed
        if (_batchCancel != null)
        {
            _batchCancel.Cancel();
            BatchButton.Content = "Stopping after this seed...";
            return;
        }

        if (!int.TryParse(BatchCountBox.Text.Trim(), out int count) || count < 1)
        {
            StatusText.Text = "Enter how many seeds to export.";
            return;
        }
        int start = int.TryParse(SeedBox.Text.Trim(), out int typed) && typed > 0
            ? typed
            : Random.Shared.Next(1, int.MaxValue - count);
        if (start > int.MaxValue - count)
        {
            StatusText.Text = "That starting seed is too large for this many seeds.";
            return;
        }

        var dialog = new OpenFolderDialog { Title = "Folder for the exported zips" };
        if (dialog.ShowDialog() != true) return;
        string folder = dialog.FolderName;

        Dictionary<string, object?> options = WithPreferences(CurrentCustomOptions());
        bool generating = new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), options).GetBool("rando_seed.generate");
        string modeName = (PresetBox.SelectedItem as Preset)?.Name ?? "Custom";
        string launcher = (PresetBox.SelectedItem as Preset)?.Launcher ?? PackageExporter.DefaultLauncher;
        string me3Dir = Path.Combine(ResourcesRoot, BuildPipeline.Me3Folder);
        string csvPath = Path.Combine(folder, $"batch_{DateTime.Now:yyyy-MM-dd_HHmmss}.csv");

        _batchCancel = new CancellationTokenSource();
        CancellationToken token = _batchCancel.Token;
        _busy = true;
        UpdateButtons();
        BatchButton.Content = "Stop batch";

        var rows = new List<string> { "Seed,PackageHash,Zip,Result" };
        int done = 0, failed = 0;
        await Task.Run(() =>
        {
            for (int i = 0; i < count && !token.IsCancellationRequested; i++)
            {
                int seed = start + i;
                int number = i + 1;
                void Progress(string message) =>
                    Dispatcher.Invoke(() => StatusText.Text = $"Seed {number} of {count} ({seed}): {message}");
                try
                {
                    BuildResult result = BuildWithSeedGeneration(seed, options, Progress);
                    string randoSeed = result.Outputs.GetValueOrDefault("rando_seed", "");
                    string label = string.Concat($"{modeName}_{seed}{FeaturedLabel(result.Outputs)}"
                        .Select(c => c == ' ' || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

                    Progress("exporting...");
                    ExportResult export = PackageExporter.Export(me3Dir, Path.Combine(folder, label + ".zip"), launcher);
                    if (randoSeed.Length > 0)
                    {
                        KeepSeedRecords(randoSeed, folder, label, deleteSeed: generating);
                    }
                    rows.Add($"{seed},{export.PackageHash},{label}.zip,ok");
                    done++;
                }
                catch (Exception ex)
                {
                    rows.Add($"{seed},,,\"failed: {ex.Message.Replace("\"", "\"\"")}\"");
                    failed++;
                }
                // Saved after every seed, so a long batch never loses its record
                File.WriteAllLines(csvPath, rows);
            }
        });

        bool stopped = token.IsCancellationRequested;
        _batchCancel.Dispose();
        _batchCancel = null;

        // The package on disk is now the last batch seed's, so Launch needs a fresh Assemble
        _lastBuildFingerprint = null;
        _lastOutputs = new();
        _busy = false;
        BatchButton.Content = "Batch export...";
        UpdateButtons();
        StatusText.Text = $"Batch finished: {done} exported, {failed} failed{(stopped ? ", stopped early" : "")}. "
            + $"See {Path.GetFileName(csvPath)} in the folder.";
    }

    // The seed's spoiler log and options file go next to the zips, never inside them.
    // Generated seeds are then deleted: the zip and the options file are all that's needed.
    private static void KeepSeedRecords(string randoSeed, string folder, string label, bool deleteSeed)
    {
        string seedDir = Path.Combine(RandomizerSeeds.Folder, randoSeed);
        foreach (var (from, to, extension) in new[] { ("spoiler", "spoilers", ".txt"), ("dionysus", "spoilers", "_dionysus.txt"), ("options", "options", ".randomizeopt"), ("bar", "spoilers", "_bar.txt") })
        {
            string source = Path.Combine(seedDir, from);
            string? file = Directory.Exists(source) ? Directory.GetFiles(source).FirstOrDefault() : null;
            if (file == null) continue;
            Directory.CreateDirectory(Path.Combine(folder, to));
            File.Copy(file, Path.Combine(folder, to, label + extension), overwrite: true);
        }
        if (deleteSeed)
        {
            Directory.Delete(seedDir, recursive: true);
        }
    }

    private async void ImportSeedButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Pick the randomizer's folder (where EldenRingRandomizer.exe is), after randomizing"
        };
        if (dialog.ShowDialog() != true) return;

        StatusText.Text = "Importing...";
        RandomizerSeeds.ImportResult result;
        try
        {
            // Thousands of files: copied in the background so the window stays responsive
            result = await Task.Run(() => RandomizerSeeds.Import(dialog.FolderName));
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Import failed: {ex.Message}";
            return;
        }

        Dictionary<string, object?> values = CurrentCustomOptions();
        values["rando_seed.enabled"] = true;
        values["rando_seed.name"] = result.Name;
        RebuildOptionsPanel(values);

        StatusText.Text = $"Imported seed \"{result.Name}\" ({result.FileCount} game files"
            + (result.HelperFound ? "" : "; no RandomizerHelper found, so Dionysus's own copy will be used")
            + (result.SpoilerFound ? "" : "; no spoiler log found") + ").";
        CustomWeaponsPanel.Show("", "");
        CustomDetailsPanel.Show("Files not imported",
            result.Skipped.Count > 0 ? "Randomizer program files: " + string.Join(", ", result.Skipped) : "");
    }

    // ---------- Modes and profiles ----------

    private void LoadPresetList()
    {
        _presets = PresetStore.LoadBuiltIn(ResourcesRoot)
            .Concat(PresetStore.LoadProfiles(AppPaths.ProfilesFolder))
            .ToList();
        PresetBox.ItemsSource = _presets;
        PresetBox.SelectedIndex = _presets.Count > 0 ? 0 : -1;
        ModeList.ItemsSource = _presets;
    }

    // Reloads modes and profiles, then selects the one stored at selectPath (or the first, if none)
    private void RefreshPresets(string? selectPath)
    {
        LoadPresetList();
        Preset? select = _presets.FirstOrDefault(p => string.Equals(p.FilePath, selectPath, StringComparison.OrdinalIgnoreCase));
        ModeList.SelectedItem = select ?? _presets.FirstOrDefault();
        if (select != null)
        {
            PresetBox.SelectedItem = select;
        }
    }

    private void ShowSelectedMode()
    {
        if (ModeList.SelectedItem is Preset preset)
        {
            ModeNameText.Text = preset.Name;
            ModeDescriptionText.Text = preset.Description.Length > 0 ? preset.Description
                : preset.IsBuiltIn ? "" : "Your saved profile.";
            ProfileActions.Visibility = preset.IsBuiltIn ? Visibility.Collapsed : Visibility.Visible;
            DeleteModeButton.Visibility = ProfileActions.Visibility;
            RenameBox.Text = "";

            _settings.LastMode = preset.DisplayName;
            SettingsService.Save(_settings);
        }
        else
        {
            ModeNameText.Text = "";
            ModeDescriptionText.Text = "";
            ProfileActions.Visibility = Visibility.Collapsed;
            DeleteModeButton.Visibility = Visibility.Collapsed;
        }
        ShowModeChoices(ModeList.SelectedItem as Preset);
        UpdateButtons();
    }

    // The dropdowns of a mode's "ask" list. What gets picked is remembered for next time.
    private void ShowModeChoices(Preset? preset)
    {
        ModeChoicesPanel.Children.Clear();
        List<ChoiceOption> choices = ModuleRegistry.All.SelectMany(m => m.Options).OfType<ChoiceOption>()
            .Where(option => preset != null && preset.Ask.Contains(option.Key)).ToList();
        foreach (ChoiceOption choice in choices)
        {
            var combo = new ComboBox
            {
                ItemsSource = choice.CurrentChoices,
                SelectedItem = choice.Normalize(_settings.ModeChoices.GetValueOrDefault(choice.Key)),
                Width = 260
            };
            combo.DropDownOpened += (_, _) =>
            {
                // The choices can come from a file, which may have changed
                object? selected = combo.SelectedItem;
                combo.ItemsSource = choice.CurrentChoices;
                combo.SelectedItem = selected;
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is string picked)
                {
                    _settings.ModeChoices[choice.Key] = picked;
                    SettingsService.Save(_settings);
                    UpdateButtons();
                }
            };
            ModeChoicesPanel.Children.Add(Labeled(choice, combo));
        }
        ModeChoicesPanel.Visibility = choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // A mode's options, with what was picked on its page
    private Dictionary<string, object?> ModeOptions(Preset preset)
    {
        var values = new Dictionary<string, object?>(preset.Options);
        foreach (string key in preset.Ask)
        {
            if (_settings.ModeChoices.TryGetValue(key, out string? picked))
            {
                values[key] = picked;
            }
        }
        return values;
    }

    // Practice seeds have their two classes in the zip's name
    private static string FeaturedLabel(IReadOnlyDictionary<string, string> outputs) =>
        outputs.TryGetValue(Dionysus.Core.Randomization.FeaturedClasses.OutputKey, out string? classes) ? "_" + classes : "";

    private void LoadPresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (PresetBox.SelectedItem is Preset preset)
        {
            ApplyOptions(ModeOptions(preset));
        }
    }

    private void CustomizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (ModeList.SelectedItem is Preset preset)
        {
            ApplyOptions(ModeOptions(preset));
            PresetBox.SelectedItem = preset;
            Tabs.SelectedIndex = 1; // the Custom tab
        }
    }

    private void SaveProfileButton_Click(object sender, RoutedEventArgs e)
    {
        string name = ProfileNameBox.Text.Trim();
        if (name.Length == 0)
        {
            StatusText.Text = "Type a name for the profile first.";
            return;
        }

        // Saving under an existing profile's name replaces it, so ask first
        bool exists = _presets.Any(p => !p.IsBuiltIn && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (exists && MessageBox.Show($"A profile called \"{name}\" already exists. Replace it?", "Dionysus Arcade",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        // Profiles save the current settings only, never the seed
        Preset saved = PresetStore.SaveProfile(AppPaths.ProfilesFolder, name, CurrentCustomOptions());
        RefreshPresets(saved.FilePath);
        ProfileNameBox.Text = "";
        StatusText.Text = $"Saved profile \"{name}\".";
    }

    private void RenameProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (ModeList.SelectedItem is not Preset profile || profile.IsBuiltIn) return;

        string newName = RenameBox.Text.Trim();
        if (newName.Length == 0)
        {
            ModeStatusText.Text = "Type the new name first.";
            return;
        }

        bool taken = _presets.Any(p => !p.IsBuiltIn && p != profile
            && string.Equals(p.Name, newName, StringComparison.OrdinalIgnoreCase));
        if (taken && MessageBox.Show($"A profile called \"{newName}\" already exists. Replace it?", "Dionysus Arcade",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        Preset renamed = PresetStore.RenameProfile(AppPaths.ProfilesFolder, profile, newName);
        RefreshPresets(renamed.FilePath);
    }

    private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
    {
        if (ModeList.SelectedItem is not Preset profile || profile.IsBuiltIn) return;

        if (MessageBox.Show($"Delete \"{profile.Name}\"?", "Dionysus Arcade",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        PresetStore.DeleteProfile(profile);
        RefreshPresets(null);
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        new SettingsWindow(_settings, this) { Owner = this }.ShowDialog();

        UpdateButtons();
    }

    // ---------- Build state ----------

    // Seed plus every option's final value, in a fixed order. Two builds with the same fingerprint are identical.
    private static string Fingerprint(int seed, IReadOnlyDictionary<string, object?> options)
    {
        var resolved = new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), options);
        var sorted = resolved.Values.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value);

        // A generated seed is identified by its seed number, not by the name it got on import
        if (resolved.GetBool("rando_seed.generate")) sorted.Remove("rando_seed.name");

        // Editing the list of featured classes makes it a different build too
        if (resolved.GetBool("featured_classes.enabled"))
        {
            sorted["featured_classes.list"] = File.GetLastWriteTimeUtc(Dionysus.Core.Randomization.FeaturedClasses.ListPath).Ticks;
        }

        return seed + "|" + JsonSerializer.Serialize(sorted);
    }

    // Is the package on disk exactly the build for this seed and these options?
    private bool IsBuilt(string seedText, IReadOnlyDictionary<string, object?> options) =>
        _lastBuildFingerprint != null
        && int.TryParse(seedText.Trim(), out int seed)
        && Fingerprint(seed, WithPreferences(options)) == _lastBuildFingerprint;

    private static bool UsesRandomizer(IReadOnlyDictionary<string, object?> options) =>
        new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), options).GetBool("randomizer.enabled");

    // Every build uses the player's preferences from the Settings window, whatever the mode says
    private Dictionary<string, object?> WithPreferences(IReadOnlyDictionary<string, object?> options)
    {
        var values = options.ToDictionary(kv => kv.Key, kv => kv.Value);
        values["preferences.boss_hp_overlay"] = _settings.BossHpOverlay;
        values["preferences.battleship_theme"] = _settings.BattleshipTheme;
        return values;
    }

    private void MarkChanged() => UpdateButtons();

    private void UpdateButtons()
    {
        Dictionary<string, object?> customOptions = CurrentCustomOptions();
        Preset? mode = ModeList.SelectedItem as Preset;

        bool customReady = !_busy && IsBuilt(SeedBox.Text, customOptions);
        bool modeReady = !_busy && mode != null && IsBuilt(ModeSeedBox.Text, ModeOptions(mode));
        bool customRandomizer = UsesRandomizer(customOptions);
        bool modeRandomizer = mode != null && UsesRandomizer(mode.Options);
        bool haveRandomizerOutput = _lastOutputs.ContainsKey("randomizeopt");

        // Assemble is only needed when the seed or options differ from what's already built
        RandomizeButton.IsEnabled = !_busy && !customReady;
        ModeRandomizeButton.IsEnabled = !_busy && mode != null && !modeReady;

        // Randomizer builds are launched from Matt's randomizer, so they show the randomizer panel instead of Launch
        LaunchButton.IsEnabled = customReady;
        ModeLaunchButton.IsEnabled = modeReady;
        LaunchButton.Visibility = customRandomizer ? Visibility.Collapsed : Visibility.Visible;
        ModeLaunchButton.Visibility = modeRandomizer ? Visibility.Collapsed : Visibility.Visible;
        ShowRandomizerPanel(CustomRandomizerPanel, customReady && customRandomizer && haveRandomizerOutput);
        ShowRandomizerPanel(ModeRandomizerPanel, modeReady && modeRandomizer && haveRandomizerOutput);

        // Only a finished build that Dionysus itself launches can be exported
        ExportButton.IsEnabled = customReady && !customRandomizer;
        ModeExportButton.IsEnabled = modeReady && !modeRandomizer;

        // While a batch runs, its button stays usable so it can stop the batch
        BatchButton.IsEnabled = !_busy || _batchCancel != null;
        BatchCountBox.IsEnabled = !_busy;

        bool haveLinks = LinksPanel.HasLinks(_lastOutputs);
        ShowLinksPanel(CustomLinksPanel, customReady && haveLinks);
        ShowLinksPanel(ModeLinksPanel, modeReady && haveLinks);

        SeedBox.IsEnabled = !_busy;
        ModeSeedBox.IsEnabled = !_busy;
        OptionsPanel.IsEnabled = !_busy;
        ModeList.IsEnabled = !_busy;
        ModeChoicesPanel.IsEnabled = !_busy;

        if (!_busy)
        {
            StatusText.Text = StatusFor(customReady, customRandomizer, SeedBox.Text, "the mod with the current seed and options");
            ModeStatusText.Text = StatusFor(modeReady, modeRandomizer, ModeSeedBox.Text, "this mode");
        }
    }

    private void ShowRandomizerPanel(RandomizerPanel panel, bool show)
    {
        panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            panel.Show(_lastOutputs);
        }
    }

    private void ShowLinksPanel(LinksPanel panel, bool show)
    {
        panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            panel.Show(_lastOutputs);
        }
    }

    private static string StatusFor(bool ready, bool randomizer, string seedText, string what) =>
        !ready ? $"Click Assemble to build {what}."
        : randomizer ? $"Assembled (seed {seedText.Trim()}). Set up Matt's randomizer with the files below."
        : $"Ready to launch (seed {seedText.Trim()}). Change the seed or options to assemble again.";

    // ---------- Building and launching ----------

    // Runs a build in the background. Returns the result, or null if it failed (the error appears in statusText).
    private async Task<BuildResult?> RunBuild(string seedText, IReadOnlyDictionary<string, object?> options, TextBlock statusText)
    {
        options = WithPreferences(options);

        int? seed = null;
        if (seedText.Trim().Length > 0)
        {
            if (!int.TryParse(seedText.Trim(), out int parsed))
            {
                statusText.Text = "The seed must be a whole number, or empty for a random seed.";
                return null;
            }
            seed = parsed;
        }

        _busy = true;
        

        UpdateButtons();
        statusText.Text = "Assembling...";

        BuildResult? result = null;
        string? error = null;
        try
        {
            result = await Task.Run(() => BuildWithSeedGeneration(seed, options,
                message => Dispatcher.Invoke(() => statusText.Text = message)));
            _lastOutputs = result.Outputs;
            _settings.LastBuiltSeed = result.Seed;
            _settings.LastBuiltOptions = options.ToDictionary(kv => kv.Key, kv => kv.Value);
            _settings.LastBuildOutputs = result.Outputs;
            SettingsService.Save(_settings);
            _lastBuildFingerprint = Fingerprint(result.Seed, options);
        }
        catch (Exception ex)
        {
            _lastBuildFingerprint = null; // the package on disk may be half-written
            _lastOutputs = new();
            error = ex.Message;
        }

        _busy = false;
        UpdateButtons();
        if (error != null)
        {
            statusText.Text = $"Assembling failed: {error}";
        }
        return result;
    }


    // Generates the seed first if the options ask for it, then builds. Runs on a background thread.
    // Generates the seed first if the options ask for it, then builds. Runs on a background thread.
    private BuildResult BuildWithSeedGeneration(int? seed, IReadOnlyDictionary<string, object?> options, Action<string> progress)
    {
        IReadOnlyDictionary<string, object?> buildOptions = options;
        var resolved = new OptionSet(ModuleRegistry.All.SelectMany(m => m.Options), options);
        string? generated = null;
        if (resolved.GetBool("rando_seed.generate"))
        {
            // Matt's randomizer needs the seed number up front, so pick one now if none was given
            seed ??= Random.Shared.Next(1, int.MaxValue);
            generated = SeedFactory.Generate(ResourcesRoot, _settings.MattRandomizerPath, _settings.GameExePath,
                resolved.GetChoice("rando_seed.template"), resolved.GetChoice("rando_seed.bar_config"), seed.Value, progress);
            var withName = options.ToDictionary(kv => kv.Key, kv => kv.Value);
            withName["rando_seed.name"] = generated;
            buildOptions = withName;
        }

        BuildResult result = BuildPipeline.Run(ResourcesRoot, seed, buildOptions);

        // Old seeds go once a new one is built; the new one is always kept
        if (generated != null && _settings.AutoCleanup)
        {
            try
            {
                AppDataCleanup.Run(_settings.KeepSeeds, new[] { generated }, _settings.MattRandomizerPath);
            }
            catch (Exception)
            {
                // Cleaning up never fails a build
            }
        }
        return result;
    }

    // Parts of the build report about what was done to weapons. They get a drop-down of their own.
    private static readonly string[] WeaponSections = { "Weapon buffs", "Weapon files", "Weapons with an ash of war",
        "Copies of class and shop weapons" };

    private static void ShowReport(BuildResult result, DetailsPanel weaponsPanel, DetailsPanel detailsPanel)
    {
        bool AboutWeapons(string name) => WeaponSections.Any(section => name.StartsWith(section, StringComparison.Ordinal));
        weaponsPanel.Show("Weapon changes", result.Report.Where(section => AboutWeapons(section.Key)));
        detailsPanel.Show("Build details", result.Report.Where(section => !AboutWeapons(section.Key)));
    }

    private async void RandomizeButton_Click(object sender, RoutedEventArgs e)
    {
        BuildResult? result = await RunBuild(SeedBox.Text, CurrentCustomOptions(), StatusText);
        if (result != null)
        {
            SeedBox.Text = result.Seed.ToString();
            ShowReport(result, CustomWeaponsPanel, CustomDetailsPanel);
        }
    }

    private async void ModeRandomizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (ModeList.SelectedItem is not Preset preset) return;

        BuildResult? result = await RunBuild(ModeSeedBox.Text, ModeOptions(preset), ModeStatusText);
        if (result != null)
        {
            ModeSeedBox.Text = result.Seed.ToString();
            ShowReport(result, ModeWeaponsPanel, ModeDetailsPanel);
        }
    }

    private void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        TextBlock status = ReferenceEquals(sender, ModeLaunchButton) ? ModeStatusText : StatusText;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c \"launch-dionysus.bat\"",
                WorkingDirectory = Path.Combine(ResourcesRoot, BuildPipeline.Me3Folder),
                UseShellExecute = false,
                CreateNoWindow = true
            });
            status.Text = "Launching Elden Ring...";
        }
        catch (Exception ex)
        {
            status.Text = $"Launch failed: {ex.Message}";
        }
    }

    private async void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        bool fromModes = ReferenceEquals(sender, ModeExportButton);
        TextBlock status = fromModes ? ModeStatusText : StatusText;
        if (!int.TryParse((fromModes ? ModeSeedBox.Text : SeedBox.Text).Trim(), out int seed)) return;

        // Name: the mode, the seed, and the imported randomizer seed if there is one
        Preset? preset = fromModes ? ModeList.SelectedItem as Preset : PresetBox.SelectedItem as Preset;
        IReadOnlyDictionary<string, object?> options = fromModes && preset != null ? preset.Options : CurrentCustomOptions();
        string randoSeed = _lastOutputs.GetValueOrDefault("rando_seed", "");
        string label = string.Concat($"{preset?.Name ?? "Custom"}_{seed}{(randoSeed.Length > 0 ? "_" + randoSeed : "")}{FeaturedLabel(_lastOutputs)}"
            .Select(c => c == ' ' || Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        var dialog = new SaveFileDialog
        {
            FileName = label + ".zip",
            Filter = "Zip archive (*.zip)|*.zip",
            DefaultExt = ".zip"
        };
        if (dialog.ShowDialog() != true) return;

        _busy = true;
        UpdateButtons();
        status.Text = "Exporting...";

        string message;
        try
        {
            ExportResult result = await Task.Run(() => PackageExporter.Export(
                Path.Combine(ResourcesRoot, BuildPipeline.Me3Folder), dialog.FileName,
                preset?.Launcher ?? PackageExporter.DefaultLauncher));
            try { Clipboard.SetText(result.PackageHash); } catch (Exception) { }
            message = $"Exported {result.FileCount} files to {Path.GetFileName(result.ZipPath)}. "
                + $"Package hash: {result.PackageHash} (copied to the clipboard).";
        }
        catch (Exception ex)
        {
            message = $"Export failed: {ex.Message}";
        }

        _busy = false;
        UpdateButtons();
        status.Text = message;
    }
}