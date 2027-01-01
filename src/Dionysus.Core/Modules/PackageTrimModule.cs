// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using Dionysus.Core.Options;
using Dionysus.Core.Pipeline;

namespace Dionysus.Core.Modules;

// Makes the package smaller by leaving out the half of the game a seed doesn't use. The randomizer changes every map,
// so a DLC seed comes with all of the base game's too. A removed map still loads, as the game's own.
// The same rules as the Ascension website's package trimmer.
public sealed class PackageTrimModule : IModule
{
    public const string Trim = "package.trim";

    private const string Everything = "Keep everything";
    private const string NoBaseGame = "Remove base game";
    private const string NoDlc = "Remove DLC";

    // The files that belong to one map: its enemies and items, its events, its dialogue. Files every map shares, such
    // as common.emevd.dcx, don't match, so they always stay.
    private static readonly Regex MapFile = new(@"^(?:map/mapstudio|event|script/talk)/(m\d\d_\d\d)_",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DlcMap = new(@"^m(?:2\d|4[0-3]|61)_",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Base game maps a DLC seed needs: shared dialogue (which starts DLC runs), the Chapel of Anticipation, Roundtable
    // Hold and the Stranded Graveyard
    private static readonly Regex StartMap = new(@"^m(?:00_00|10_01|11_10|18_\d\d)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public string Id => "package";
    public string DisplayName => "Package Size";
    public string Category => "Setup";

    public IReadOnlyList<OptionDefinition> Options { get; } = new List<OptionDefinition>
    {
        new ChoiceOption(Trim, "Files of unused areas", Everything, new[] { Everything, NoBaseGame, NoDlc },
            $"{Everything}: for seeds that use both, so it's the largest download.\n"
            + $"{NoBaseGame}: for DLC seeds. Keeps the DLC, Chapel of Anticipation, Stranded Graveyard and Roundtable Hold. "
            + "Other base game areas load without the randomizer's changes.\n"
            + $"{NoDlc}: for base game seeds. Keeps the whole base game. DLC areas load without the randomizer's changes."),
    };

    public bool IsActive(OptionSet options) => options.GetChoice(Trim) != Everything;

    public void Apply(BuildContext context) { }

    // Before seed_data.bin records the files and before the zip is made, so both have the smaller package
    public void Finish(BuildContext context)
    {
        string choice = context.Options.GetChoice(Trim);

        // Matt's randomizer builds on this package and makes every map again, so there is nothing to gain
        if (context.Options.GetBool("randomizer.enabled"))
        {
            context.Report["Package size"] = new List<string>
            {
                $"{choice}: skipped, because this build is finished by Matt's randomizer",
            };
            return;
        }

        string packageDir = context.Resource(BuildPipeline.Me3Folder, "package");
        int removed = 0;
        long bytes = 0;
        foreach (string file in Directory.GetFiles(packageDir, "*", SearchOption.AllDirectories))
        {
            string gamePath = Path.GetRelativePath(packageDir, file).Replace('\\', '/');
            if (Unused(gamePath, choice))
            {
                bytes += new FileInfo(file).Length;
                File.Delete(file);
                removed++;
            }
        }
        context.Report["Package size"] = new List<string>
        {
            $"{choice}: {removed} map, event and dialogue files removed, {bytes / 1048576.0:0.0} MB",
        };
    }

    // Whether a file (by its path in the package) is for a map the choice leaves out
    private static bool Unused(string gamePath, string choice)
    {
        Match match = MapFile.Match(gamePath);
        if (!match.Success)
        {
            return false;
        }
        string map = match.Groups[1].Value;
        bool dlc = DlcMap.IsMatch(map);
        return choice == NoDlc ? dlc : !dlc && !StartMap.IsMatch(map);
    }
}
