using System.Text.Json;

namespace PromeSim.Core.Replay;

public sealed class FflogsReplayDataset
{
    public string SchemaVersion { get; set; } = "1.0";
    public string Source { get; set; } = string.Empty;
    public FflogsReplayMetadata Metadata { get; set; } = new();
    public FflogsMeasuredStats? MeasuredStats { get; set; }
    public List<FflogsRaidBuffWindow> RaidBuffWindows { get; set; } = new();
    public List<FflogsCastRecord> Casts { get; set; } = new();
    public List<FflogsBuffEventRecord> KeyBuffEvents { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static FflogsReplayDataset LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<FflogsReplayDataset>(json, JsonOptions)
            ?? throw new InvalidOperationException($"FFLogs 回放数据加载失败：{path}");
    }
}

public sealed class FflogsReplayMetadata
{
    public string Label { get; set; } = string.Empty;
    public string ReportCode { get; set; } = string.Empty;
    public int FightId { get; set; }
    public int SourceActorId { get; set; }
    public int BossId { get; set; }
    public string EncounterName { get; set; } = string.Empty;
    public string ZoneName { get; set; } = string.Empty;
    public int Difficulty { get; set; }
    public bool Kill { get; set; }
    public long DurationMs { get; set; }
    public long CombatTimeMs { get; set; }
    public string Job { get; set; } = string.Empty;
    public byte JobId { get; set; }
    public int Level { get; set; } = 100;
    public double MeasuredMedianGcdMs { get; set; } = 2500;
    public double MeasuredMinGcdMs { get; set; } = 2450;
    public double MeasuredMedianAutoAttackIntervalMs { get; set; }
    public List<string> PartyJobs { get; set; } = new();
}

public sealed class FflogsMeasuredStats
{
    public Dictionary<string, FflogsDelayStat>? ApplicationDelaysMs { get; set; }
    public Dictionary<string, FflogsLockStat>? AnimationLockLowerBoundsMs { get; set; }
}

public sealed class FflogsDelayStat
{
    public uint ActionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SampleCount { get; set; }
    public double MinMs { get; set; }
    public double P10Ms { get; set; }
    public double MedianMs { get; set; }
    public double P90Ms { get; set; }
    public double MaxMs { get; set; }
}

public sealed class FflogsLockStat
{
    public uint ActionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SampleCount { get; set; }
    public double MinMs { get; set; }
    public double P10Ms { get; set; }
    public double MedianMs { get; set; }
}

public sealed class FflogsRaidBuffWindow
{
    public uint StatusId { get; set; }
    public string Name { get; set; } = string.Empty;
    public long StartMs { get; set; }
    public long EndMs { get; set; }
}

public sealed class FflogsCastRecord
{
    public long TimeMs { get; set; }
    public uint ActionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsGcd { get; set; }
    public bool IsItem { get; set; }
    public long? PacketId { get; set; }
    public int? ApplicationDelayMs { get; set; }
    public int? HitType { get; set; }
    public bool? DirectHit { get; set; }
    public double? CalculatedAmount { get; set; }
    public double? CalculatedMultiplier { get; set; }
}

public sealed class FflogsBuffEventRecord
{
    public long TimeMs { get; set; }
    public string EventType { get; set; } = string.Empty;
    public uint StatusId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsSelfBuff { get; set; }
    public int? Stacks { get; set; }
    public long? DurationMs { get; set; }
    public long? PacketId { get; set; }
}

public sealed class FflogsReplayOptions
{
    /// <summary>冷却/连击边界抖动容差（FFXIV 服务端帧量化与长战累计漂移实测通常 <= 150ms）。</summary>
    public int CooldownToleranceMs { get; set; } = 150;
    /// <summary>延迟生效 Buff（如爆发药 49）的生效时间抖动容差。</summary>
    public int BuffApplyToleranceMs { get; set; } = 60;
    /// <summary>Buff 自然到期 removebuff 与理论到期时间的服务端 Tick 容差。</summary>
    public int BuffExpiryToleranceMs { get; set; } = 250;
    /// <summary>可选限定仅核验特定自身 StatusId；为空时核验日志中所有 isSelfBuff=true 事件。</summary>
    public HashSet<uint>? TrackStatusIds { get; set; }
    /// <summary>可选指定初始主量谱（默认 0）。</summary>
    public int InitialGauge { get; set; }
}

public sealed record ReplayCastViolation(
    long TimeMs,
    uint ActionId,
    string Name,
    string Reason,
    int GaugeBefore);

public sealed record ReplayBuffMismatch(
    long TimeMs,
    string EventType,
    uint StatusId,
    string Name,
    string Expected,
    string Actual);

public sealed record StatusAlignmentSummary(
    uint StatusId,
    string Name,
    int TotalEvents,
    int MatchedEvents,
    double AccuracyPct,
    double? MaxDurationDeltaMs);

public sealed record FflogsReplayReport(
    string Label,
    string ReportCode,
    int FightId,
    string EncounterName,
    string Job,
    int Level,
    long DurationMs,
    double MeasuredMedianGcdMs,
    int TotalCasts,
    int LegalCasts,
    int IllegalCasts,
    double CastLegalityRatePct,
    int TotalBuffChecks,
    int MatchedBuffChecks,
    double BuffAlignmentRatePct,
    int UncomboedGcdCount,
    int GaugeOvercapTotal,
    int MaxGaugeReached,
    double EffectivePotencyPerSecond,
    IReadOnlyList<StatusAlignmentSummary> PerStatusAlignment,
    IReadOnlyList<ReplayCastViolation> CastViolations,
    IReadOnlyList<ReplayBuffMismatch> BuffMismatches);
