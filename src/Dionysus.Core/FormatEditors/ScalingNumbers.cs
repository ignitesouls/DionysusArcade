// SPDX-License-Identifier: GPL-3.0-only
using Andre.Formats;
using Dionysus.Core.Pipeline;
using Dionysus.Core.Workspace;
using SoulsFormats;
using System.Globalization;

namespace Dionysus.Core.FormatEditors;

// Shows a weapon's scaling as a letter and a number in the menus: "B (101)" instead of "B".
//
// The game has no way to put the two together. A menu line (MenuPropertySpecParam) says in FormatType which table of
// MenuValueTableParam turns its number into a text; the scaling lines use the one at row 100: from 175 on "S", from 140 on
// "A" and so on. So this adds a table with a row and a text for every number, and points the scaling lines at it.
// The text fields in three menu files are too narrow for that. Wider ones are in ExtraMods/scaling_numbers.
//
// Anyone can turn the numbers off by deleting one folder from a seed. The seed's own texts for the new table are only the
// letters. The ones with numbers are in mods, in a folder with the menu files:
//   hfam_scaling_numbers   in a seed with the winter mod. That has menu texts of its own, which win over the seed's. So
//                          this folder has the winter mod's texts with the numbers, and loads after it
//   scaling_numbers        in every other seed: the seed's texts with the numbers
// A player who deletes the winter mod but keeps hfam_scaling_numbers still sees the winter mod's menu texts: IGNITE at a new
// grace, its loading tips, and its weapon names on the class screen.
// GrigLog's mod No Scaling Letters (nexusmods.com/eldenring/mods/3770) showed which lines and text fields these are.
public static class ScalingNumbers
{
    public const string ModFolder = "scaling_numbers";
    private const string HfamFolder = "hfam_scaling_numbers";

    // The lines with Str, Dex, Int, Fai and Arc scaling: on weapons, then on tools
    private static readonly int[] ScalingLines = { 201, 202, 203, 204, 205, 370, 371, 372, 373, 374 };

    private const int GameTable = 100;
    private const int NoScalingRow = 106; // the last row of the game's table: "-" for 0

    private const int FirstRow = 500;     // the game's rows end at 412. From here on, one for each number, highest first
    private const int Highest = 500;      // the highest scaling in the game is 459; anything above shows as this
    private const int FirstText = 420000; // GR_MenuText has nothing from 406002 to 501998. The text for 101 is 420101

    private static readonly (int From, string Letter)[] Letters =
        { (175, "S"), (140, "A"), (90, "B"), (60, "C"), (25, "D"), (1, "E") };

    // In a table, the first row that fits counts. CompareType 1 means "this number or more"
    private const int OrMore = 1;

    public static void AddTable(BND4 regulation, string defsFolder)
    {
        (BinderFile tableFile, Param table) = Open(regulation, "MenuValueTableParam", defsFolder, "MenuValueTableSpecParam.xml");
        Param.Row noScaling = table[NoScalingRow]
            ?? throw new InvalidDataException($"MenuValueTableParam has no row {NoScalingRow}.");
        for (int number = Highest; number >= 1; number--)
        {
            AddRow(FirstRow + Highest - number, number, FirstText + number, OrMore, Text(number));
        }
        AddRow(FirstRow + Highest, Get(table, noScaling, "value"), Get(table, noScaling, "textId"),
            Get(table, noScaling, "compareType"), "no scaling");
        tableFile.Bytes = table.Write();

        (BinderFile linesFile, Param lines) = Open(regulation, "MenuPropertySpecParam", defsFolder, "MenuPropertySpecParam.xml");
        foreach (int id in ScalingLines)
        {
            Param.Row line = lines[id] ?? throw new InvalidDataException($"MenuPropertySpecParam has no row {id}.");
            if (Get(lines, line, "FormatType") != GameTable)
            {
                throw new InvalidDataException($"Row {id} of MenuPropertySpecParam isn't a scaling line any more.");
            }
            Set(lines, line, "FormatType", FirstRow);
        }
        linesFile.Bytes = lines.Write();

        void AddRow(int id, int value, int textId, int compareType, string name)
        {
            Param.Row row = ParamPatcher.AddRow(table, id, name);
            Set(table, row, "value", value);
            Set(table, row, "textId", textId);
            Set(table, row, "compareType", compareType);
        }
    }

    // The seed's own texts: the letters, as in the game's table. They are the same in every language
    public static void AddLetters(MenuBndEditorService menuText) =>
        menuText.SetMenuTexts(Enumerable.Range(1, Highest).Select(number => (FirstText + number, Letter(number))));

    // Adds the texts with numbers to the mod's folder, which has the menu files already. mods: the extra mods in this build.
    // Returns the folder's final name. It has to load last.
    public static string AddNumbers(string packageDir, string modsDir, IEnumerable<string> mods)
    {
        // The menu texts the game would load without this: an extra mod's if one has any, or the seed's
        string textsFrom = mods.Where(mod => mod != ModFolder).Select(mod => Path.Combine(modsDir, mod))
            .LastOrDefault(mod => PackageExporter.MsgLanguages.Any(language => File.Exists(MenuText(mod, language)))) ?? packageDir;
        string name = textsFrom == packageDir ? ModFolder : HfamFolder;
        string folder = Path.Combine(modsDir, name);
        if (name != ModFolder)
        {
            Directory.Move(Path.Combine(modsDir, ModFolder), folder);
        }

        foreach (string language in PackageExporter.MsgLanguages)
        {
            string? source = new[] { textsFrom, packageDir }.Select(from => MenuText(from, language)).FirstOrDefault(File.Exists);
            if (source != null)
            {
                MenuBndEditorService menuText = MenuBndEditorService.ReadFromMenuBndFilePath(source);
                menuText.SetMenuTexts(Enumerable.Range(1, Highest).Select(number => (FirstText + number, Text(number))));
                menuText.WriteToMenuBndFilePath(MenuText(folder, language));
            }
        }
        return name;
    }

    private static string MenuText(string folder, string language) =>
        Path.Combine(folder, "msg", language, GameFiles.MenuTextArchive);

    private static string Letter(int number) => Letters.First(letter => number >= letter.From).Letter;
    private static string Text(int number) => $"{Letter(number)} ({number})";

    private static (BinderFile File, Param Param) Open(BND4 regulation, string name, string defsFolder, string def)
    {
        BinderFile file = regulation.Files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f.Name) == name)
            ?? throw new InvalidDataException($"The regulation has no '{name}'.");
        Param param = Param.Read(file.Bytes);
        param.ApplyParamdef(PARAMDEF.XmlDeserialize(Path.Combine(defsFolder, def)));
        return (file, param);
    }

    private static int Get(Param param, Param.Row row, string field) =>
        Convert.ToInt32(Column(param, field).GetValue(row), CultureInfo.InvariantCulture);

    private static void Set(Param param, Param.Row row, string field, int value)
    {
        Param.Column column = Column(param, field);
        column.SetValue(row, ParamPatcher.ParseValue(column, value.ToString(CultureInfo.InvariantCulture)));
    }

    private static Param.Column Column(Param param, string field) =>
        param[field] ?? throw new InvalidDataException($"{param.ParamType} has no field '{field}'.");
}
