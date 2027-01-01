// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Modules;

namespace Dionysus.Core.Pipeline;

public static class ModuleRegistry
{
    // Modules run in this order
    public static IReadOnlyList<IModule> All { get; } = new List<IModule>
    {
        new PatchModule(),
        new PatchSetModule(),
        new StartingGracesModule(),
        new StartingClassesModule(),
        new FeaturedClassesModule(), // after everything that changes starting classes
        new ItemShuffleModule(),
        new TweaksModule(),
        new TalismanShopModule(),
        new StarlightShopModule(),
        new PackModule(),
        new AbsolootPowersModule(),
        new ScalingNumbersModule(), // before Mod Engine: extra mods load in this order, and the winter mod goes last
        new ModEngineModule(),
        new PackageTrimModule(),
        new RandomizerSeedModule(),
        new RandomizerModule(),
        new PreferencesModule(),

    };
}