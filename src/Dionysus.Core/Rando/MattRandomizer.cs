// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.IO.Compression;

namespace Dionysus.Core.Rando;

// Runs Matt's Item and Enemy Randomizer from the user's own copy (zip or folder).
// Kept in this one class (plus the runner program) so it's easy to replace when an official mechanism exists.
public static class MattRandomizer
{
    private const string ExeName = "EldenRingRandomizer.exe";

    // Set by the app at startup
    public static string WorkFolder { get; set; } = "";
    public static string RunnerExe { get; set; } = "";

    // Dionysus's own working copy of the randomizer, unpacked once per zip, and the DLLs extracted from its exe
    public static (string RandomizerDir, string LibDir) Prepare(string source, Action<string> progress)
    {
        string randomizerDir;
        if (Directory.Exists(source))
        {
            randomizerDir = FindRandomizerDir(source);
        }
        else if (File.Exists(source) && source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var info = new FileInfo(source);
            string copy = Path.Combine(WorkFolder, $"{Path.GetFileNameWithoutExtension(source)}_{info.Length}_{info.LastWriteTimeUtc.Ticks}");
            if (!Directory.Exists(copy))
            {
                progress("Unpacking Matt's randomizer...");
                string temp = copy + ".partial";
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
                ZipFile.ExtractToDirectory(source, temp);
                Directory.Move(temp, copy);
            }
            randomizerDir = FindRandomizerDir(copy);
        }
        else
        {
            throw new FileNotFoundException("Set Matt's randomizer (its .zip or its folder) in Settings first.");
        }

        string libDir = Path.Combine(randomizerDir, "dionysus_lib");
        if (!File.Exists(Path.Combine(libDir, "RandomizerCommon.dll")))
        {
            progress("Extracting the randomizer's libraries...");
            SingleFileBundle.Extract(Path.Combine(randomizerDir, ExeName), libDir);
        }
        return (randomizerDir, libDir);
    }

    // slotTagRules: a template's .slottags.txt, or null (see SlotTags in Dionysus.RandoRunner)
    public static void Run(string randomizerDir, string libDir, string optionsFile, string outDir, string gameExe,
        string? slotTagRules, Action<string> progress)
    {
        if (!File.Exists(RunnerExe)) throw new FileNotFoundException($"The randomizer runner is missing: {RunnerExe}");
        if (!File.Exists(gameExe)) throw new FileNotFoundException("Set eldenring.exe in Settings first.");

        var start = new ProcessStartInfo(RunnerExe)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string arg in new[] { randomizerDir, libDir, optionsFile, outDir, gameExe })
        {
            start.ArgumentList.Add(arg);
        }
        if (slotTagRules != null)
        {
            start.ArgumentList.Add(slotTagRules);
        }

        using Process process = Process.Start(start)!;
        var errors = new List<string>();
        string? line;
        while ((line = process.StandardError.ReadLine()) != null)
        {
            if (line.StartsWith("STATUS ")) progress(line[7..]);
            else errors.Add(line);
        }
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            string detail = string.Join(" ", errors.Take(3)).Replace("ERROR ", "");
            throw new InvalidOperationException($"Matt's randomizer failed: {detail}");
        }
    }

    private static string FindRandomizerDir(string root) =>
        Path.GetDirectoryName(Directory.EnumerateFiles(root, ExeName, SearchOption.AllDirectories).FirstOrDefault()
            ?? throw new FileNotFoundException($"{ExeName} wasn't found in {root}."))!;
}