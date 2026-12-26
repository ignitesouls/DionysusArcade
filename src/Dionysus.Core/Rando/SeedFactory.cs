// SPDX-License-Identifier: GPL-3.0-only
namespace Dionysus.Core.Rando;

// One seed number -> BAR's arena assignments -> Matt's randomizer -> an imported seed
public static class SeedFactory
{
    public static string Generate(string resourcesRoot, string randomizerSource, string gameExe,
        string templateName, string barConfig, int seed, Action<string> progress)
    {
        if (seed <= 0) throw new ArgumentException("Generated seeds need a positive seed number.");
        string templatePath = RandomizerTemplates.PathFor(templateName)
            ?? throw new FileNotFoundException($"Randomizer template '{templateName}' wasn't found.");
        var (randomizerDir, libDir) = MattRandomizer.Prepare(randomizerSource, progress);

        string work = Path.Combine(MattRandomizer.WorkFolder, "runs", $"{seed}_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(work);
        try
        {
            // BAR writes this seed into the options file, so Matt's randomizer uses the same number
            progress("Shuffling boss arenas (BAR)...");
            var barNotes = new List<string>();
            string optionsFile = BarRunner.Run(resourcesRoot, barConfig, templatePath, work, seed, barNotes);
            barNotes.ForEach(note => progress($"BAR: {note}"));

            string output = Path.Combine(work, "output");
            string slotTagRules = Path.ChangeExtension(templatePath, ".slottags.txt");
            MattRandomizer.Run(randomizerDir, libDir, optionsFile, output, gameExe,
                File.Exists(slotTagRules) ? slotTagRules : null, progress);

            progress("Importing the seed...");
            string name = RandomizerSeeds.Import(output, $"{DateTime.Now:yyyy-MM-dd_HHmmss}_seed{seed}").Name;

            // Keep the options file with the seed: it's shareable, and reproduces the seed in Matt's own window (except
            // for templates with a .slottags.txt, which Matt's window doesn't know about)
            string optionsCopy = Path.Combine(RandomizerSeeds.Folder, name, "options");
            Directory.CreateDirectory(optionsCopy);
            File.Copy(optionsFile, Path.Combine(optionsCopy, Path.GetFileName(optionsFile)));
            if (barNotes.Count > 0)
            {
                string barFolder = Path.Combine(RandomizerSeeds.Folder, name, "bar");
                Directory.CreateDirectory(barFolder);
                File.WriteAllLines(Path.Combine(barFolder, "bar_notes.txt"), barNotes);
            }
            return name;
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (Exception) { }
        }
    }
}