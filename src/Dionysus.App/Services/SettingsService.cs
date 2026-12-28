// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Text.Json;

namespace Dionysus.App.Services;

public sealed class AppSettings
{
    public int SettingsVersion { get; set; } = 1;
    public int? LastBuiltSeed { get; set; }
    public Dictionary<string, object?> LastBuiltOptions { get; set; } = new();
    public string Theme { get; set; } = "System";

    public string? LastMode { get; set; }

    // What was picked in the dropdowns on the modes' pages, by option key
    public Dictionary<string, string> ModeChoices { get; set; } = new();

    public string BattleshipToken { get; set; } = "";

    public bool BossHpOverlay { get; set; } = true;
    public bool BattleshipTheme { get; set; } = false;

    public string MattRandomizerPath { get; set; } = "";
    public string GameExePath { get; set; } = @"C:\Program Files (x86)\Steam\steamapps\common\ELDEN RING\Game\eldenring.exe";

    public int KeepSeeds { get; set; } = 5;
    public bool AutoCleanup { get; set; } = true;

    public Dictionary<string, string> LastBuildOutputs { get; set; } = new();
}

public static class SettingsService
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DionysusArcade");

    private static readonly string SettingsFile = Path.Combine(SettingsDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile)) ?? new AppSettings();
            }
        }
        catch (JsonException)
        {
            // A damaged settings file shouldn't stop the app from starting
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(SettingsDir);
        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsFile, json);
    }
}