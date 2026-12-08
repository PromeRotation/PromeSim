using System.Text.Json;

namespace PromeSim.Core.Mitigation;

public sealed class MitigationSkillSpec
{
    public string Key { get; set; } = string.Empty;
    public uint ActionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Job { get; set; } = string.Empty;
    public int MinLevel { get; set; } = 1;
    public int MaxLevel { get; set; } = 100;
    public string Scope { get; set; } = "Raid";
    public string Category { get; set; } = "RaidMit";
    public bool IsTargetDebuff { get; set; }
    public string StackGroup { get; set; } = string.Empty;
    public double CooldownSec { get; set; } = 60.0;
    public int Charges { get; set; } = 1;
    public double DurationSec { get; set; } = 15.0;
    public double LeadTimeSec { get; set; } = 0.8;
    public double PhysicalMit { get; set; }
    public double MagicMit { get; set; }
    public double DarknessMit { get; set; }
    public bool IsInvuln { get; set; }
    public double ShieldMaxHpPct { get; set; }
    public int ShieldHpAtLv100 { get; set; }
    public int HealHpAtLv100 { get; set; }
    public int HotTotalHpAtLv100 { get; set; }
    public double GcdTax { get; set; }
    public int Priority { get; set; } = 20;

    public double GetMitigationFor(string damageType) => damageType switch
    {
        nameof(DamageAttribute.Physical) => PhysicalMit,
        nameof(DamageAttribute.Magic) => MagicMit,
        nameof(DamageAttribute.Darkness) => DarknessMit,
        _ => System.Math.Min(PhysicalMit, MagicMit),
    };
}

public sealed class MitigationCatalogDocument
{
    public string SchemaVersion { get; set; } = "1.0";
    public List<MitigationSkillSpec> Skills { get; set; } = new();
}

public sealed record PartyMemberSlot(int Index, string JobCode, string Role, string DisplayLabel);

public sealed class MitigationCatalog
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly Dictionary<string, string> JobAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Warrior"] = "WAR", ["WAR"] = "WAR",
        ["DarkKnight"] = "DRK", ["DRK"] = "DRK",
        ["Paladin"] = "PLD", ["PLD"] = "PLD",
        ["Gunbreaker"] = "GNB", ["GNB"] = "GNB",
        ["WhiteMage"] = "WHM", ["WHM"] = "WHM",
        ["Scholar"] = "SCH", ["SCH"] = "SCH",
        ["Astrologian"] = "AST", ["AST"] = "AST",
        ["Sage"] = "SGE", ["SGE"] = "SGE",
        ["Monk"] = "MNK", ["MNK"] = "MNK",
        ["Dragoon"] = "DRG", ["DRG"] = "DRG",
        ["Ninja"] = "NIN", ["NIN"] = "NIN",
        ["Samurai"] = "SAM", ["SAM"] = "SAM",
        ["Reaper"] = "RPR", ["RPR"] = "RPR",
        ["Viper"] = "VPR", ["VPR"] = "VPR",
        ["Bard"] = "BRD", ["BRD"] = "BRD",
        ["Machinist"] = "MCH", ["MCH"] = "MCH",
        ["Dancer"] = "DNC", ["DNC"] = "DNC",
        ["BlackMage"] = "BLM", ["BLM"] = "BLM",
        ["Summoner"] = "SMN", ["SMN"] = "SMN",
        ["RedMage"] = "RDM", ["RDM"] = "RDM",
        ["Pictomancer"] = "PCT", ["PCT"] = "PCT",
    };

    public string SchemaVersion { get; }
    public IReadOnlyList<MitigationSkillSpec> Skills { get; }
    private readonly Dictionary<string, MitigationSkillSpec> _byKey;

    public MitigationCatalog(string schemaVersion, IReadOnlyList<MitigationSkillSpec> skills)
    {
        SchemaVersion = schemaVersion;
        Skills = skills;
        _byKey = skills.ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);
    }

    public static MitigationCatalog LoadFromFile(string path)
        => ParseJson(File.ReadAllText(path));

    public static MitigationCatalog ParseJson(string json)
    {
        var doc = JsonSerializer.Deserialize<MitigationCatalogDocument>(json, ReadOptions)
            ?? throw new InvalidOperationException("减伤与治疗技能表 JSON 解析失败。");
        return new MitigationCatalog(doc.SchemaVersion, doc.Skills);
    }

    public bool TryGetSkill(string key, out MitigationSkillSpec spec)
        => _byKey.TryGetValue(key, out spec!);

    public static string NormalizeJobCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;
        var trimmed = raw.Trim();
        return JobAliases.TryGetValue(trimmed, out var code) ? code : trimmed.ToUpperInvariant();
    }

    public static string GetRoleForJob(string jobCode) => NormalizeJobCode(jobCode) switch
    {
        "WAR" or "DRK" or "PLD" or "GNB" => "Tank",
        "WHM" or "SCH" or "AST" or "SGE" => "Healer",
        "MNK" or "DRG" or "NIN" or "SAM" or "RPR" or "VPR" => "Melee",
        "BRD" or "MCH" or "DNC" => "Ranged",
        "BLM" or "SMN" or "RDM" or "PCT" => "Caster",
        _ => "Unknown",
    };

    public static List<PartyMemberSlot> BuildPartySlots(IReadOnlyList<string> rawJobs)
    {
        var slots = new List<PartyMemberSlot>(rawJobs.Count);
        var tankCount = 0;
        var healerCount = 0;
        var dpsCount = 0;

        for (var i = 0; i < rawJobs.Count; i++)
        {
            var code = NormalizeJobCode(rawJobs[i]);
            if (string.IsNullOrWhiteSpace(code))
                continue;
            var role = GetRoleForJob(code);
            string label;
            if (role == "Tank")
            {
                tankCount++;
                label = tankCount == 1 ? $"MT({code})" : tankCount == 2 ? $"ST({code})" : $"T{tankCount}({code})";
            }
            else if (role == "Healer")
            {
                healerCount++;
                label = $"H{healerCount}({code})";
            }
            else
            {
                dpsCount++;
                label = $"D{dpsCount}({code})";
            }

            slots.Add(new PartyMemberSlot(slots.Count, code, role, label));
        }

        return slots;
    }

    public List<MitigationSkillSpec> GetSkillsForMember(PartyMemberSlot member, int level)
    {
        var list = new List<MitigationSkillSpec>();
        foreach (var s in Skills)
        {
            if (level < s.MinLevel || level > s.MaxLevel)
                continue;

            var match = string.Equals(s.Job, member.JobCode, StringComparison.OrdinalIgnoreCase)
                || (string.Equals(s.Job, "ALL_TANK", StringComparison.OrdinalIgnoreCase) && member.Role == "Tank")
                || (string.Equals(s.Job, "ALL_MELEE", StringComparison.OrdinalIgnoreCase) && member.Role == "Melee")
                || (string.Equals(s.Job, "ALL_CASTER", StringComparison.OrdinalIgnoreCase) && member.Role == "Caster");

            if (match)
                list.Add(s);
        }

        return list;
    }

    public static int GetDefaultSquishyHp(int level) => level switch
    {
        <= 70 => 22_000,
        <= 80 => (int)System.Math.Round(22_000 + (level - 70) / 10.0 * (44_000 - 22_000)),
        <= 90 => (int)System.Math.Round(44_000 + (level - 80) / 10.0 * (80_000 - 44_000)),
        < 100 => (int)System.Math.Round(80_000 + (level - 90) / 10.0 * (210_000 - 80_000)),
        _ => 210_000,
    };

    public static int GetDefaultTankHp(int level) => level switch
    {
        <= 70 => 36_000,
        <= 80 => (int)System.Math.Round(36_000 + (level - 70) / 10.0 * (72_000 - 36_000)),
        <= 90 => (int)System.Math.Round(72_000 + (level - 80) / 10.0 * (130_000 - 72_000)),
        < 100 => (int)System.Math.Round(130_000 + (level - 90) / 10.0 * (340_000 - 130_000)),
        _ => 340_000,
    };

    public static double GetHpScaleForLevel(int level)
        => GetDefaultSquishyHp(level) / 210_000.0;

    public static int ComputeShieldHp(MitigationSkillSpec spec, int targetMaxHp, int level)
    {
        var scale = GetHpScaleForLevel(level);
        return (int)System.Math.Round(targetMaxHp * spec.ShieldMaxHpPct + spec.ShieldHpAtLv100 * scale);
    }

    public static int ComputeHealHp(MitigationSkillSpec spec, int level)
        => (int)System.Math.Round(spec.HealHpAtLv100 * GetHpScaleForLevel(level));

    public static int ComputeHotTotalHp(MitigationSkillSpec spec, int level)
        => (int)System.Math.Round(spec.HotTotalHpAtLv100 * GetHpScaleForLevel(level));
}
