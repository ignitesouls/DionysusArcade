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
        List<string> ArenaIds, List<string> BossIds, string PairingPresetPath, List<BossLimit> Limits,
        List<BossReplacement> Replacements)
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

        // Major bosses are listed like in BAR's rule files: by name, ID or group, so both can share one list
        string barData = Path.Combine(barRoot, "Data");
        settings.MajorBosses = PairingRules.Ids(settings.MajorBosses, arenas, barData, $"{configName} MajorBosses").ToList();

        string pairingPath = Path.Combine(barRoot, "Data", "Pairings", config.PairingPreset);
        if (config.PairingRules.Count > 0)
        {
            pairingPath = WithPairingRules(pairingPath, barData, config.PairingRules, arenas);
        }
        List<BossLimit> limits = PairingRules.Limits(arenas, config.PairingRules, barData);
        List<BossReplacement> replacements = PairingRules.Replacements(arenas, config.PairingRules, barData);

        return new BarSetup(config, settings, moods, arenas, bosses, arenaIds, bossIds, pairingPath, limits, replacements);
    }

    // A copy of the pairing preset without the pairs BAR's pairing rules (Data/PairingRules) take out, so both engines,
    // BAR's own preset check and the stats tool simply see fewer legal bosses in those arenas
    private static string WithPairingRules(string pairingPath, string barDataFolder, List<string> ruleNames,
        Dictionary<string, ArenaInfo> arenas)
    {
        PairingPresetValidator preset = PairingPresetValidator.Load(pairingPath);
        PairingPresetValidator ruled = PairingRules.Apply(preset, arenas, ruleNames, barDataFolder, new List<string>());
        Dictionary<string, List<string>> allowed = ruled.AllowedBossIdsByArenaId
            .ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(id => id, StringComparer.Ordinal).ToList());

        string folder = Path.Combine(Path.GetTempPath(), "DionysusArcade", "Pairings");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(pairingPath)} - {string.Join(", ", ruleNames)}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(allowed));
        return path;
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
                config.RandomizeRegularEnemiesToNpcFights, setup.Settings, setup.Limits, setup.Replacements, setup.Moods,
                notes ?? new List<string>());
        }

        var service = new GenerationService(
            _ => new DionysusBarPaths(templatePath, Path.GetDirectoryName(setup.PairingPresetPath)!),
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
            SelectedPairingPreset = Path.GetFileName(setup.PairingPresetPath),
            ClearArenasEnabled = config.ClearArenasEnabled ?? false,
            ClearArenaReplacementId = config.ClearArenaReplacementId,
            RandomizeRegularEnemiesToNpcFights = config.RandomizeRegularEnemiesToNpcFights,
            PairingRules = config.PairingRules, // the pairs are already out of the preset; this brings the limits and replacements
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