// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
using Dionysus.Core.Data;
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// One row of a patch set's boss_names.csv: an enemy, by its entity ID in Matt's randomizer, and its health bar name.
// boss_names.fr.csv has the French names. A language without a name for one gets the English one.
public sealed record BossNameRow(uint EntityId, string Name);

// Names on boss health bars for enemies that don't have one. A boss brings its own name to its new arena, but a
// regular enemy keeps the name of the arena's original boss, so a Frost Lion Guardian could be called Commander Gaius.
//
// The name is part of the event line that shows the bar, DisplayBossHealthBar (2003[11]: on or off, entity, slot, name
// ID), and the entity is the arena's. So for every arena whose boss is in the list, this puts a name ID of ours in
// that line, using the game's own text where it already has the same name (it's translated then) and adding the rest.
// How the line works is described in SpeedFog's documentation (https://github.com/rbignon/speedfog).
public static class BossNames
{
    public const string ListFile = "boss_names.csv";

    private const int FirstNameId = 907990000;      // above the game's own names; one ID per row of the list
    private const string TextArchive = "item_dlc02.msgbnd.dcx";
    private const string NameText = "NpcName";       // NpcName.fmg, NpcName_dlc01.fmg, NpcName_dlc02.fmg

    // Where each value sits in the line
    private const int EntityOffset = 4, NameOffset = 12, LineLength = 16;

    // placements: the arenas' entity IDs with the entity ID of the enemy placed there (see ReadPlacements)
    public static List<string> Apply(string packageDir, string setDir, IReadOnlyDictionary<uint, uint> placements)
    {
        List<BossNameRow> rows = CsvReaderUtils.Read<BossNameRow>(Path.Combine(setDir, ListFile));
        var nameIds = new Dictionary<uint, int>();
        for (int i = 0; i < rows.Count; i++)
        {
            nameIds[rows[i].EntityId] = FirstNameId + i;
        }
        Dictionary<uint, int> arenas = placements
            .Where(p => nameIds.ContainsKey(p.Value))
            .ToDictionary(p => p.Key, p => nameIds[p.Value]);
        if (arenas.Count == 0)
        {
            return new List<string> { "Every boss in this seed has its own name" };
        }

        // English decides which names the game already has; every language gets the ones it doesn't
        string msgDir = Path.Combine(packageDir, "msg");
        string english = Path.Combine(msgDir, "engus", TextArchive);
        if (!File.Exists(english))
        {
            return new List<string> { $"No names written: the package has no msg/engus/{TextArchive}" };
        }
        Dictionary<int, int> gameNames = GameNames(english, rows);
        foreach (string archive in Directory.GetFiles(msgDir, TextArchive, SearchOption.AllDirectories))
        {
            string language = Path.GetFileName(Path.GetDirectoryName(archive))!;
            AddNames(archive, rows, gameNames,
                GameLanguages.Translated<BossNameRow>(Path.Combine(setDir, ListFile), language) ?? new List<BossNameRow>());
        }

        var found = new HashSet<uint>();
        foreach (string path in Directory.GetFiles(Path.Combine(packageDir, "event"), "m*.emevd.dcx"))
        {
            EMEVD emevd = EMEVD.Read(File.ReadAllBytes(path));
            bool changed = false;
            foreach (EMEVD.Event ev in emevd.Events)
            {
                for (int i = 0; i < ev.Instructions.Count; i++)
                {
                    EMEVD.Instruction line = ev.Instructions[i];
                    if (line.Bank != 2003 || line.ID != 11 || line.ArgData.Length < LineLength
                        || !arenas.TryGetValue(BitConverter.ToUInt32(line.ArgData, EntityOffset), out int nameId))
                    {
                        continue;
                    }
                    // A name passed in by whatever starts the event would replace ours, so leave those lines alone
                    int index = i;
                    if (ev.Parameters.Any(p => p.InstructionIndex == index && p.TargetStartByte < NameOffset + 4
                        && p.TargetStartByte + p.ByteCount > NameOffset))
                    {
                        continue;
                    }

                    byte[] data = (byte[])line.ArgData.Clone();
                    BitConverter.GetBytes(gameNames.GetValueOrDefault(nameId, nameId)).CopyTo(data, NameOffset);
                    line.ArgData = data;
                    found.Add(BitConverter.ToUInt32(data, EntityOffset));
                    changed = true;
                }
            }
            if (changed)
            {
                File.WriteAllBytes(path, emevd.Write());
            }
        }

        var report = new List<string> { $"{found.Count} of {arenas.Count} bosses without a name of their own got one" };
        List<uint> missing = arenas.Keys.Where(arena => !found.Contains(arena)).Order().ToList();
        if (missing.Count > 0)
        {
            report.Add($"No health bar line found for these arenas: {string.Join(", ", missing)}");
        }
        return report;
    }

    // "arena: enemy" under Enemies: in a seed's .randomizeopt file
    public static Dictionary<uint, uint> ReadPlacements(string optionsFile)
    {
        var placements = new Dictionary<uint, uint>();
        bool inside = false;
        foreach (string line in File.ReadAllLines(optionsFile))
        {
            if (line.Trim() == "Enemies:")
            {
                inside = true;
                continue;
            }
            if (!inside)
            {
                continue;
            }
            Match pair = Regex.Match(line, @"^\s*(\d+)\s*:\s*(\d+)\s*$");
            if (pair.Success)
            {
                placements[uint.Parse(pair.Groups[1].Value)] = uint.Parse(pair.Groups[2].Value);
            }
            else if (line.Trim().Length > 0)
            {
                break;
            }
        }
        return placements;
    }

    // Our name ID -> the game's, for the names the game has word for word
    private static Dictionary<int, int> GameNames(string archivePath, List<BossNameRow> rows)
    {
        var byText = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (BinderFile file in NameFiles(BND4.Read(File.ReadAllBytes(archivePath))))
        {
            foreach (FMG.Entry entry in FMG.Read(file.Bytes).Entries)
            {
                if (!string.IsNullOrWhiteSpace(entry.Text))
                {
                    byText.TryAdd(entry.Text, entry.ID);
                }
            }
        }

        var gameNames = new Dictionary<int, int>();
        for (int i = 0; i < rows.Count; i++)
        {
            if (byText.TryGetValue(rows[i].Name, out int id))
            {
                gameNames[FirstNameId + i] = id;
            }
        }
        return gameNames;
    }

    private static void AddNames(string archivePath, List<BossNameRow> rows, Dictionary<int, int> gameNames,
        List<BossNameRow> translated)
    {
        BND4 archive = BND4.Read(File.ReadAllBytes(archivePath));
        BinderFile file = NameFiles(archive).FirstOrDefault(f =>
                Path.GetFileNameWithoutExtension(f.Name).Equals(NameText, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"{archivePath} has no {NameText}.fmg.");

        FMG names = FMG.Read(file.Bytes);
        for (int i = 0; i < rows.Count; i++)
        {
            if (!gameNames.ContainsKey(FirstNameId + i))
            {
                // Changes the entry, or adds it if it doesn't exist
                names[FirstNameId + i] = translated.FirstOrDefault(t => t.EntityId == rows[i].EntityId
                    && !string.IsNullOrWhiteSpace(t.Name))?.Name ?? rows[i].Name;
            }
        }
        names.Entries.Sort();
        file.Bytes = names.Write();
        File.WriteAllBytes(archivePath, archive.Write());
    }

    private static IEnumerable<BinderFile> NameFiles(BND4 archive) =>
        archive.Files.Where(f => Path.GetFileName(f.Name).StartsWith(NameText, StringComparison.OrdinalIgnoreCase));
}
