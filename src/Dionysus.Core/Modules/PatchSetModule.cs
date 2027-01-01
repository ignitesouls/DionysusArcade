// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.FormatEditors;
using Dionysus.Core.Options;
using Dionysus.Core.Overlay;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Rando;
using Dionysus.Core.Randomization;

namespace Dionysus.Core.Modules;

// A format's changes as one set: params in Resources/ParamPatches/<name>.csv,
// text and events in Resources/PatchSets/<name>/. Add a line here and an option for each new set.
// A set with a shuffle_checks.csv also deals out the race's special items (SpecialItemShuffle), and tells the
// HFaM overlay where the shards went and what the seed's files are (SeedDataFile). A set with a
// starting_weapons.csv swaps listed weapons out of the starting classes (StartingWeapons) and, if it has a
// roundtable_items.csv too, base-game-only weapons out of Roundtable Hold (RoundtableWeapons), and with a
// copy_replacements.csv the buffed weapons that a class or shop has out of the world (WeaponCopies). One with a
// parry_shields.csv sells a random way to parry there if there is none yet (ParryShields), one with a
// backup_weapons.csv sells two or three plain weapons there (BackupWeapons), and one with a
// boss_names.csv names the enemies that have no name of their own on their health bar (BossNames). Weapons that
// weapon_buffs.csv gives an ash of war are handed out with it (CustomWeapons).
public sealed class PatchSetModule : IModule
{
    private const string HfamOverlayFolder = "HfamOverlay";

    private static readonly (string Key, string Name)[] Sets =
    {
        ("patch_sets.ignite_2v2", "ignite_2v2"),
    };

    public string Id => "patch_sets";
    public string DisplayName => "Patch Sets";
    public string Category => "Patches";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new BoolOption("patch_sets.ignite_2v2", "Ignite 2v2 DLC race", false,
            "The Ignite 2v2 DLC race format's param, text and event changes, and its buffed weapons."),
    };

    public bool IsActive(OptionSet options) => Sets.Any(s => options.GetBool(s.Key));

    public void Apply(BuildContext context)
    {
        foreach (var (key, name) in Sets)
        {
            string setDir = context.Resource("PatchSets", name);
            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, SpecialItemShuffle.ChecksFile)))
            {
                // A failed build must never leave the last seed's shard locations behind
                string overlayDir = context.Resource(BuildPipeline.Me3Folder, HfamOverlayFolder);
                File.Delete(Path.Combine(overlayDir, SeedDataFile.FileName));

                SpecialItemResult result = SpecialItemShuffle.Apply(context, setDir, name);
                context.SpecialItems = (name, result); // seed_data.bin is written in Record, once every file is final
                context.Report[$"Special items ({name})"] = result.Report;
            }

            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, StartingWeapons.ListFile)))
            {
                WeaponSwaps swaps = WeaponSwaps.Load(context, setDir, name);
                context.Report[$"Starting weapons ({name})"] = StartingWeapons.Apply(context, swaps);
                if (File.Exists(Path.Combine(setDir, RoundtableWeapons.ListFile)))
                {
                    context.Report[$"Roundtable weapons ({name})"] = RoundtableWeapons.Apply(context, setDir, swaps);
                }
                if (File.Exists(Path.Combine(setDir, WeaponCopies.ListFile)))
                {
                    context.Report[$"Copies of class and shop weapons ({name})"] =
                        WeaponCopies.Apply(context, setDir, name, swaps.Lists);
                }
            }

            // After the swap above, so it can't take the shield out again
            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, ParryShields.ListFile)))
            {
                context.Report[$"Parry shield ({name})"] = ParryShields.Apply(context, setDir, name);
            }

            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, BackupWeapons.ListFile)))
            {
                context.Report[$"Backup weapons ({name})"] = BackupWeapons.Apply(context, setDir, name);
            }

            // After everything above, so it catches the weapons those steps handed out
            if (context.Options.GetBool(key) && File.Exists(Path.Combine(setDir, WeaponBuffs.BuffsFile)))
            {
                List<string> ashes = CustomWeapons.AddAshes(context, setDir);
                if (ashes.Count > 0)
                {
                    context.Report[$"Weapons with an ash of war ({name})"] = ashes;
                }
            }
        }
    }

    // The package loses what the player's zip leaves out, so the copy here and the zip match exactly
    public void Finish(BuildContext context)
    {
        if (context.SpecialItems is not { } special)
        {
            return;
        }
        var (name, result) = special;

        string me3Dir = context.Resource(BuildPipeline.Me3Folder);
        int pruned = PackageExporter.PruneForPlayers(me3Dir);
        NameBosses(context, name, Path.Combine(me3Dir, "package"));
        result.Report.Add($"Removed {pruned} package files players don't get (other languages' text, logs)");
    }

    // The overlay's seed data: shard locations, and what the seed's files and the Mod Engine profile look like
    public void Record(BuildContext context)
    {
        if (context.SpecialItems is not { } special)
        {
            return;
        }
        var (name, result) = special;

        string me3Dir = context.Resource(BuildPipeline.Me3Folder);
        SortedDictionary<string, string> playerFiles = PackageExporter.PlayerFiles(me3Dir);
        SeedDataFile.Write(Path.Combine(me3Dir, HfamOverlayFolder), $"{name} {context.Randomizer.GetBaseSeed()}",
            result.ShardCheckFlags.Select(flag => checked((int)flag)), checked((int)result.OMotherCheckFlag), playerFiles);

        int packageFiles = playerFiles.Keys.Count(path => path.StartsWith("package/", StringComparison.OrdinalIgnoreCase));
        int modFiles = playerFiles.Keys.Count(path => path.StartsWith("mods/", StringComparison.OrdinalIgnoreCase));
        int dlls = playerFiles.Keys.Count(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        result.Report.Add($"{HfamOverlayFolder}/{SeedDataFile.FileName}: shard locations, hashes of {packageFiles} package files, "
            + $"{modFiles} files in mods and the Mod Engine profile, {dlls} DLLs");
    }

    // The seed's options file says which enemy is in which arena
    private static void NameBosses(BuildContext context, string setName, string packageDir)
    {
        string setDir = context.Resource("PatchSets", setName);
        if (!File.Exists(Path.Combine(setDir, BossNames.ListFile)))
        {
            return;
        }
        string optionsDir = Path.Combine(RandomizerSeeds.Folder, context.Options.GetChoice("rando_seed.name"), "options");
        string? optionsFile = Directory.Exists(optionsDir)
            ? Directory.GetFiles(optionsDir, "*.randomizeopt").FirstOrDefault()
            : null;
        context.Report[$"Boss names ({setName})"] = optionsFile == null
            ? new List<string> { "The seed has no options file, so there's no telling which boss is where" }
            : BossNames.Apply(packageDir, setDir, BossNames.ReadPlacements(optionsFile));
    }

    // Native DLLs, relative to the Mod Engine 3 folder, that come with each set
    public IEnumerable<string> Natives(OptionSet options)
    {
        if (options.GetBool("patch_sets.ignite_2v2")) yield return HfamOverlayFolder + "/hfam_overlay.dll";
    }

    public IEnumerable<string> ParamPatches(OptionSet options) =>
        Sets.Where(s => options.GetBool(s.Key)).Select(s => s.Name + ".csv");

    public IEnumerable<string> PatchSets(OptionSet options) =>
        Sets.Where(s => options.GetBool(s.Key)).Select(s => s.Name);

    // Weapon buffs are part of the Ignite set (PatchSets/ignite_2v2/weapon_buffs.csv)
    public IEnumerable<string> WeaponBuffSets(OptionSet options) =>
        options.GetBool("patch_sets.ignite_2v2") ? new[] { "ignite_2v2" } : Array.Empty<string>();
}