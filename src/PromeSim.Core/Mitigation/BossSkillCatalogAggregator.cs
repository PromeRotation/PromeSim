using System.Text.Encodings.Web;
using System.Text.Json;

namespace PromeSim.Core.Mitigation;

public sealed class BossSkillStatsEntry
{
    public uint AbilityId { get; set; }
    public string AbilityName { get; set; } = string.Empty;
    public string DamageType { get; set; } = nameof(DamageAttribute.Unknown);
    public string Category { get; set; } = nameof(BossDamageCategory.Raidwide);
    public int SeenInLogsCount { get; set; }
    public int TotalLogsCount { get; set; }
    public bool IsPartialCoverage { get; set; }
    public List<string> LogIds { get; set; } = new();
    public int TotalOccurrences { get; set; }
    public double EarliestSec { get; set; }
    public double LatestSec { get; set; }
    public int NonTankRawMin { get; set; }
    public int NonTankRawMedian { get; set; }
    public int NonTankRawMax { get; set; }
    public int TankRawMin { get; set; }
    public int TankRawMedian { get; set; }
    public int TankRawMax { get; set; }
    public double ObservedMultMedian { get; set; } = 1.0;
}

public sealed class DutyDamageCatalogEntry
{
    public string DutyKey { get; set; } = string.Empty;
    public string DutyName { get; set; } = string.Empty;
    public int Level { get; set; } = 100;
    public int LogCount { get; set; }
    public List<string> LogIds { get; set; } = new();
    public string RecommendedLogId { get; set; } = string.Empty;
    public int TotalUniqueSkills { get; set; }
    public int GuaranteedSkillsCount { get; set; }
    public int PartialOrRngSkillsCount { get; set; }
    public Dictionary<string, List<string>> MissingSkillsByLog { get; set; } = new();
    public List<BossSkillStatsEntry> Skills { get; set; } = new();
}

public sealed class UltimateBossSkillCatalog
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
    public string GeneratedAtUtc { get; set; } = string.Empty;
    public List<DutyDamageCatalogEntry> Duties { get; set; } = new();

    public static UltimateBossSkillCatalog ParseJson(string json)
        => JsonSerializer.Deserialize<UltimateBossSkillCatalog>(json, ReadJsonOptions)
            ?? throw new InvalidOperationException("跨日志全技能图鉴 JSON 解析失败。");

    public static UltimateBossSkillCatalog LoadJsonFile(string path)
        => ParseJson(File.ReadAllText(path));

    public static string SerializeJson(UltimateBossSkillCatalog catalog)
        => JsonSerializer.Serialize(catalog, WriteJsonOptions);

    public static void SaveJsonFile(UltimateBossSkillCatalog catalog, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, SerializeJson(catalog));
    }
}

/// <summary>
/// 跨日志 Boss 技能聚合器：合并同一副本多份日志的技能并标记“部分日志/RNG/慢杀机制”，防止单份日志遗漏关键减伤点。
/// </summary>
public static class BossSkillCatalogAggregator
{
    private static readonly Dictionary<string, int> DutyOrder = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ucob"] = 1,
        ["uwu"] = 2,
        ["tea"] = 3,
        ["dsr"] = 4,
        ["top"] = 5,
        ["fru"] = 6,
        ["dmu"] = 7,
    };

    public static UltimateBossSkillCatalog BuildFromTimelines(IEnumerable<EncounterDamageTimeline> timelines)
    {
        var all = timelines.ToList();
        var groups = all
            .GroupBy(t => ResolveDutyKey(t), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => DutyOrder.TryGetValue(g.Key, out var ord) ? ord : 99)
            .ThenBy(g => g.First().Level)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var duties = new List<DutyDamageCatalogEntry>(groups.Count);
        foreach (var group in groups)
        {
            var logs = group.OrderBy(l => l.DurationSec).ToList();
            var logIds = logs.Select(l => l.Id).ToList();
            var first = logs[0];
            var dutyKey = group.Key.ToLowerInvariant();
            var dutyName = logs.Select(l => l.DutyName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                ?? first.Name;

            var skillBuckets = new Dictionary<(uint AbilityId, string AbilityName), List<(string LogId, BossDamageEvent Event)>>();
            var uniqueByLog = logIds.ToDictionary(id => id, _ => new HashSet<(uint, string)>(), StringComparer.OrdinalIgnoreCase);

            foreach (var log in logs)
            {
                foreach (var ev in log.Events)
                {
                    if (ev.NonTankRawDamage <= 0 && ev.TankRawDamage <= 0)
                        continue;

                    var key = (ev.AbilityId, ev.AbilityName ?? string.Empty);
                    if (!skillBuckets.TryGetValue(key, out var list))
                    {
                        list = new List<(string, BossDamageEvent)>();
                        skillBuckets[key] = list;
                    }
                    list.Add((log.Id, ev));
                    uniqueByLog[log.Id].Add(key);
                }
            }

            var skills = new List<BossSkillStatsEntry>(skillBuckets.Count);
            foreach (var (key, items) in skillBuckets)
            {
                var seenLogs = items.Select(x => x.LogId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var nonTankRaws = items.Select(x => x.Event.NonTankRawDamage).Where(v => v > 0).OrderBy(v => v).ToList();
                var tankRaws = items.Select(x => x.Event.TankRawDamage).Where(v => v > 0).OrderBy(v => v).ToList();
                var mults = items.Select(x => x.Event.ObservedMultiplier).Where(m => m > 0.01 && m <= 1.5).OrderBy(m => m).ToList();

                // 取出现次数最多的 DamageType 与 Category
                var topType = items.GroupBy(x => x.Event.DamageType).OrderByDescending(g => g.Count()).First().Key;
                var topCat = items.GroupBy(x => x.Event.Category).OrderByDescending(g => g.Count()).First().Key;

                skills.Add(new BossSkillStatsEntry
                {
                    AbilityId = key.AbilityId,
                    AbilityName = key.AbilityName,
                    DamageType = topType,
                    Category = topCat,
                    SeenInLogsCount = seenLogs.Count,
                    TotalLogsCount = logs.Count,
                    IsPartialCoverage = seenLogs.Count < logs.Count,
                    LogIds = seenLogs,
                    TotalOccurrences = items.Count,
                    EarliestSec = System.Math.Round(items.Min(x => x.Event.SnapshotSec), 2),
                    LatestSec = System.Math.Round(items.Max(x => x.Event.SnapshotSec), 2),
                    NonTankRawMin = nonTankRaws.Count > 0 ? nonTankRaws[0] : 0,
                    NonTankRawMedian = nonTankRaws.Count > 0 ? MedianInt(nonTankRaws) : 0,
                    NonTankRawMax = nonTankRaws.Count > 0 ? nonTankRaws[^1] : 0,
                    TankRawMin = tankRaws.Count > 0 ? tankRaws[0] : 0,
                    TankRawMedian = tankRaws.Count > 0 ? MedianInt(tankRaws) : 0,
                    TankRawMax = tankRaws.Count > 0 ? tankRaws[^1] : 0,
                    ObservedMultMedian = mults.Count > 0 ? System.Math.Round(MedianDouble(mults), 3) : 1.0,
                });
            }

            skills.Sort((a, b) =>
            {
                var cmp = a.EarliestSec.CompareTo(b.EarliestSec);
                if (cmp != 0)
                    return cmp;
                return System.Math.Max(b.NonTankRawMax, b.TankRawMax)
                    .CompareTo(System.Math.Max(a.NonTankRawMax, a.TankRawMax));
            });

            var missingByLog = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var log in logs)
            {
                var present = uniqueByLog[log.Id];
                var missing = skills
                    .Where(s => !present.Contains((s.AbilityId, s.AbilityName)))
                    .Select(s => s.AbilityName)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                missingByLog[log.Id] = missing;
            }

            var recommended = logs
                .OrderByDescending(l => uniqueByLog[l.Id].Count)
                .ThenByDescending(l => l.DurationSec)
                .First().Id;

            var partialCount = skills.Count(s => s.IsPartialCoverage);
            duties.Add(new DutyDamageCatalogEntry
            {
                DutyKey = dutyKey,
                DutyName = dutyName,
                Level = first.Level,
                LogCount = logs.Count,
                LogIds = logIds,
                RecommendedLogId = recommended,
                TotalUniqueSkills = skills.Count,
                GuaranteedSkillsCount = skills.Count - partialCount,
                PartialOrRngSkillsCount = partialCount,
                MissingSkillsByLog = missingByLog,
                Skills = skills,
            });
        }

        return new UltimateBossSkillCatalog
        {
            SchemaVersion = "1.0",
            GeneratedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            Duties = duties,
        };
    }

    private static string ResolveDutyKey(EncounterDamageTimeline t)
    {
        if (!string.IsNullOrWhiteSpace(t.DutyKey))
            return t.DutyKey.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(t.Id))
        {
            var idx = t.Id.IndexOf('_');
            if (idx > 0)
                return t.Id[..idx].ToLowerInvariant();
        }
        return "custom";
    }

    private static int MedianInt(List<int> sorted)
    {
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (int)System.Math.Round((sorted[mid - 1] + sorted[mid]) / 2.0);
    }

    private static double MedianDouble(List<double> sorted)
    {
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }
}
