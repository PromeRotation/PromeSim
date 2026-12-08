using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using PromeSim.Core.Replay;

namespace PromeSim.Core.Engine;

public sealed record RaidBuffTemplate(
    uint StatusId,
    string Name,
    double DamageMultiplier,
    double CritRateBonus,
    double DirectHitRateBonus,
    bool IsTargetDebuff,
    long DefaultDurationMs = 20_000,
    bool IsSingleTarget = false);

/// <summary>
/// 已知 FFXIV 7.x 团队增益/目标易伤元数据目录（StatusId 均来自 PromeSim.Jobs 已核验定义）。
/// </summary>
public static class KnownRaidBuffCatalog
{
    private static readonly Dictionary<uint, RaidBuffTemplate> Templates = new()
    {
        [1878] = new(1878, "占卜", 1.06, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [3887] = new(3887, "太阳神之衡", 1.06, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 15_000, IsSingleTarget: true),
        [141] = new(141, "战斗之声", 1.0, 0.0, 0.20, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [2964] = new(2964, "光明神的最终乐章", 1.06, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [1822] = new(1822, "技巧舞步结束", 1.05, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [1825] = new(1825, "进攻之探戈", 1.0, 0.20, 0.20, IsTargetDebuff: false, DefaultDurationMs: 20_000, IsSingleTarget: true),
        [786] = new(786, "战斗连祷", 1.0, 0.10, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [1185] = new(1185, "义结金兰", 1.05, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [638] = new(638, "夺取", 1.05, 0.0, 0.0, IsTargetDebuff: true, DefaultDurationMs: 20_000),
        [3685] = new(3685, "星空构想", 1.05, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [2599] = new(2599, "神秘环", 1.03, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [1221] = new(1221, "连环计", 1.0, 0.10, 0.0, IsTargetDebuff: true, DefaultDurationMs: 20_000),
        [2703] = new(2703, "灼热之光", 1.05, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
        [1297] = new(1297, "鼓励", 1.05, 0.0, 0.0, IsTargetDebuff: false, DefaultDurationMs: 20_000),
    };

    public static uint NormalizeFflogsStatusId(uint rawGuid)
        => rawGuid >= 1_000_000 ? rawGuid - 1_000_000 : rawGuid;

    public static bool TryGet(uint statusId, out RaidBuffTemplate template)
        => Templates.TryGetValue(statusId, out template!);

    public static bool TryGetFromFflogsGuid(uint rawGuid, out RaidBuffTemplate template)
        => Templates.TryGetValue(NormalizeFflogsStatusId(rawGuid), out template!);

    public static string BuildFflogsAbilityFilter(bool isEnemyDebuff, bool includeSingleTarget)
    {
        var ids = Templates.Values
            .Where(t => t.IsTargetDebuff == isEnemyDebuff && (includeSingleTarget || !t.IsSingleTarget))
            .Select(t => 1_000_000 + t.StatusId)
            .OrderBy(id => id);
        return $"ability.id in ({string.Join(",", ids)})";
    }

    public static IReadOnlyList<PartyBuffTimelineItem> CreateDefaultTwoMinutePeriodicBuffs(
        double firstSec = 7.5,
        double periodSec = 120.0,
        double durationSec = 20.0) =>
    [
        new() { StatusId = 1878, Name = "占卜", FirstApplySec = firstSec, PeriodSec = periodSec, DurationSec = durationSec, DamageMultiplier = 1.06 },
        new() { StatusId = 1185, Name = "义结金兰", FirstApplySec = firstSec, PeriodSec = periodSec, DurationSec = durationSec, DamageMultiplier = 1.05 },
        new() { StatusId = 786, Name = "战斗连祷", FirstApplySec = firstSec, PeriodSec = periodSec, DurationSec = durationSec, CritRateBonus = 0.10 },
        new() { StatusId = 141, Name = "战斗之声", FirstApplySec = firstSec, PeriodSec = periodSec, DurationSec = durationSec, DirectHitRateBonus = 0.20 },
        new() { StatusId = 1221, Name = "连环计", FirstApplySec = firstSec + 0.5, PeriodSec = periodSec, DurationSec = durationSec, CritRateBonus = 0.10 },
    ];
}

public sealed record UltimateDutyInfo(string DutyKey, string DutyName, int Level, string Category = "Ultimate");

/// <summary>
/// FFXIV 全 7 大绝境战 FFLogs Encounter ID 与同步等级映射目录。
/// </summary>
public static class KnownUltimateCatalog
{
    private static readonly Dictionary<int, UltimateDutyInfo> ByEncounterId = new()
    {
        [1047] = new("ucob", "巴哈姆特绝境战", 70),
        [1060] = new("ucob", "巴哈姆特绝境战", 70),
        [1073] = new("ucob", "巴哈姆特绝境战", 70),
        [1048] = new("uwu", "究极神兵绝境战", 70),
        [1061] = new("uwu", "究极神兵绝境战", 70),
        [1074] = new("uwu", "究极神兵绝境战", 70),
        [1050] = new("tea", "亚历山大绝境战", 80),
        [1062] = new("tea", "亚历山大绝境战", 80),
        [1075] = new("tea", "亚历山大绝境战", 80),
        [1065] = new("dsr", "幻想龙诗绝境战", 90),
        [1076] = new("dsr", "幻想龙诗绝境战", 90),
        [1068] = new("top", "欧米茄绝境验证战", 90),
        [1077] = new("top", "欧米茄绝境验证战", 90),
        [1079] = new("fru", "光暗未来绝境战", 100),
        [1085] = new("dmu", "妖星乱舞绝境战", 100),
    };

    public static bool TryGetByEncounterId(int encounterId, out UltimateDutyInfo info)
        => ByEncounterId.TryGetValue(encounterId, out info!);
}

public sealed class EncounterTimelineDocument
{
    public string SchemaVersion { get; set; } = "1.0";
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = "自定义副本时间轴";
    public string Source { get; set; } = "Manual";
    public int Level { get; set; } = 100;
    public string DutyKey { get; set; } = string.Empty;
    public string DutyName { get; set; } = string.Empty;
    public string Category { get; set; } = "Custom";
    public double DurationSec { get; set; } = 480.0;
    public double PrePullCountdownSec { get; set; } = 5.0;
    public double ServerTickOffsetSec { get; set; } = 1.5;
    public bool DelayPeriodicPartyBuffsAcrossDowntime { get; set; } = true;
    public double PeriodicBuffDelayAfterDowntimeSec { get; set; } = 2.5;
    public List<DowntimeTimelineItem> Downtimes { get; set; } = new();
    public List<PhaseTimelineItem> Phases { get; set; } = new();
    public List<TargetCountTimelineItem> TargetCounts { get; set; } = [new() { StartSec = 0, TargetCount = 1 }];
    public List<PartyBuffTimelineItem> PartyBuffs { get; set; } = new();
    public List<ExplicitPartyBuffTimelineItem> ExplicitPartyBuffs { get; set; } = new();
}

public sealed class DowntimeTimelineItem
{
    public double StartSec { get; set; }
    public double EndSec { get; set; }
    public string Label { get; set; } = "Boss 不可选中";
    public string Kind { get; set; } = "Untargetable";
    public bool ClearsTargetDebuffs { get; set; } = true;
}

public sealed class PhaseTimelineItem
{
    public double StartSec { get; set; }
    public double EndSec { get; set; }
    public string Name { get; set; } = "Phase";
    public double DamageWeight { get; set; } = 1.0;
    public bool ClearsTargetDebuffsOnStart { get; set; }
}

public sealed class TargetCountTimelineItem
{
    public double StartSec { get; set; }
    public int TargetCount { get; set; } = 1;
}

public sealed class PartyBuffTimelineItem
{
    public uint StatusId { get; set; }
    public string Name { get; set; } = string.Empty;
    public double FirstApplySec { get; set; }
    public double PeriodSec { get; set; } = 120.0;
    public double DurationSec { get; set; } = 20.0;
    public double DamageMultiplier { get; set; } = 1.0;
    public double CritRateBonus { get; set; }
    public double DirectHitRateBonus { get; set; }
}

public sealed class ExplicitPartyBuffTimelineItem
{
    public uint StatusId { get; set; }
    public string Name { get; set; } = string.Empty;
    public double StartSec { get; set; }
    public double EndSec { get; set; }
    public double DamageMultiplier { get; set; } = 1.0;
    public double CritRateBonus { get; set; }
    public double DirectHitRateBonus { get; set; }
    public bool IsTargetDebuff { get; set; }
}

public sealed record EncounterTimelineSummary(
    string Id,
    string Name,
    string Source,
    double DurationSec,
    double UptimeSec,
    double UptimePct,
    int DowntimeCount,
    int PhaseCount,
    int RaidBuffWindowCount,
    int Level = 100,
    string DutyKey = "",
    string DutyName = "",
    string Category = "Custom",
    int MaxTargetCount = 1);

/// <summary>
/// 副本时间轴统一编解码与导入器：支持标准 JSON、Cactbot/ACT .txt 时间轴与本地 FFLogs 回放数据集。
/// </summary>
public static class EncounterTimelineCodec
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

    private static readonly Regex CactbotEntryRegex = new(
        @"^\s*(\d+(?:\.\d+)?)\s+""([^""]+)""",
        RegexOptions.Compiled);

    private static readonly Regex UntargetableRegex = new(
        @"(--untargetable--|untargetable|不可选中|上天)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TargetableRegex = new(
        @"(--targetable--|targetable|可选中|落地)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CutsceneRegex = new(
        @"(cutscene|过场|动画|stun|眩晕)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex EnrageRegex = new(
        @"(enrage|狂暴|时间到)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PhaseCommentRegex = new(
        @"^#\s*(P\d+|Phase\s*\d+.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static EncounterTimelineDocument ParseJson(string json)
    {
        return JsonSerializer.Deserialize<EncounterTimelineDocument>(json, ReadJsonOptions)
            ?? throw new InvalidOperationException("副本时间轴 JSON 解析失败。");
    }

    public static EncounterTimelineDocument LoadJsonFile(string path)
    {
        var json = File.ReadAllText(path);
        var doc = ParseJson(json);
        if (string.IsNullOrWhiteSpace(doc.Id))
            doc.Id = Path.GetFileNameWithoutExtension(path);
        return doc;
    }

    public static string SerializeJson(EncounterTimelineDocument doc)
        => JsonSerializer.Serialize(doc, WriteJsonOptions);

    public static void SaveJsonFile(EncounterTimelineDocument doc, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, SerializeJson(doc));
    }

    public static EncounterProfile ToEncounter(EncounterTimelineDocument doc)
    {
        var durMs = System.Math.Max(1_000L, (long)System.Math.Round(doc.DurationSec * 1000.0));
        var prePullMs = System.Math.Max(0L, (long)System.Math.Round(doc.PrePullCountdownSec * 1000.0));
        var tickOffsetMs = System.Math.Clamp((long)System.Math.Round(doc.ServerTickOffsetSec * 1000.0), 0L, 2999L);
        var delayAfterDtMs = System.Math.Max(0L, (long)System.Math.Round(doc.PeriodicBuffDelayAfterDowntimeSec * 1000.0));

        var downtimes = (doc.Downtimes ?? new List<DowntimeTimelineItem>())
            .Select(d =>
            {
                var s = System.Math.Max(0L, (long)System.Math.Round(d.StartSec * 1000.0));
                var e = System.Math.Min(durMs, (long)System.Math.Round(d.EndSec * 1000.0));
                var kind = string.Equals(d.Kind, nameof(DowntimeKind.CutsceneStun), StringComparison.OrdinalIgnoreCase)
                    ? DowntimeKind.CutsceneStun
                    : DowntimeKind.Untargetable;
                var label = string.IsNullOrWhiteSpace(d.Label) ? "Boss 不可选中" : d.Label.Trim();
                return new DowntimeWindow(s, e, label, kind, d.ClearsTargetDebuffs);
            })
            .Where(d => d.EndMs > d.StartMs && d.StartMs < durMs)
            .OrderBy(d => d.StartMs)
            .ToList();

        var phases = (doc.Phases ?? new List<PhaseTimelineItem>())
            .Select(p =>
            {
                var s = System.Math.Max(0L, (long)System.Math.Round(p.StartSec * 1000.0));
                var e = System.Math.Min(durMs, (long)System.Math.Round(p.EndSec * 1000.0));
                var name = string.IsNullOrWhiteSpace(p.Name) ? "Phase" : p.Name.Trim();
                return new EncounterPhase(s, e, name, System.Math.Max(0.0, p.DamageWeight), p.ClearsTargetDebuffsOnStart);
            })
            .Where(p => p.EndMs > p.StartMs && p.StartMs < durMs)
            .OrderBy(p => p.StartMs)
            .ToList();

        var targets = (doc.TargetCounts ?? new List<TargetCountTimelineItem>())
            .Select(t => new TargetCountSegment(
                System.Math.Max(0L, (long)System.Math.Round(t.StartSec * 1000.0)),
                System.Math.Max(1, t.TargetCount)))
            .Where(t => t.StartMs < durMs)
            .OrderBy(t => t.StartMs)
            .ToList();
        if (targets.Count == 0)
            targets.Add(new TargetCountSegment(0, 1));

        var periodicBuffs = (doc.PartyBuffs ?? new List<PartyBuffTimelineItem>())
            .Where(b => b.PeriodSec > 0 && b.DurationSec > 0)
            .Select(b => new PartyBuffSpec(
                b.StatusId,
                string.IsNullOrWhiteSpace(b.Name) ? $"Buff-{b.StatusId}" : b.Name.Trim(),
                System.Math.Max(0L, (long)System.Math.Round(b.FirstApplySec * 1000.0)),
                System.Math.Max(1_000L, (long)System.Math.Round(b.PeriodSec * 1000.0)),
                System.Math.Max(1_000L, (long)System.Math.Round(b.DurationSec * 1000.0)),
                b.DamageMultiplier <= 0 ? 1.0 : b.DamageMultiplier,
                b.CritRateBonus,
                b.DirectHitRateBonus))
            .ToList();

        var explicitBuffs = (doc.ExplicitPartyBuffs ?? new List<ExplicitPartyBuffTimelineItem>())
            .Select(b =>
            {
                var s = System.Math.Max(0L, (long)System.Math.Round(b.StartSec * 1000.0));
                var e = System.Math.Min(durMs, (long)System.Math.Round(b.EndSec * 1000.0));
                return new ExplicitPartyBuffWindow(
                    b.StatusId,
                    string.IsNullOrWhiteSpace(b.Name) ? $"Buff-{b.StatusId}" : b.Name.Trim(),
                    s,
                    e,
                    b.DamageMultiplier <= 0 ? 1.0 : b.DamageMultiplier,
                    b.CritRateBonus,
                    b.DirectHitRateBonus,
                    b.IsTargetDebuff || b.StatusId is 1221 or 638);
            })
            .Where(b => b.EndMs > b.StartMs && b.StartMs < durMs)
            .OrderBy(b => b.StartMs)
            .ThenBy(b => b.StatusId)
            .ToList();

        return new EncounterProfile
        {
            Id = doc.Id ?? string.Empty,
            Name = string.IsNullOrWhiteSpace(doc.Name) ? "自定义副本时间轴" : doc.Name.Trim(),
            Source = string.IsNullOrWhiteSpace(doc.Source) ? "JSON" : doc.Source.Trim(),
            Level = System.Math.Clamp(doc.Level <= 0 ? 100 : doc.Level, 1, 100),
            DutyKey = (doc.DutyKey ?? string.Empty).Trim().ToLowerInvariant(),
            DutyName = (doc.DutyName ?? string.Empty).Trim(),
            Category = string.IsNullOrWhiteSpace(doc.Category) ? "Custom" : doc.Category.Trim(),
            DurationMs = durMs,
            PrePullCountdownMs = prePullMs,
            ServerTickOffsetMs = tickOffsetMs,
            Downtimes = downtimes,
            Phases = phases,
            TargetCounts = targets,
            PartyBuffs = periodicBuffs,
            ExplicitPartyBuffs = explicitBuffs,
            DelayPeriodicPartyBuffsAcrossDowntime = doc.DelayPeriodicPartyBuffsAcrossDowntime,
            PeriodicBuffDelayAfterDowntimeMs = delayAfterDtMs,
        };
    }

    public static EncounterTimelineDocument FromEncounter(EncounterProfile profile)
    {
        return new EncounterTimelineDocument
        {
            Id = profile.Id,
            Name = profile.Name,
            Source = profile.Source,
            Level = profile.Level,
            DutyKey = profile.DutyKey,
            DutyName = profile.DutyName,
            Category = profile.Category,
            DurationSec = System.Math.Round(profile.DurationMs / 1000.0, 2),
            PrePullCountdownSec = System.Math.Round(profile.PrePullCountdownMs / 1000.0, 2),
            ServerTickOffsetSec = System.Math.Round(profile.ServerTickOffsetMs / 1000.0, 2),
            DelayPeriodicPartyBuffsAcrossDowntime = profile.DelayPeriodicPartyBuffsAcrossDowntime,
            PeriodicBuffDelayAfterDowntimeSec = System.Math.Round(profile.PeriodicBuffDelayAfterDowntimeMs / 1000.0, 2),
            Downtimes = profile.Downtimes.Select(d => new DowntimeTimelineItem
            {
                StartSec = System.Math.Round(d.StartMs / 1000.0, 2),
                EndSec = System.Math.Round(d.EndMs / 1000.0, 2),
                Label = d.Label,
                Kind = d.Kind.ToString(),
                ClearsTargetDebuffs = d.ClearsTargetDebuffs,
            }).ToList(),
            Phases = profile.Phases.Select(p => new PhaseTimelineItem
            {
                StartSec = System.Math.Round(p.StartMs / 1000.0, 2),
                EndSec = System.Math.Round(p.EndMs / 1000.0, 2),
                Name = p.Name,
                DamageWeight = p.DamageWeight,
                ClearsTargetDebuffsOnStart = p.ClearsTargetDebuffsOnStart,
            }).ToList(),
            TargetCounts = profile.TargetCounts.Select(t => new TargetCountTimelineItem
            {
                StartSec = System.Math.Round(t.StartMs / 1000.0, 2),
                TargetCount = t.TargetCount,
            }).ToList(),
            PartyBuffs = profile.PartyBuffs.Select(b => new PartyBuffTimelineItem
            {
                StatusId = b.StatusId,
                Name = b.Name,
                FirstApplySec = System.Math.Round(b.FirstApplyMs / 1000.0, 2),
                PeriodSec = System.Math.Round(b.PeriodMs / 1000.0, 2),
                DurationSec = System.Math.Round(b.DurationMs / 1000.0, 2),
                DamageMultiplier = b.DamageMultiplier,
                CritRateBonus = b.CritRateBonus,
                DirectHitRateBonus = b.DirectHitRateBonus,
            }).ToList(),
            ExplicitPartyBuffs = profile.ExplicitPartyBuffs.Select(b => new ExplicitPartyBuffTimelineItem
            {
                StatusId = b.StatusId,
                Name = b.Name,
                StartSec = System.Math.Round(b.StartMs / 1000.0, 2),
                EndSec = System.Math.Round(b.EndMs / 1000.0, 2),
                DamageMultiplier = b.DamageMultiplier,
                CritRateBonus = b.CritRateBonus,
                DirectHitRateBonus = b.DirectHitRateBonus,
                IsTargetDebuff = b.IsTargetDebuff,
            }).ToList(),
        };
    }

    public static EncounterTimelineSummary Summarize(EncounterTimelineDocument doc)
    {
        var profile = ToEncounter(doc);
        var dtMs = profile.Downtimes.Sum(d => System.Math.Max(0, System.Math.Min(profile.DurationMs, d.EndMs) - System.Math.Max(0, d.StartMs)));
        var uptimeMs = System.Math.Max(0, profile.DurationMs - dtMs);
        var uptimePct = profile.DurationMs > 0 ? (double)uptimeMs / profile.DurationMs * 100.0 : 0.0;
        var expandedBuffs = profile.ExpandPartyBuffWindows();
        var windowGroups = GroupRaidBuffClusters(expandedBuffs);
        var maxTargets = profile.TargetCounts.Count > 0 ? profile.TargetCounts.Max(t => t.TargetCount) : 1;

        return new EncounterTimelineSummary(
            profile.Id,
            profile.Name,
            profile.Source,
            System.Math.Round(profile.DurationMs / 1000.0, 2),
            System.Math.Round(uptimeMs / 1000.0, 2),
            System.Math.Round(uptimePct, 1),
            profile.Downtimes.Count,
            profile.Phases.Count,
            windowGroups.Count,
            profile.Level,
            profile.DutyKey,
            profile.DutyName,
            profile.Category,
            maxTargets);
    }

    public static List<(long StartMs, long EndMs, string Label)> GroupRaidBuffClusters(
        IReadOnlyList<ExplicitPartyBuffWindow> windows,
        long mergeGapMs = 1500)
    {
        var clusters = new List<(long StartMs, long EndMs, string Label)>();
        if (windows.Count == 0)
            return clusters;

        var ordered = windows.OrderBy(w => w.StartMs).ToList();
        var curStart = ordered[0].StartMs;
        var curEnd = ordered[0].EndMs;
        var names = new List<string> { ordered[0].Name };

        for (var i = 1; i < ordered.Count; i++)
        {
            var w = ordered[i];
            if (w.StartMs <= curEnd + mergeGapMs)
            {
                curEnd = System.Math.Max(curEnd, w.EndMs);
                if (!names.Contains(w.Name, StringComparer.Ordinal))
                    names.Add(w.Name);
            }
            else
            {
                clusters.Add((curStart, curEnd, FormatClusterLabel(names)));
                curStart = w.StartMs;
                curEnd = w.EndMs;
                names = [w.Name];
            }
        }

        clusters.Add((curStart, curEnd, FormatClusterLabel(names)));
        return clusters;
    }

    private static string FormatClusterLabel(List<string> names)
    {
        if (names.Count == 0)
            return "团辅";
        if (names.Count <= 2)
            return string.Join("+", names);
        return $"团辅 ({names.Count}层)";
    }

    /// <summary>
    /// 解析 Cactbot / ACT 时间轴文本（.txt），提取上天/落地窗口、狂暴时长与阶段切分。
    /// </summary>
    public static EncounterTimelineDocument ParseCactbotTimeline(
        string text,
        string? name = null,
        double? durationOverrideSec = null,
        bool addDefaultRaidBuffs = true)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Cactbot 时间轴文本不能为空。", nameof(text));

        var downtimes = new List<DowntimeTimelineItem>();
        double? pendingUntargetableStart = null;
        var pendingUntargetableLabel = "Boss 不可选中";
        var pendingUntargetableKind = "Untargetable";
        double maxSec = 0;
        double? enrageSec = null;

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
                continue;

            if (line.StartsWith('#'))
            {
                _ = PhaseCommentRegex.Match(line);
                continue;
            }

            if (line.StartsWith("hideall", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("alertall", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("define ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var m = CactbotEntryRegex.Match(line);
            if (!m.Success)
                continue;

            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sec))
                continue;

            var label = m.Groups[2].Value.Trim();
            maxSec = System.Math.Max(maxSec, sec);

            if (EnrageRegex.IsMatch(label))
                enrageSec = enrageSec.HasValue ? System.Math.Max(enrageSec.Value, sec) : sec;

            var isUntargetable = UntargetableRegex.IsMatch(label);
            var isTargetable = !isUntargetable && TargetableRegex.IsMatch(label);

            if (isUntargetable)
            {
                if (!pendingUntargetableStart.HasValue)
                {
                    pendingUntargetableStart = sec;
                    var cleanLabel = UntargetableRegex.Replace(label, string.Empty).Trim(' ', '-', ':');
                    pendingUntargetableLabel = string.IsNullOrWhiteSpace(cleanLabel) ? "Boss 不可选中" : cleanLabel;
                    pendingUntargetableKind = CutsceneRegex.IsMatch(label) ? "CutsceneStun" : "Untargetable";
                }
            }
            else if (isTargetable && pendingUntargetableStart.HasValue)
            {
                if (sec > pendingUntargetableStart.Value)
                {
                    downtimes.Add(new DowntimeTimelineItem
                    {
                        StartSec = System.Math.Round(pendingUntargetableStart.Value, 2),
                        EndSec = System.Math.Round(sec, 2),
                        Label = pendingUntargetableLabel,
                        Kind = pendingUntargetableKind,
                        ClearsTargetDebuffs = true,
                    });
                }

                pendingUntargetableStart = null;
            }
        }

        var finalDuration = durationOverrideSec
            ?? enrageSec
            ?? (maxSec > 0 ? maxSec + 10.0 : 480.0);
        finalDuration = System.Math.Max(15.0, finalDuration);

        if (pendingUntargetableStart.HasValue && pendingUntargetableStart.Value < finalDuration)
        {
            downtimes.Add(new DowntimeTimelineItem
            {
                StartSec = System.Math.Round(pendingUntargetableStart.Value, 2),
                EndSec = System.Math.Round(finalDuration, 2),
                Label = pendingUntargetableLabel,
                Kind = pendingUntargetableKind,
                ClearsTargetDebuffs = true,
            });
        }

        var phases = BuildPhasesFromDowntimes(downtimes, finalDuration);

        return new EncounterTimelineDocument
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Cactbot 导入时间轴" : name.Trim(),
            Source = "Cactbot Timeline (.txt)",
            DurationSec = System.Math.Round(finalDuration, 2),
            DelayPeriodicPartyBuffsAcrossDowntime = true,
            PeriodicBuffDelayAfterDowntimeSec = 2.5,
            Downtimes = downtimes,
            Phases = phases,
            PartyBuffs = addDefaultRaidBuffs
                ? KnownRaidBuffCatalog.CreateDefaultTwoMinutePeriodicBuffs().ToList()
                : new List<PartyBuffTimelineItem>(),
        };
    }

    /// <summary>
    /// 从本地脱敏 FFLogs 回放数据集提取时间轴（含实测团辅窗口与可选的长停手推断）。
    /// </summary>
    public static EncounterTimelineDocument FromFflogsReplayDataset(
        FflogsReplayDataset dataset,
        double? inferDowntimeGapSec = null)
    {
        var durSec = System.Math.Max(15.0, dataset.Metadata.DurationMs / 1000.0);
        var downtimes = new List<DowntimeTimelineItem>();

        if (inferDowntimeGapSec.HasValue && inferDowntimeGapSec.Value > 2.0 && dataset.Casts.Count > 1)
        {
            var gapThresholdMs = (long)(inferDowntimeGapSec.Value * 1000.0);
            var orderedCasts = dataset.Casts.OrderBy(c => c.TimeMs).ToList();
            for (var i = 1; i < orderedCasts.Count; i++)
            {
                var prev = orderedCasts[i - 1].TimeMs;
                var cur = orderedCasts[i].TimeMs;
                if (cur - prev >= gapThresholdMs && prev >= 0 && cur <= dataset.Metadata.DurationMs)
                {
                    downtimes.Add(new DowntimeTimelineItem
                    {
                        StartSec = System.Math.Round((prev + 1500) / 1000.0, 2),
                        EndSec = System.Math.Round(cur / 1000.0, 2),
                        Label = $"推断停手 (Cast 间隔 {(cur - prev) / 1000.0:F1}s)",
                        Kind = "Untargetable",
                        ClearsTargetDebuffs = true,
                    });
                }
            }
        }

        var explicitBuffs = new List<ExplicitPartyBuffTimelineItem>();
        foreach (var rb in dataset.RaidBuffWindows)
        {
            if (rb.EndMs <= rb.StartMs)
                continue;

            var hasTemplate = KnownRaidBuffCatalog.TryGet(rb.StatusId, out var tpl);
            explicitBuffs.Add(new ExplicitPartyBuffTimelineItem
            {
                StatusId = rb.StatusId,
                Name = !string.IsNullOrWhiteSpace(rb.Name) ? rb.Name : (hasTemplate ? tpl.Name : $"Buff-{rb.StatusId}"),
                StartSec = System.Math.Round(System.Math.Max(0, rb.StartMs) / 1000.0, 2),
                EndSec = System.Math.Round(System.Math.Min(dataset.Metadata.DurationMs, rb.EndMs) / 1000.0, 2),
                DamageMultiplier = hasTemplate ? tpl.DamageMultiplier : 1.05,
                CritRateBonus = hasTemplate ? tpl.CritRateBonus : 0.0,
                DirectHitRateBonus = hasTemplate ? tpl.DirectHitRateBonus : 0.0,
                IsTargetDebuff = hasTemplate ? tpl.IsTargetDebuff : rb.StatusId is 1221 or 638,
            });
        }

        var phases = BuildPhasesFromDowntimes(downtimes, durSec);
        var encName = !string.IsNullOrWhiteSpace(dataset.Metadata.EncounterName)
            ? $"{dataset.Metadata.EncounterName} ({dataset.Metadata.ReportCode}#f{dataset.Metadata.FightId})"
            : (!string.IsNullOrWhiteSpace(dataset.Metadata.Label) ? dataset.Metadata.Label : "FFLogs 回放时间轴");

        return new EncounterTimelineDocument
        {
            Name = encName,
            Source = $"FFLogs Replay ({dataset.Metadata.ReportCode}#f{dataset.Metadata.FightId})",
            DurationSec = System.Math.Round(durSec, 2),
            DelayPeriodicPartyBuffsAcrossDowntime = false,
            Downtimes = downtimes,
            Phases = phases,
            ExplicitPartyBuffs = explicitBuffs,
        };
    }

    public static List<PhaseTimelineItem> BuildPhasesFromDowntimes(
        IReadOnlyList<DowntimeTimelineItem> downtimes,
        double durationSec)
    {
        var phases = new List<PhaseTimelineItem>();
        if (downtimes.Count == 0)
            return phases;

        var ordered = downtimes.OrderBy(d => d.StartSec).ToList();
        double cursor = 0;
        var phaseIdx = 1;

        foreach (var dt in ordered)
        {
            if (dt.StartSec > cursor + 0.5)
            {
                phases.Add(new PhaseTimelineItem
                {
                    StartSec = System.Math.Round(cursor, 2),
                    EndSec = System.Math.Round(dt.StartSec, 2),
                    Name = $"P{phaseIdx}",
                    DamageWeight = 1.0,
                    ClearsTargetDebuffsOnStart = phaseIdx > 1,
                });
                phaseIdx++;
            }

            cursor = System.Math.Max(cursor, dt.EndSec);
        }

        if (durationSec > cursor + 0.5)
        {
            phases.Add(new PhaseTimelineItem
            {
                StartSec = System.Math.Round(cursor, 2),
                EndSec = System.Math.Round(durationSec, 2),
                Name = $"P{phaseIdx}",
                DamageWeight = 1.0,
                ClearsTargetDebuffsOnStart = phaseIdx > 1,
            });
        }

        return phases;
    }
}
