// SPDX-License-Identifier: GPL-3.0-only
using Dionysus.Core.Data;
using Dionysus.Core.Pipeline;

namespace Dionysus.Core.FormatEditors;

// The game's text is in one folder per language, like msg/engus and msg/frafr. A patch set's text lists are English; a
// list's French version is next to it, with .fr in its name (text.fr.csv), as eldentrans writes it.
public static class GameLanguages
{
    public const string English = "engus";

    // The languages to write text in: English, and every other one that players get and the package has files for
    public static List<string> In(string packageDir) => PackageExporter.MsgLanguages
        .Where(language => language == English || Directory.Exists(Path.Combine(packageDir, "msg", language)))
        .OrderByDescending(language => language == English).ToList();

    // A list in one language, or null if there is only the English one
    public static List<T>? Translated<T>(string csvPath, string language)
    {
        string path = Path.ChangeExtension(csvPath, $".{language[..2]}.csv"); // frafr is fr
        return language != English && File.Exists(path) ? CsvReaderUtils.Read<T>(path) : null;
    }
}
