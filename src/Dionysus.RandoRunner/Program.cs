// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows.Forms;

namespace Dionysus.RandoRunner;

internal static class Program
{
    // Usage: Dionysus.RandoRunner <randomizer folder> <lib folder> <options.randomizeopt> <output folder> <eldenring.exe>
    //        [slot tag rules, see SlotTags]
    // Progress goes to stderr as "STATUS ..." lines; the spoiler log goes to <output>/spoiler_logs.
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (5 or 6))
        {
            Console.Error.WriteLine("Usage: Dionysus.RandoRunner <randomizer> <lib> <options> <output> <eldenring.exe> [slot tags]");
            return 2;
        }
        try
        {
            Run(args.Select(Path.GetFullPath).ToArray());
            return 0;
        }
        catch (Exception ex)
        {
            Exception inner = ex is TargetInvocationException { InnerException: not null } t ? t.InnerException : ex;
            Console.Error.WriteLine("ERROR " + inner);
            return 1;
        }
    }

    private static void Run(string[] a)
    {
        string randomizerDir = a[0], libDir = a[1], optionsPath = a[2], outDir = a[3], gameExe = a[4];
        string? slotTagRules = a.Length > 5 ? a[5] : null;

        // Matt's DLLs, and the native libraries that came with them
        Environment.SetEnvironmentVariable("PATH", $"{libDir};{randomizerDir};{Environment.GetEnvironmentVariable("PATH")}");
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            string path = Path.Combine(libDir, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };

        // The randomizer finds its data (diste, presets) relative to the working directory, as when run from its folder
        Directory.SetCurrentDirectory(randomizerDir);

        Assembly rc = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(libDir, "RandomizerCommon.dll"));
        Type T(string name) =>
            rc.GetType("RandomizerCommon." + name)
            ?? rc.GetExportedTypes().FirstOrDefault(t => t.Name == name)
            ?? throw new MissingMemberException($"RandomizerCommon has no type {name}; this randomizer version may not be supported.");

        // Text measuring exactly as Matt's own window sets it up
        T("CharacterWriter").GetField("MeasureText")!
            .SetValue(null, new Func<string, Font, int>((s, f) => TextRenderer.MeasureText(s, f).Width));

        // The options file, read the same way Matt's "Import options" reads it
        Type fileType = T("RandomizerOptionsFile");
        object file = fileType.GetMethod("Load", new[] { typeof(string) })!.Invoke(null, new object[] { optionsPath })!;
        object options = fileType.GetProperty("OptionsValue")!.GetValue(file)!;
        object? enemyPreset = fileType.GetProperty("EnemyPresetValue")!.GetValue(file);
        object? itemPreset = fileType.GetProperty("ItemPresetValue")!.GetValue(file);
        string? helperConfig = (string?)fileType.GetProperty("HelperConfig")!.GetValue(file);

        string fileVersion = (string)fileType.GetProperty("Version")!.GetValue(file)!;
        string version = (string)T("Randomizer").GetField("EldenVersion")!.GetValue(null)!;
        if (fileVersion != version)
        {
            Console.Error.WriteLine($"STATUS Warning: the options file is for randomizer {fileVersion}, this randomizer is {version}");
        }

        object messages = Activator.CreateInstance(T("Messages"), "diste", false)!;

        // The same setup his window does before randomizing (copies oo2core, backs up saves)
        object?[] setupArgs = { messages, gameExe, null };
        if (!(bool)T("MiscSetup").GetMethod("ModifyEldenRingFiles")!.Invoke(null, setupArgs)!)
        {
            throw new InvalidOperationException((string?)setupArgs[2] ?? "Randomizer setup failed.");
        }

        Type randomizerType = T("Randomizer");
        MethodInfo randomize = randomizerType.GetMethods().First(m =>
            m.Name == "Randomize" && m.GetParameters().Length > 2 && m.GetParameters()[0].ParameterType.Name == "RandomizerOptions");
        object? Arg(ParameterInfo p) => p.Name switch
        {
            "opt" => options,
            "type" => Enum.Parse(p.ParameterType, "ER"),
            "notify" => new Action<string>(status => Console.Error.WriteLine("STATUS " + status)),
            "outPath" => outDir,
            "enemyPreset" => enemyPreset,
            "itemPreset" => itemPreset,
            "messages" => messages,
            "gameExe" => gameExe,
            "modDirs" => p.ParameterType.GetMethod("FromPath", new[] { typeof(string) })?.Invoke(null, new object?[] { "" }),
            _ => p.HasDefaultValue ? p.DefaultValue : null,
        };
        object?[] callArgs = randomize.GetParameters().Select(Arg).ToArray();

        // The spoiler log, named the way Matt's window names it
        Directory.CreateDirectory(outDir);
        string logDir = Path.Combine(outDir, "spoiler_logs");
        Directory.CreateDirectory(logDir);
        object seed = options.GetType().GetProperty("Seed")!.GetValue(options)!;
        object hash = options.GetType().GetMethod("ConfigHash")!.Invoke(options, null)!;
        string logPath = Path.Combine(logDir, $"{DateTime.Now:yyyy-MM-dd_HH.mm.ss}_log_{seed}_{hash}.txt");

        TextWriter stdout = Console.Out;
        using (new SlotTags(randomizerDir, slotTagRules))
        using (StreamWriter log = File.CreateText(logPath))
        {
            Console.SetOut(log);
            try
            {
                randomize.Invoke(Activator.CreateInstance(randomizerType), callArgs);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                throw;
            }
            finally
            {
                Console.SetOut(stdout);
            }
        }

        if (helperConfig != null)
        {
            File.WriteAllText(Path.Combine(outDir, "RandomizerHelper_config.ini"), helperConfig);
        }
        Console.Error.WriteLine("STATUS Randomization complete");
    }
}