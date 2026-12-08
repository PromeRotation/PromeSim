using System.Text.Json;
using PromeSim.Core.Data;
using PromeSim.Core.Diagnostics;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Core.Benchmark;

public sealed class SuiteGatePolicy
{
    public double MinCompositeGainPct { get; set; } = 0.0;
    public double MaxSingleScenarioRegressionPct { get; set; } = -0.30;
    public long MaxClipIncreaseMs { get; set; } = 100;
    public bool AllowOvercapIncrease { get; set; } = false;
}

public sealed class SuiteScenarioSpec
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public double Weight { get; set; } = 1.0;
    public int DurationSec { get; set; } = 600;
    public int TargetCount { get; set; } = 1;
    public int? SkillSpeedOverride { get; set; }
    public bool EnablePartyBuffs { get; set; }
    public double PartyBuffFirstSec { get; set; } = 5.0;
    public double PartyBuffPeriodSec { get; set; } = 120.0;
    public double PartyBuffDurationSec { get; set; } = 20.0;
    public List<SuiteDowntimeSpec> Downtimes { get; set; } = new();

    public EncounterProfile ToEncounter()
    {
        var durMs = System.Math.Clamp(DurationSec, 30, 1200) * 1000L;
        var dts = Downtimes
            .Where(d => d.EndSec > d.StartSec && d.StartSec >= 0)
            .Select(d => new DowntimeWindow((long)(d.StartSec * 1000), System.Math.Min(durMs, (long)(d.EndSec * 1000)), d.Label))
            .ToList();

        var buffs = new List<PartyBuffSpec>();
        if (EnablePartyBuffs)
        {
            var firstMs = System.Math.Max(0, (long)(PartyBuffFirstSec * 1000));
            var periodMs = System.Math.Max(30_000, (long)(PartyBuffPeriodSec * 1000));
            var bDurMs = System.Math.Max(5_000, (long)(PartyBuffDurationSec * 1000));
            buffs.Add(new PartyBuffSpec(1878, "占卜", firstMs, periodMs, bDurMs, DamageMultiplier: 1.06));
            buffs.Add(new PartyBuffSpec(1185, "义结金兰", firstMs, periodMs, bDurMs, DamageMultiplier: 1.05));
            buffs.Add(new PartyBuffSpec(786, "战斗连祷", firstMs, periodMs, bDurMs, CritRateBonus: 0.10));
            buffs.Add(new PartyBuffSpec(141, "战斗之声", firstMs, periodMs, bDurMs, DirectHitRateBonus: 0.20));
            buffs.Add(new PartyBuffSpec(1221, "连环计", firstMs + 500, periodMs, bDurMs, CritRateBonus: 0.10));
        }

        return new EncounterProfile
        {
            Name = Name,
            DurationMs = durMs,
            PrePullCountdownMs = 5_000,
            Downtimes = dts,
            TargetCounts = [new(0, System.Math.Max(1, TargetCount))],
            PartyBuffs = buffs,
        };
    }
}

public sealed class SuiteDowntimeSpec
{
    public double StartSec { get; set; }
    public double EndSec { get; set; }
    public string Label { get; set; } = "Boss 不可选中";
}

public sealed class BenchmarkSuiteSpec
{
    public string SuiteId { get; set; } = "war_default";
    public string Name { get; set; } = "WAR 默认核心套件";
    public string JobAbbreviation { get; set; } = "WAR";
    public SuiteGatePolicy GatePolicy { get; set; } = new();
    public List<SuiteScenarioSpec> Scenarios { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static BenchmarkSuiteSpec LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<BenchmarkSuiteSpec>(json, JsonOptions)
            ?? throw new InvalidOperationException($"基准套件加载失败：{path}");
    }
}

public sealed record ScenarioScoreRecord(
    string ScenarioId,
    string ScenarioName,
    double Weight,
    int SkillSpeed,
    int GcdMs,
    long DurationMs,
    double EffectivePotencyPerSecond,
    double TotalEffectivePotency,
    double TotalRawPotency,
    double RaidBuffSharePct,
    double GcdUptimePct,
    long TotalClipMs,
    int GaugeOvercapTotal,
    int GcdCount,
    int OgcdCount,
    IReadOnlyList<RotationDiagnostic> Diagnostics);

public sealed record ScenarioDeltaRecord(
    string ScenarioId,
    string ScenarioName,
    double BaselineEpPerSec,
    double CandidateEpPerSec,
    double DeltaEpPerSec,
    double DeltaPct,
    long DeltaClipMs,
    int DeltaOvercap,
    bool Passed);

public sealed record GateVerdict(
    string BaselineId,
    string BaselineName,
    bool Passed,
    double BaselineCompositeEpPerSec,
    double CandidateCompositeEpPerSec,
    double CompositeDeltaPct,
    IReadOnlyList<string> FailureReasons,
    IReadOnlyList<ScenarioDeltaRecord> ScenarioDeltas);

public sealed record SuiteRunResult(
    string SuiteId,
    string SuiteName,
    double CompositeEpPerSecond,
    double ElapsedMs,
    IReadOnlyList<ScenarioScoreRecord> Scenarios,
    IReadOnlyList<RotationDiagnostic> TopDiagnostics,
    GateVerdict? Gate);

/// <summary>
/// 多场景套件执行器与硬门禁评估器：防止针对单一木桩过拟合。
/// </summary>
public static class BenchmarkSuiteRunner
{
    public static SuiteRunResult RunSuite(
        BenchmarkSuiteSpec suite,
        PlayerStats baseStats,
        JobRulePack rules,
        GameDataSnapshot? snapshot,
        Func<IJobModule> jobModuleFactory,
        Func<SuiteScenarioSpec, IJobModule, IRotationDriver> driverFactory,
        string? baselineId = null,
        string? baselineName = null,
        IReadOnlyList<ScenarioScoreRecord>? baselineScenarios = null,
        double? baselineComposite = null,
        IReadOnlyDictionary<string, string>? diagnosticSourceHints = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var engine = new SimulationEngine();
        var results = new List<ScenarioScoreRecord>(suite.Scenarios.Count);

        foreach (var sc in suite.Scenarios)
        {
            var stats = sc.SkillSpeedOverride.HasValue
                ? baseStats.WithSkillSpeed(sc.SkillSpeedOverride.Value)
                : baseStats;
            var encounter = sc.ToEncounter();
            var module = jobModuleFactory();
            var driver = driverFactory(sc, module);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var report = engine.Run(world, module, driver, recordTimeline: true);
            var diags = RotationLossAnalyzer.Analyze(report, encounter, rules, diagnosticSourceHints);

            results.Add(new ScenarioScoreRecord(
                sc.Id,
                sc.Name,
                sc.Weight,
                stats.SkillSpeed,
                report.GcdMs,
                report.DurationMs,
                System.Math.Round(report.EffectivePotencyPerSecond, 2),
                System.Math.Round(report.TotalEffectivePotency, 1),
                System.Math.Round(report.TotalRawPotency, 0),
                System.Math.Round(report.RaidBuffEffectivePotencyShare, 1),
                System.Math.Round(report.GcdUptimePercent, 2),
                report.TotalClipMs,
                report.GaugeOvercapTotal,
                report.GcdCount,
                report.OgcdCount,
                diags));
        }

        var totalWeight = System.Math.Max(0.0001, results.Sum(r => r.Weight));
        var composite = System.Math.Round(results.Sum(r => r.EffectivePotencyPerSecond * r.Weight) / totalWeight, 2);

        // 汇总跨场景最突出的扣分项
        var topDiags = results
            .SelectMany(r => r.Diagnostics.Select(d => d with { Summary = $"[{r.ScenarioId}] {d.Summary}" }))
            .OrderByDescending(d => d.EstimatedLossPotency)
            .Take(10)
            .ToList();

        GateVerdict? gate = null;
        if (baselineScenarios is { Count: > 0 } && baselineComposite.HasValue)
        {
            gate = EvaluateGate(
                suite.GatePolicy,
                baselineId ?? "baseline",
                baselineName ?? "Baseline",
                baselineComposite.Value,
                composite,
                baselineScenarios,
                results);
        }

        sw.Stop();
        return new SuiteRunResult(
            suite.SuiteId,
            suite.Name,
            composite,
            System.Math.Round(sw.Elapsed.TotalMilliseconds, 1),
            results,
            topDiags,
            gate);
    }

    public static GateVerdict EvaluateGate(
        SuiteGatePolicy policy,
        string baselineId,
        string baselineName,
        double baselineComposite,
        double candidateComposite,
        IReadOnlyList<ScenarioScoreRecord> baselineScenarios,
        IReadOnlyList<ScenarioScoreRecord> candidateScenarios)
    {
        var baseMap = baselineScenarios.ToDictionary(s => s.ScenarioId, StringComparer.OrdinalIgnoreCase);
        var deltas = new List<ScenarioDeltaRecord>();
        var failures = new List<string>();

        var compositeDeltaPct = baselineComposite > 0
            ? (candidateComposite - baselineComposite) / baselineComposite * 100.0
            : 0.0;

        if (compositeDeltaPct < policy.MinCompositeGainPct - 1e-6)
        {
            failures.Add($"加权总分未达标：{compositeDeltaPct:+0.00;-0.00}% < 要求 {policy.MinCompositeGainPct:+0.00;-0.00}%");
        }

        foreach (var cand in candidateScenarios)
        {
            if (!baseMap.TryGetValue(cand.ScenarioId, out var b))
                continue;

            var dEps = cand.EffectivePotencyPerSecond - b.EffectivePotencyPerSecond;
            var dPct = b.EffectivePotencyPerSecond > 0 ? dEps / b.EffectivePotencyPerSecond * 100.0 : 0.0;
            var dClip = cand.TotalClipMs - b.TotalClipMs;
            var dOvercap = cand.GaugeOvercapTotal - b.GaugeOvercapTotal;
            var scOk = true;

            if (dPct < policy.MaxSingleScenarioRegressionPct - 1e-6)
            {
                scOk = false;
                failures.Add($"场景 [{cand.ScenarioId}] 退化 {dPct:F2}% 超过门禁上限 {policy.MaxSingleScenarioRegressionPct:F2}%");
            }
            if (dClip > policy.MaxClipIncreaseMs)
            {
                scOk = false;
                failures.Add($"场景 [{cand.ScenarioId}] 卡 GCD 增加 +{dClip}ms（上限 +{policy.MaxClipIncreaseMs}ms）");
            }
            if (!policy.AllowOvercapIncrease && dOvercap > 0)
            {
                scOk = false;
                failures.Add($"场景 [{cand.ScenarioId}] 量谱溢出增加 +{dOvercap}");
            }

            deltas.Add(new ScenarioDeltaRecord(
                cand.ScenarioId,
                cand.ScenarioName,
                b.EffectivePotencyPerSecond,
                cand.EffectivePotencyPerSecond,
                System.Math.Round(dEps, 2),
                System.Math.Round(dPct, 2),
                dClip,
                dOvercap,
                scOk));
        }

        return new GateVerdict(
            baselineId,
            baselineName,
            failures.Count == 0,
            baselineComposite,
            candidateComposite,
            System.Math.Round(compositeDeltaPct, 2),
            failures,
            deltas);
    }
}
