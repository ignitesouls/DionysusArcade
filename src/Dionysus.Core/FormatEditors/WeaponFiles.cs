// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// The part of a weapon change that isn't params: new models, animations and scripts. Used with weapon_buffs.csv.
// Each folder in a patch set's weapon_files/ holds one weapon's files (or files several weapons share):
//
//   weapon_files/<name>/package/...      copied into the package as is, e.g. package/parts/wp_a_1206.partsbnd.dcx
//   weapon_files/<name>/tae/a271.tae     put into the player's animation file (chr/c0000.anibnd.dcx) under its number,
//                                        replacing the one there or added as a new one
//
// TAEs go in one by one because the package already has a c0000.anibnd.dcx (the Incursion pack's), and a second whole
// copy would undo the first. A new TAE also has to be registered in chr/c0000.behbnd.dcx (ERClipGeneratorTool,
// File > Import From Anibnd); that file is copied whole, so all weapons share one.
public static class WeaponFiles
{
    public const string Folder = "weapon_files";
    private const string PlayerAnimations = "chr/c0000.anibnd.dcx";

    private static readonly Regex TaeName = new(@"[\\/]tae[\\/]a(\d+)\.tae$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static List<string> Apply(string packageDir, string setDir)
    {
        var report = new List<string>();
        string root = Path.Combine(setDir, Folder);
        if (!Directory.Exists(root))
        {
            return report;
        }

        var from = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // file or TAE -> the weapon it's from
        var taes = new SortedDictionary<int, byte[]>();
        foreach (string weaponDir in Directory.GetDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            string weapon = Path.GetFileName(weaponDir);
            var added = new List<string>();

            string files = Path.Combine(weaponDir, "package");
            if (Directory.Exists(files))
            {
                foreach (string file in Directory.GetFiles(files, "*", SearchOption.AllDirectories))
                {
                    string gamePath = Path.GetRelativePath(files, file).Replace('\\', '/');
                    if (gamePath.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
                        || gamePath.EndsWith(".prev", StringComparison.OrdinalIgnoreCase))
                    {
                        continue; // editor backups
                    }
                    if (gamePath.Equals(PlayerAnimations, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException(
                            $"{Folder}/{weapon} has a whole {PlayerAnimations}, which would undo the pack's. Put its new TAEs in {Folder}/{weapon}/tae instead.");
                    }
                    Claim(gamePath, weapon);
                    string target = Path.Combine(packageDir, gamePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, overwrite: true);
                    added.Add(gamePath);
                }
            }

            string taeDir = Path.Combine(weaponDir, "tae");
            if (Directory.Exists(taeDir))
            {
                foreach (string file in Directory.GetFiles(taeDir, "*.tae"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (!name.StartsWith('a') || !int.TryParse(name[1..], out int number))
                    {
                        throw new InvalidDataException($"{Folder}/{weapon}/tae/{name}.tae should be named a<number>.tae, like a271.tae.");
                    }
                    Claim($"a{number}.tae", weapon);
                    taes[number] = File.ReadAllBytes(file);
                    added.Add($"a{number}.tae");
                }
            }

            if (added.Count > 0)
            {
                report.Add($"{weapon}: {string.Join(", ", added)}");
            }
        }

        if (taes.Count > 0)
        {
            report.Add(AddTaes(Path.Combine(packageDir, PlayerAnimations), taes));
        }
        return report;

        void Claim(string item, string weapon)
        {
            if (!from.TryAdd(item, weapon))
            {
                throw new InvalidDataException($"{Folder}: '{from[item]}' and '{weapon}' both have {item}. Merge them into one folder.");
            }
        }
    }

    // A TAE's file ID in the archive is its number plus a fixed base, and they all share one folder; both are read
    // from the TAEs already there.
    private static string AddTaes(string path, SortedDictionary<int, byte[]> taes)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"{PlayerAnimations} isn't in the package, so there is nothing to add TAEs to. "
                + "Add the game's own copy to a pack.");
        }

        BND4 archive = BND4.Read(File.ReadAllBytes(path));
        var existing = archive.Files
            .Select(file => (File: file, Match: TaeName.Match(file.Name ?? "")))
            .Where(f => f.Match.Success)
            .Select(f => (f.File, Number: int.Parse(f.Match.Groups[1].Value)))
            .ToList();
        if (existing.Count == 0)
        {
            throw new InvalidDataException($"{PlayerAnimations} has no TAEs.");
        }
        BinderFile sample = existing[0].File;
        int idBase = sample.ID - existing[0].Number;
        string folder = sample.Name[..(sample.Name.LastIndexOfAny(new[] { '\\', '/' }) + 1)];

        int replaced = 0;
        foreach (var (number, bytes) in taes)
        {
            BinderFile? old = existing.FirstOrDefault(f => f.Number == number).File;
            if (old != null)
            {
                old.Bytes = bytes;
                replaced++;
                continue;
            }
            int id = idBase + number;
            if (archive.Files.Any(file => file.ID == id))
            {
                throw new InvalidDataException($"{PlayerAnimations} already has another file with a{number}.tae's ID ({id}).");
            }
            int index = archive.Files.FindIndex(file => file.ID > id);
            archive.Files.Insert(index < 0 ? archive.Files.Count : index,
                new BinderFile(sample.Flags, id, $"{folder}a{number:00}.tae", bytes));
        }
        File.WriteAllBytes(path, archive.Write());
        return $"{PlayerAnimations}: {taes.Count - replaced} TAEs added, {replaced} replaced";
    }
}
