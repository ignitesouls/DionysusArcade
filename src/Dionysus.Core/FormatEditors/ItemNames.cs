// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using Dionysus.Core.Workspace;
using SoulsFormats;
using System.Text.RegularExpressions;

namespace Dionysus.Core.FormatEditors;

// One row of an extra mod's names.csv. Kind is "weapon" (Id is its base ID) or "skill" (Id is the textId of its row in
// SwordArtsParam). GameName is only a note: the Id decides.
public sealed record ItemNameRow(string Kind, int Id, string GameName, string NewName);

// New names for weapons and skills. A weapon's affinities get it too ("Heavy Just Milady"), and so do the lines on the
// class screen that list the weapon. Other texts that mention the name stay as they are: "Black Knife" is also an armor, a
// kind of assassin and a catacomb.
// names.fr.csv has the French ones. A language without a list keeps the game's names.
public static class ItemNames
{
    public const string ListFile = "names.csv";

    private const int LastAffinity = 1200; // Occult. A weapon's affinities follow its own ID in steps of 100

    // folder: a mod's folder with its own copy of the text archives
    public static List<string> Apply(string folder, string changesDir)
    {
        string csv = Path.Combine(changesDir, ListFile);
        List<ItemNameRow> english = CsvReaderUtils.Read<ItemNameRow>(csv);
        return GameLanguages.In(folder)
            .Select(language => (language == GameLanguages.English ? english : GameLanguages.Translated<ItemNameRow>(csv, language))
                is { } rows ? Rename(folder, language, rows) : $"{language}: no list of new names, so the game's stay")
            .ToList();
    }

    private static string Rename(string folder, string language, List<ItemNameRow> rows)
    {
        string itemText = Path.Combine(folder, "msg", language, GameFiles.ItemTextArchive);
        if (!File.Exists(itemText))
        {
            return $"{language}: no item text in this build, so no new names";
        }

        BND4 archive = BND4.Read(File.ReadAllBytes(itemText));
        var found = new HashSet<ItemNameRow>();
        var weapons = new List<(string Old, string New)>();
        foreach (BinderFile file in archive.Files)
        {
            // WeaponName.fmg, WeaponName_dlc01.fmg and so on; skills are in ArtsName
            string name = Path.GetFileNameWithoutExtension(file.Name);
            string kind = name.StartsWith("WeaponName", StringComparison.Ordinal) ? "weapon"
                : name.StartsWith("ArtsName", StringComparison.Ordinal) ? "skill" : "";
            List<ItemNameRow> here = rows.Where(row => row.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase)).ToList();
            if (here.Count == 0)
            {
                continue;
            }

            FMG texts = FMG.Read(file.Bytes);
            bool changed = false;
            foreach (ItemNameRow row in here)
            {
                if (texts[row.Id] is not { Length: > 0 } old)
                {
                    continue;
                }
                int last = kind == "weapon" ? row.Id + LastAffinity : row.Id;
                foreach (FMG.Entry entry in texts.Entries.Where(e => e.ID >= row.Id && e.ID <= last && !string.IsNullOrEmpty(e.Text)))
                {
                    string renamed = entry.Text.Replace(old, row.NewName);
                    if (kind == "weapon")
                    {
                        weapons.Add((entry.Text, renamed)); // "Heavy Milady" has to be found in a class line too
                    }
                    entry.Text = renamed;
                }
                found.Add(row);
                changed = true;
            }
            if (changed)
            {
                file.Bytes = texts.Write();
            }
        }
        if (found.Count > 0)
        {
            File.WriteAllBytes(itemText, archive.Write());
        }

        int lines = RenameInClassLines(Path.Combine(folder, "msg", language, GameFiles.MenuTextArchive), weapons);
        string missing = string.Join(", ", rows.Where(row => !found.Contains(row)).Select(row => $"{row.Kind} {row.Id} {row.GameName}"));
        return $"{language}: {found.Count} new names, and in {lines} class lines"
            + (missing.Length > 0 ? $". Not found: {missing}" : "");
    }

    private static int RenameInClassLines(string menuTextPath, List<(string Old, string New)> weapons)
    {
        if (weapons.Count == 0 || !File.Exists(menuTextPath))
        {
            return 0;
        }
        MenuBndEditorService menuText = MenuBndEditorService.ReadFromMenuBndFilePath(menuTextPath);
        int changed = 0;
        for (int i = 0; i < MenuBndEditorService.LineHelpClassDescriptionIDs.Length; i++)
        {
            string line = menuText.GetClassDescription(i) ?? "";
            string renamed = weapons.Aggregate(line, (text, weapon) => InClassLine(weapon.Old).Replace(text, _ => weapon.New));
            if (renamed != line)
            {
                menuText.SetClassDescription(i, renamed);
                changed++;
            }
        }
        if (changed > 0)
        {
            menuText.WriteToMenuBndFilePath(menuTextPath);
        }
        return changed;
    }

    // A whole item of a list like "Milady +10, Black Knife (-3)". The randomizer wraps these lines itself, so a name can be
    // split over two rows.
    private static Regex InClassLine(string name) => new(@"(?<=(^|[,，])\s*)"
        + string.Join(@"\s+", name.Split(' ').Select(Regex.Escape)) + @"(?=\s*([,，(（+]|$))");
}
