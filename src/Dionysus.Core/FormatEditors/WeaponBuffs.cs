// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using Andre.Formats;
using Dionysus.Core.Data;
using SoulsFormats;

namespace Dionysus.Core.FormatEditors;

// One line of a patch set's weapon_buffs.csv. A line with only a Weapon puts it in the pool without a buff yet; with a
// Note too, its buff is somewhere else (weapon_files), and the note says where.
public sealed record WeaponBuffRow(string Weapon, string Affinity, string Part, string Field, string Change, string Note);

// One line of weapon_skills.csv: a skill (SwordArtsParam ID) and the attacks its animations use, as behavior judge IDs
public sealed record WeaponSkillRow(int SkillId, string Skill, string Attacks, string Note);

// Applies a patch set's weapon_buffs.csv to a regulation, before anything else reads it.
//
//   Weapon    the name in GameData/AllWeapons.csv
//   Affinity  blank for every affinity the weapon has, or one of them (Standard, Heavy, ... Occult). Weapon lines only.
//   Part      weapon                  the weapon itself (EquipParamWeapon)
//             R1, R2, charged R2      those attacks, one- and two-handed, with every hit each of them has
//             normal attacks          every attack except the skill
//             skill                   the weapon's own skill, from weapon_skills.csv
//             attack 105;115          attacks by behavior judge ID, as DSAnimStudio shows them (skills are 3000 and up)
//   Field     weapon:   damage, scaling, add effect, swap effect, ash of war, or any EquipParamWeapon field
//             attacks:  damage, motion value, stance, stamina damage, stamina cost, copy attack, extra hit, add effect, any
//                       AtkParam_Pc field, or Bullet.<any Bullet field>
//             skill:    all of those, plus FP L2, FP R1 and FP R2 (what the skill costs on each button)
//   Change    +15%  -10%  +15  -5  =value   (damage, scaling and stamina damage take percentages only)
//             40 > 60                 only where the value is 40 now, for attacks whose hits differ
//
//   motion value  the percentage of the weapon's attack power a hit deals; =187 sets it on the attacks that have one
//   stance        what the hit takes off an enemy's stance, after the weapon's own multiplier; =18 or +40 set it exactly.
//                 Only hits that already do stance damage change. ("poise damage" is the same field.)
//   copy attack   "805, second blade" makes the attack a copy of the weapon's attack 805, done by one blade of a pair
//                 (first blade or second blade). For the two-handed moves of a weapon that becomes paired; it comes
//                 before the lines that change the new attack
//   extra hit     "=82" gives each of the attacks a second hit with 82% of its motion value, as attack 5100 + its number,
//                 that only does damage: no stance, status, stamina or effects. The animations have to play it (a34 does
//                 during a flail's sweet spot); weapons without these attacks aren't affected by that
//   add effect    an on-hit effect (SpEffectParam ID) in a free slot of the weapon. A weapon only has three; for attacks,
//                 it goes on the attacks themselves, which have five each. A hit with all five taken goes without
//   swap effect   "6400 > 87000000" replaces an on-hit effect wherever the weapon's affinities have it
//   ash of war    "=412000" (EquipParamGem ID): wherever the weapon is found, it has this ash on it (CustomWeapons). It
//                 comes before the weapon's skill lines, which are then about the ash's skill
//
// Effects vanilla doesn't have come from weapon_effects.csv, a param patch file (see ParamPatcher) applied first.
//
// An attack's rows are usually shared: with other weapons, or for a skill with everything that can carry it. So the
// first time a line changes one of a weapon's attacks, the weapon gets its own copy of that attack: its own behavior
// variation, and its own BehaviorParam_PC, AtkParam_Pc and Bullet rows. No other weapon or NPC is ever affected.
// The game looks an attack up under the weapon's variation, then its class's (the hundred below), then 0.
public static class WeaponBuffs
{
    public const string BuffsFile = "weapon_buffs.csv";
    public const string SkillsFile = "weapon_skills.csv";
    public const string EffectsFile = "weapon_effects.csv";
    public const int PoolSize = 43;

    private const int FirstNewRow = 870000000; // new AtkParam_Pc and Bullet rows; vanilla has none here
    private const int NormalAttacks = 1;       // BehaviorParam_PC IDs are group * 100000000 + variation * 1000 + judge

    internal static readonly string[] Affinities =
    {
        "Standard", "Heavy", "Keen", "Quality", "Fire", "Flame Art", "Lightning", "Sacred", "Magic", "Cold", "Poison",
        "Blood", "Occult",
    };

    // Ranges of judges, first to last. A move's follow-up hits, and the other blade of a paired weapon, are the numbers
    // after its first: a charged R2 is 105, then 106 to 109. From 200 up it's the same moves two-handed.
    private static readonly Dictionary<string, (int First, int Last)[]> Moves = new(StringComparer.OrdinalIgnoreCase)
    {
        ["R1"] = new[] { (0, 59), (200, 259) },
        ["R2"] = new[] { (100, 104), (110, 114), (300, 304), (310, 314) },
        ["charged R2"] = new[] { (105, 109), (115, 119), (305, 309), (315, 319) },
    };

    private static readonly Dictionary<string, string[]> WeaponGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["damage"] = new[] { "attackBasePhysics", "attackBaseMagic", "attackBaseFire", "attackBaseThunder", "attackBaseDark" },
        ["scaling"] = new[] { "correctStrength", "correctAgility", "correctMagic", "correctFaith", "correctLuck" },
    };

    // Motion values, plus the flat damage some skills and bullets have instead
    private static readonly Dictionary<string, string[]> AttackGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["damage"] = new[]
        {
            "atkPhysCorrection", "atkMagCorrection", "atkFireCorrection", "atkThunCorrection", "atkDarkCorrection",
            "atkPhys", "atkMag", "atkFire", "atkThun", "atkDark",
        },
        ["stamina damage"] = new[] { "atkStamCorrection", "atkStam" },
    };

    private static readonly string[] MotionValues =
    {
        "atkPhysCorrection", "atkMagCorrection", "atkFireCorrection", "atkThunCorrection", "atkDarkCorrection",
    };

    // Stance damage is the weapon's saWeaponDamage x the first field / 100. The second is only added to it on the few
    // attacks that have isAddBaseAtk on
    private const string StancePercent = "atkSuperArmorCorrection", StanceFlat = "atkSuperArmor";

    // Which model of a paired weapon a hit follows: AtkParam_Pc's points are 10000 higher for the first, 11000 for the second
    private static readonly Dictionary<string, int> Blades = new(StringComparer.OrdinalIgnoreCase)
    {
        ["first blade"] = 10000, ["second blade"] = 11000,
    };
    private const int TwoHandedAttack = 12; // BehaviorParam_PC.category

    // The skill's FP cost on each button, in SwordArtsParam
    private static readonly Dictionary<string, string> FpFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FP L1"] = "useMagicPoint_L1", ["FP L2"] = "useMagicPoint_L2",
        ["FP R1"] = "useMagicPoint_R1", ["FP R2"] = "useMagicPoint_R2",
    };

    private const string AshField = "ash of war";

    // The weapons a patch set gives an ash of war: weapon ID -> EquipParamGem ID
    public static Dictionary<int, int> Ashes(string setDir, string weaponNamesFile)
    {
        Dictionary<string, int> ids = WeaponIds(weaponNamesFile);
        return CsvReaderUtils.Read<WeaponBuffRow>(Path.Combine(setDir, BuffsFile))
            .Where(line => line.Field.Trim().Equals(AshField, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(line => ids[line.Weapon.Trim()], line => AshId(line.Change));
    }

    private static int AshId(string change) => int.Parse(change.Trim().TrimStart('='), CultureInfo.InvariantCulture);

    // Every weapon's ID by its name
    internal static Dictionary<string, int> WeaponIds(string weaponNamesFile)
    {
        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (GameItemModel item in CsvReaderUtils.Read<GameItemModel>(weaponNamesFile))
        {
            ids.TryAdd(item.Name.Trim(), item.ID);
        }
        return ids;
    }

    public static List<string> Apply(BND4 regulation, string setDir, string weaponNamesFile, string defsFolder)
    {
        List<WeaponBuffRow> lines = CsvReaderUtils.Read<WeaponBuffRow>(Path.Combine(setDir, BuffsFile));
        Dictionary<int, WeaponSkillRow> skills = CsvReaderUtils.Read<WeaponSkillRow>(Path.Combine(setDir, SkillsFile))
            .ToDictionary(skill => skill.SkillId);
        Dictionary<string, int> ids = WeaponIds(weaponNamesFile);

        string effects = Path.Combine(setDir, EffectsFile);
        if (File.Exists(effects))
        {
            ParamPatcher.Apply(regulation, new[] { effects }, defsFolder);
        }

        // Every weapon the file names, so a skill they share can change its FP cost
        HashSet<int> poolIds = lines.Select(line => ids.TryGetValue(line.Weapon.Trim(), out int id) ? id : 0).ToHashSet();
        Dictionary<int, string> names = ids.GroupBy(pair => pair.Value).ToDictionary(g => g.Key, g => g.First().Key);

        var editor = new Editor(regulation, ParamPatcher.LoadDefs(defsFolder), skills, poolIds, names);
        var pool = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); // weapon -> what changed
        for (int i = 0; i < lines.Count; i++)
        {
            WeaponBuffRow line = lines[i];
            string name = line.Weapon.Trim();
            if (name.Length == 0)
            {
                continue;
            }
            try
            {
                if (!ids.TryGetValue(name, out int id))
                {
                    throw new InvalidDataException("no weapon has this name in AllWeapons.csv.");
                }
                if (!pool.TryGetValue(name, out List<string>? changes))
                {
                    pool[name] = changes = new List<string>();
                }
                if ((line.Part + line.Field + line.Change).Trim().Length > 0)
                {
                    changes.Add(editor.Apply(id, line));
                }
                else if (line.Note.Trim().Length > 0)
                {
                    changes.Add(line.Note.Trim()); // a buff that is all in weapon_files
                }
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"{BuffsFile} line {i + 2} ({name}): {ex.Message}", ex);
            }
        }
        editor.Save();

        List<string> waiting = pool.Where(w => w.Value.Count == 0).Select(w => w.Key).ToList();
        var report = new List<string>
        {
            $"{pool.Count} weapons in the buffed pool" + (pool.Count == PoolSize ? "" : $" (the format wants {PoolSize})"),
        };
        report.AddRange(pool.Where(w => w.Value.Count > 0).Select(w => $"{w.Key}: {string.Join("; ", w.Value)}"));
        if (waiting.Count > 0)
        {
            report.Add($"Buffed outside {BuffsFile} ({waiting.Count}): {string.Join(", ", waiting)}");
        }
        return report;
    }

    // One param: its rows by ID, and new rows added in ID order (the game searches params as sorted lists)
    private sealed class Table
    {
        private readonly BinderFile _file;
        private readonly Param _param;
        private readonly Dictionary<int, Param.Row> _rows = new();
        private readonly Dictionary<string, Param.Column> _columns = new();
        private int _nextNew = FirstNewRow;

        public Table(BND4 regulation, IReadOnlyDictionary<string, PARAMDEF> defs, string name)
        {
            _file = regulation.Files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f.Name) == name)
                ?? throw new InvalidDataException($"The regulation has no '{name}'.");
            _param = Param.Read(_file.Bytes);
            if (_param.ParamType == null || !defs.TryGetValue(_param.ParamType, out PARAMDEF? def))
            {
                throw new InvalidDataException($"No definition for '{name}' ({_param.ParamType}).");
            }
            _param.ApplyParamdef(def);
            foreach (Param.Row row in _param.Rows)
            {
                _rows.TryAdd(row.ID, row);
            }
            foreach (Param.Column column in _param.Columns)
            {
                _columns.TryAdd(column.Def.InternalName, column);
            }
        }

        public IEnumerable<Param.Row> Rows => _param.Rows;
        public Param.Row? Find(int id) => _rows.TryGetValue(id, out Param.Row? row) ? row : null;
        public void Save() => _file.Bytes = _param.Write();

        public Param.Column Column(string field) => _columns.TryGetValue(field, out Param.Column? column)
            ? column
            : throw new InvalidDataException($"there is no field called '{field}'.");

        public double Number(Param.Row row, string field) =>
            Convert.ToDouble(Column(field).GetValue(row), CultureInfo.InvariantCulture);

        public int Int(Param.Row row, string field) =>
            Convert.ToInt32(Column(field).GetValue(row), CultureInfo.InvariantCulture);

        // Whole-number fields are rounded; a value the field can't hold is an error
        public void Set(Param.Row row, string field, double value)
        {
            Param.Column column = Column(field);
            bool isFloat = column.Def.DisplayType is PARAMDEF.DefType.f32 or PARAMDEF.DefType.angle32 or PARAMDEF.DefType.f64;
            string text = isFloat
                ? value.ToString("R", CultureInfo.InvariantCulture)
                : Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
            column.SetValue(row, ParamPatcher.ParseValue(column, text));
        }

        // A copy of a row under a new ID: the given one, or the next free one in the new-row range
        public Param.Row Copy(Param.Row source, int? id = null)
        {
            while (id == null && _rows.ContainsKey(_nextNew))
            {
                _nextNew++;
            }
            var copy = new Param.Row(source) { ID = id ?? _nextNew };
            if (_rows.ContainsKey(copy.ID))
            {
                throw new InvalidDataException($"row {copy.ID} already exists.");
            }

            int index = _param.Rows.Count;
            while (index > 0 && _param.Rows[index - 1].ID > copy.ID)
            {
                index--;
            }
            _param.InsertRow(index, copy);
            _rows[copy.ID] = copy;
            return copy;
        }
    }

    // One weapon's own copies, made as its lines need them
    private sealed class Weapon
    {
        public required int Id { get; init; }
        public required List<Param.Row> Rows { get; init; }            // one per affinity it has
        public required int Skill { get; set; }                         // its SwordArtsParam ID, or its ash of war's
        public int Variation { get; set; }                              // the behavior variation it uses now
        public bool OwnsVariation { get; set; }
        public Dictionary<int, Param.Row> Behaviors { get; } = new();   // judge -> its own BehaviorParam_PC row
        public Dictionary<int, Param.Row> Attacks { get; } = new();     // shared AtkParam_Pc ID -> its own copy
        public Dictionary<int, Param.Row> Bullets { get; } = new();     // shared Bullet ID -> its own copy
    }

    private sealed class Editor
    {
        private readonly IReadOnlyDictionary<int, WeaponSkillRow> _skills;
        private readonly IReadOnlySet<int> _pool;
        private readonly IReadOnlyDictionary<int, string> _names;
        private readonly Table _weapons, _behaviors, _attacks, _bullets, _reinforce, _skillRows, _effects, _ashes;
        private readonly Dictionary<int, Weapon> _known = new();
        private readonly HashSet<int> _usedVariations;

        public Editor(BND4 regulation, IReadOnlyDictionary<string, PARAMDEF> defs, IReadOnlyDictionary<int, WeaponSkillRow> skills,
            IReadOnlySet<int> pool, IReadOnlyDictionary<int, string> names)
        {
            _skills = skills;
            _pool = pool;
            _names = names;
            _weapons = new Table(regulation, defs, "EquipParamWeapon");
            _behaviors = new Table(regulation, defs, "BehaviorParam_PC");
            _attacks = new Table(regulation, defs, "AtkParam_Pc");
            _bullets = new Table(regulation, defs, "Bullet");
            _reinforce = new Table(regulation, defs, "ReinforceParamWeapon");
            _skillRows = new Table(regulation, defs, "SwordArtsParam");
            _effects = new Table(regulation, defs, "SpEffectParam"); // only read, to catch mistyped IDs
            _ashes = new Table(regulation, defs, "EquipParamGem");   // only read
            _usedVariations = _weapons.Rows.Select(row => _weapons.Int(row, "behaviorVariationId"))
                .Concat(_behaviors.Rows.Select(row => _behaviors.Int(row, "variationId")))
                .ToHashSet();
        }

        public void Save()
        {
            _weapons.Save();
            _behaviors.Save();
            _attacks.Save();
            _bullets.Save();
            _skillRows.Save();
        }

        // Applies one line and says what it did
        public string Apply(int weaponId, WeaponBuffRow line)
        {
            Weapon weapon = Get(weaponId);
            string part = line.Part.Trim(), field = line.Field.Trim();
            if (part.Equals("weapon", StringComparison.OrdinalIgnoreCase))
            {
                return ChangeWeapon(weapon, line.Affinity.Trim(), field, line.Change.Trim());
            }
            if (line.Affinity.Trim().Length > 0)
            {
                throw new InvalidDataException("attacks are the same for every affinity, so leave Affinity blank.");
            }
            if (FpFields.TryGetValue(field, out string? fpField))
            {
                return part.Equals("skill", StringComparison.OrdinalIgnoreCase)
                    ? ChangeFpCost(weapon, field, fpField, line.Change.Trim())
                    : throw new InvalidDataException($"'{field}' goes with the Part 'skill'.");
            }

            if (field.Equals("copy attack", StringComparison.OrdinalIgnoreCase))
            {
                return $"{part} " + CopyAttack(weapon, JudgesOf(weapon, part), line.Change.Trim());
            }

            if (field.Equals("extra hit", StringComparison.OrdinalIgnoreCase))
            {
                return $"{part} " + AddExtraHits(weapon, JudgesOf(weapon, part), line.Change.Trim());
            }

            // This weapon's own copies of the attacks, each once, however many of the line's attacks share it
            var behaviors = new HashSet<Param.Row>();
            var attacks = new HashSet<Param.Row>();
            var bullets = new HashSet<Param.Row>();
            foreach (int judge in JudgesOf(weapon, part))
            {
                Param.Row behavior = OwnBehavior(weapon, judge);
                behaviors.Add(behavior);
                Collect(weapon, behavior, attacks, bullets);
            }

            if (field.Equals("stamina cost", StringComparison.OrdinalIgnoreCase))
            {
                // Follow-up hits of a move cost nothing; an exact value must not make them cost something
                List<Param.Row> costing = behaviors.Where(row => _behaviors.Number(row, "stamina") > 0).ToList();
                return $"{part} " + Change(_behaviors, costing, "stamina", line.Change.Trim(), AttackGroups, "stamina cost");
            }
            if (field.Equals("stance", StringComparison.OrdinalIgnoreCase)
                || field.Equals("poise damage", StringComparison.OrdinalIgnoreCase))
            {
                return $"{part} " + ChangeStance(weapon, attacks, line.Change.Trim());
            }
            if (field.Equals("motion value", StringComparison.OrdinalIgnoreCase))
            {
                return $"{part} " + ChangeMotionValue(attacks, line.Change.Trim());
            }
            if (field.Equals("add effect", StringComparison.OrdinalIgnoreCase))
            {
                return $"{part} " + AddAttackEffect(attacks, line.Change.Trim());
            }

            const string bulletPrefix = "Bullet.";
            bool onBullets = field.StartsWith(bulletPrefix, StringComparison.OrdinalIgnoreCase);
            return $"{part} " + Change(onBullets ? _bullets : _attacks, onBullets ? bullets : attacks,
                onBullets ? field[bulletPrefix.Length..] : field, line.Change.Trim(), AttackGroups);
        }

        private Weapon Get(int id)
        {
            if (_known.TryGetValue(id, out Weapon? weapon))
            {
                return weapon;
            }
            List<Param.Row> rows = Enumerable.Range(0, Affinities.Length)
                .Select(affinity => _weapons.Find(id + affinity * 100)).OfType<Param.Row>().ToList();
            if (rows.Count == 0 || rows[0].ID != id)
            {
                throw new InvalidDataException($"EquipParamWeapon has no row {id}.");
            }
            weapon = new Weapon
            {
                Id = id,
                Rows = rows,
                Skill = _weapons.Int(rows[0], "swordArtsParamId"),
                Variation = _weapons.Int(rows[0], "behaviorVariationId"),
            };
            _known[id] = weapon;
            return weapon;
        }

        // ---------- The weapon itself ----------

        private string ChangeWeapon(Weapon weapon, string affinity, string field, string change)
        {
            List<Param.Row> rows = weapon.Rows;
            if (affinity.Length > 0)
            {
                int index = Array.FindIndex(Affinities, a => a.Equals(affinity, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    throw new InvalidDataException($"'{affinity}' isn't an affinity ({string.Join(", ", Affinities)}).");
                }
                rows = rows.Where(row => row.ID == weapon.Id + index * 100).ToList();
                if (rows.Count == 0)
                {
                    throw new InvalidDataException($"it has no {affinity} version.");
                }
            }

            string what = affinity.Length > 0 ? affinity + " " : "";
            if (field.Equals("add effect", StringComparison.OrdinalIgnoreCase))
            {
                int effect = EffectId(change.TrimStart('='));
                foreach (Param.Row row in rows)
                {
                    _weapons.Set(row, FreeEffectSlot(row), effect);
                }
                return $"{what}effect {effect} added";
            }
            if (field.Equals("swap effect", StringComparison.OrdinalIgnoreCase))
            {
                return what + SwapEffect(rows, change);
            }
            if (field.Equals(AshField, StringComparison.OrdinalIgnoreCase))
            {
                if (affinity.Length > 0)
                {
                    throw new InvalidDataException("the ash is the same for every affinity, so leave Affinity blank.");
                }
                Param.Row ash = _ashes.Find(AshId(change))
                    ?? throw new InvalidDataException($"there is no ash of war {change.TrimStart('=')} (EquipParamGem).");
                weapon.Skill = _ashes.Int(ash, "swordArtsParamId");
                return $"comes with ash of war {ash.ID} (skill {weapon.Skill})";
            }
            string report = what + Change(_weapons, rows, field, change, WeaponGroups);
            weapon.Skill = field == "swordArtsParamId" ? _weapons.Int(weapon.Rows[0], field) : weapon.Skill;
            return report;
        }

        private int EffectId(string text)
        {
            int id = int.Parse(text, CultureInfo.InvariantCulture);
            return _effects.Find(id) != null ? id : throw new InvalidDataException($"there is no effect {id} (SpEffectParam).");
        }

        private string SwapEffect(List<Param.Row> rows, string change)
        {
            string[] ids = change.Split('>', StringSplitOptions.TrimEntries);
            if (ids.Length != 2)
            {
                throw new InvalidDataException($"'{change}' isn't a swap (like 6400 > 87000000).");
            }
            int from = EffectId(ids[0]), to = EffectId(ids[1]), count = 0;
            foreach (Param.Row row in rows)
            {
                for (int slot = 0; slot < 3; slot++)
                {
                    string field = $"spEffectBehaviorId{slot}";
                    if (_weapons.Int(row, field) == from)
                    {
                        _weapons.Set(row, field, to);
                        count++;
                    }
                }
            }
            return count > 0
                ? $"effect {from} replaced by {to} on {count} affinities"
                : throw new InvalidDataException($"it doesn't have effect {from}.");
        }

        // A slot for an on-hit effect: empty, and not one whose effect ID the upgrade level moves (as Cold's frost does)
        private string FreeEffectSlot(Param.Row row)
        {
            int type = _weapons.Int(row, "reinforceTypeId");
            Param.Row? top = _reinforce.Find(type + 25) ?? _reinforce.Find(type + 10);
            for (int slot = 0; slot < 3; slot++)
            {
                string field = $"spEffectBehaviorId{slot}";
                if (_weapons.Int(row, field) == -1 && (top == null || _reinforce.Int(top, $"spEffectId{slot + 1}") == 0))
                {
                    return field;
                }
            }
            throw new InvalidDataException($"row {row.ID} has no free on-hit effect slot.");
        }

        // An on-hit effect on the attacks themselves. Grabs and critical hits have effects of their own and are left alone,
        // and so are attacks that do no damage, like a kick.
        private string AddAttackEffect(IEnumerable<Param.Row> attacks, string change)
        {
            int effect = EffectId(change.TrimStart('='));
            int count = 0, full = 0;
            foreach (Param.Row attack in attacks)
            {
                if (_attacks.Int(attack, "throwFlag") != 0
                    || AttackGroups["damage"].All(field => _attacks.Number(attack, field) == 0))
                {
                    continue;
                }
                string? slot = Enumerable.Range(0, 5).Select(i => $"spEffectId{i}")
                    .FirstOrDefault(field => _attacks.Int(attack, field) <= 0);
                if (slot == null)
                {
                    full++; // all five are taken: this hit goes without
                    continue;
                }
                _attacks.Set(attack, slot, effect);
                count++;
            }
            return count > 0
                ? $"effect {effect} on {count} hits" + (full > 0 ? $" ({full} without a free slot)" : "")
                : throw new InvalidDataException("none of these attacks does damage and has a free effect slot.");
        }

        // ---------- Its skill's FP cost ----------

        // The cost belongs to the skill, not the weapon, so it only changes if every weapon that comes with the skill is
        // in the pool. Weapons that share one can each have a line, as long as they agree.
        private readonly HashSet<(int Skill, string Field)> _fpChanged = new();

        private string ChangeFpCost(Weapon weapon, string label, string field, string change)
        {
            int skill = weapon.Skill;
            Param.Row row = _skillRows.Find(skill) ?? throw new InvalidDataException($"SwordArtsParam has no row {skill}.");
            List<string> others = _weapons.Rows
                .Where(other => _weapons.Int(other, "swordArtsParamId") == skill && !_pool.Contains(other.ID) && _names.ContainsKey(other.ID))
                .Select(other => _names[other.ID]).ToList();
            if (others.Count > 0)
            {
                throw new InvalidDataException($"its skill ({skill}) also comes with {string.Join(", ", others.Take(3))}, "
                    + "outside the pool, so its FP cost would change for them too.");
            }

            if (!_fpChanged.Add((skill, field)))
            {
                bool same = change.StartsWith('=')
                    && double.TryParse(change[1..], NumberStyles.Float, CultureInfo.InvariantCulture, out double wanted)
                    && wanted == _skillRows.Number(row, field);
                return same
                    ? $"{label} {change} (shared skill)"
                    : throw new InvalidDataException($"another line already set {label} of its skill to {_skillRows.Number(row, field)}.");
            }
            return Change(_skillRows, new[] { row }, field, change, WeaponGroups, label);
        }

        // ---------- Its attacks ----------

        private List<int> JudgesOf(Weapon weapon, string part)
        {
            List<int> judges;
            if (Moves.TryGetValue(part, out (int First, int Last)[]? move))
            {
                judges = move.SelectMany(range => Enumerable.Range(range.First, range.Last - range.First + 1))
                    .Where(judge => Lookup(weapon, judge) != null).ToList();
            }
            else if (part.Equals("normal attacks", StringComparison.OrdinalIgnoreCase))
            {
                int own = RowId(NormalAttacks * 1000, weapon.Variation), shared = RowId(NormalAttacks * 1000, ClassOf(weapon.Variation));
                judges = _behaviors.Rows.Select(row => row.ID)
                    .Where(id => (id >= own && id < own + 1000) || (id >= shared && id < shared + 1000))
                    .Select(id => id % 1000).Distinct().Order().ToList();
            }
            else if (part.Equals("skill", StringComparison.OrdinalIgnoreCase))
            {
                int skill = weapon.Skill;
                judges = _skills.TryGetValue(skill, out WeaponSkillRow? row)
                    ? ParseJudges(row.Attacks).Where(judge => Lookup(weapon, judge) != null).ToList()
                    : throw new InvalidDataException($"its skill ({skill}) isn't in {SkillsFile} yet.");
            }
            else if (part.StartsWith("attack ", StringComparison.OrdinalIgnoreCase))
            {
                judges = ParseJudges(part["attack ".Length..]);
            }
            else
            {
                throw new InvalidDataException($"'{part}' isn't a Part (weapon, R1, R2, charged R2, normal attacks, skill, attack <IDs>).");
            }
            return judges.Count > 0 ? judges : throw new InvalidDataException($"it has no attacks for '{part}'.");
        }

        private static List<int> ParseJudges(string text) => text
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(id => int.Parse(id, CultureInfo.InvariantCulture)).ToList();

        private static int ClassOf(int variation) => variation / 100 * 100;

        // Judges under 1000 are normal attacks (group 1). From 3000 up, the thousands are the group.
        private static int RowId(int judge, int variation) =>
            checked((judge < 1000 ? NormalAttacks : judge / 1000) * 100000000 + variation * 1000 + judge % 1000);

        private Param.Row? Lookup(Weapon weapon, int judge) =>
            _behaviors.Find(RowId(judge, weapon.Variation))
            ?? _behaviors.Find(RowId(judge, ClassOf(weapon.Variation)))
            ?? _behaviors.Find(RowId(judge, 0));

        // The weapon's own BehaviorParam_PC row for an attack, pointing at its own copies of what the attack does
        private Param.Row OwnBehavior(Weapon weapon, int judge)
        {
            if (weapon.Behaviors.TryGetValue(judge, out Param.Row? own))
            {
                return own;
            }
            TakeVariation(weapon);
            Param.Row source = Lookup(weapon, judge) ?? throw new InvalidDataException($"it has no attack {judge}.");
            int id = RowId(judge, weapon.Variation);
            own = source.ID == id ? source : _behaviors.Copy(source, id);
            _behaviors.Set(own, "variationId", weapon.Variation);

            int refersTo = _behaviors.Int(own, "refId");
            Param.Row? copy = _behaviors.Int(own, "refType") switch
            {
                0 => OwnAttack(weapon, refersTo),
                1 => OwnBullet(weapon, refersTo),
                _ => null,
            };
            if (copy != null)
            {
                _behaviors.Set(own, "refId", copy.ID);
            }
            weapon.Behaviors[judge] = own;
            return own;
        }

        // A new attack for one blade of a pair, as the game makes them: Death Knight's Twin Axes' 200 and 205 are the axe
        // class's 800 and 805 with each hit on its own axe, and without the strength bonus for two-handing.
        private string CopyAttack(Weapon weapon, List<int> judges, string change)
        {
            string[] words = change.Split(',', StringSplitOptions.TrimEntries);
            if (words.Length != 2 || judges.Count != 1 || !Blades.TryGetValue(words[1], out int bladePoints)
                || !int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out int from))
            {
                throw new InvalidDataException($"'{change}' isn't an attack to copy (like 'attack 205', 'copy attack', '805, second blade').");
            }
            int judge = judges[0];
            if (weapon.Behaviors.ContainsKey(judge))
            {
                throw new InvalidDataException($"attack {judge} was changed by an earlier line. Put the copy first.");
            }

            TakeVariation(weapon);
            Param.Row source = Lookup(weapon, from) ?? throw new InvalidDataException($"it has no attack {from}.");
            Param.Row? hit = _behaviors.Int(source, "refType") == 0 ? _attacks.Find(_behaviors.Int(source, "refId")) : null;
            if (hit == null)
            {
                throw new InvalidDataException($"attack {from} isn't a melee hit.");
            }

            Param.Row attack = _attacks.Copy(hit);
            for (int part = 0; part < 16; part++)
            {
                foreach (string field in new[] { $"hit{part}_DmyPoly1", $"hit{part}_DmyPoly2" })
                {
                    int point = _attacks.Int(attack, field);
                    if (point is >= 0 and < 10000)
                    {
                        _attacks.Set(attack, field, point + bladePoints);
                    }
                }
            }
            _attacks.Set(attack, "isDisableBothHandsAtkBonus", 1);

            Param.Row behavior = _behaviors.Copy(source, RowId(judge, weapon.Variation));
            _behaviors.Set(behavior, "variationId", weapon.Variation);
            _behaviors.Set(behavior, "behaviorJudgeId", judge);
            _behaviors.Set(behavior, "category", TwoHandedAttack);
            _behaviors.Set(behavior, "refId", attack.ID);
            weapon.Behaviors[judge] = behavior;
            return $"copied from {from} ({words[1]})";
        }

        // Attack 5100 + a normal attack's number. The game's own 5000s are extra hits too: they are the wind of the
        // Serpent-Hunter, the only weapon with rows from 5100 up.
        private const int ExtraHits = 5100;
        private static readonly string[] NotOnExtraHits =
        {
            "atkStamCorrection", "atkStam", StancePercent, StanceFlat, "statusAilmentAtkPowerCorrectRate",
            "statusAilmentAtkPowerCorrectRate_byPoint", "hitStopTime", "knockbackDist",
        };

        private string AddExtraHits(Weapon weapon, List<int> judges, string change)
        {
            (bool percent, double share) = ParseChange(change);
            if (percent || change[0] != '=' || share <= 0)
            {
                throw new InvalidDataException($"'{change}' isn't the size of an extra hit (like =82: 82% of the attack's motion value).");
            }

            TakeVariation(weapon);
            int count = 0;
            foreach (int judge in judges.Where(judge => judge < 900)) // the 900s are backstabs and the like
            {
                Param.Row? source = Lookup(weapon, judge);
                if (source == null || _behaviors.Int(source, "refType") != 0
                    || _attacks.Find(_behaviors.Int(source, "refId")) is not { } hit)
                {
                    continue; // not a melee hit
                }

                Param.Row attack = _attacks.Copy(hit);
                foreach (string field in MotionValues)
                {
                    _attacks.Set(attack, field, _attacks.Number(hit, field) * share / 100);
                }
                foreach (string field in NotOnExtraHits)
                {
                    _attacks.Set(attack, field, 0);
                }
                for (int slot = 0; slot < 5; slot++)
                {
                    _attacks.Set(attack, $"spEffectId{slot}", -1);
                }
                _attacks.Set(attack, "disableHitSpEffect", 1);

                Param.Row behavior = _behaviors.Copy(source, RowId(ExtraHits + judge, weapon.Variation));
                _behaviors.Set(behavior, "variationId", weapon.Variation);
                _behaviors.Set(behavior, "stamina", 0);
                _behaviors.Set(behavior, "refId", attack.ID);
                count++;
            }
            return count > 0
                ? $"a second hit with {share:0.##}% of the motion value for {count} attacks"
                : throw new InvalidDataException("none of these attacks is a melee hit.");
        }

        // Gives the weapon a behavior variation no other weapon uses, with everything its old one had. It stays in the
        // same hundred, so attacks it has no row for still come from its class.
        private void TakeVariation(Weapon weapon)
        {
            if (weapon.OwnsVariation)
            {
                return;
            }
            weapon.OwnsVariation = true;
            int old = weapon.Variation, shared = ClassOf(old);
            var mine = weapon.Rows.Select(row => row.ID).ToHashSet();
            bool alone = old != shared
                && _weapons.Rows.All(row => mine.Contains(row.ID) || _weapons.Int(row, "behaviorVariationId") != old);
            if (alone)
            {
                return;
            }

            int variation = Enumerable.Range(shared + 1, 99).Reverse().FirstOrDefault(v => !_usedVariations.Contains(v));
            if (variation == 0)
            {
                throw new InvalidDataException($"behavior variations {shared + 1} to {shared + 99} are all in use.");
            }
            _usedVariations.Add(variation);
            weapon.Variation = variation;
            foreach (Param.Row row in weapon.Rows)
            {
                _weapons.Set(row, "behaviorVariationId", variation);
            }
            if (old == shared)
            {
                return; // it had no rows of its own
            }
            foreach (Param.Row row in _behaviors.Rows.Where(r => r.ID % 100000000 / 1000 == old).ToList())
            {
                Param.Row copy = _behaviors.Copy(row, row.ID + (variation - old) * 1000);
                _behaviors.Set(copy, "variationId", variation);
            }
        }

        private Param.Row? OwnAttack(Weapon weapon, int id)
        {
            if (id <= 0)
            {
                return null;
            }
            if (!weapon.Attacks.TryGetValue(id, out Param.Row? own) && _attacks.Find(id) is { } source)
            {
                weapon.Attacks[id] = own = _attacks.Copy(source);
            }
            return own;
        }

        // Bullets fire more bullets, on hit and at intervals; the whole chain is copied
        private Param.Row? OwnBullet(Weapon weapon, int id)
        {
            if (id <= 0)
            {
                return null;
            }
            if (weapon.Bullets.TryGetValue(id, out Param.Row? own) || _bullets.Find(id) is not { } source)
            {
                return own;
            }
            weapon.Bullets[id] = own = _bullets.Copy(source);
            if (OwnAttack(weapon, _bullets.Int(own, "atkId_Bullet")) is { } attack)
            {
                _bullets.Set(own, "atkId_Bullet", attack.ID);
            }
            foreach (string next in NextBullets)
            {
                if (OwnBullet(weapon, _bullets.Int(own, next)) is { } bullet)
                {
                    _bullets.Set(own, next, bullet.ID);
                }
            }
            return own;
        }

        private static readonly string[] NextBullets = { "HitBulletID", "intervalCreateBulletId" };

        // Every attack and bullet row an own behavior row leads to
        private void Collect(Weapon weapon, Param.Row behavior, HashSet<Param.Row> attacks, HashSet<Param.Row> bullets)
        {
            int id = _behaviors.Int(behavior, "refId");
            switch (_behaviors.Int(behavior, "refType"))
            {
                case 0 when _attacks.Find(id) is { } attack:
                    attacks.Add(attack);
                    break;
                case 1:
                    Follow(id);
                    break;
            }

            void Follow(int bulletId)
            {
                if (_bullets.Find(bulletId) is not { } bullet || !bullets.Add(bullet))
                {
                    return;
                }
                if (weapon.Attacks.Values.FirstOrDefault(a => a.ID == _bullets.Int(bullet, "atkId_Bullet")) is { } attack)
                {
                    attacks.Add(attack);
                }
                foreach (string next in NextBullets)
                {
                    Follow(_bullets.Int(bullet, next));
                }
            }
        }

        // ---------- Values ----------

        private string ChangeStance(Weapon weapon, IEnumerable<Param.Row> attacks, string change)
        {
            (bool percent, double amount) = ParseChange(change);
            double multiplier = _weapons.Number(weapon.Rows[0], "saWeaponDamage");
            double Stance(Param.Row row) => multiplier * _attacks.Number(row, StancePercent) / 100
                + (_attacks.Int(row, "isAddBaseAtk") == 1 ? _attacks.Number(row, StanceFlat) : 0);

            var seen = new List<string>();
            foreach (Param.Row row in attacks.Where(row => Stance(row) > 0))
            {
                double before = Stance(row);
                if (percent)
                {
                    _attacks.Set(row, StancePercent, _attacks.Number(row, StancePercent) * (1 + amount / 100));
                    _attacks.Set(row, StanceFlat, _attacks.Number(row, StanceFlat) * (1 + amount / 100));
                }
                else if (multiplier > 0)
                {
                    // An exact number goes in the percentage, which every weapon attack uses
                    _attacks.Set(row, StancePercent, (change[0] == '=' ? amount : before + amount) / multiplier * 100);
                    _attacks.Set(row, StanceFlat, 0);
                }
                else
                {
                    _attacks.Set(row, StanceFlat, change[0] == '=' ? amount : before + amount);
                }
                seen.Add($"{before:0.##} to {Stance(row):0.##}");
            }
            return Summary("stance", change, seen);
        }

        private string ChangeMotionValue(IEnumerable<Param.Row> attacks, string change)
        {
            bool swap = change.Contains('>');
            (double from, double to) = swap ? ParseSwap(change) : default;
            (bool percent, double amount) = swap ? (false, to) : ParseChange(change);
            var seen = new List<string>();
            foreach (Param.Row row in attacks)
            {
                foreach (string field in MotionValues.Where(field => _attacks.Number(row, field) > 0))
                {
                    double before = _attacks.Number(row, field);
                    if (swap && !SameValue(before, from))
                    {
                        continue;
                    }
                    _attacks.Set(row, field,
                        percent ? before * (1 + amount / 100) : swap || change[0] == '=' ? amount : before + amount);
                    seen.Add($"{before:0.##} to {_attacks.Number(row, field):0.##}");
                }
            }
            return Summary("motion value", change, seen);
        }

        private static (bool Percent, double Amount) ParseChange(string change)
        {
            bool percent = change.EndsWith('%');
            string number = change.TrimStart('=').TrimEnd('%');
            if (change.Length == 0 || !"+-=".Contains(change[0]) || (percent && change[0] == '=')
                || !double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double amount))
            {
                throw new InvalidDataException($"'{change}' isn't a Change (+15%, -10%, +15, -5, =value or 40 > 60).");
            }
            return (percent, amount);
        }

        // "stance =18 (15 to 18)"; a line that changes nothing is a mistake
        private static string Summary(string field, string change, List<string> seen)
        {
            if (seen.Count == 0)
            {
                throw new InvalidDataException($"'{field} {change}' changes nothing.");
            }
            List<string> values = seen.Distinct().ToList();
            return $"{field} {change} ({string.Join(", ", values.Take(4))}{(values.Count > 4 ? ", ..." : "")})";
        }

        private static string Change(Table table, IReadOnlyCollection<Param.Row> rows, string field, string change,
            IReadOnlyDictionary<string, string[]> groups, string? label = null)
        {
            if (rows.Count == 0)
            {
                throw new InvalidDataException("nothing here has that field.");
            }
            bool percent = change.EndsWith('%');
            bool grouped = groups.TryGetValue(field, out string[]? fields);
            fields ??= new[] { field };
            if (!grouped && change.Contains('>'))
            {
                return SwapValue(table, rows, field, change, label ?? field);
            }
            if (grouped && !percent)
            {
                throw new InvalidDataException($"'{field}' takes a percentage, like +15%. For a set amount, name the exact field.");
            }

            (_, double amount) = ParseChange(change);

            var seen = new List<string>();
            foreach (Param.Row row in rows)
            {
                foreach (string name in fields)
                {
                    double before = table.Number(row, name);
                    double after = percent ? before * (1 + amount / 100) : change[0] == '=' ? amount : before + amount;
                    if (after == before)
                    {
                        continue;
                    }
                    table.Set(row, name, after);
                    seen.Add($"{before:0.##} to {table.Number(row, name):0.##}");
                }
            }
            return Summary(label ?? field, change, seen);
        }

        // "40 > 60": sets the field to 60 on the rows where it's 40 now, and leaves the others alone
        private static string SwapValue(Table table, IEnumerable<Param.Row> rows, string field, string change, string label)
        {
            (double from, double to) = ParseSwap(change);
            int count = 0;
            foreach (Param.Row row in rows.Where(row => SameValue(table.Number(row, field), from)))
            {
                table.Set(row, field, to);
                count++;
            }
            return count > 0
                ? $"{label} {change} on {count} rows"
                : throw new InvalidDataException($"none of its rows has {label} {from}.");
        }

        private static (double From, double To) ParseSwap(string change)
        {
            string[] values = change.Split('>', StringSplitOptions.TrimEntries);
            if (values.Length != 2
                || !double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double from)
                || !double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double to))
            {
                throw new InvalidDataException($"'{change}' isn't a swap of two values (like 40 > 60).");
            }
            return (from, to);
        }

        // Param floats are 32-bit, so 0.3 comes back as 0.30000001
        private static bool SameValue(double value, double wanted) => Math.Abs(value - wanted) < 0.0001;
    }
}
