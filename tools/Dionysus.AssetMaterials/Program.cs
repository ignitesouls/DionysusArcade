// SPDX-License-Identifier: GPL-3.0-only
// Writes which materials every asset and map piece of an unpacked game uses, as a CSV with one line per model. The winter
// mod changes materials, so this is how to tell which buildings a material is on (Resources/ExtraMods/README.md).
//
//   Dionysus.AssetMaterials <game folder> <output .csv>
//
// Only reads the game's files.
using SoulsFormats;
using System.Collections.Concurrent;
using System.Text;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: Dionysus.AssetMaterials <game folder> <output .csv>");
    return 1;
}
string game = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);

// SoulsFormats looks for oo2core_6_win64.dll in the working directory, so work from the tool's own folder
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

List<string> models = new[] { ("asset", "*.geombnd.dcx"), ("map", "*.mapbnd.dcx") }
    .Select(kind => (Folder: Path.Combine(game, kind.Item1), Pattern: kind.Item2))
    .Where(kind => Directory.Exists(kind.Folder))
    .SelectMany(kind => Directory.EnumerateFiles(kind.Folder, kind.Pattern, SearchOption.AllDirectories)).ToList();
if (models.Count == 0)
{
    Console.Error.WriteLine($"There are no asset or map files in {game}. It has to be the folder of an unpacked game, with 'asset' in it.");
    return 1;
}
Console.WriteLine($"Reading {models.Count} models...");

var lines = new ConcurrentBag<string>();
var failed = new ConcurrentBag<string>();
Parallel.ForEach(models, path =>
{
    string name = Path.GetFileName(path).Split('.')[0];
    try
    {
        IEnumerable<string> materials = BND4.Read(File.ReadAllBytes(path)).Files
            .Where(file => file.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase))
            .SelectMany(file => Materials(file.Bytes.ToArray()))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        lines.Add($"{name},{string.Join(';', materials)}");
    }
    catch (Exception ex)
    {
        failed.Add($"{name}: {ex.Message}");
    }
});

File.WriteAllLines(output, lines.Order(StringComparer.OrdinalIgnoreCase).Prepend("Model,Materials"));
Console.WriteLine($"{lines.Count} models written to {output}");
foreach (string problem in failed.Take(10))
{
    Console.WriteLine($"Couldn't read {problem}");
}
return 0;

// The material files a FLVER model names, without folder and extension. They follow the header and the dummy points.
static List<string> Materials(byte[] flver)
{
    int Number(int at) => BitConverter.ToInt32(flver, at);
    int dummies = Number(0x14), count = Number(0x18);
    return Enumerable.Range(0, count).Select(i =>
    {
        int start = Number(0x80 + dummies * 0x40 + i * 0x20 + 4), end = start;
        while (flver[end] != 0 || flver[end + 1] != 0)
        {
            end += 2;
        }
        string path = Encoding.Unicode.GetString(flver, start, end - start);
        string file = path[(path.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        return file.Contains('.') ? file[..file.LastIndexOf('.')] : file;
    }).Where(name => name.Length > 0).ToList();
}
