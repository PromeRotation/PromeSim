using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PromeSim.Adapters.Sample;
using PromeSim.Core.Benchmark;
using PromeSim.Core.Data;
using PromeSim.Core.Diagnostics;
using PromeSim.Core.Engine;
using PromeSim.Core.Experiments;
using PromeSim.Core.Math;
using PromeSim.Core.Mitigation;
using PromeSim.Core.Optimization;
using PromeSim.Core.Plugins;
using PromeSim.Core.Replay;
using PromeSim.Core.Reporting;
using PromeSim.Data;
using PromeSim.HostShim;
using PromeSim.Jobs;

namespace PromeSim.Cli;

internal static class Program
{
    private static readonly string RepoRoot = ResolveRepoRoot();
    private static readonly string DefaultSqpack =
        Environment.GetEnvironmentVariable("PROMESIM_SQPACK_PATH") ?? string.Empty;
    private static readonly string DefaultSnapshotPath = Path.Combine(RepoRoot, "data", "snapshots", "latest.json");
    private static readonly string JobsDataDir = Path.Combine(RepoRoot, "data", "jobs");
    private static readonly string SuitesDir = Path.Combine(RepoRoot, "data", "suites");
    private static readonly string FflogsDir = Path.Combine(RepoRoot, "data", "fflogs");
    private static readonly string EncountersDir = Path.Combine(RepoRoot, "data", "encounters");
    private static readonly string DamageDir = Path.Combine(RepoRoot, "data", "damage");
    private static readonly string MitigationSkillsPath = Path.Combine(RepoRoot, "data", "mitigation_skills.json");
    private static readonly string ExperimentsDir = Path.Combine(RepoRoot, "data", "experiments");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        // 确保 HostShim 提前进入默认 AssemblyLoadContext，与外部插件共享 SimHostScope
        _ = SimHostScope.Current;

        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "plugins" => RunPlugins(args.Skip(1).ToArray()),
                "extract" => RunExtract(args.Skip(1).ToArray()),
                "diff" => RunDiff(args.Skip(1).ToArray()),
                "run" => RunSimulation(args.Skip(1).ToArray()),
                "sweep" => RunSweep(args.Skip(1).ToArray()),
                "optimize" => RunOptimize(args.Skip(1).ToArray()),
                "suite" => await RunSuiteAsync(args.Skip(1).ToArray()),
                "diagnose" => RunDiagnose(args.Skip(1).ToArray()),
                "replay" => RunReplay(args.Skip(1).ToArray()),
                "timeline" => await RunTimelineAsync(args.Skip(1).ToArray()),
                "mitigate" => RunMitigate(args.Skip(1).ToArray()),
                "exp" => RunExperiments(args.Skip(1).ToArray()),
                "live-stats" => await RunLiveStatsAsync(args.Skip(1).ToArray()),
                _ => UnknownCommand(args[0]),
            };
        }
        catch (Exception ex)
        {
            if (args.Contains("--json"))
            {
                Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message }, JsonOpts));
            }
            else
            {
                Console.Error.WriteLine($"[ERROR] {ex.Message}");
            }
            return 1;
        }
    }

    private static AcrPluginRegistry CreatePluginRegistry(string[] args)
    {
        var registry = new AcrPluginRegistry();
        registry.RegisterBuiltIn(new SampleAcrAdapterPlugin());

        var extraPaths = GetMultiArgs(args, "--plugin");
        registry.DiscoverDefaultLocations(RepoRoot, extraPaths);
        return registry;
    }

    private static int RunPlugins(string[] args)
    {
        var asJson = args.Contains("--json");
        var plugins = CreatePluginRegistry(args);
        var adapters = plugins.ListAdapters();

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { adapters, warnings = plugins.Warnings }, JsonOpts));
            return 0;
        }

        Console.WriteLine($"=== 已加载 ACR 适配器 ({adapters.Count}) ===");
        foreach (var a in adapters)
        {
            var kind = a.IsExternal ? "External" : "BuiltIn";
            Console.WriteLine($"  [{kind,-8}] {a.AdapterId,-14} v{a.Version,-6} | Jobs: {string.Join(",", a.SupportedJobs),-12} | {a.DisplayName}");
            if (!string.IsNullOrWhiteSpace(a.AssemblyPath))
                Console.WriteLine($"             DLL: {a.AssemblyPath}");
        }
        foreach (var w in plugins.Warnings)
            Console.WriteLine($"  [WARN] {w}");
        return 0;
    }

    private static async Task<int> RunSuiteAsync(string[] args)
    {
        var asJson = args.Contains("--json");
        var jobArg = GetArg(args, "--job", string.Empty).Trim().ToUpperInvariant();
        var suiteArg = GetArg(args, "--suite", string.Empty);
        var adapterArg = GetArg(args, "--adapter", string.Empty);
        var suiteId = !string.IsNullOrWhiteSpace(suiteArg)
            ? suiteArg
            : (!string.IsNullOrWhiteSpace(jobArg) ? $"{jobArg.ToLowerInvariant()}_default" : "war_default");
        var suite = LoadSuite(suiteId);
        var jobKey = !string.IsNullOrWhiteSpace(jobArg)
            ? jobArg
            : (string.IsNullOrWhiteSpace(suite.JobAbbreviation) ? "WAR" : suite.JobAbbreviation.ToUpperInvariant());

        var plugins = CreatePluginRegistry(args);
        var plugin = plugins.Resolve(jobKey, adapterArg);
        var openerArg = GetArg(args, "--opener", plugin.GetDefaultOpener(jobKey));
        var sks = int.Parse(GetArg(args, "--sks", "420"));
        var potion = !args.Contains("--no-potion");
        var prePullGapCloser = args.Contains("--countdown-onslaught") || args.Contains("--prepull-gapcloser");
        var useLive = args.Contains("--live");
        var saveExp = GetArg(args, "--save-exp", string.Empty);
        var author = GetArg(args, "--author", "AI");
        var note = GetArg(args, "--note", string.Empty);
        var noBaseline = args.Contains("--no-baseline");

        var snapshot = File.Exists(DefaultSnapshotPath) ? LuminaSnapshotExtractor.LoadSnapshot(DefaultSnapshotPath) : null;
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDataDir, jobKey);
        var store = new ExperimentStore(ExperimentsDir);

        var stats = new PlayerStats { JobId = rules.JobId, SkillSpeed = sks };
        var statsSource = "Default";
        if (useLive)
        {
            var live = await new DalamudMcpClient().ReadLivePlayerSnapshotAsync();
            if (live.Available && live.LoggedIn)
            {
                stats = live.ToPlayerStats(stats);
                statsSource = $"DalamudMCP ({live.ClassJobName} Lv{live.EffectiveLevel})";
            }
        }

        var driverLabel = $"{plugin.DisplayName}-{jobKey} ({openerArg}{(prePullGapCloser ? "+prePull" : string.Empty)})";
        var driverOptions = new AcrDriverOptions
        {
            Label = driverLabel,
            Opener = openerArg,
            EnablePotion = potion,
            PrePullGapCloser = prePullGapCloser,
        };

        var baseline = noBaseline ? null : store.GetActiveBaseline(suite.SuiteId);
        var res = BenchmarkSuiteRunner.RunSuite(
            suite,
            stats,
            rules,
            snapshot,
            () => registry.CreateModule(jobKey),
            (_, mod) => plugin.CreateDriver(jobKey, mod, driverOptions),
            baseline?.Id,
            baseline?.Name,
            baseline?.Scenarios,
            baseline?.CompositeEpPerSecond,
            plugin.GetDiagnosticSourceHints(jobKey));

        ExperimentRecord? saved = null;
        if (!string.IsNullOrWhiteSpace(saveExp))
        {
            var repoInfo = plugin.InspectSourceRepo();
            saved = store.SaveNew(new ExperimentRecord
            {
                Name = saveExp,
                Author = author,
                Status = baseline == null ? "Baseline" : "PendingReview",
                SuiteId = suite.SuiteId,
                SuiteName = suite.Name,
                StatsSource = statsSource,
                Stats = stats,
                AcrLabel = driverLabel,
                AcrConfigSummary = $"adapter={plugin.AdapterId}, job={jobKey}, opener={openerArg}, pot={potion}, sks={stats.SkillSpeed}",
                TargetGitCommit = repoInfo.Commit,
                TargetModifiedFiles = repoInfo.ModifiedFiles.ToList(),
                CompositeEpPerSecond = res.CompositeEpPerSecond,
                Scenarios = res.Scenarios.ToList(),
                TopDiagnostics = res.TopDiagnostics.ToList(),
                Gate = res.Gate,
                AuthorNote = note,
            });
        }

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                adapterId = plugin.AdapterId,
                adapterName = plugin.DisplayName,
                statsSource,
                suiteResult = res,
                savedExperimentId = saved?.Id,
                savedStatus = saved?.Status,
            }, JsonOpts));
            return res.Gate is { Passed: false } ? 2 : 0;
        }

        Console.WriteLine($"=== {res.SuiteName} [{plugin.AdapterId}] (耗时 {res.ElapsedMs} ms | 属性来源: {statsSource}) ===");
        Console.WriteLine($"加权综合 EP/s: {res.CompositeEpPerSecond:F2}");
        foreach (var s in res.Scenarios)
        {
            Console.WriteLine($"  [{s.ScenarioId,-14}] EP/s={s.EffectivePotencyPerSecond,7:F2} | 团辅={s.RaidBuffSharePct,4:F1}% | GCD={s.GcdUptimePct,5:F1}% | Clip={s.TotalClipMs,4}ms | 溢出={s.GaugeOvercapTotal,2} | 诊断={s.Diagnostics.Count}条");
        }
        if (res.Gate != null)
        {
            Console.WriteLine($"\n--- 门禁对比基线 [{res.Gate.BaselineId}] {res.Gate.BaselineName}: {(res.Gate.Passed ? "PASS" : "FAIL")} ({res.Gate.CompositeDeltaPct:+0.00;-0.00}%) ---");
            foreach (var f in res.Gate.FailureReasons)
                Console.WriteLine($"  [FAIL] {f}");
        }
        if (saved != null)
            Console.WriteLine($"\n已保存实验: {saved.Id} (Status={saved.Status})");

        return res.Gate is { Passed: false } ? 2 : 0;
    }

    private static int RunDiagnose(string[] args)
    {
        var asJson = args.Contains("--json");
        var jobKey = GetArg(args, "--job", "WAR").Trim().ToUpperInvariant();
        var adapterArg = GetArg(args, "--adapter", string.Empty);
        var defaultSuite = $"{jobKey.ToLowerInvariant()}_default";
        var suiteId = GetArg(args, "--suite", defaultSuite);
        var scenarioId = GetArg(args, "--scenario", "raid_3gcd_600");
        var plugins = CreatePluginRegistry(args);
        var plugin = plugins.Resolve(jobKey, adapterArg);
        var openerArg = GetArg(args, "--opener", plugin.GetDefaultOpener(jobKey));
        var sks = int.Parse(GetArg(args, "--sks", "420"));
        var potion = !args.Contains("--no-potion");

        var suite = LoadSuite(suiteId);
        var sc = suite.Scenarios.FirstOrDefault(s => s.Id.Equals(scenarioId, StringComparison.OrdinalIgnoreCase))
            ?? suite.Scenarios[0];
        var snapshot = File.Exists(DefaultSnapshotPath) ? LuminaSnapshotExtractor.LoadSnapshot(DefaultSnapshotPath) : null;
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDataDir, jobKey);
        var stats = new PlayerStats { JobId = rules.JobId, SkillSpeed = sks };
        var encounter = sc.ToEncounter();

        var mod = registry.CreateModule(jobKey);
        var world = new SimWorld(stats, encounter, rules, snapshot);
        var driver = plugin.CreateDriver(jobKey, mod, new AcrDriverOptions
        {
            Label = $"{plugin.DisplayName}-{jobKey} ({openerArg})",
            Opener = openerArg,
            EnablePotion = potion,
        });
        var report = new SimulationEngine().Run(world, mod, driver, recordTimeline: true);
        var diags = RotationLossAnalyzer.Analyze(report, encounter, rules, plugin.GetDiagnosticSourceHints(jobKey));

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                adapterId = plugin.AdapterId,
                scenarioId = sc.Id,
                scenarioName = sc.Name,
                effectivePotencyPerSecond = System.Math.Round(report.EffectivePotencyPerSecond, 2),
                raidBuffSharePct = System.Math.Round(report.RaidBuffEffectivePotencyShare, 1),
                totalClipMs = report.TotalClipMs,
                gaugeOvercapTotal = report.GaugeOvercapTotal,
                diagnostics = diags,
            }, JsonOpts));
            return 0;
        }

        Console.WriteLine($"=== 扣分诊断 [{plugin.AdapterId}]: {sc.Name} | EP/s={report.EffectivePotencyPerSecond:F2} ===");
        foreach (var d in diags)
        {
            Console.WriteLine($"  [{d.Severity,-6}] {d.Code,-24} 损威~{d.EstimatedLossPotency,5:F0} | {d.Summary} (线索: {d.SuggestedSourceHint})");
        }
        return 0;
    }

    private static int RunReplay(string[] args)
    {
        var asJson = args.Contains("--json");
        var runAll = args.Contains("--all");
        var fileArg = GetArg(args, "--file", string.Empty);
        var jobArg = GetArg(args, "--job", string.Empty);
        var toleranceMs = int.Parse(GetArg(args, "--tolerance", "120"));

        var files = new List<string>();
        if (runAll)
        {
            if (Directory.Exists(FflogsDir))
                files.AddRange(Directory.GetFiles(FflogsDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        }
        else if (!string.IsNullOrWhiteSpace(fileArg))
        {
            var resolved = Path.IsPathRooted(fileArg) ? fileArg : Path.Combine(RepoRoot, fileArg);
            files.Add(resolved);
        }
        else if (Directory.Exists(FflogsDir))
        {
            var first = Directory.GetFiles(FflogsDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (first != null)
                files.Add(first);
        }

        if (files.Count == 0)
            throw new FileNotFoundException($"未找到 FFLogs 回放样本文件，请通过 --file <json> 指定，或将样本放入 {FflogsDir}");

        var snapshot = File.Exists(DefaultSnapshotPath) ? LuminaSnapshotExtractor.LoadSnapshot(DefaultSnapshotPath) : null;
        var registry = JobRegistry.CreateDefault();
        var options = new FflogsReplayOptions { CooldownToleranceMs = toleranceMs };
        var reports = new List<FflogsReplayReport>(files.Count);

        foreach (var path in files)
        {
            var ds = FflogsReplayDataset.LoadFromFile(path);
            var jobKey = !string.IsNullOrWhiteSpace(jobArg)
                ? jobArg
                : (string.IsNullOrWhiteSpace(ds.Metadata.Job) ? "WAR" : ds.Metadata.Job);
            var rules = JobRegistry.LoadRulePack(JobsDataDir, jobKey);
            var mod = registry.CreateModule(jobKey);
            reports.Add(FflogsReplayVerifier.Verify(ds, rules, mod, snapshot, options));
        }

        var allPassed = reports.All(r => r.IllegalCasts == 0 && r.BuffMismatches.Count == 0);

        if (asJson)
        {
            object payload = reports.Count == 1 ? reports[0] : new { allPassed, reports };
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOpts));
            return allPassed ? 0 : 2;
        }

        foreach (var r in reports)
        {
            Console.WriteLine($"=== FFLogs Replay: {r.Label} ({r.ReportCode}#f{r.FightId} | {r.Job} Lv{r.Level} | {r.DurationMs / 1000.0:F1}s | 中位GCD {r.MeasuredMedianGcdMs}ms) ===");
            Console.WriteLine($"  技能合法率: {r.LegalCasts}/{r.TotalCasts} ({r.CastLegalityRatePct:F2}%) | Buff对齐率: {r.MatchedBuffChecks}/{r.TotalBuffChecks} ({r.BuffAlignmentRatePct:F2}%)");
            Console.WriteLine($"  未连击裸打: {r.UncomboedGcdCount} | 兽魂溢出: {r.GaugeOvercapTotal} | 峰值量谱: {r.MaxGaugeReached} | 回放EP/s: {r.EffectivePotencyPerSecond:F2}");
            foreach (var st in r.PerStatusAlignment)
            {
                var durInfo = st.MaxDurationDeltaMs.HasValue ? $" | maxDurDelta={st.MaxDurationDeltaMs:F0}ms" : string.Empty;
                Console.WriteLine($"    Status {st.StatusId,4} ({st.Name,-8}): {st.MatchedEvents,2}/{st.TotalEvents,2} ({st.AccuracyPct,6:F2}%){durInfo}");
            }
            foreach (var v in r.CastViolations.Take(10))
                Console.WriteLine($"    [CAST VIOLATION] {v.TimeMs}ms {v.ActionId} {v.Name}: {v.Reason} (gauge={v.GaugeBefore})");
            foreach (var m in r.BuffMismatches.Take(10))
                Console.WriteLine($"    [BUFF MISMATCH]  {m.TimeMs}ms {m.EventType} {m.StatusId}({m.Name}): expected={m.Expected}, actual={m.Actual}");
        }

        return allPassed ? 0 : 2;
    }

    private static int RunExperiments(string[] args)
    {
        var asJson = args.Contains("--json");
        var sub = args.Length > 0 && !args[0].StartsWith("--") ? args[0].ToLowerInvariant() : "list";
        var store = new ExperimentStore(ExperimentsDir);

        switch (sub)
        {
            case "list":
            {
                var all = store.ListAll();
                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(all, JsonOpts));
                    return 0;
                }
                foreach (var e in all)
                {
                    Console.WriteLine($"  {e.Id} | {e.Status,-13} | {e.Author,-5} | EP/s={e.CompositeEpPerSecond,7:F2} | {e.Name} | {e.HumanReviewNote}");
                }
                return 0;
            }
            case "feedback":
            {
                var fb = store.GetHumanFeedback();
                Console.WriteLine(JsonSerializer.Serialize(fb, JsonOpts));
                return 0;
            }
            case "brief":
            {
                var id = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
                var brief = store.BuildAiOptimizationBrief(id);
                Console.WriteLine(asJson ? JsonSerializer.Serialize(new { brief }, JsonOpts) : brief);
                return 0;
            }
            case "promote":
            {
                if (args.Length < 2) throw new ArgumentException("用法: exp promote <expId> [note]");
                var note = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : null;
                var promoted = store.ApproveAndPromoteBaseline(args[1], note);
                Console.WriteLine(asJson ? JsonSerializer.Serialize(promoted, JsonOpts) : $"已晋升基线: {promoted.Id}");
                return 0;
            }
            case "reject":
            {
                if (args.Length < 2) throw new ArgumentException("用法: exp reject <expId> <reason>");
                var reason = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : "人工驳回";
                var rejected = store.Reject(args[1], reason);
                Console.WriteLine(asJson ? JsonSerializer.Serialize(rejected, JsonOpts) : $"已驳回: {rejected.Id} ({rejected.HumanReviewNote})");
                return 0;
            }
            default:
                throw new ArgumentException($"未知 exp 子命令: {sub}");
        }
    }

    private static async Task<int> RunLiveStatsAsync(string[] args)
    {
        var asJson = args.Contains("--json");
        var endpoint = GetArg(args, "--endpoint", string.Empty);
        var client = new DalamudMcpClient(string.IsNullOrWhiteSpace(endpoint) ? null : endpoint);
        var snap = await client.ReadLivePlayerSnapshotAsync();

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(snap, JsonOpts));
            return snap.Available ? 0 : 2;
        }

        if (!snap.Available)
        {
            Console.WriteLine($"[未连接] {snap.Error} ({snap.Endpoint})");
            return 2;
        }

        Console.WriteLine($"[卫月 MCP 已连接] {snap.Endpoint}");
        Console.WriteLine($"职业: {snap.ClassJobName} (ID={snap.ClassJobId}) Lv{snap.EffectiveLevel}/{snap.Level}");
        Console.WriteLine($"SkS={snap.SkillSpeed} | Crit={snap.CriticalHit} | DH={snap.DirectHit} | Det={snap.Determination} | Ten={snap.Tenacity} | Delay={snap.WeaponDelayMs}ms");
        return 0;
    }

    private static int RunExtract(string[] args)
    {
        var sqpack = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : DefaultSqpack;
        if (string.IsNullOrWhiteSpace(sqpack))
            throw new ArgumentException("请传入本地 FFXIV sqpack 目录路径，或设置环境变量 PROMESIM_SQPACK_PATH。用法: extract <sqpackPath> [outJson]");

        var outPath = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : DefaultSnapshotPath;

        var jobs = new HashSet<byte> { 1, 3, 19, 21, 32, 43 };
        var extraActions = new HashSet<uint>
        {
            // WAR
            31, 37, 42, 45, 46, 41, 16462, 49, 3549, 51, 3550, 16465, 16463, 25753, 36925,
            38, 7389, 52, 7386, 7387, 25752, 36924, 7533,
            // PLD
            9, 15, 21, 3539, 7381, 16457, 16, 24, 3538, 16460, 36918, 36919, 7384, 16458, 16459,
            25748, 25749, 25750, 36922, 20, 28, 32065, 23, 29, 25747, 16461, 7383, 36921,
            // DRK
            3617, 3623, 3632, 3621, 16468, 3624, 7392, 7391, 36928, 36929, 36930, 36931, 36932,
            16467, 16470, 16466, 16469, 3625, 7390, 3643, 3639, 3641, 25757, 25755, 16472, 7393, 3629, 32067, 36926,
            17904, 17905, 17906, 17907, 17908, 17909, 17910, 25881, 36933,
        };
        var extraStatuses = new HashSet<uint>
        {
            // WAR
            2677, 1897, 1177, 2663, 2624, 3833, 3834, 3901, 91, 409, 2678, 735, 89, 3832, 87, 1191, 1193, 1209,
            // PLD
            76, 79, 248, 1368, 1902, 2673, 3019, 3827, 3828, 3831, 3847, 1175,
            // DRK
            742, 743, 749, 1178, 1972, 3836, 3837,
            // 爆发药与通用团辅
            49, 141, 786, 1182, 1185, 1297, 1822, 1825, 1848, 1878, 2599, 2703, 2964, 3685, 3887, 638, 1221
        };

        var extractor = new LuminaSnapshotExtractor();
        var snap = extractor.Extract(sqpack, jobs, extraActions, extraStatuses);
        extractor.SaveSnapshot(snap, outPath);

        var versionedPath = Path.Combine(Path.GetDirectoryName(outPath)!, $"snapshot_{snap.GameBuildVersion}.json");
        if (!string.Equals(outPath, versionedPath, StringComparison.OrdinalIgnoreCase))
            extractor.SaveSnapshot(snap, versionedPath);

        Console.WriteLine($"[Extract OK] Build={snap.GameBuildVersion} Lang={snap.Language} Actions={snap.Actions.Count} Statuses={snap.Statuses.Count} Traits={snap.Traits.Count}");
        return 0;
    }

    private static int RunDiff(string[] args)
    {
        if (args.Length < 2) throw new ArgumentException("用法: diff <oldSnapshot.json> <newSnapshot.json>");
        var oldSnap = LuminaSnapshotExtractor.LoadSnapshot(args[0]);
        var newSnap = LuminaSnapshotExtractor.LoadSnapshot(args[1]);
        var report = SnapshotDiffEngine.Compare(oldSnap, newSnap);

        if (args.Contains("--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(report, JsonOpts));
            return 0;
        }

        Console.WriteLine($"=== Patch Diff: {report.OldBuild} -> {report.NewBuild} (变更: {report.ActionChanges.Count}) ===");
        foreach (var ch in report.ActionChanges)
            Console.WriteLine($"  [{ch.ChangeKind,-8}] {ch.ActionId,-6} {ch.Name} : {string.Join("; ", ch.ChangedFields)}");
        return 0;
    }

    private static int RunSimulation(string[] args)
    {
        var asJson = args.Contains("--json");
        var jobKey = GetArg(args, "--job", "WAR").Trim().ToUpperInvariant();
        var adapterArg = GetArg(args, "--adapter", string.Empty);
        var encounterKind = GetArg(args, "--encounter", "raid");
        var level = int.Parse(GetArg(args, "--level", "100"));
        var sks = int.Parse(GetArg(args, "--sks", "420"));
        var durationSec = int.Parse(GetArg(args, "--duration", "600"));
        var plugins = CreatePluginRegistry(args);
        var plugin = plugins.Resolve(jobKey, adapterArg);
        var openerArg = GetArg(args, "--opener", plugin.GetDefaultOpener(jobKey));
        var htmlPath = GetArg(args, "--html", string.Empty);
        var potion = !args.Contains("--no-potion");
        var prePullGapCloser = args.Contains("--countdown-onslaught") || args.Contains("--prepull-gapcloser");

        var snapshot = File.Exists(DefaultSnapshotPath) ? LuminaSnapshotExtractor.LoadSnapshot(DefaultSnapshotPath) : null;
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDataDir, jobKey);
        var encounter = ResolveEncounter(args, encounterKind, durationSec);
        var effectiveLevel = HasArg(args, "--level") ? level : encounter.Level;
        var stats = HasArg(args, "--sks") || !HasArg(args, "--timeline")
            ? new PlayerStats { Level = effectiveLevel, JobId = rules.JobId, SkillSpeed = sks }
            : PlayerStats.CreateDefaultForLevel(effectiveLevel, rules.JobId);

        if (!HasArg(args, "--opener") && effectiveLevel < 100)
        {
            var levelOpener = effectiveLevel <= 70 ? "lv70" : effectiveLevel <= 80 ? "lv80" : "lv90";
            if (plugin.BuildSweepPresets(jobKey, potion).Any(p => string.Equals(p.OpenerKey, levelOpener, StringComparison.OrdinalIgnoreCase)))
                openerArg = levelOpener;
        }

        var jobModule = registry.CreateModule(jobKey);
        var label = $"{plugin.DisplayName}-{jobKey} (Lv{effectiveLevel}, SkS={stats.SkillSpeed}, Opener={openerArg}, Pot={potion})";
        var world = new SimWorld(stats, encounter, rules, snapshot);
        var driver = plugin.CreateDriver(jobKey, jobModule, new AcrDriverOptions
        {
            Label = label,
            Opener = openerArg,
            EnablePotion = potion,
            PrePullGapCloser = prePullGapCloser,
        });
        var report = new SimulationEngine().Run(world, jobModule, driver, recordTimeline: true);
        var diags = RotationLossAnalyzer.Analyze(report, encounter, rules, plugin.GetDiagnosticSourceHints(jobKey));

        if (!string.IsNullOrWhiteSpace(htmlPath))
            HtmlTimelineExporter.Export(report, htmlPath);

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { adapterId = plugin.AdapterId, report, diagnostics = diags }, JsonOpts));
            return 0;
        }

        Console.WriteLine($"=== {report.DriverName} [{plugin.AdapterId}] ===");
        Console.WriteLine($"副本: {report.EncounterName} | Lv{report.Level} | SkS={report.SkillSpeed} (GCD {report.GcdMs / 1000.0:F2}s)");
        Console.WriteLine($"EP/s: {report.EffectivePotencyPerSecond:F2} | 总EP: {report.TotalEffectivePotency:N1} | 团辅占比: {report.RaidBuffEffectivePotencyShare:F1}% | GCD覆盖: {report.GcdUptimePercent:F2}% | Clip: {report.TotalClipMs}ms | 溢出: {report.GaugeOvercapTotal}");
        return 0;
    }

    private static int RunSweep(string[] args)
    {
        var jobKey = GetArg(args, "--job", "WAR").Trim().ToUpperInvariant();
        var adapterArg = GetArg(args, "--adapter", string.Empty);
        var encounterKind = GetArg(args, "--encounter", "raid");
        var durationSec = int.Parse(GetArg(args, "--duration", "600"));
        var potion = !args.Contains("--no-potion");
        var snapshot = File.Exists(DefaultSnapshotPath) ? LuminaSnapshotExtractor.LoadSnapshot(DefaultSnapshotPath) : null;
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDataDir, jobKey);
        var encounter = ResolveEncounter(args, encounterKind, durationSec);

        var plugins = CreatePluginRegistry(args);
        var plugin = plugins.Resolve(jobKey, adapterArg);
        var presets = plugin.BuildSweepPresets(jobKey, potion);
        if (presets.Count == 0)
        {
            var defOpener = plugin.GetDefaultOpener(jobKey);
            presets = [new($"默认({defOpener})", defOpener, new AcrDriverOptions { Opener = defOpener, EnablePotion = potion })];
        }

        var sksTiers = new[] { 420, 610, 840, 1120 };
        var candidates = new List<(string Label, AcrDriverOptions Config, PlayerStats Stats)>();
        foreach (var sks in sksTiers)
        {
            var stats = new PlayerStats { JobId = rules.JobId, SkillSpeed = sks };
            var gcd = FfxivDamageMath.ComputeGcdMs(2500, sks, 100, 0, snapshot);
            foreach (var preset in presets)
            {
                var label = $"GCD={gcd / 1000.0:F2}s(SkS={sks}) | {preset.LabelSuffix}";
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
                candidates.Add((label, opts, stats));
            }
        }

        var ranked = RotationOptimizer.SweepParallel(
            candidates,
            encounter,
            rules,
            snapshot,
            () => registry.CreateModule(jobKey),
            cfg => plugin.CreateDriver(jobKey, registry.CreateModule(jobKey), cfg));

        if (args.Contains("--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(ranked.Select((r, i) => new
            {
                rank = i + 1,
                adapterId = plugin.AdapterId,
                r.Label,
                epPerSec = System.Math.Round(r.Report.EffectivePotencyPerSecond, 2),
                clipMs = r.Report.TotalClipMs,
                overcap = r.Report.GaugeOvercapTotal,
            }), JsonOpts));
            return 0;
        }

        for (var i = 0; i < ranked.Count; i++)
            Console.WriteLine($"{i + 1,-3} {ranked[i].Report.EffectivePotencyPerSecond,8:F2} EP/s | {ranked[i].Label}");
        return 0;
    }

    private static int RunOptimize(string[] args)
    {
        var jobKey = GetArg(args, "--job", "WAR").Trim().ToUpperInvariant();
        var encounterKind = GetArg(args, "--encounter", "raid");
        var durationSec = int.Parse(GetArg(args, "--duration", "180"));
        var sks = int.Parse(GetArg(args, "--sks", "420"));
        var beam = int.Parse(GetArg(args, "--beam", "48"));
        var usePotion = args.Contains("--potion");

        var snapshot = File.Exists(DefaultSnapshotPath) ? LuminaSnapshotExtractor.LoadSnapshot(DefaultSnapshotPath) : null;
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDataDir, jobKey);
        var encounter = ResolveEncounter(args, encounterKind, durationSec);
        var stats = HasArg(args, "--sks") || !HasArg(args, "--timeline")
            ? new PlayerStats { Level = encounter.Level, JobId = rules.JobId, SkillSpeed = sks }
            : PlayerStats.CreateDefaultForLevel(encounter.Level, rules.JobId);

        var optResult = RotationOptimizer.SearchBestSequence(
            stats,
            encounter,
            rules,
            registry.CreateModule(jobKey),
            snapshot,
            new BeamSearchOptions(BeamWidth: beam, MaxSteps: 0, EnablePotion: usePotion));
        if (args.Contains("--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                optResult.EvaluatedStates,
                elapsedMs = optResult.Elapsed.TotalMilliseconds,
                epPerSec = System.Math.Round(optResult.BestReport.EffectivePotencyPerSecond, 2),
                timeline = optResult.BestReport.Timeline.Take(30),
                tail = optResult.BestReport.Timeline.TakeLast(8),
            }, JsonOpts));
            return 0;
        }

        Console.WriteLine($"BeamSearch ({jobKey}, Lv{encounter.Level}, 时长 {encounter.DurationMs / 1000.0:F1}s): EP/s={optResult.BestReport.EffectivePotencyPerSecond:F2} ({optResult.EvaluatedStates} states, {optResult.Elapsed.TotalMilliseconds:F0} ms)");
        var tail = string.Join(" -> ", optResult.BestReport.Timeline.TakeLast(6).Select(c => $"{c.Name}@{c.TimeMs / 1000.0:F1}s"));
        if (!string.IsNullOrEmpty(tail))
            Console.WriteLine($"  收尾序列: {tail}");
        return 0;
    }

    private static async Task<int> RunTimelineAsync(string[] args)
    {
        var asJson = args.Contains("--json");
        var sub = args.Length > 0 && !args[0].StartsWith("--") ? args[0].ToLowerInvariant() : "list";
        var rest = args.Length > 0 && !args[0].StartsWith("--") ? args.Skip(1).ToArray() : args;

        switch (sub)
        {
            case "list":
            {
                var items = new List<EncounterTimelineSummary>();
                if (Directory.Exists(EncountersDir))
                {
                    foreach (var file in Directory.GetFiles(EncountersDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                    {
                        var doc = EncounterTimelineCodec.LoadJsonFile(file);
                        items.Add(EncounterTimelineCodec.Summarize(doc));
                    }
                }

                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(items, JsonOpts));
                    return 0;
                }

                Console.WriteLine($"=== 已保存副本时间轴 ({items.Count}) ===");
                foreach (var item in items)
                {
                    var dutyTag = string.IsNullOrWhiteSpace(item.DutyKey) ? item.Category : item.DutyKey.ToUpperInvariant();
                    Console.WriteLine($"  {item.Id,-20} | Lv{item.Level,-3} | {dutyTag,-8} | {item.DurationSec,6:F1}s | 输出 {item.UptimePct,5:F1}% | 上天={item.DowntimeCount} | 团辅={item.RaidBuffWindowCount,2} | {item.Name}");
                }
                return 0;
            }

            case "inspect":
            {
                var target = rest.FirstOrDefault(a => !a.StartsWith("--"))
                    ?? throw new ArgumentException("用法: timeline inspect <path-or-id> [--json]");
                var doc = LoadTimelineDocument(target);
                var summary = EncounterTimelineCodec.Summarize(doc);
                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { summary, document = doc }, JsonOpts));
                    return 0;
                }

                Console.WriteLine($"=== 时间轴: {summary.Name} ({summary.Id}) ===");
                Console.WriteLine($"等级: Lv{summary.Level} | 分类: {summary.Category} ({summary.DutyName}) | 来源: {summary.Source} | 时长: {summary.DurationSec:F1}s | 有效输出: {summary.UptimeSec:F1}s ({summary.UptimePct:F1}%) | 团辅窗口: {summary.RaidBuffWindowCount}");
                foreach (var dt in doc.Downtimes)
                    Console.WriteLine($"  [上天/{dt.Kind}] {dt.StartSec:F1}s -> {dt.EndSec:F1}s ({dt.Label})");
                foreach (var ph in doc.Phases)
                    Console.WriteLine($"  [阶段] {ph.StartSec:F1}s -> {ph.EndSec:F1}s | {ph.Name} | 权重={ph.DamageWeight:F2}");
                return 0;
            }

            case "import-cactbot":
            {
                var filePath = rest.FirstOrDefault(a => !a.StartsWith("--"))
                    ?? throw new ArgumentException("用法: timeline import-cactbot <file.txt> [--id <id>] [--name <name>] [--duration <sec>] [--out <path>] [--json]");
                var resolved = ResolveExistingPath(filePath);
                var text = await File.ReadAllTextAsync(resolved);
                var name = GetArg(rest, "--name", Path.GetFileNameWithoutExtension(resolved));
                var durArg = GetArg(rest, "--duration", string.Empty);
                double? durOverride = double.TryParse(durArg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dv) ? dv : null;

                var doc = EncounterTimelineCodec.ParseCactbotTimeline(text, name, durOverride);
                return SaveAndPrintImportedTimeline(doc, rest, asJson, Path.GetFileNameWithoutExtension(resolved));
            }

            case "import-replay":
            {
                var filePath = rest.FirstOrDefault(a => !a.StartsWith("--"))
                    ?? throw new ArgumentException("用法: timeline import-replay <fflogs_replay.json> [--id <id>] [--infer-downtime-sec <sec>] [--out <path>] [--json]");
                var resolved = ResolveExistingPath(filePath);
                var ds = FflogsReplayDataset.LoadFromFile(resolved);
                var gapArg = GetArg(rest, "--infer-downtime-sec", string.Empty);
                double? gapSec = double.TryParse(gapArg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gv) ? gv : null;

                var doc = EncounterTimelineCodec.FromFflogsReplayDataset(ds, gapSec);
                var fallbackId = $"{ds.Metadata.ReportCode}_f{ds.Metadata.FightId}".Trim('_').ToLowerInvariant();
                return SaveAndPrintImportedTimeline(doc, rest, asJson, string.IsNullOrWhiteSpace(fallbackId) ? Path.GetFileNameWithoutExtension(resolved) : fallbackId);
            }

            case "import-fflogs":
            {
                var report = GetArg(rest, "--report", string.Empty);
                var fightStr = GetArg(rest, "--fight", string.Empty);
                if (string.IsNullOrWhiteSpace(report) || !int.TryParse(fightStr, out var fightId))
                    throw new ArgumentException("用法: timeline import-fflogs --report <code> --fight <id> [--actor <id>] [--api-key <key>] [--id <id>] [--out <path>] [--json]");

                var actorStr = GetArg(rest, "--actor", string.Empty);
                int? actorId = int.TryParse(actorStr, out var aid) ? aid : null;
                var apiKey = GetArg(rest, "--api-key", string.Empty);

                using var client = new FflogsV1Client(string.IsNullOrWhiteSpace(apiKey) ? null : apiKey);
                var doc = await FflogsEncounterExtractor.ExtractFromFightAsync(client, report, fightId, actorId);
                var lvArg = GetArg(rest, "--level", string.Empty);
                if (int.TryParse(lvArg, out var lvOverride) && lvOverride is >= 1 and <= 100)
                    doc.Level = lvOverride;
                var dutyArg = GetArg(rest, "--duty", string.Empty);
                if (!string.IsNullOrWhiteSpace(dutyArg))
                    doc.DutyKey = dutyArg.Trim().ToLowerInvariant();
                var dutyNameArg = GetArg(rest, "--duty-name", string.Empty);
                if (!string.IsNullOrWhiteSpace(dutyNameArg))
                    doc.DutyName = dutyNameArg.Trim();
                var catArg = GetArg(rest, "--category", string.Empty);
                if (!string.IsNullOrWhiteSpace(catArg))
                    doc.Category = catArg.Trim();
                return SaveAndPrintImportedTimeline(doc, rest, asJson, $"{report}_f{fightId}".ToLowerInvariant());
            }

            case "extract-damage":
            {
                var report = GetArg(rest, "--report", string.Empty);
                var fightStr = GetArg(rest, "--fight", string.Empty);
                if (string.IsNullOrWhiteSpace(report) || !int.TryParse(fightStr, out var fightId))
                    throw new ArgumentException("用法: timeline extract-damage --report <code> --fight <id> [--id <id>] [--out <path>] [--api-key <key>] [--json]");

                var apiKey = GetArg(rest, "--api-key", string.Empty);
                using var client = new FflogsV1Client(string.IsNullOrWhiteSpace(apiKey) ? null : apiKey);
                var dmgDoc = await FflogsDamageExtractor.ExtractFromFightAsync(client, report, fightId);

                var idArg = GetArg(rest, "--id", string.Empty);
                dmgDoc.Id = SanitizeTimelineId(!string.IsNullOrWhiteSpace(idArg) ? idArg : dmgDoc.Id);
                var outArg = GetArg(rest, "--out", string.Empty);
                var outPath = string.IsNullOrWhiteSpace(outArg)
                    ? Path.Combine(DamageDir, $"{dmgDoc.Id}.damage.json")
                    : (Path.IsPathRooted(outArg) ? outArg : Path.Combine(RepoRoot, outArg));

                EncounterDamageTimeline.SaveJsonFile(dmgDoc, outPath);
                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { savedPath = outPath, eventCount = dmgDoc.Events.Count, document = dmgDoc }, JsonOpts));
                    return 0;
                }

                Console.WriteLine($"[Damage Timeline Saved] {outPath}");
                Console.WriteLine($"  ID={dmgDoc.Id} | Lv{dmgDoc.Level} | {dmgDoc.Name} | 机制波次={dmgDoc.Events.Count} | 平A={dmgDoc.AutoAttacks.TotalHits}次 (T中位原伤={dmgDoc.AutoAttacks.MedianTankRawDamage:N0})");
                return 0;
            }

            case "inspect-damage":
            {
                var target = rest.FirstOrDefault(a => !a.StartsWith("--"))
                    ?? throw new ArgumentException("用法: timeline inspect-damage <path-or-id> [--min-raw <n>] [--top <n>] [--json]");
                var dmgPath = ResolveDamageTimelinePath(target);
                var dmgDoc = EncounterDamageTimeline.LoadJsonFile(dmgPath);
                var minRaw = int.Parse(GetArg(rest, "--min-raw", "0"));
                var topN = int.Parse(GetArg(rest, "--top", "40"));

                var filtered = dmgDoc.Events
                    .Where(e => System.Math.Max(e.NonTankRawDamage, e.TankRawDamage) >= minRaw)
                    .Take(topN)
                    .ToList();

                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { dmgDoc.Id, dmgDoc.Name, dmgDoc.Level, dmgDoc.AutoAttacks, events = filtered }, JsonOpts));
                    return 0;
                }

                Console.WriteLine($"=== Boss 伤害轴: {dmgDoc.Name} (Lv{dmgDoc.Level}, {dmgDoc.DurationSec:F1}s) ===");
                Console.WriteLine($"阵容: {string.Join(", ", dmgDoc.PartyJobs)}");
                Console.WriteLine($"平A: {dmgDoc.AutoAttacks.TotalHits} 次 | 间隔 ~{dmgDoc.AutoAttacks.AverageIntervalSec:F2}s | T中位原伤 {dmgDoc.AutoAttacks.MedianTankRawDamage:N0} (峰值 {dmgDoc.AutoAttacks.MaxTankRawDamage:N0})");
                Console.WriteLine($"总机制波次: {dmgDoc.Events.Count} (筛选 >= {minRaw:N0} 显示 {filtered.Count} 条):");
                foreach (var ev in filtered)
                {
                    Console.WriteLine($"  {ev.SnapshotSec,6:F1}s->{ev.HitSec,6:F1}s | {ev.Category,-13} | {ev.DamageType,-8} | 非T原伤={ev.NonTankRawDamage,7:N0} | T原伤={ev.TankRawDamage,9:N0} | 实伤倍率={ev.ObservedMultiplier:F2} | {ev.AbilityName} ({ev.AbilityId})");
                }
                return 0;
            }

            case "aggregate-damage":
            {
                if (!Directory.Exists(DamageDir))
                    throw new DirectoryNotFoundException($"未找到伤害轴目录：{DamageDir}");

                var timelines = Directory.GetFiles(DamageDir, "*.damage.json")
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(EncounterDamageTimeline.LoadJsonFile)
                    .ToList();

                var catalog = BossSkillCatalogAggregator.BuildFromTimelines(timelines);
                var outArg = GetArg(rest, "--out", string.Empty);
                var outPath = string.IsNullOrWhiteSpace(outArg)
                    ? Path.Combine(DamageDir, "ultimate_boss_skills.json")
                    : (Path.IsPathRooted(outArg) ? outArg : Path.Combine(RepoRoot, outArg));

                UltimateBossSkillCatalog.SaveJsonFile(catalog, outPath);
                if (asJson)
                {
                    Console.WriteLine(UltimateBossSkillCatalog.SerializeJson(catalog));
                    return 0;
                }

                Console.WriteLine($"[Cross-Log Boss Skill Catalog Saved] {outPath}");
                Console.WriteLine("  Duty | Name                 | Lv  | Logs | Unique | Guaranteed | Partial/RNG | Recommended Log");
                foreach (var d in catalog.Duties)
                {
                    Console.WriteLine($"  {d.DutyKey,-4} | {d.DutyName,-20} | {d.Level,3} | {d.LogCount,4} | {d.TotalUniqueSkills,6} | {d.GuaranteedSkillsCount,10} | {d.PartialOrRngSkillsCount,11} | {d.RecommendedLogId}");
                }
                foreach (var d in catalog.Duties.Where(x => x.PartialOrRngSkillsCount > 0))
                {
                    var samples = d.Skills.Where(s => s.IsPartialCoverage)
                        .OrderByDescending(s => System.Math.Max(s.NonTankRawMax, s.TankRawMax))
                        .Take(6)
                        .Select(s => $"{s.AbilityName}({s.SeenInLogsCount}/{s.TotalLogsCount}, 非T={s.NonTankRawMax:N0}/T={s.TankRawMax:N0})");
                    Console.WriteLine($"  [{d.DutyKey.ToUpperInvariant()} 部分/RNG 技能] {string.Join("; ", samples)}");
                }
                return 0;
            }

            default:
                throw new ArgumentException($"未知 timeline 子命令: {sub}");
        }
    }

    private static int SaveAndPrintImportedTimeline(EncounterTimelineDocument doc, string[] args, bool asJson, string fallbackId)
    {
        var idArg = GetArg(args, "--id", string.Empty);
        doc.Id = SanitizeTimelineId(!string.IsNullOrWhiteSpace(idArg) ? idArg : (string.IsNullOrWhiteSpace(doc.Id) ? fallbackId : doc.Id));
        var outArg = GetArg(args, "--out", string.Empty);
        var outPath = string.IsNullOrWhiteSpace(outArg)
            ? Path.Combine(EncountersDir, $"{doc.Id}.json")
            : (Path.IsPathRooted(outArg) ? outArg : Path.Combine(RepoRoot, outArg));

        EncounterTimelineCodec.SaveJsonFile(doc, outPath);
        var summary = EncounterTimelineCodec.Summarize(doc);

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { savedPath = outPath, summary, document = doc }, JsonOpts));
            return 0;
        }

        Console.WriteLine($"[Timeline Saved] {outPath}");
        Console.WriteLine($"  ID={summary.Id} | {summary.Name} | 时长={summary.DurationSec:F1}s | 有效输出={summary.UptimePct:F1}% | 上天={summary.DowntimeCount} | 团辅窗={summary.RaidBuffWindowCount}");
        return 0;
    }

    private static int RunMitigate(string[] args)
    {
        var asJson = args.Contains("--json");
        var damageArg = GetArg(args, "--damage", string.Empty);
        if (string.IsNullOrWhiteSpace(damageArg))
            throw new ArgumentException("请提供 --damage <id-or-path> 参数。");

        var damagePath = ResolveDamageTimelinePath(damageArg);
        var damageTimeline = EncounterDamageTimeline.LoadJsonFile(damagePath);

        EncounterProfile? encounter = null;
        var timelineArg = GetArg(args, "--timeline", string.Empty);
        if (!string.IsNullOrWhiteSpace(timelineArg))
        {
            encounter = EncounterTimelineCodec.ToEncounter(LoadTimelineDocument(timelineArg));
        }
        else if (!string.IsNullOrWhiteSpace(damageTimeline.Id))
        {
            var autoPath = Path.Combine(EncountersDir, $"{damageTimeline.Id}.json");
            if (File.Exists(autoPath))
                encounter = EncounterTimelineCodec.ToEncounter(EncounterTimelineCodec.LoadJsonFile(autoPath));
        }

        if (!File.Exists(MitigationSkillsPath))
            throw new FileNotFoundException($"未找到减伤技能表：{MitigationSkillsPath}");
        var catalog = MitigationCatalog.LoadFromFile(MitigationSkillsPath);

        var options = new MitigationSolveOptions();
        var partyArg = GetArg(args, "--party", string.Empty);
        if (!string.IsNullOrWhiteSpace(partyArg))
            options.PartyJobs = partyArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        if (HasArg(args, "--squishy-hp"))
            options.SquishyMaxHp = int.Parse(GetArg(args, "--squishy-hp", "210000"));
        if (HasArg(args, "--tank-hp"))
            options.TankMaxHp = int.Parse(GetArg(args, "--tank-hp", "340000"));
        if (HasArg(args, "--margin"))
            options.SafetyMarginPct = double.Parse(GetArg(args, "--margin", "0.15"));

        var result = MitigationSolver.Solve(damageTimeline, catalog, encounter, options);

        var outArg = GetArg(args, "--out", string.Empty);
        if (!string.IsNullOrWhiteSpace(outArg))
        {
            var outPath = Path.IsPathRooted(outArg) ? outArg : Path.Combine(RepoRoot, outArg);
            MitigationPlanResult.SaveJsonFile(result, outPath);
        }

        if (asJson)
        {
            Console.WriteLine(MitigationPlanResult.SerializeJson(result));
            return 0;
        }

        var top = int.Parse(GetArg(args, "--top", "25"));
        var s = result.Summary;
        Console.WriteLine($"=== 自动减伤与排奶方案: {s.TimelineName} (Lv{s.Level}, {s.DurationSec:F1}s) ===");
        Console.WriteLine($"阵容: {string.Join(" / ", s.PartySlots)}");
        Console.WriteLine($"血量基准: 非坦 {s.SquishyMaxHp:N0} | 坦克 {s.TankMaxHp:N0} | 安全冗余 {s.SafetyMarginPct * 100:F0}%");
        Console.WriteLine($"全团波次 ({s.TotalRaidCheckpoints}): 安全={s.RaidSafeCount}, 警告={s.RaidWarningCount}, 致死={s.RaidLethalCount} | 机制特殊判定={s.ScriptedMechanicCount}");
        Console.WriteLine($"坦克死刑 ({s.TotalTankCheckpoints}): 安全={s.TankSafeCount}, 警告={s.TankWarningCount}, 致死={s.TankLethalCount}");
        Console.WriteLine($"排轴统计: 总技能={s.TotalScheduledCasts} | 治疗 GCD 税={s.HealerGcdTaxCount:F1} | 提前施放={s.EarlyCastCount} | 一技多波={s.MultiWaveDoubleDipCount} | 耗时={s.ElapsedMs:F1}ms");

        Console.WriteLine($"\n--- 高压全团波次 (Top {top} by Raw) ---");
        Console.WriteLine("  Time     | Mechanic                     | Type     | Raw        | Mult  | Shield   | Net        | HP Before->After (%)       | Status  | Active Mits");
        foreach (var cp in result.Checkpoints
                     .Where(c => c.Line == "Raid" && !c.IsScriptedMechanic)
                     .OrderByDescending(c => c.RawDamage)
                     .Take(top)
                     .OrderBy(c => c.SnapshotSec))
        {
            var mits = cp.ActiveMitigations.Count > 0 ? string.Join(", ", cp.ActiveMitigations) : "-";
            var name = cp.Label.Length > 28 ? cp.Label[..28] : cp.Label;
            Console.WriteLine(
                $"  {cp.SnapshotSec,6:F1}s  | {name,-28} | {cp.DamageType,-8} | {cp.RawDamage,10:N0} | {cp.CombinedMultiplier,5:F2} | {cp.ShieldAbsorbed,8:N0} | {cp.NetDamage,10:N0} | {cp.HpBefore,7:N0}->{cp.HpAfter,7:N0} ({cp.HpAfterPct,4:F0}%) | {cp.Status,-7} | {mits}");
        }

        Console.WriteLine($"\n--- 坦克死刑波次 ({result.Checkpoints.Count(c => c.Line == "Tank")}) ---");
        foreach (var tb in result.Checkpoints.Where(c => c.Line == "Tank").Take(top))
        {
            var mits = tb.ActiveMitigations.Count > 0 ? string.Join(", ", tb.ActiveMitigations) : "-";
            Console.WriteLine(
                $"  {tb.SnapshotSec,6:F1}s  | {tb.Label,-24} | {tb.DamageType,-8} | Raw={tb.RawDamage,9:N0} -> Net={tb.NetDamage,8:N0} | {tb.Status,-7} | {mits}");
        }

        Console.WriteLine($"\n--- 代表性减伤/排奶施放 (前 {top} 条，含提前施放与一技多波) ---");
        foreach (var cast in result.Casts
                     .Where(c => c.IsEarlyCast || c.CoveredCheckpointCount >= 2 || c.GcdTax > 0)
                     .Concat(result.Casts.Where(c => !c.IsEarlyCast && c.CoveredCheckpointCount < 2 && c.GcdTax == 0))
                     .DistinctBy(c => c.CastId)
                     .Take(top)
                     .OrderBy(c => c.CastSec))
        {
            var tag = cast.IsEarlyCast ? "[提前]" : (cast.CoveredCheckpointCount >= 2 ? $"[x{cast.CoveredCheckpointCount}]" : (cast.GcdTax > 0 ? "[GCD]" : "      "));
            Console.WriteLine($"  {cast.CastSec,6:F1}s {tag,-6} {cast.MemberLabel,-8} {cast.SkillName,-14} | {cast.Reason}");
        }

        return 0;
    }

    private static EncounterProfile ResolveEncounter(string[] args, string defaultKind, int defaultDurationSec)
    {
        var timelineArg = GetArg(args, "--timeline", string.Empty);
        if (string.IsNullOrWhiteSpace(timelineArg))
            return BuildEncounter(defaultKind, defaultDurationSec * 1000L);

        var doc = LoadTimelineDocument(timelineArg);
        var profile = EncounterTimelineCodec.ToEncounter(doc);
        if (HasArg(args, "--duration"))
            profile = profile.WithDurationMs(defaultDurationSec * 1000L);
        return profile;
    }

    private static string ResolveDamageTimelinePath(string pathOrId)
    {
        var direct = Path.IsPathRooted(pathOrId) ? pathOrId : Path.Combine(RepoRoot, pathOrId);
        if (File.Exists(direct))
            return direct;

        var clean = pathOrId.EndsWith(".damage.json", StringComparison.OrdinalIgnoreCase)
            ? pathOrId
            : $"{pathOrId}.damage.json";
        var inDamage = Path.Combine(DamageDir, clean);
        if (File.Exists(inDamage))
            return inDamage;

        var inEncounters = Path.Combine(EncountersDir, clean);
        if (File.Exists(inEncounters))
            return inEncounters;

        throw new FileNotFoundException($"未找到 Boss 伤害时间轴文件或 ID：{pathOrId}");
    }

    private static EncounterTimelineDocument LoadTimelineDocument(string pathOrId)
    {
        var direct = Path.IsPathRooted(pathOrId) ? pathOrId : Path.Combine(RepoRoot, pathOrId);
        if (!File.Exists(direct))
        {
            var inEncounters = Path.Combine(EncountersDir, pathOrId.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? pathOrId : $"{pathOrId}.json");
            if (File.Exists(inEncounters))
                direct = inEncounters;
        }

        if (!File.Exists(direct))
            throw new FileNotFoundException($"未找到副本时间轴文件或 ID：{pathOrId}");

        if (direct.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            var doc = EncounterTimelineCodec.ParseCactbotTimeline(File.ReadAllText(direct), Path.GetFileNameWithoutExtension(direct));
            doc.Id = SanitizeTimelineId(Path.GetFileNameWithoutExtension(direct));
            return doc;
        }

        return EncounterTimelineCodec.LoadJsonFile(direct);
    }

    private static string ResolveExistingPath(string path)
    {
        var resolved = Path.IsPathRooted(path) ? path : Path.Combine(RepoRoot, path);
        if (!File.Exists(resolved))
            throw new FileNotFoundException($"文件不存在：{resolved}");
        return resolved;
    }

    private static string SanitizeTimelineId(string raw)
    {
        var chars = raw.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray();
        var cleaned = new string(chars).Trim('_');
        return string.IsNullOrWhiteSpace(cleaned) ? $"timeline_{DateTimeOffset.UtcNow:yyyyMMddHHmmss}" : cleaned;
    }

    private static bool HasArg(string[] args, string name)
        => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    private static BenchmarkSuiteSpec LoadSuite(string suiteId)
    {
        var path = Path.Combine(SuitesDir, $"{suiteId}.json");
        if (!File.Exists(path))
            path = Path.Combine(SuitesDir, "war_default.json");
        return BenchmarkSuiteSpec.LoadFromFile(path);
    }

    private static EncounterProfile BuildEncounter(string kind, long durationMs) => kind.ToLowerInvariant() switch
    {
        "dummy" => EncounterProfile.StandardDummy(durationMs),
        "downtime" => EncounterProfile.DowntimeRaid(durationMs),
        "raid2gcd" => new EncounterProfile
        {
            Name = $"2m 团辅 · 2GCD 开团辅 ({durationMs / 1000}s)",
            DurationMs = durationMs,
            PrePullCountdownMs = 5_000,
            PartyBuffs =
            [
                new(1878, "占卜", 5_000, 120_000, 20_000, DamageMultiplier: 1.06),
                new(1185, "义结金兰", 5_000, 120_000, 20_000, DamageMultiplier: 1.05),
                new(786, "战斗连祷", 5_000, 120_000, 20_000, CritRateBonus: 0.10),
                new(141, "战斗之声", 5_000, 120_000, 20_000, DirectHitRateBonus: 0.20),
                new(1221, "连环计", 5_500, 120_000, 20_000, CritRateBonus: 0.10),
            ],
        },
        _ => new EncounterProfile
        {
            Name = $"2m 团辅 · 3GCD 开团辅 ({durationMs / 1000}s)",
            DurationMs = durationMs,
            PrePullCountdownMs = 5_000,
            PartyBuffs =
            [
                new(1878, "占卜", 7_500, 120_000, 20_000, DamageMultiplier: 1.06),
                new(1185, "义结金兰", 7_500, 120_000, 20_000, DamageMultiplier: 1.05),
                new(786, "战斗连祷", 7_500, 120_000, 20_000, CritRateBonus: 0.10),
                new(141, "战斗之声", 7_500, 120_000, 20_000, DirectHitRateBonus: 0.20),
                new(1221, "连环计", 8_000, 120_000, 20_000, CritRateBonus: 0.10),
            ],
        },
    };

    private static string GetArg(string[] args, string name, string defaultVal)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return defaultVal;
    }

    private static List<string> GetMultiArgs(string[] args, string name)
    {
        var list = new List<string>();
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                list.Add(args[i + 1]);
        return list;
    }

    private static int UnknownCommand(string cmd) { Console.Error.WriteLine($"未知命令：{cmd}"); PrintUsage(); return 2; }

    private static void PrintUsage()
    {
        Console.WriteLine("PromeSim CLI (全部核心命令支持 --json、--adapter <id> 与 --plugin <dll|dir>)");
        Console.WriteLine("  plugins    [--plugin <path>] [--json]  列出已加载的 ACR 适配器插件");
        Console.WriteLine("  suite      [--job <21职业缩写>] [--suite <job>_default] [--adapter <id>] [--opener <name>] [--sks 420] [--live] [--save-exp <name>] [--note <text>] [--json]");
        Console.WriteLine("  diagnose   [--job <21职业缩写>] [--scenario dummy_600|raid_2gcd_600|raid_3gcd_600] [--adapter <id>] [--json]");
        Console.WriteLine("  replay     [--file <fflogs.json>] [--all] [--job <职业>] [--tolerance 120] [--json]");
        Console.WriteLine("  timeline   list | inspect <path-or-id> | import-cactbot <txt> | import-replay <json> | import-fflogs ... | extract-damage ... | inspect-damage <id> | aggregate-damage");
        Console.WriteLine("  mitigate   --damage <id-or-path> [--timeline <id-or-path>] [--party WAR,DRK,...] [--squishy-hp N] [--tank-hp N] [--out <json>] [--json]");
        Console.WriteLine("  exp        list | feedback | brief [id] | promote <id> [note] | reject <id> <reason> [--json]");
        Console.WriteLine("  live-stats [--endpoint http://127.0.0.1:18777/mcp] [--json]  从卫月 MCP 读取实时面板");
        Console.WriteLine("  extract    <sqpackPath> [outJson]");
        Console.WriteLine("  diff       <oldSnap.json> <newSnap.json> [--json]");
        Console.WriteLine("  run / sweep / optimize [--job <21职业缩写>] [--timeline <path-or-id>] [--adapter <id>] [--plugin <path>] [--json]");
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
}
