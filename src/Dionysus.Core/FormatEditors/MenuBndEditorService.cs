// SPDX-License-Identifier: GPL-3.0-only
// Originally part of the Athena Randomizer (https://github.com/ignitesouls/AthenaRandomizer),
// copyright the Athena Randomizer contributors. Modified for Dionysus Arcade.
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

public class MenuBndEditorService
{
    private readonly BND4 menuBnd;
    private readonly FMG lineHelp;
    private FMG? menuText; // only opened for changes
    public static readonly int[] LineHelpClassDescriptionIDs = { 297130, 297131, 297132, 297133, 297134, 297135, 297138, 297136, 297137, 297139, 297140, 297141 };

    private MenuBndEditorService(BND4 bnd)
    {
        menuBnd = bnd;
        BinderFile file = menuBnd.Files.FirstOrDefault(f => Path.GetFileName(f.Name) == "GR_LineHelp.fmg")
            ?? throw new Exception("Failed to read FMG file necessary for rewriting starting class descriptions.");
        lineHelp = FMG.Read(file.Bytes);
    }

    // The line under class i on the character creation screen, or null if there isn't one
    public string? GetClassDescription(int i) =>
        i >= 0 && i < LineHelpClassDescriptionIDs.Length ? lineHelp[LineHelpClassDescriptionIDs[i]] : null;

    public void SetClassDescription(int i, string classDescription)
    {
        int lineHelpFmgIndex = LineHelpClassDescriptionIDs[i];
        lineHelp[lineHelpFmgIndex] = classDescription;
    }

    // The first screen's names are a run of their own, in the order of the classes
    private const int FirstClassName = 288100;

    // Changes class i's name on both screens that show it
    public void SetClassName(int i, string name)
    {
        menuText ??= FMG.Read(MenuTextFile().Bytes);
        menuText[FirstClassName + i] = name;
        menuText[LineHelpClassDescriptionIDs[i]] = name; // the character creator's names have the same IDs as its lines
    }

    // Adds or changes texts the menus use, by their ID
    public void SetMenuTexts(IEnumerable<(int Id, string Text)> texts)
    {
        menuText ??= FMG.Read(MenuTextFile().Bytes);
        foreach (var (id, text) in texts)
        {
            menuText[id] = text;
        }
    }

    private BinderFile MenuTextFile() => menuBnd.Files.FirstOrDefault(f => Path.GetFileName(f.Name) == "GR_MenuText.fmg")
        ?? throw new InvalidDataException("The menu text has no GR_MenuText.fmg.");

    public static MenuBndEditorService ReadFromMenuBndFilePath(string menuBndFilePathIn) =>
        new(BND4.Read(File.ReadAllBytes(menuBndFilePathIn)));

    // Opens an archive that has already been read (and possibly patched)
    public static MenuBndEditorService FromBnd(BND4 bnd) => new(bnd);

    public void WriteToMenuBndFilePath(string menuBndFilePathOut)
    {
        foreach (BinderFile file in menuBnd.Files)
        {
            if (Path.GetFileName(file.Name) == "GR_LineHelp.fmg")
            {
                file.Bytes = lineHelp.Write();
            }
        }

        if (menuText != null)
        {
            MenuTextFile().Bytes = menuText.Write();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(menuBndFilePathOut)!);
        File.WriteAllBytes(menuBndFilePathOut, menuBnd.Write());
    }
}