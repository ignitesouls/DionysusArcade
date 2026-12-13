// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using BossArenaRandomizer.Core;
using BossArenaRandomizer.Services;
using Dionysus.Bar;

namespace Dionysus.Core.Rando;

// Runs the Boss Arena Randomizer (BAR) with a BAR configuration shipped with Dionysus
public static class BarRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    // Everything a BAR configuration points at, loaded and checked against BAR's database
    public sealed record BarSetup(
        PresetConfiguration Config, DionysusBarSettings Settings, List<BarMood> Moods,
        Dictionary<string, ArenaInfo> Arenas, Dictionary<string, BossInfo> Bosses,
        List<string> ArenaIds, List<string> BossIds, string PairingPresetPath)
    {
        public bool UsesDionysusEngine => Settings.Engine.Equals("Dionysus", StringComparison.OrdinalIgnoreCase);
    }

    // barRoot is the folder holding BAR's Data folder (next to the app, or the submodule's BossArenaRandomizer folder)
    public static BarSetup Load(string resourcesRoot, string barRoot, string configName)
    {
        // Dionysus's BAR configurations, presets and moods
        string barFiles = Path.Combine(resourcesRoot, "BAR");

        string configJson = File.ReadAllText(Path.Combine(barFiles, "Configurations", configName + ".json"));
        PresetConfiguration config = JsonSerializer.Deserialize<PresetConfiguration>(configJson)
            ?? throw new InvalidDataException($"BAR configuration '{configName}' is empty.");
        DionysusBarSettings settings = JsonSerializer.Deserialize<DionysusBarSettings>(configJson, JsonOptions)
            ?? new DionysusBarSettings();
        List<BarMood> moods = settings.Moods
            .Select(name => JsonSerializer.Deserialize<BarMood>(
                File.ReadAllText(Path.Combine(barFiles, "Moods", name + ".json")), JsonOptions)
                ?? throw new InvalidDataException($"BAR mood '{name}' is empty."))
            .ToList();

        var (arenas, bosses) = new DataRepository(barRoot).LoadAllArenaBossDatabase();
        if (arenas.Count == 0)
        {
            throw new FileNotFoundException($"BAR's database isn't in {Path.Combine(barRoot, "Data")}.");
        }

        // Like BAR's own window, only use preset IDs that exist in the database
        var arenaIdsInDatabase = arenas.Values.Select(a => a.id).ToHashSet();
        var bossIdsInDatabase = bosses.Values.Select(b => b.id).ToHashSet();
        List<string> arenaIds = ReadIdList(Path.Combine(barFiles, "Presets", "Arenas", config.ArenaPreset))
            .Where(arenaIdsInDatabase.Contains).ToList();
        List<string> bossIds = ReadIdList(Path.Combine(barFiles, "Presets", "Bosses", config.BossPreset))
            .Where(bossIdsInDatabase.Contains).ToList();

        return new BarSetup(config, settings, moods, arenas, bosses, arenaIds, bossIds,
            Path.Combine(barRoot, "Data", "Pairings", config.PairingPreset));
    }

    // Returns the path of the new .randomizeopt. Notes (the seed's mood and so on) are added to `notes` if given.
    public static string Run(string resourcesRoot, string configName, string templatePath, string outputFolder, int seed,
        List<string>? notes = null)
    {
        // BAR's Data folder sits next to the app, where BAR's own code also looks for it
        string barRoot = AppContext.BaseDirectory;
        BarSetup setup = Load(resourcesRoot, barRoot, configName);
        var (config, arenas, bosses, arenaIds, bossIds) = (setup.Config, setup.Arenas, setup.Bosses, setup.ArenaIds, setup.BossIds);

        if (setup.UsesDionysusEngine)
        {
            return DionysusBarGenerator.Generate(arenas, bosses, arenaIds, bossIds, setup.PairingPresetPath, templatePath,
                Path.Combine(outputFolder, $"{Path.GetFileNameWithoutExtension(templatePath)}_BAR_{seed}.randomizeopt"), seed,
                config.ClearArenasEnabled ?? false, config.ClearArenaReplacementId,
                setup.Settings, setup.Moods, notes ?? new List<string>());
        }

        var service = new GenerationService(
            _ => new DionysusBarPaths(templatePath, Path.Combine(barRoot, "Data", "Pairings")),
            new PairingPresetFileLoader(),
            new RandomizeOptionsAssignmentWriter(),
            new UniformityReporter(),
            new GenerationDisplayBuilder());

        GenerationResult result = service.Generate(new GenerationRequest
        {
            Arenas = arenas,
            Bosses = bosses,
            SelectedArenaIds = arenaIds,
            SelectedBossIds = bossIds,
            BasePath = barRoot,
            OutputFolderPath = outputFolder,
            SelectedOptionsPreset = Path.GetFileNameWithoutExtension(templatePath),
            SelectedPairingPreset = config.PairingPreset,
            ClearArenasEnabled = config.ClearArenasEnabled ?? false,
            ClearArenaReplacementId = config.ClearArenaReplacementId,
            SeedCount = 1,
            ReplaySeed = seed
        });

        BatchSeedResult? batch = result.BatchResults.FirstOrDefault(b => b.Success);
        if (!result.Success || batch == null)
        {
            string details = string.Join(" ", result.ValidationLines.Take(3));
            throw new InvalidOperationException($"The Boss Arena Randomizer failed: {result.ErrorMessage} {details}".Trim());
        }
        return batch.OutputPath;
    }

    private static List<string> ReadIdList(string path) =>
        JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? new List<string>();

    // Tells BAR where Dionysus keeps the template, the pairing presets and the output
    private sealed class DionysusBarPaths : IProjectPaths
    {
        private readonly string _templatePath;
        private readonly string _pairingFolder;

        public DionysusBarPaths(string templatePath, string pairingFolder)
        {
            _templatePath = templatePath;
            _pairingFolder = pairingFolder;
        }

        public string OptionsPresetPath(string presetName) => _templatePath;

        public string PairingPresetPath(string presetFileName) => Path.Combine(_pairingFolder, presetFileName);

        public string BuildBatchOutputPath(string outputFolderPath, string fileNamePattern,
            string selectedOptionsPreset, int index, int seed) =>
            Path.Combine(outputFolderPath, $"{selectedOptionsPreset}_BAR_{seed}.randomizeopt");
    }
}