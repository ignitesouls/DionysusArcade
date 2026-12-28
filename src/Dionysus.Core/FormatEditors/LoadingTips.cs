// SPDX-License-Identifier: GPL-3.0-only
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's loading_tips.csv: a loading screen tip. A \n in Text starts a new line.
public sealed record LoadingTipRow(string Title, string Text);

// Replaces every tip on the game's loading screens with the ones in loading_tips.csv, in every language the package has
// text for (loading_tips.fr.csv is the French version, and languages without one get the English tips). The game
// picks a tip by its ID, so the new ones are dealt out over the game's own IDs and each fills about as many of them.
public static class LoadingTips
{
    public const string ListFile = "loading_tips.csv";

    private const string TextArchive = "menu_dlc02.msgbnd.dcx";
    private const string TitleText = "LoadingTitle"; // LoadingTitle.fmg, LoadingTitle_dlc01.fmg, LoadingTitle_dlc02.fmg
    private const string BodyText = "LoadingText";   // the same for the text under the title

    public static string Apply(string packageDir, string vanillaDir, string language, List<LoadingTipRow> tips)
    {
        string packaged = Path.Combine(packageDir, "msg", language, TextArchive);
        string vanilla = Path.Combine(vanillaDir, "msg", language, TextArchive);
        if (language != GameLanguages.English && !File.Exists(packaged) && !File.Exists(vanilla))
        {
            return $"{language}: no menu text in the package, so its loading screen tips stay";
        }
        BND4 archive = BND4.Read(File.ReadAllBytes(File.Exists(packaged) ? packaged : vanilla));

        List<(BinderFile File, FMG Text)> titles = Read(archive, TitleText);
        List<(BinderFile File, FMG Text)> bodies = Read(archive, BodyText);
        List<int> ids = titles.SelectMany(t => t.Text.Entries)
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Text))
            .Select(entry => entry.ID).Distinct().Order().ToList();
        if (ids.Count == 0)
        {
            throw new InvalidDataException($"{TextArchive} has no loading screen tips to replace.");
        }

        Replace(titles, ids, tips, tip => tip.Title);
        Replace(bodies, ids, tips, tip => tip.Text);

        Directory.CreateDirectory(Path.GetDirectoryName(packaged)!);
        File.WriteAllBytes(packaged, archive.Write());
        return $"{language}: {tips.Count} loading screen tips";
    }

    private static List<(BinderFile File, FMG Text)> Read(BND4 archive, string name) =>
        archive.Files.Where(f => Path.GetFileName(f.Name).StartsWith(name, StringComparison.OrdinalIgnoreCase))
            .Select(f => (f, FMG.Read(f.Bytes))).ToList();

    private static void Replace(List<(BinderFile File, FMG Text)> files, List<int> ids, List<LoadingTipRow> tips,
        Func<LoadingTipRow, string> part)
    {
        foreach (var (file, text) in files)
        {
            foreach (FMG.Entry entry in text.Entries.Where(e => !string.IsNullOrWhiteSpace(e.Text)))
            {
                int place = ids.IndexOf(entry.ID);
                if (place >= 0)
                {
                    entry.Text = part(tips[place % tips.Count]).Replace("\\n", "\n");
                }
            }
            file.Bytes = text.Write();
        }
    }
}
