// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Windows;
using Dionysus.Core.Rando;

namespace Dionysus.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Show any unexpected error in a message box instead of closing silently
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.ToString(), "Dionysus Arcade error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            Shutdown();
        };

        // SoulsFormats and ParamsEditor find their files relative to the working directory,
        // so always run from the app's own folder, however the app was launched.
        Directory.SetCurrentDirectory(AppPaths.AppFolder);
        RandomizerTemplates.BuiltInFolder = Path.Combine(AppPaths.ResourcesRoot, "RandomizerTemplates");
        Dionysus.Core.Randomization.FeaturedClasses.ListPath = Path.Combine(AppPaths.ResourcesRoot, "PatchSets", "ignite_2v2",
            Dionysus.Core.Randomization.FeaturedClasses.ListFile);
        RandomizerTemplates.UserFolder = Path.Combine(AppPaths.DataFolder, "RandomizerTemplates");
        RandomizerSeeds.Folder = Path.Combine(AppPaths.DataFolder, "Seeds");
        RandomizerSeeds.BarConfigFolder = Path.Combine(AppPaths.ResourcesRoot, "BAR", "Configurations");
        MattRandomizer.WorkFolder = Path.Combine(AppPaths.DataFolder, "MattRandomizer");
        MattRandomizer.RunnerExe = Path.Combine(AppPaths.AppFolder, "RandoRunner", "Dionysus.RandoRunner.exe");
        base.OnStartup(e);
    }
}