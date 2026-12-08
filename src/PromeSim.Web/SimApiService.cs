using System.Diagnostics;
using System.Globalization;
using PromeSim.Adapters.Sample;
using PromeSim.Core.Benchmark;
using PromeSim.Core.Data;
using PromeSim.Core.Diagnostics;
using PromeSim.Core.Drivers;
using PromeSim.Core.Engine;
using PromeSim.Core.Experiments;
using PromeSim.Core.Math;
using PromeSim.Core.Mitigation;
using PromeSim.Core.Optimization;
using PromeSim.Core.Plugins;
using PromeSim.Core.Replay;
using PromeSim.Data;
using PromeSim.HostShim;
using PromeSim.Jobs;

namespace PromeSim.Web;

public sealed class SimApiService
{
    private readonly object _staticSyncLock = new();
    private readonly string _repoRoot;
    private readonly string _jobsDataDir;
    private readonly string _suitesDir;
    private readonly string _encountersDir;
    private readonly string _damageDir;
    private readonly string _mitigationSkillsPath;
    private readonly string _snapshotPath;
    private readonly string _defaultSqpackPath;
    private readonly ExperimentStore _experimentStore;

    private volatile GameDataSnapshot? _snapshot;
    private readonly JobRegistry _registry = JobRegistry.CreateDefault();
    private readonly AcrPluginRegistry _plugins = new();
    private readonly Dictionary<string, JobRulePack> _rulesByJob = new(StringComparer.OrdinalIgnoreCase);

    public SimApiService()
    {
        _ = SimHostScope.Current;
        _repoRoot = ResolveRepoRoot();
        _jobsDataDir = Path.Combine(_repoRoot, "data", "jobs");
        _suitesDir = Path.Combine(_repoRoot, "data", "suites");
        _encountersDir = Path.Combine(_repoRoot, "data", "encounters");
        _damageDir = Path.Combine(_repoRoot, "data", "damage");
        _mitigationSkillsPath = Path.Combine(_repoRoot, "data", "mitigation_skills.json");
        _snapshotPath = Path.Combine(_repoRoot, "data", "snapshots", "latest.json");
        _defaultSqpackPath = Environment.GetEnvironmentVariable("PROMESIM_SQPACK_PATH") ?? string.Empty;
        _experimentStore = new ExperimentStore(Path.Combine(_repoRoot, "data", "experiments"));
        _plugins.RegisterBuiltIn(new SampleAcrAdapterPlugin());
        _plugins.DiscoverDefaultLocations(_repoRoot);
        LoadAllJobRules();
        if (File.Exists(_snapshotPath))
        {
            _snapshot = LuminaSnapshotExtractor.LoadSnapshot(_snapshotPath);
        }
    }

    public IReadOnlyList<AcrAdapterDescriptor> ListAdapters() => _plugins.ListAdapters();

    public AdapterReloadResponse ReloadAdapters(string? job = null, string? preferredAdapterId = null)
    {
        var key = NormalizeJob(job);
        AcrPluginReloadResult reload;
        string activeId;
        lock (_staticSyncLock)
        {
            reload = _plugins.ReloadExternalPlugins(_repoRoot);
            activeId = ResolveActiveAdapterIdSafe(key, preferredAdapterId);
        }

        return new AdapterReloadResponse(
            reload.LoadedExternalCount,
            reload.UnloadedContexts,
            activeId,
            reload.Adapters,
            reload.Warnings);
    }

    private string ResolveActiveAdapterIdSafe(string jobKey, string? preferredAdapterId)
    {
        if (!string.IsNullOrWhiteSpace(preferredAdapterId))
        {
            try
            {
                return _plugins.Resolve(jobKey, preferredAdapterId).AdapterId;
            }
            catch
            {
                // 若原选插件已被移除或不再支持该职业，自动回退默认优先级
            }
        }
        return _plugins.Resolve(jobKey).AdapterId;
    }

    private void LoadAllJobRules()
    {
        foreach (var j in _registry.RegisteredJobs)
        {
            var path = Path.Combine(_jobsDataDir, $"{j.ToLowerInvariant()}.json");
            if (File.Exists(path))
                _rulesByJob[j] = JobRegistry.LoadRulePack(_jobsDataDir, j);
        }
    }

    private JobRulePack GetRules(string? job)
    {
        var key = NormalizeJob(job);
        return _rulesByJob.TryGetValue(key, out var r) ? r : _rulesByJob["WAR"];
    }

    private string NormalizeJob(string? job)
    {
        var k = (job ?? "WAR").Trim().ToUpperInvariant();
        return _registry.IsRegistered(k) ? k : "WAR";
    }

    private (IAcrAdapterPlugin Plugin, IRotationDriver Driver) CreateAcrDriver(
        string jobKey,
        IJobModule module,
        WarAcrConfigDto dto,
        string? customLabel,
        int sks,
        string? adapterId = null)
    {
        var plugin = _plugins.Resolve(jobKey, adapterId);
        var options = ToDriverOptions(plugin, jobKey, dto, customLabel, sks);
        return (plugin, plugin.CreateDriver(jobKey, module, options));
    }

    private static AcrDriverOptions ToDriverOptions(
        IAcrAdapterPlugin plugin,
        string jobKey,
        WarAcrConfigDto dto,
        string? customLabel,
        int sks)
    {
        var opener = string.IsNullOrWhiteSpace(dto.Opener) ? plugin.GetDefaultOpener(jobKey) : dto.Opener;
        var label = string.IsNullOrWhiteSpace(customLabel)
            ? $"{plugin.DisplayName}-{jobKey} (SkS={sks}, {opener}, {(dto.EnablePotion ? "有药" : "无药")})"
            : customLabel!;

        var prePullGap = jobKey switch
        {
            "PLD" => dto.PrePullIntervene,
            "DRK" => dto.PrePullPlunge,
            _ => dto.PrePullOnslaught,
        };
        var reservedGap = jobKey switch
        {
            "PLD" => System.Math.Clamp(dto.InterveneReservedCharges, 0, 2),
            _ => System.Math.Clamp(dto.OnslaughtReservedCharges, 0, 3),
        };
        var refreshSec = jobKey == "DRK"
            ? System.Math.Clamp(dto.DarksideRefreshThreshold, 3f, 30f)
            : System.Math.Clamp(dto.SurgingRefreshLeft, 2f, 30f);

        var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["align60Qt"] = dto.Align60Qt.ToString(),
            ["prePullHolySpirit"] = dto.PrePullHolySpirit.ToString(),
            ["interveneReservedCharges"] = System.Math.Clamp(dto.InterveneReservedCharges, 0, 2).ToString(CultureInfo.InvariantCulture),
            ["highEndMpReserve"] = System.Math.Clamp(dto.HighEndMpReserve, 3000, 10000).ToString(CultureInfo.InvariantCulture),
            ["mpOvercapThreshold"] = System.Math.Clamp(dto.MpOvercapThreshold, 3000, 10000).ToString(CultureInfo.InvariantCulture),
            ["darksideRefreshThreshold"] = System.Math.Clamp(dto.DarksideRefreshThreshold, 3f, 30f).ToString(CultureInfo.InvariantCulture),
            ["shadowbringerDelaySec"] = System.Math.Clamp(dto.ShadowbringerDelayAfterLivingShadowSeconds, 0f, 15f).ToString(CultureInfo.InvariantCulture),
        };

        return new AcrDriverOptions
        {
            Label = label,
            Opener = opener,
            EnablePotion = dto.EnablePotion,
            PrePullPotion = dto.PrePullPotion,
            PrePullGapCloser = prePullGap,
            PotionLeadTimeMs = System.Math.Clamp(dto.PotionLeadTimeMs, 0, 10_000),
            ReserveGapCloser = dto.ReserveOnslaught,
            ReservedGapCloserCharges = reservedGap,
            BurstGcdWindow = System.Math.Clamp(dto.BurstGcdWindow, 0.5f, 2.5f),
            BuffRefreshLeftSec = refreshSec,
            DumpBurstQt = dto.DumpBurstQt,
            SaveResourcesQt = dto.SaveResourcesQt,
            Extra = extra,
        };
    }

    public MetaResponse GetMeta(string? job = null, string? adapterId = null)
    {
        var snap = _snapshot;
        var key = NormalizeJob(job);
        var rules = GetRules(key);
        var palette = BuildJobPalette(key, rules);
        var defaultAcr = key switch
        {
            "PLD" => new WarAcrConfigDto
            {
                Opener = "default",
                PotionLeadTimeMs = 6000,
                Align60Qt = true,
                InterveneReservedCharges = 1,
                PrePullHolySpirit = false,
                PrePullIntervene = false,
            },
            "DRK" => new WarAcrConfigDto
            {
                Opener = "lv100",
                PotionLeadTimeMs = 6000,
                HighEndMpReserve = 9600,
                MpOvercapThreshold = 7600,
                DarksideRefreshThreshold = 15.0f,
                ShadowbringerDelayAfterLivingShadowSeconds = 4.5f,
                PrePullPlunge = false,
            },
            _ => new WarAcrConfigDto
            {
                Opener = "lv100",
                PotionLeadTimeMs = 2500,
                ReserveOnslaught = true,
                OnslaughtReservedCharges = 1,
                SurgingRefreshLeft = 15.0f,
                BurstGcdWindow = 1.25f,
            },
        };
        var activeId = ResolveActiveAdapterIdSafe(key, adapterId);
        return new MetaResponse(
            snap?.GameBuildVersion ?? rules.GameBuildVersion,
            snap?.Language ?? "ChineseSimplified",
            _defaultSqpackPath,
            snap?.Actions.Count ?? rules.Actions.Count,
            palette,
            new StatsDto(),
            new EncounterDto(),
            defaultAcr,
            _plugins.ListAdapters(),
            activeId);
    }

    public StatPreviewResponse ComputeStatPreview(StatsDto dto)
    {
        var snap = _snapshot;
        var lv = System.Math.Clamp(dto.Level, 1, 100);
        return new StatPreviewResponse(
            FfxivDamageMath.ComputeGcdMs(2500, dto.SkillSpeed, lv, 0.0, snap),
            System.Math.Round(FfxivDamageMath.ComputeCritChance(dto.CriticalHit, lv, snap) * 100.0, 2),
            System.Math.Round(FfxivDamageMath.ComputeCritMultiplier(dto.CriticalHit, lv, snap), 3),
            System.Math.Round(FfxivDamageMath.ComputeDirectHitChance(dto.DirectHit, lv, snap) * 100.0, 2),
            System.Math.Round(FfxivDamageMath.ComputeDeterminationMultiplier(dto.Determination, lv, snap), 3),
            System.Math.Round(FfxivDamageMath.ComputeTenacityMultiplier(dto.Tenacity, lv, snap), 3));
    }

    public SimulateResponse Simulate(SimulateRequest req)
    {
        var sw = Stopwatch.StartNew();
        var jobKey = NormalizeJob(req.Job);
        var rules = GetRules(jobKey);
        var stats = ToPlayerStats(req.Stats, rules.JobId);
        var encounter = ToEncounter(req.Encounter);
        var snap = _snapshot;
        var warnings = new List<string>();

        IReadOnlyDictionary<string, string>? diagnosticSourceHints = null;
        SimReport report;
        if (string.Equals(req.Mode, "sequence", StringComparison.OrdinalIgnoreCase))
        {
            var steps = (req.Sequence ?? new List<SequenceStepDto>())
                .Select(s => NormalizeStep(s, rules))
                .ToList();

            var label = string.IsNullOrWhiteSpace(req.Label) ? $"自定义排轴 ({steps.Count} 步)" : req.Label!;
            var world = new SimWorld(stats, encounter, rules, snap);
            var module = _registry.CreateModule(jobKey);
            var driver = new ValidatingSequenceDriver(label, steps, module, warnings);
            report = new SimulationEngine().Run(world, module, driver, recordTimeline: true);
        }
        else
        {
            lock (_staticSyncLock)
            {
                var world = new SimWorld(stats, encounter, rules, snap);
                var module = _registry.CreateModule(jobKey);
                var (plugin, driver) = CreateAcrDriver(jobKey, module, req.Acr, req.Label, stats.SkillSpeed, req.AdapterId);
                diagnosticSourceHints = plugin.GetDiagnosticSourceHints(jobKey);
                report = new SimulationEngine().Run(world, module, driver, recordTimeline: true);
            }
        }

        sw.Stop();
        return BuildSimResponse(report, encounter, rules, warnings, sw.Elapsed.TotalMilliseconds, diagnosticSourceHints);
    }

    public SweepResponse Sweep(SweepRequest req)
    {
        var sw = Stopwatch.StartNew();
        var jobKey = NormalizeJob(req.Job);
        var rules = GetRules(jobKey);
        var baseStats = ToPlayerStats(req.Stats, rules.JobId);
        var encounter = ToEncounter(req.Encounter);
        var snap = _snapshot;

        var sksTiers = req.SkillSpeedTiers is { Count: > 0 }
            ? req.SkillSpeedTiers.Distinct().OrderBy(x => x).ToList()
            : [420, 610, 840, 1120];

        var plugin = _plugins.Resolve(jobKey, req.AdapterId);
        var presets = plugin.BuildSweepPresets(jobKey, req.EnablePotion);
        if (presets.Count == 0)
        {
            var defOpener = plugin.GetDefaultOpener(jobKey);
            presets = [new($"默认 ({defOpener})", defOpener, new AcrDriverOptions { Opener = defOpener, EnablePotion = req.EnablePotion })];
        }

        var candidates = new List<(string Label, SweepMeta Config, PlayerStats Stats)>();
        foreach (var sks in sksTiers)
        {
            var stats = baseStats.WithSkillSpeed(sks);
            var gcd = FfxivDamageMath.ComputeGcdMs(2500, sks, stats.Level, 0.0, snap);

            foreach (var preset in presets)
            {
                var label = $"GCD {gcd / 1000.0:F2}s (SkS {sks}) | {preset.LabelSuffix}";
                var opts = new AcrDriverOptions
                {
                    Label = label,
                    Opener = preset.Options.Opener,
                    EnablePotion = preset.Options.EnablePotion,
                    PrePullPotion = preset.Options.PrePullPotion,
                    PrePullGapCloser = preset.Options.PrePullGapCloser,
                    PotionLeadTimeMs = preset.Options.PotionLeadTimeMs,
                    ReserveGapCloser = preset.Options.ReserveGapCloser,
                    ReservedGapCloserCharges = preset.Options.ReservedGapCloserCharges,
                    BurstGcdWindow = preset.Options.BurstGcdWindow,
                    BuffRefreshLeftSec = preset.Options.BuffRefreshLeftSec,
                    DumpBurstQt = preset.Options.DumpBurstQt,
                    SaveResourcesQt = preset.Options.SaveResourcesQt,
                    Extra = preset.Options.Extra,
                };
                candidates.Add((label, new SweepMeta(
                    jobKey,
                    sks,
                    gcd,
                    preset.OpenerKey,
                    preset.ReserveGapCloser,
                    preset.ReservedGapCloserCharges,
                    preset.SecondaryReservedCharges,
                    preset.SecondaryDelaySec,
                    opts), stats));
            }
        }

        IReadOnlyList<SweepCandidate<SweepMeta>> ranked;
        lock (_staticSyncLock)
        {
            ranked = RotationOptimizer.SweepParallel(
                candidates,
                encounter,
                rules,
                snap,
                () => _registry.CreateModule(jobKey),
                meta => plugin.CreateDriver(jobKey, _registry.CreateModule(jobKey), meta.Options));
        }

        sw.Stop();
        var rows = ranked.Select((item, idx) => new SweepRowDto(
            idx + 1,
            item.Config.JobKey,
            item.Label,
            item.Config.SkillSpeed,
            item.Config.GcdMs,
            item.Config.OpenerKey,
            item.Config.ReserveOnslaught,
            item.Config.OnslaughtReservedCharges,
            item.Config.InterveneReservedCharges,
            item.Config.ShadowbringerDelaySec,
            System.Math.Round(item.Report.EffectivePotencyPerSecond, 2),
            System.Math.Round(item.Report.TotalEffectivePotency, 1),
            System.Math.Round(item.Report.RaidBuffEffectivePotencyShare, 1),
            System.Math.Round(item.Report.GcdUptimePercent, 2),
            item.Report.TotalClipMs,
            item.Report.GaugeOvercapTotal)).ToList();

        return new SweepResponse(encounter.Name, rows.Count, System.Math.Round(sw.Elapsed.TotalMilliseconds, 1), rows);
    }

    public OptimizeResponse Optimize(OptimizeRequest req)
    {
        var cappedEncounterDto = new EncounterDto
        {
            Preset = req.Encounter.Preset,
            DurationSec = System.Math.Clamp(req.Encounter.DurationSec, 30, 1200),
            TargetCount = req.Encounter.TargetCount,
            EnablePartyBuffs = req.Encounter.EnablePartyBuffs,
            PartyBuffFirstSec = req.Encounter.PartyBuffFirstSec,
            PartyBuffPeriodSec = req.Encounter.PartyBuffPeriodSec,
            PartyBuffDurationSec = req.Encounter.PartyBuffDurationSec,
            TimelineId = req.Encounter.TimelineId,
            CustomTimeline = req.Encounter.CustomTimeline,
            DelayPeriodicPartyBuffsAcrossDowntime = req.Encounter.DelayPeriodicPartyBuffsAcrossDowntime,
            CustomDowntimes = req.Encounter.CustomDowntimes,
        };
        var encounter = ToEncounter(cappedEncounterDto);
        var snap = _snapshot;
        var jobKey = NormalizeJob(req.Job);
        var rules = GetRules(jobKey);
        var stats2 = ToPlayerStats(req.Stats, rules.JobId);
        var maxBeam = encounter.DurationMs > 480_000 ? 40 : 96;
        var beam = System.Math.Clamp(req.BeamWidth, 8, maxBeam);

        var opt = RotationOptimizer.SearchBestSequence(
            stats2,
            encounter,
            rules,
            _registry.CreateModule(jobKey),
            snap,
            new BeamSearchOptions(
                BeamWidth: beam,
                MaxSteps: 0,
                EnablePotion: req.EnablePotion));

        SimReport acrReport;
        IReadOnlyDictionary<string, string>? acrSourceHints;
        var swAcr = Stopwatch.StartNew();
        lock (_staticSyncLock)
        {
            var acrWorld = new SimWorld(stats2, encounter, rules, snap);
            var acrMod = _registry.CreateModule(jobKey);
            var (plugin, acrDriver) = CreateAcrDriver(
                jobKey,
                acrMod,
                new WarAcrConfigDto { Opener = "none", EnablePotion = req.EnablePotion },
                null,
                stats2.SkillSpeed,
                req.AdapterId);
            acrSourceHints = plugin.GetDiagnosticSourceHints(jobKey);
            acrDriver = plugin.CreateDriver(jobKey, acrMod, new AcrDriverOptions
            {
                Label = $"{plugin.DisplayName}-{jobKey} ({(req.EnablePotion ? "有药" : "无药")}同条件对比)",
                Opener = "none",
                EnablePotion = req.EnablePotion,
            });
            acrReport = new SimulationEngine().Run(acrWorld, acrMod, acrDriver, recordTimeline: true);
        }
        swAcr.Stop();

        var optResp = BuildSimResponse(opt.BestReport, encounter, rules, Array.Empty<string>(), opt.Elapsed.TotalMilliseconds);
        var acrResp = BuildSimResponse(acrReport, encounter, rules, Array.Empty<string>(), swAcr.Elapsed.TotalMilliseconds, acrSourceHints);
        var diffPct = (acrReport.EffectivePotencyPerSecond / System.Math.Max(0.01, opt.BestReport.EffectivePotencyPerSecond) - 1.0) * 100.0;

        return new OptimizeResponse(
            optResp,
            acrResp,
            opt.EvaluatedStates,
            System.Math.Round(opt.Elapsed.TotalMilliseconds, 1),
            System.Math.Round(diffPct, 2));
    }

    public MetaResponse ExtractFromSqpack(ExtractRequest req)
    {
        var sqpack = string.IsNullOrWhiteSpace(req.SqpackPath) ? _defaultSqpackPath : req.SqpackPath!;
        if (string.IsNullOrWhiteSpace(sqpack))
            throw new ArgumentException("请提供本地 FFXIV 客户端 sqpack 目录路径，或设置环境变量 PROMESIM_SQPACK_PATH。");
        var jobs = new HashSet<byte> { 1, 3, 19, 21, 32, 43 };
        var extraActions = new HashSet<uint>
        {
            31, 37, 42, 45, 46, 41, 16462, 49, 3549, 51, 3550, 16465, 16463, 25753, 36925,
            38, 7389, 52, 7386, 7387, 25752, 36924, 7533
        };
        var extraStatuses = new HashSet<uint>
        {
            2677, 1897, 1177, 2663, 2624, 3834, 3901, 91, 409, 2678, 735, 89, 3832, 87, 1191, 1193, 1209,
            49, 141, 786, 1182, 1185, 1297, 1822, 1825, 1848, 1878, 2599, 2703, 2964, 3685, 3887, 638, 1221
        };

        var extractor = new LuminaSnapshotExtractor();
        var snap = extractor.Extract(sqpack, jobs, extraActions, extraStatuses);
        extractor.SaveSnapshot(snap, _snapshotPath);
        _snapshot = snap;
        LoadAllJobRules();
        return GetMeta();
    }

    private SimulateResponse BuildSimResponse(
        SimReport report,
        EncounterProfile encounter,
        JobRulePack rules,
        IReadOnlyList<string> warnings,
        double elapsedMs,
        IReadOnlyDictionary<string, string>? diagnosticSourceHints = null)
    {
        var raidWindows = EncounterTimelineCodec
            .GroupRaidBuffClusters(encounter.ExpandPartyBuffWindows())
            .Select(c => new TimeWindowDto(c.StartMs, c.EndMs, c.Label))
            .ToList();

        var dtWindows = encounter.Downtimes
            .Select(d => new TimeWindowDto(d.StartMs, d.EndMs, d.Label))
            .ToList();

        var phaseWindows = encounter.Phases
            .Select(p => new TimeWindowDto(p.StartMs, p.EndMs, p.Name))
            .ToList();

        var extractedSeq = report.Timeline
            .Select(c => new SequenceStepDto
            {
                ActionId = c.ActionId,
                IsItem = c.IsItem,
                IsGcd = c.IsGcd,
            })
            .ToList();

        var diagnostics = RotationLossAnalyzer.Analyze(report, encounter, rules, diagnosticSourceHints);

        return new SimulateResponse(
            report,
            raidWindows,
            dtWindows,
            extractedSeq,
            warnings,
            diagnostics,
            System.Math.Round(elapsedMs, 2),
            phaseWindows);
    }

    public async Task<LivePlayerSnapshot> ReadDalamudLivePlayerAsync(string? endpoint, CancellationToken ct)
    {
        var client = new DalamudMcpClient(endpoint);
        return await client.ReadLivePlayerSnapshotAsync(ct);
    }

    public SuiteRunApiResponse RunSuite(SuiteRunRequest req)
    {
        var jobKey = NormalizeJob(req.Job);
        var defaultSuiteId = $"{jobKey.ToLowerInvariant()}_default";
        var suiteId = string.IsNullOrWhiteSpace(req.SuiteId) ? defaultSuiteId : req.SuiteId;
        var suitePath = Path.Combine(_suitesDir, $"{suiteId}.json");
        if (!File.Exists(suitePath))
            suitePath = Path.Combine(_suitesDir, $"{defaultSuiteId}.json");

        var suite = BenchmarkSuiteSpec.LoadFromFile(suitePath);
        if (!string.IsNullOrWhiteSpace(suite.JobAbbreviation))
            jobKey = NormalizeJob(suite.JobAbbreviation);
        var plugin = _plugins.Resolve(jobKey, req.AdapterId);
        var rules = GetRules(jobKey);
        var stats = ToPlayerStats(req.Stats, rules.JobId);
        var label = $"{plugin.DisplayName}-{jobKey} ({req.Acr.Opener})";
        var baseline = _experimentStore.GetActiveBaseline(suite.SuiteId);

        SuiteRunResult runResult;
        lock (_staticSyncLock)
        {
            runResult = BenchmarkSuiteRunner.RunSuite(
                suite,
                stats,
                rules,
                _snapshot,
                () => _registry.CreateModule(jobKey),
                (_, mod) => CreateAcrDriver(jobKey, mod, req.Acr, req.ExperimentName, stats.SkillSpeed, req.AdapterId).Driver,
                baseline?.Id,
                baseline?.Name,
                baseline?.Scenarios,
                baseline?.CompositeEpPerSecond,
                plugin.GetDiagnosticSourceHints(jobKey));
        }

        ExperimentRecord? saved = null;
        if (req.SaveAsExperiment)
        {
            var repoInfo = plugin.InspectSourceRepo();
            saved = _experimentStore.SaveNew(new ExperimentRecord
            {
                Name = string.IsNullOrWhiteSpace(req.ExperimentName)
                    ? $"{req.Author}-{jobKey}-{req.Acr.Opener}-{DateTimeOffset.Now:MMdd-HHmm}"
                    : req.ExperimentName.Trim(),
                Author = string.IsNullOrWhiteSpace(req.Author) ? "Human" : req.Author,
                Status = baseline == null ? "Baseline" : "PendingReview",
                SuiteId = suite.SuiteId,
                SuiteName = suite.Name,
                StatsSource = string.IsNullOrWhiteSpace(req.StatsSource) ? "Default" : req.StatsSource,
                Stats = stats,
                AcrLabel = label,
                AcrConfigSummary = $"adapter={plugin.AdapterId}, job={jobKey}, opener={req.Acr.Opener}, pot={req.Acr.EnablePotion}, sks={stats.SkillSpeed}",
                TargetGitCommit = repoInfo.Commit,
                TargetModifiedFiles = repoInfo.ModifiedFiles.ToList(),
                CompositeEpPerSecond = runResult.CompositeEpPerSecond,
                Scenarios = runResult.Scenarios.ToList(),
                TopDiagnostics = runResult.TopDiagnostics.ToList(),
                Gate = runResult.Gate,
                AuthorNote = req.AuthorNote ?? string.Empty,
            });
        }

        return new SuiteRunApiResponse(runResult, saved);
    }

    public IReadOnlyList<ExperimentRecord> ListExperiments() => _experimentStore.ListAll();

    public HumanFeedbackDigest GetHumanFeedback() => _experimentStore.GetHumanFeedback();

    public string BuildAiBrief(string? experimentId) => _experimentStore.BuildAiOptimizationBrief(experimentId);

    public ExperimentRecord ApproveExperiment(string id, string? note) => _experimentStore.ApproveAndPromoteBaseline(id, note);

    public ExperimentRecord RejectExperiment(string id, string note) => _experimentStore.Reject(id, note);

    private static DriverActionRequest NormalizeStep(SequenceStepDto step, JobRulePack rules)
    {
        if (step.IsItem || step.ActionId == SimWorld.DefaultPotionItemId)
            return new DriverActionRequest(SimWorld.DefaultPotionItemId, IsItem: true, IsGcd: false);

        var rule = rules.GetAction(step.ActionId);
        return new DriverActionRequest(step.ActionId, IsItem: false, IsGcd: rule?.IsGcd ?? step.IsGcd);
    }

    private static PlayerStats ToPlayerStats(StatsDto dto, byte jobId = 21) => new()
    {
        Level = System.Math.Clamp(dto.Level, 1, 100),
        JobId = jobId,
        SkillSpeed = System.Math.Clamp(dto.SkillSpeed, 300, 3500),
        CriticalHit = System.Math.Clamp(dto.CriticalHit, 300, 5000),
        DirectHit = System.Math.Clamp(dto.DirectHit, 300, 5000),
        Determination = System.Math.Clamp(dto.Determination, 300, 5000),
        Tenacity = System.Math.Clamp(dto.Tenacity, 300, 4000),
        NetworkLockTaxMs = System.Math.Clamp(dto.NetworkLockTaxMs, 0, 300),
        IncludeAutoAttacks = dto.IncludeAutoAttacks,
    };

    public IReadOnlyList<TimelineListItemDto> ListTimelines()
    {
        if (!Directory.Exists(_encountersDir))
            return Array.Empty<TimelineListItemDto>();

        var list = new List<TimelineListItemDto>();
        foreach (var file in Directory.GetFiles(_encountersDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var doc = EncounterTimelineCodec.LoadJsonFile(file);
            var sum = EncounterTimelineCodec.Summarize(doc);
            list.Add(new TimelineListItemDto(
                sum.Id,
                sum.Name,
                sum.Source,
                sum.DurationSec,
                sum.UptimePct,
                sum.DowntimeCount,
                sum.PhaseCount,
                sum.RaidBuffWindowCount,
                sum.Level,
                sum.DutyKey,
                sum.DutyName,
                sum.Category,
                sum.MaxTargetCount));
        }

        return list;
    }

    public EncounterTimelineDocument GetTimeline(string id)
    {
        var safeId = SanitizeTimelineId(id);
        var path = Path.Combine(_encountersDir, $"{safeId}.json");
        if (!File.Exists(path))
            throw new FileNotFoundException($"未找到时间轴：{safeId}");
        return EncounterTimelineCodec.LoadJsonFile(path);
    }

    public async Task<TimelineImportResponse> ImportTimelineAsync(TimelineImportRequest req, CancellationToken ct)
    {
        var fmt = (req.Format ?? "cactbot").Trim().ToLowerInvariant();
        EncounterTimelineDocument doc;
        switch (fmt)
        {
            case "json":
            {
                if (string.IsNullOrWhiteSpace(req.Content))
                    throw new ArgumentException("请提供时间轴 JSON 内容。");
                doc = EncounterTimelineCodec.ParseJson(req.Content);
                if (!string.IsNullOrWhiteSpace(req.Name))
                    doc.Name = req.Name.Trim();
                break;
            }
            case "cactbot":
            {
                if (string.IsNullOrWhiteSpace(req.Content))
                    throw new ArgumentException("请提供 Cactbot / ACT 时间轴文本。");
                doc = EncounterTimelineCodec.ParseCactbotTimeline(req.Content, req.Name, req.DurationOverrideSec);
                break;
            }
            case "fflogs_replay":
            {
                if (string.IsNullOrWhiteSpace(req.Content))
                    throw new ArgumentException("请提供本地 FFLogs 回放 JSON 内容。");
                var ds = System.Text.Json.JsonSerializer.Deserialize<FflogsReplayDataset>(
                    req.Content,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new InvalidOperationException("FFLogs 回放 JSON 解析失败。");
                doc = EncounterTimelineCodec.FromFflogsReplayDataset(ds, req.InferDowntimeGapSec);
                if (!string.IsNullOrWhiteSpace(req.Name))
                    doc.Name = req.Name.Trim();
                break;
            }
            case "fflogs":
            {
                if (string.IsNullOrWhiteSpace(req.ReportCode) || !req.FightId.HasValue)
                    throw new ArgumentException("请提供 FFLogs ReportCode 和 FightId。");
                using var client = new FflogsV1Client(string.IsNullOrWhiteSpace(req.ApiKey) ? null : req.ApiKey);
                doc = await FflogsEncounterExtractor.ExtractFromFightAsync(client, req.ReportCode.Trim(), req.FightId.Value, req.ActorId, ct);
                if (!string.IsNullOrWhiteSpace(req.Name))
                    doc.Name = req.Name.Trim();
                break;
            }
            default:
                throw new ArgumentException($"不支持的时间轴格式：{req.Format}");
        }

        if (req.DurationOverrideSec is > 10)
        {
            var overridden = EncounterTimelineCodec.ToEncounter(doc).WithDurationMs((long)(req.DurationOverrideSec.Value * 1000.0));
            doc = EncounterTimelineCodec.FromEncounter(overridden);
        }

        var fallbackId = !string.IsNullOrWhiteSpace(doc.Id)
            ? doc.Id
            : $"{fmt}_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}";
        doc.Id = SanitizeTimelineId(string.IsNullOrWhiteSpace(req.SaveAsId) ? fallbackId : req.SaveAsId);

        var outPath = Path.Combine(_encountersDir, $"{doc.Id}.json");
        EncounterTimelineCodec.SaveJsonFile(doc, outPath);
        var summary = EncounterTimelineCodec.Summarize(doc);
        return new TimelineImportResponse(doc.Id, doc, summary);
    }

    private static string SanitizeTimelineId(string raw)
    {
        var chars = raw.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray();
        var cleaned = new string(chars).Trim('_');
        return string.IsNullOrWhiteSpace(cleaned) ? $"timeline_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}" : cleaned;
    }

    public TimelineImportResponse SaveTimeline(TimelineSaveRequest req)
    {
        var doc = req.Document ?? throw new ArgumentException("请提供时间轴数据。");
        var fallback = !string.IsNullOrWhiteSpace(doc.Id) ? doc.Id : $"custom_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}";
        doc.Id = SanitizeTimelineId(string.IsNullOrWhiteSpace(req.SaveAsId) ? fallback : req.SaveAsId);
        if (string.IsNullOrWhiteSpace(doc.Source))
            doc.Source = "Custom Editor";

        var outPath = Path.Combine(_encountersDir, $"{doc.Id}.json");
        EncounterTimelineCodec.SaveJsonFile(doc, outPath);
        var summary = EncounterTimelineCodec.Summarize(doc);
        return new TimelineImportResponse(doc.Id, doc, summary);
    }

    public bool DeleteTimeline(string id)
    {
        var safeId = SanitizeTimelineId(id);
        var path = Path.Combine(_encountersDir, $"{safeId}.json");
        if (!File.Exists(path))
            return false;
        File.Delete(path);
        return true;
    }

    public BatchSimulateResponse BatchSimulate(BatchSimulateRequest req)
    {
        var sw = Stopwatch.StartNew();
        var jobKey = NormalizeJob(req.Job);
        var rules = GetRules(jobKey);
        var rows = new List<BatchSimulateRowDto>(req.TimelineIds.Count);

        foreach (var id in req.TimelineIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var doc = GetTimeline(id);
            var sum = EncounterTimelineCodec.Summarize(doc);
            var encounter = EncounterTimelineCodec.ToEncounter(doc);

            var stats = ToPlayerStats(req.Stats, rules.JobId);
            var acrDto = req.Acr;
            if (req.AutoSyncLevel && encounter.Level != stats.Level)
            {
                var synced = PlayerStats.CreateDefaultForLevel(encounter.Level, rules.JobId);
                stats = new PlayerStats
                {
                    Level = encounter.Level,
                    JobId = rules.JobId,
                    SkillSpeed = synced.SkillSpeed,
                    CriticalHit = synced.CriticalHit,
                    DirectHit = synced.DirectHit,
                    Determination = synced.Determination,
                    Tenacity = synced.Tenacity,
                    NetworkLockTaxMs = stats.NetworkLockTaxMs,
                    IncludeAutoAttacks = stats.IncludeAutoAttacks,
                };
            }

            SimReport report;
            IReadOnlyList<RotationDiagnostic> diags;
            lock (_staticSyncLock)
            {
                var world = new SimWorld(stats, encounter, rules, _snapshot);
                var module = _registry.CreateModule(jobKey);
                var (plugin, driver) = CreateAcrDriver(jobKey, module, acrDto, null, stats.SkillSpeed, req.AdapterId);
                report = new SimulationEngine().Run(world, module, driver, recordTimeline: true);
                diags = RotationLossAnalyzer.Analyze(report, encounter, rules, plugin.GetDiagnosticSourceHints(jobKey));
            }

            rows.Add(new BatchSimulateRowDto(
                sum.Id,
                sum.Name,
                sum.DutyKey,
                encounter.Level,
                sum.DurationSec,
                sum.UptimePct,
                sum.DowntimeCount,
                System.Math.Round(report.EffectivePotencyPerSecond, 2),
                System.Math.Round(report.TotalEffectivePotency, 1),
                System.Math.Round(report.RaidBuffEffectivePotencyShare, 1),
                System.Math.Round(report.GcdUptimePercent, 2),
                report.TotalClipMs,
                report.GaugeOvercapTotal,
                diags.Count));
        }

        sw.Stop();
        return new BatchSimulateResponse(jobKey, System.Math.Round(sw.Elapsed.TotalMilliseconds, 2), rows);
    }

    private EncounterProfile ToEncounter(EncounterDto dto)
    {
        if (dto.CustomTimeline != null)
        {
            var custom = EncounterTimelineCodec.ToEncounter(dto.CustomTimeline);
            return dto.DurationSec > 0 ? custom.WithDurationMs(System.Math.Clamp(dto.DurationSec, 15, 1800) * 1000L) : custom;
        }

        if (!string.IsNullOrWhiteSpace(dto.TimelineId))
        {
            var doc = GetTimeline(dto.TimelineId);
            var profile = EncounterTimelineCodec.ToEncounter(doc);
            if (dto.DurationSec > 0)
                profile = profile.WithDurationMs(System.Math.Clamp(dto.DurationSec, 15, 1800) * 1000L);
            return profile;
        }

        var durationMs = System.Math.Clamp(dto.DurationSec, 15, 1800) * 1000L;
        var targetCount = System.Math.Clamp(dto.TargetCount, 1, 10);

        var downtimes = new List<DowntimeWindow>();
        if (dto.CustomDowntimes is { Count: > 0 })
        {
            foreach (var d in dto.CustomDowntimes)
            {
                var s = (long)(d.StartSec * 1000);
                var e = (long)(d.EndSec * 1000);
                if (e > s && s >= 0 && s < durationMs)
                    downtimes.Add(new DowntimeWindow(s, System.Math.Min(e, durationMs), string.IsNullOrWhiteSpace(d.Label) ? "上天停手" : d.Label));
            }
        }
        else if (string.Equals(dto.Preset, "downtime", StringComparison.OrdinalIgnoreCase))
        {
            downtimes.Add(new DowntimeWindow(145_000, 165_000, "P1→P2 转场上天"));
            downtimes.Add(new DowntimeWindow(310_000, 325_000, "运动会上天"));
        }

        var buffs = new List<PartyBuffSpec>();
        var enableBuffs = dto.EnablePartyBuffs && !string.Equals(dto.Preset, "dummy", StringComparison.OrdinalIgnoreCase);
        if (enableBuffs)
        {
            var firstMs = System.Math.Max(0, (long)(dto.PartyBuffFirstSec * 1000));
            var periodMs = System.Math.Max(30_000, (long)(dto.PartyBuffPeriodSec * 1000));
            var durMs = System.Math.Max(5_000, (long)(dto.PartyBuffDurationSec * 1000));
            buffs.Add(new PartyBuffSpec(1878, "占卜", firstMs, periodMs, durMs, DamageMultiplier: 1.06));
            buffs.Add(new PartyBuffSpec(1185, "义结金兰", firstMs, periodMs, durMs, DamageMultiplier: 1.05));
            buffs.Add(new PartyBuffSpec(786, "战斗连祷", firstMs, periodMs, durMs, CritRateBonus: 0.10));
            buffs.Add(new PartyBuffSpec(141, "战斗之声", firstMs, periodMs, durMs, DirectHitRateBonus: 0.20));
            buffs.Add(new PartyBuffSpec(1221, "连环计", firstMs + 500, periodMs, durMs, CritRateBonus: 0.10));
        }

        var presetLabel = dto.Preset.ToLowerInvariant() switch
        {
            "dummy" => "木桩",
            "downtime" => "含上天停手2m本",
            "raid_2gcd" => "2m 团辅 · 2GCD 开团辅",
            "raid_3gcd" => "2m 团辅 · 3GCD 开团辅",
            _ => "标准2m团辅本",
        };

        return new EncounterProfile
        {
            Name = $"{presetLabel} ({durationMs / 1000}s, {targetCount}目标)",
            DurationMs = durationMs,
            PrePullCountdownMs = 5_000,
            Downtimes = downtimes,
            TargetCounts = [new(0, targetCount)],
            PartyBuffs = buffs,
            DelayPeriodicPartyBuffsAcrossDowntime = dto.DelayPeriodicPartyBuffsAcrossDowntime,
        };
    }

    private static IReadOnlyList<ActionPaletteItem> BuildJobPalette(string jobKey, JobRulePack rules)
    {
        uint[] order = jobKey switch
        {
            "PLD" => [9, 15, 3539, 3538, 16460, 36918, 36919, 7384, 16459, 25748, 25749, 25750, 20, 36921, 36922, 25747, 23, 16461],
            "DRK" => [3617, 3623, 3632, 7392, 36928, 36929, 36930, 36932, 16470, 7390, 16472, 25757, 3643, 3639, 25755, 7393],
            "WAR" => [31, 37, 42, 45, 3549, 16465, 25753, 36925, 41, 16462, 3550, 16463, 46, 7389, 52, 7387, 36924, 7386, 25752],
            _ => rules.Actions.Values
                .Where(a => !a.IsUtility)
                .OrderByDescending(a => a.IsGcd)
                .ThenBy(a => a.IsAoe)
                .ThenByDescending(a => a.ResolvePotency(100, a.ComboFromId != 0))
                .Take(24)
                .Select(a => a.Id)
                .ToArray(),
        };

        var list = new List<ActionPaletteItem>();
        foreach (var id in order)
        {
            var r = rules.GetAction(id);
            if (r == null) continue;
            var pot = r.ResolvePotency(100, r.ComboFromId != 0);
            var cat = r.IsGcd
                ? (r.GuaranteedCrit && r.GuaranteedDirectHit ? "burst-gcd" : r.IsAoe ? "aoe-gcd" : "gcd")
                : "ogcd";

            list.Add(new ActionPaletteItem(
                r.Id,
                r.Name,
                r.IsGcd,
                IsItem: false,
                r.IsAoe,
                r.BaseRecastMs,
                r.ResolveMaxCharges(100),
                r.GuaranteedCrit && r.GuaranteedDirectHit,
                pot,
                cat));
        }

        list.Add(new ActionPaletteItem(
            SimWorld.DefaultPotionItemId,
            "爆发药",
            IsGcd: false,
            IsItem: true,
            IsAoe: false,
            BaseRecastMs: 270_000,
            MaxCharges: 1,
            GuaranteedCritDh: false,
            BasePotencyLv100: 0,
            Category: "item"));

        return list;
    }

    public IReadOnlyList<DamageTimelineSummaryDto> ListDamageTimelines()
    {
        if (!Directory.Exists(_damageDir))
            return Array.Empty<DamageTimelineSummaryDto>();

        var list = new List<DamageTimelineSummaryDto>();
        foreach (var file in Directory.GetFiles(_damageDir, "*.damage.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var doc = EncounterDamageTimeline.LoadJsonFile(file);
                var id = string.IsNullOrWhiteSpace(doc.Id)
                    ? Path.GetFileName(file).Replace(".damage.json", string.Empty, StringComparison.OrdinalIgnoreCase)
                    : doc.Id;
                list.Add(new DamageTimelineSummaryDto(
                    id,
                    doc.Name,
                    doc.Level,
                    doc.DutyKey,
                    doc.DutyName,
                    doc.DurationSec,
                    doc.Events.Count,
                    doc.PartyJobs.Select(MitigationCatalog.NormalizeJobCode).ToList(),
                    doc.Source));
            }
            catch
            {
                // 跳过损坏文件
            }
        }
        return list;
    }

    public IReadOnlyList<MitigationSkillSpec> GetMitigationSkills()
    {
        if (!File.Exists(_mitigationSkillsPath))
            throw new FileNotFoundException($"未找到减伤技能表：{_mitigationSkillsPath}");
        return MitigationCatalog.LoadFromFile(_mitigationSkillsPath).Skills;
    }

    public UltimateBossSkillCatalog GetUltimateBossSkillCatalog()
    {
        var catalogPath = Path.Combine(_damageDir, "ultimate_boss_skills.json");
        if (File.Exists(catalogPath))
            return UltimateBossSkillCatalog.LoadJsonFile(catalogPath);

        if (!Directory.Exists(_damageDir))
            return new UltimateBossSkillCatalog();

        var timelines = Directory.GetFiles(_damageDir, "*.damage.json")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(EncounterDamageTimeline.LoadJsonFile)
            .ToList();
        return BossSkillCatalogAggregator.BuildFromTimelines(timelines);
    }

    public MitigationSolveResponse SolveMitigation(MitigationSolveRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.DamageTimelineId))
            throw new ArgumentException("请提供 DamageTimelineId。");

        var safeDamageId = SanitizeTimelineId(req.DamageTimelineId.Replace(".damage.json", string.Empty, StringComparison.OrdinalIgnoreCase));
        var damagePath = Path.Combine(_damageDir, $"{safeDamageId}.damage.json");
        if (!File.Exists(damagePath))
            throw new FileNotFoundException($"未找到 Boss 伤害时间轴：{safeDamageId}");

        var damageTimeline = EncounterDamageTimeline.LoadJsonFile(damagePath);

        EncounterProfile? encounter = null;
        var encId = !string.IsNullOrWhiteSpace(req.EncounterTimelineId) ? req.EncounterTimelineId : damageTimeline.Id;
        if (!string.IsNullOrWhiteSpace(encId))
        {
            var safeEncId = SanitizeTimelineId(encId);
            var encPath = Path.Combine(_encountersDir, $"{safeEncId}.json");
            if (File.Exists(encPath))
                encounter = EncounterTimelineCodec.ToEncounter(EncounterTimelineCodec.LoadJsonFile(encPath));
        }

        var catalog = MitigationCatalog.LoadFromFile(_mitigationSkillsPath);
        var options = new MitigationSolveOptions
        {
            PartyJobs = req.PartyJobs is { Count: > 0 } ? req.PartyJobs : null,
            SquishyMaxHp = req.SquishyMaxHp,
            TankMaxHp = req.TankMaxHp,
            SafetyMarginPct = req.SafetyMarginPct,
            IncludeRaidwides = req.IncludeRaidwides,
            IncludeTankbusters = req.IncludeTankbusters,
            EnableEarlyCastLookahead = req.EnableEarlyCastLookahead,
            LockedCasts = req.LockedCasts?.Select(l => new LockedMitigationCast(l.SkillKey, l.MemberLabel, l.CastSec)).ToList()
                ?? new List<LockedMitigationCast>(),
            TankbusterOverrides = req.TankbusterOverrides?.Select(o => new TankbusterClusterOverride(o.ClusterId, o.Strategy)).ToList()
                ?? new List<TankbusterClusterOverride>(),
        };

        var plan = MitigationSolver.Solve(damageTimeline, catalog, encounter, options);
        var downtimes = encounter?.Downtimes
            .Select(d => new MitigationDowntimeDto(d.StartMs / 1000.0, d.EndMs / 1000.0, d.Label, d.Kind.ToString()))
            .ToList() ?? new List<MitigationDowntimeDto>();
        var phases = encounter?.Phases
            .Select(p => new MitigationPhaseDto(p.StartMs / 1000.0, p.EndMs / 1000.0, p.Name))
            .ToList() ?? new List<MitigationPhaseDto>();

        return new MitigationSolveResponse(plan, downtimes, phases);
    }

    public async Task<DamageTimelineSummaryDto> ExtractFflogsDamageAsync(FflogsDamageExtractRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.UrlOrCode))
            throw new ArgumentException("请输入 FFLogs 报告链接或 Report Code。");

        var (code, parsedFightId) = ParseFflogsUrlOrCode(req.UrlOrCode);
        var fightId = req.FightId ?? parsedFightId
            ?? throw new ArgumentException("请提供 Fight ID（或在链接中附带 #fight=数字）。");

        using var client = new FflogsV1Client(string.IsNullOrWhiteSpace(req.ApiKey) ? null : req.ApiKey.Trim());
        var timeline = await FflogsDamageExtractor.ExtractFromFightAsync(client, code, fightId, ct);

        var defaultId = string.IsNullOrWhiteSpace(timeline.DutyKey)
            ? $"{code}_{fightId}"
            : $"{timeline.DutyKey}_{code[..System.Math.Min(4, code.Length)]}_f{fightId}";
        var id = SanitizeTimelineId(string.IsNullOrWhiteSpace(req.CustomId) ? defaultId : req.CustomId);
        timeline.Id = id;

        var outPath = Path.Combine(_damageDir, $"{id}.damage.json");
        EncounterDamageTimeline.SaveJsonFile(timeline, outPath);

        return new DamageTimelineSummaryDto(
            id,
            timeline.Name,
            timeline.Level,
            timeline.DutyKey,
            timeline.DutyName,
            timeline.DurationSec,
            timeline.Events.Count,
            timeline.PartyJobs.Select(MitigationCatalog.NormalizeJobCode).ToList(),
            timeline.Source);
    }

    private static (string Code, int? FightId) ParseFflogsUrlOrCode(string raw)
    {
        var s = raw.Trim();
        int? fightId = null;
        var fightMatch = System.Text.RegularExpressions.Regex.Match(s, @"(?:fight=|#)(\d+)");
        if (fightMatch.Success && int.TryParse(fightMatch.Groups[1].Value, out var f))
            fightId = f;

        var urlMatch = System.Text.RegularExpressions.Regex.Match(s, @"reports/([A-Za-z0-9]+)");
        if (urlMatch.Success)
            return (urlMatch.Groups[1].Value, fightId);

        var codeOnly = s.Split('#', '?')[0].Trim('/');
        return (codeOnly, fightId);
    }

    private static string ResolveRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PromeSim.slnx")) || File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    private sealed record SweepMeta(
        string JobKey,
        int SkillSpeed,
        int GcdMs,
        string OpenerKey,
        bool ReserveOnslaught,
        int OnslaughtReservedCharges,
        int InterveneReservedCharges,
        float ShadowbringerDelaySec,
        AcrDriverOptions Options);

    /// <summary>带诊断告警的自定义序列驱动器：遇到非法/冷却中动作时记录明确原因并安全跳过。</summary>
    private sealed class ValidatingSequenceDriver : IRotationDriver
    {
        private readonly IReadOnlyList<DriverActionRequest> _steps;
        private readonly IJobModule _module;
        private readonly List<string> _warnings;
        private int _cursor;

        public string Name { get; }

        public ValidatingSequenceDriver(string name, IReadOnlyList<DriverActionRequest> steps, IJobModule module, List<string> warnings)
        {
            Name = name;
            _steps = steps;
            _module = module;
            _warnings = warnings;
        }

        public void Initialize(SimWorld world) => _cursor = 0;

        public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
        {
            while (_cursor < _steps.Count)
            {
                var next = _steps[_cursor];
                if (next.IsGcd)
                {
                    if (!isGcdReady)
                        return null;

                    _cursor++;
                    if (!_module.CanExecute(world, next.ActionId, out var reason))
                    {
                        var name = world.Rules.GetAction(next.ActionId)?.Name ?? next.ActionId.ToString();
                        _warnings.Add($"第 {_cursor} 步 ({world.NowMs / 1000.0:F2}s) [{name}] 条件不满足已跳过：{reason}");
                        continue;
                    }
                    return next;
                }

                if (!canWeaveOffGcd && !isGcdReady)
                    return null;

                _cursor++;
                if (next.IsItem)
                {
                    if (world.NowMs < world.PotionReadyAtMs)
                    {
                        _warnings.Add($"第 {_cursor} 步 ({world.NowMs / 1000.0:F2}s) [爆发药] 冷却中已跳过");
                        continue;
                    }
                    return next;
                }

                if (!_module.CanExecute(world, next.ActionId, out var ogcdReason))
                {
                    var name = world.Rules.GetAction(next.ActionId)?.Name ?? next.ActionId.ToString();
                    _warnings.Add($"第 {_cursor} 步 ({world.NowMs / 1000.0:F2}s) [{name}] 条件不满足已跳过：{ogcdReason}");
                    continue;
                }
                return next;
            }

            return null;
        }
    }
}
