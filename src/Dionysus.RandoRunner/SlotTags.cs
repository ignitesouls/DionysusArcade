// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Dionysus.RandoRunner;

// Changes location tags in the randomizer's item slot lists (diste\Base\itemslots*.txt) for one run, and puts the lists
// back when disposed. If a run was stopped halfway, the next one puts them back first.
//
// The rules are in a text file next to the randomizer template, e.g. HFaM2v2.slottags.txt. One rule per line:
//   bosssoulshop: partdlc > dlc     in every location tagged bosssoulshop, the tag partdlc becomes dlc
internal sealed class SlotTags : IDisposable
{
    private const string TagsLine = "  Tags: ";
    private const string BackupEnding = ".before_dionysus";
    private readonly string _folder;

    public SlotTags(string randomizerDir, string? rulesFile)
    {
        _folder = Path.Combine(randomizerDir, "diste", "Base");
        Restore();
        if (rulesFile == null)
        {
            return;
        }

        List<(string Where, string From, string To)> rules = File.ReadAllLines(rulesFile)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split(new[] { ':', '>' }, StringSplitOptions.TrimEntries))
            .Select(parts => parts.Length == 3 ? (parts[0], parts[1], parts[2])
                : throw new InvalidDataException($"{Path.GetFileName(rulesFile)}: write a rule as 'location tag: old tag > new tag'."))
            .ToList();
        try
        {
            int changed = Directory.GetFiles(_folder, "itemslots*.txt").Sum(list => Change(list, rules));
            if (changed == 0)
            {
                Console.Error.WriteLine("STATUS Warning: no location in this randomizer version has the tags the template changes");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Restore();
            Console.Error.WriteLine($"STATUS Warning: the randomizer's location tags couldn't be changed: {ex.Message}");
        }
    }

    public void Dispose() => Restore();

    private static int Change(string list, List<(string Where, string From, string To)> rules)
    {
        string[] lines = File.ReadAllLines(list);
        int changed = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith(TagsLine, StringComparison.Ordinal))
            {
                continue;
            }
            List<string> tags = lines[i][TagsLine.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach ((string where, string from, string to) in rules)
            {
                int at = tags.Contains(where) ? tags.IndexOf(from) : -1;
                if (at >= 0)
                {
                    tags[at] = to;
                    lines[i] = TagsLine + string.Join(' ', tags);
                    changed++;
                }
            }
        }
        if (changed > 0)
        {
            File.Copy(list, list + BackupEnding, overwrite: true);
            File.WriteAllLines(list, lines);
        }
        return changed;
    }

    private void Restore()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }
        foreach (string backup in Directory.GetFiles(_folder, "*" + BackupEnding))
        {
            File.Move(backup, backup[..^BackupEnding.Length], overwrite: true);
        }
    }
}
