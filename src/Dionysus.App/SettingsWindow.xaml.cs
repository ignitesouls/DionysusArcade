// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Dionysus.App.Services;
using Microsoft.Win32;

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
}