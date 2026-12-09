using System.Text.Encodings.Web;
using System.Text.Json;

namespace PromeSim.Core.Mitigation;

public enum DamageAttribute
{
    Unknown = 0,
    Physical = 1,
    Magic = 2,
    Darkness = 3,
}

public enum BossDamageCategory
{
    Raidwide = 0,
    Tankbuster = 1,
    StackOrSpread = 2,
    MultiHit = 3,
    BleedTick = 4,
    AutoAttack = 5,
}

public sealed class BossDamageEvent
{
    public double SnapshotSec { get; set; }
    public double HitSec { get; set; }
    public uint AbilityId { get; set; }
    public string AbilityName { get; set; } = string.Empty;
    public string DamageType { get; set; } = nameof(DamageAttribute.Unknown);
    public string Category { get; set; } = nameof(BossDamageCategory.Raidwide);
    public int HitCount { get; set; }
    public int UniqueTargets { get; set; }
    public int TankTargets { get; set; }
    public int NonTankTargets { get; set; }
    public int NonTankRawDamage { get; set; }
    public int TankRawDamage { get; set; }
    public int ObservedActualDamage { get; set; }
    public double ObservedMultiplier { get; set; } = 1.0;
    public bool IsDotTick { get; set; }
    public bool InflictsTankVuln { get; set; }
    public string TankVulnType { get; set; } = string.Empty;
    public string TankVulnName { get; set; } = string.Empty;
    public double TankVulnDurationSec { get; set; }
    public int PrimaryTankSlot { get; set; }
}

public sealed class AutoAttackProfile
{
    public int TotalHits { get; set; }
    public int MedianTankRawDamage { get; set; }
    public int MaxTankRawDamage { get; set; }
    public double AverageIntervalSec { get; set; }
}

/// <summary>
/// 副本 Boss 伤害事件轴：记录每次全屏 AOE、死刑、分摊分散与流血的快照时刻、命中时刻、伤害属性与原始未减伤数值。
/// </summary>
public sealed class EncounterDamageTimeline
{
    private static readonly JsonSerializerOptions ReadJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string SchemaVersion { get; set; } = "1.0";
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public int Level { get; set; } = 100;
    public string DutyKey { get; set; } = string.Empty;
    public string DutyName { get; set; } = string.Empty;
    public double DurationSec { get; set; }
    public List<string> PartyJobs { get; set; } = new();
    public AutoAttackProfile AutoAttacks { get; set; } = new();
    public List<BossDamageEvent> Events { get; set; } = new();

    public static EncounterDamageTimeline ParseJson(string json)
        => JsonSerializer.Deserialize<EncounterDamageTimeline>(json, ReadJsonOptions)
            ?? throw new InvalidOperationException("Boss 伤害时间轴 JSON 解析失败。");

    public static EncounterDamageTimeline LoadJsonFile(string path)
    {
        var doc = ParseJson(File.ReadAllText(path));
        if (string.IsNullOrWhiteSpace(doc.Id))
            doc.Id = Path.GetFileNameWithoutExtension(path);
        return doc;
    }

    public static string SerializeJson(EncounterDamageTimeline timeline)
        => JsonSerializer.Serialize(timeline, WriteJsonOptions);

    public static void SaveJsonFile(EncounterDamageTimeline timeline, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, SerializeJson(timeline));
    }
}
