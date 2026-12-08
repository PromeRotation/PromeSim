using PromeSim.Core.Benchmark;
using PromeSim.Core.Diagnostics;
using PromeSim.Core.Engine;
using PromeSim.Core.Experiments;
using PromeSim.Core.Mitigation;
using PromeSim.Core.Plugins;

namespace PromeSim.Web;

public sealed class StatsDto
{
    public int Level { get; set; } = 100;
    public int SkillSpeed { get; set; } = 420;
    public int CriticalHit { get; set; } = 2850;
    public int DirectHit { get; set; } = 1350;
    public int Determination { get; set; } = 2100;
    public int Tenacity { get; set; } = 750;
    public int NetworkLockTaxMs { get; set; } = 50;
    public bool IncludeAutoAttacks { get; set; } = true;
}

public sealed class DowntimeDto
{
    public double StartSec { get; set; }
    public double EndSec { get; set; }
    public string Label { get; set; } = "Boss 上天";
}

public sealed class EncounterDto
{
    public string Preset { get; set; } = "raid_3gcd";
    public int DurationSec { get; set; } = 600;
    public int TargetCount { get; set; } = 1;
    public bool EnablePartyBuffs { get; set; } = true;
    public double PartyBuffFirstSec { get; set; } = 7.5;
    public double PartyBuffPeriodSec { get; set; } = 120.0;
    public double PartyBuffDurationSec { get; set; } = 20.0;
    public string? TimelineId { get; set; }
    public EncounterTimelineDocument? CustomTimeline { get; set; }
    public bool DelayPeriodicPartyBuffsAcrossDowntime { get; set; } = false;
    public List<DowntimeDto>? CustomDowntimes { get; set; }
}

public sealed class TimelineImportRequest
{
    public string Format { get; set; } = "cactbot"; // "cactbot" | "json" | "fflogs" | "fflogs_replay"
    public string? Content { get; set; }
    public string? ReportCode { get; set; }
    public int? FightId { get; set; }
    public int? ActorId { get; set; }
    public string? ApiKey { get; set; }
    public string? Name { get; set; }
    public double? DurationOverrideSec { get; set; }
    public double? InferDowntimeGapSec { get; set; }
    public string? SaveAsId { get; set; }
}

public sealed record TimelineListItemDto(
    string Id,
    string Name,
    string Source,
    double DurationSec,
    double UptimePct,
    int DowntimeCount,
    int PhaseCount,
    int RaidBuffWindowCount,
    int Level,
    string DutyKey,
    string DutyName,
    string Category,
    int MaxTargetCount);

public sealed record TimelineImportResponse(
    string SavedId,
    EncounterTimelineDocument Document,
    EncounterTimelineSummary Summary);

public sealed class TimelineSaveRequest
{
    public EncounterTimelineDocument Document { get; set; } = new();
    public string? SaveAsId { get; set; }
}

public sealed class BatchSimulateRequest
{
    public string Job { get; set; } = "WAR";
    public string? AdapterId { get; set; }
    public StatsDto Stats { get; set; } = new();
    public WarAcrConfigDto Acr { get; set; } = new();
    public List<string> TimelineIds { get; set; } = new();
    public bool AutoSyncLevel { get; set; } = true;
}

public sealed record BatchSimulateRowDto(
    string TimelineId,
    string Name,
    string DutyKey,
    int Level,
    double DurationSec,
    double UptimePct,
    int DowntimeCount,
    double EffectivePotencyPerSecond,
    double TotalEffectivePotency,
    double RaidBuffSharePct,
    double GcdUptimePct,
    long TotalClipMs,
    int GaugeOvercapTotal,
    int DiagnosticCount);

public sealed record BatchSimulateResponse(
    string Job,
    double ElapsedMs,
    IReadOnlyList<BatchSimulateRowDto> Rows);

public sealed class WarAcrConfigDto
{
    public string Opener { get; set; } = "lv100";
    public bool EnablePotion { get; set; } = true;
    public bool PrePullPotion { get; set; } = false;
    public bool PrePullOnslaught { get; set; } = false;
    public bool ReserveOnslaught { get; set; } = true;
    public int OnslaughtReservedCharges { get; set; } = 1;
    public float BurstGcdWindow { get; set; } = 1.25f;
    public int PotionLeadTimeMs { get; set; } = 2500;
    public float SurgingRefreshLeft { get; set; } = 15.0f;
    public bool DumpBurstQt { get; set; } = false;

    // PLD 专属参数
    public bool Align60Qt { get; set; } = true;
    public bool PrePullHolySpirit { get; set; } = false;
    public bool PrePullIntervene { get; set; } = false;
    public int InterveneReservedCharges { get; set; } = 1;
    public bool SaveResourcesQt { get; set; } = false;

    // DRK 专属参数
    public bool PrePullPlunge { get; set; } = false;
    public int HighEndMpReserve { get; set; } = 9600;
    public int MpOvercapThreshold { get; set; } = 7600;
    public float DarksideRefreshThreshold { get; set; } = 15.0f;
    public float ShadowbringerDelayAfterLivingShadowSeconds { get; set; } = 4.5f;
}

public sealed class SequenceStepDto
{
    public uint ActionId { get; set; }
    public bool IsItem { get; set; }
    public bool IsGcd { get; set; } = true;
}

public sealed class SimulateRequest
{
    public string Job { get; set; } = "WAR";
    public string Mode { get; set; } = "acr"; // "acr" | "sequence"
    public string? AdapterId { get; set; }
    public string? Label { get; set; }
    public StatsDto Stats { get; set; } = new();
    public EncounterDto Encounter { get; set; } = new();
    public WarAcrConfigDto Acr { get; set; } = new();
    public List<SequenceStepDto>? Sequence { get; set; }
}

public sealed class SweepRequest
{
    public string Job { get; set; } = "WAR";
    public string? AdapterId { get; set; }
    public StatsDto Stats { get; set; } = new();
    public EncounterDto Encounter { get; set; } = new();
    public List<int>? SkillSpeedTiers { get; set; }
    public bool EnablePotion { get; set; } = true;
}

public sealed class OptimizeRequest
{
    public string Job { get; set; } = "WAR";
    public string? AdapterId { get; set; }
    public StatsDto Stats { get; set; } = new();
    public EncounterDto Encounter { get; set; } = new();
    public int BeamWidth { get; set; } = 48;
    public bool EnablePotion { get; set; } = false;
}

public sealed class ExtractRequest
{
    public string? SqpackPath { get; set; }
}

public sealed record TimeWindowDto(long StartMs, long EndMs, string Label);

public sealed record ActionPaletteItem(
    uint Id,
    string Name,
    bool IsGcd,
    bool IsItem,
    bool IsAoe,
    int BaseRecastMs,
    int MaxCharges,
    bool GuaranteedCritDh,
    int BasePotencyLv100,
    string Category);

public sealed record MetaResponse(
    string GameBuildVersion,
    string Language,
    string DefaultSqpackPath,
    int LoadedActionCount,
    IReadOnlyList<ActionPaletteItem> WarPalette,
    StatsDto DefaultStats,
    EncounterDto DefaultEncounter,
    WarAcrConfigDto DefaultAcr,
    IReadOnlyList<AcrAdapterDescriptor> Adapters,
    string ActiveAdapterId);

public sealed record AdapterReloadResponse(
    int LoadedExternalCount,
    int UnloadedContexts,
    string ActiveAdapterId,
    IReadOnlyList<AcrAdapterDescriptor> Adapters,
    IReadOnlyList<string> Warnings);

public sealed record StatPreviewResponse(
    int GcdMs,
    double CritChancePct,
    double CritMultiplier,
    double DirectHitChancePct,
    double DeterminationMultiplier,
    double TenacityMultiplier);

public sealed record SimulateResponse(
    SimReport Report,
    IReadOnlyList<TimeWindowDto> RaidBuffWindows,
    IReadOnlyList<TimeWindowDto> DowntimeWindows,
    IReadOnlyList<SequenceStepDto> ExtractedSequence,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<RotationDiagnostic> Diagnostics,
    double ElapsedMs,
    IReadOnlyList<TimeWindowDto>? PhaseWindows = null);

public sealed class SuiteRunRequest
{
    public string Job { get; set; } = "WAR";
    public string? AdapterId { get; set; }
    public string SuiteId { get; set; } = "war_default";
    public StatsDto Stats { get; set; } = new();
    public string StatsSource { get; set; } = "Default";
    public WarAcrConfigDto Acr { get; set; } = new();
    public bool SaveAsExperiment { get; set; } = false;
    public string? ExperimentName { get; set; }
    public string Author { get; set; } = "Human";
    public string? AuthorNote { get; set; }
}

public sealed class ReviewDecisionRequest
{
    public string? Note { get; set; }
}

public sealed record SuiteRunApiResponse(
    SuiteRunResult SuiteResult,
    ExperimentRecord? SavedExperiment);

public sealed record SweepRowDto(
    int Rank,
    string Job,
    string Label,
    int SkillSpeed,
    int GcdMs,
    string Opener,
    bool ReserveOnslaught,
    int OnslaughtReservedCharges,
    int InterveneReservedCharges,
    float ShadowbringerDelaySec,
    double EffectivePotencyPerSecond,
    double TotalEffectivePotency,
    double RaidBuffSharePct,
    double GcdUptimePct,
    long TotalClipMs,
    int GaugeOvercapTotal);

public sealed record SweepResponse(
    string EncounterName,
    int Count,
    double ElapsedMs,
    IReadOnlyList<SweepRowDto> Rows);

public sealed record OptimizeResponse(
    SimulateResponse Optimal,
    SimulateResponse AcrBaseline,
    int EvaluatedStates,
    double SearchElapsedMs,
    double AcrVsOptimalPct);

public sealed record DamageTimelineSummaryDto(
    string Id,
    string Name,
    int Level,
    string DutyKey,
    string DutyName,
    double DurationSec,
    int EventCount,
    IReadOnlyList<string> PartyJobs,
    string Source);

public sealed record LockedCastDto(string SkillKey, string MemberLabel, double CastSec);

public sealed record TankbusterOverrideDto(int ClusterId, string Strategy);

public sealed record MitigationSolveRequest(
    string DamageTimelineId,
    string? EncounterTimelineId = null,
    List<string>? PartyJobs = null,
    int? SquishyMaxHp = null,
    int? TankMaxHp = null,
    double SafetyMarginPct = 0.15,
    bool IncludeRaidwides = true,
    bool IncludeTankbusters = true,
    bool EnableEarlyCastLookahead = true,
    List<LockedCastDto>? LockedCasts = null,
    List<TankbusterOverrideDto>? TankbusterOverrides = null);

public sealed record MitigationDowntimeDto(double StartSec, double EndSec, string Label, string Kind);

public sealed record MitigationPhaseDto(double StartSec, double EndSec, string Name);

public sealed record MitigationSolveResponse(
    MitigationPlanResult Plan,
    IReadOnlyList<MitigationDowntimeDto> Downtimes,
    IReadOnlyList<MitigationPhaseDto> Phases);

public sealed record FflogsDamageExtractRequest(
    string UrlOrCode,
    int? FightId = null,
    string? ApiKey = null,
    string? CustomId = null);
