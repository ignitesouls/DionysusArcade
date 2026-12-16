// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Dionysus.App.Services;
using Microsoft.Win32;
using Dionysus.Core.Rando;
using System.Threading.Tasks;

namespace Dionysus.App;

public partial class SettingsWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly AppSettings _settings;
    private readonly Window _mainWindow;

    // True while the checkboxes are being filled in, so that doesn't count as a change
    private bool _loading;

    // Receives the main window's settings object, so changes here are saved and seen everywhere
    public SettingsWindow(AppSettings settings, Window mainWindow)
    {
        InitializeComponent();
        _settings = settings;
        _mainWindow = mainWindow;

        ThemeBox.SelectedIndex = _settings.Theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
        ThemeBox.SelectionChanged += (_, _) =>
        {
            _settings.Theme = ((ComboBoxItem)ThemeBox.SelectedItem).Content.ToString()!;
            SettingsService.Save(_settings);
            ThemeService.Apply(_settings.Theme, _mainWindow);
        };

        TokenBox.Text = _settings.BattleshipToken;

        _loading = true;
        BossHpOverlayBox.IsChecked = _settings.BossHpOverlay;
        BattleshipThemeBox.IsChecked = _settings.BattleshipTheme;
        KeepSeedsBox.SelectedIndex = Math.Max(0, Array.IndexOf(KeepChoices, _settings.KeepSeeds));
        AutoCleanupBox.IsChecked = _settings.AutoCleanup;
        _loading = false;

        MattRandomizerBox.Text = _settings.MattRandomizerPath;
        GameExeBox.Text = _settings.GameExePath;
    }

    private void BrowseMattZip_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Matt's randomizer zip, as downloaded", Filter = "Zip archive (*.zip)|*.zip" };
        if (dialog.ShowDialog() == true) SetMattRandomizer(dialog.FileName);
    }
    private void BrowseMattFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Matt's randomizer folder (where EldenRingRandomizer.exe is)" };
        if (dialog.ShowDialog() == true) SetMattRandomizer(dialog.FolderName);
    }

    private void SetMattRandomizer(string path)
    {
        _settings.MattRandomizerPath = path;
        MattRandomizerBox.Text = path;
        SettingsService.Save(_settings);
    }

    private void BrowseGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "eldenring.exe", Filter = "eldenring.exe|eldenring.exe" };
        if (dialog.ShowDialog() != true) return;
        _settings.GameExePath = dialog.FileName;
        GameExeBox.Text = dialog.FileName;
        SettingsService.Save(_settings);
    }

    private void SaveTokenButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.BattleshipToken = TokenBox.Text.Trim();
        SettingsService.Save(_settings);

        try
        {
            TokenStatusText.Text = OverlayConfigService.WriteToken(_settings.BattleshipToken)
                ? "Token saved."
                : "Token saved, but the overlay's config file wasn't found.";
        }
        catch (IOException ex)
        {
            TokenStatusText.Text = $"Token saved, but the overlay's config file couldn't be updated: {ex.Message}";
        }
    }

    private void GameFileOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.BossHpOverlay = BossHpOverlayBox.IsChecked == true;
        _settings.BattleshipTheme = BattleshipThemeBox.IsChecked == true;
        SettingsService.Save(_settings);
    }

    private static readonly int[] KeepChoices = { 1, 5, 10, 20, 50 };

    private void KeepSeedsBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => SaveStorage();

    private void AutoCleanupBox_Changed(object sender, RoutedEventArgs e) => SaveStorage();

    private void SaveStorage()
    {
        if (_loading) return;
        _settings.KeepSeeds = KeepChoices[Math.Max(0, KeepSeedsBox.SelectedIndex)];
        _settings.AutoCleanup = AutoCleanupBox.IsChecked == true;
        SettingsService.Save(_settings);
    }

    private async void CleanupButton_Click(object sender, RoutedEventArgs e)
    {
        CleanupStatusText.Text = "Cleaning up...";
        string? lastSeed = _settings.LastBuildOutputs.GetValueOrDefault("rando_seed");
        CleanupResult result = await Task.Run(() =>
            AppDataCleanup.Run(_settings.KeepSeeds, new[] { lastSeed }, _settings.MattRandomizerPath));
        long left = await Task.Run(AppDataCleanup.SeedsSize);
        CleanupStatusText.Text =
            $"Removed {result.SeedsRemoved} seeds and freed {result.BytesFreed / 1048576.0:0} MB. Seeds now take {left / 1048576.0:0} MB.";
    }
}