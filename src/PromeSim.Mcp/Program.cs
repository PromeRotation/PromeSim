using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PromeSim.Adapters.PromeBinary;
using PromeSim.Adapters.Sample;
using PromeSim.Core.Benchmark;
using PromeSim.Core.Data;
using PromeSim.Core.Diagnostics;
using PromeSim.Core.Engine;
using PromeSim.Core.Experiments;
using PromeSim.Core.Math;
using PromeSim.Core.Optimization;
using PromeSim.Core.Plugins;
using PromeSim.Core.Replay;
using PromeSim.Data;
using PromeSim.HostShim;
using PromeSim.Jobs;

namespace PromeSim.Mcp;

/// <summary>
/// 标准 stdio JSON-RPC 2.0 MCP Server（协议版本 2024-11-05）。
/// 让 Antigravity / Claude Code / Codex 直接调用多场景套件、扣分诊断、Beam Search、卫月实时属性与人机共享实验账本。
/// </summary>
internal static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly string RepoRoot = ResolveRepoRoot();
    private static readonly string SnapshotPath = Path.Combine(RepoRoot, "data", "snapshots", "latest.json");
    private static readonly string JobsDir = Path.Combine(RepoRoot, "data", "jobs");
    private static readonly string SuitesDir = Path.Combine(RepoRoot, "data", "suites");
    private static readonly string FflogsDir = Path.Combine(RepoRoot, "data", "fflogs");
    private static readonly string ExperimentsDir = Path.Combine(RepoRoot, "data", "experiments");

    private static GameDataSnapshot? _snapshot;
    private static ExperimentStore _store = null!;
    private static AcrPluginRegistry _plugins = null!;

    public static async Task<int> Main()
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = new UTF8Encoding(false);
        _ = SimHostScope.Current;

        if (File.Exists(SnapshotPath))
            _snapshot = LuminaSnapshotExtractor.LoadSnapshot(SnapshotPath);
        _store = new ExperimentStore(ExperimentsDir);
        _plugins = new AcrPluginRegistry();
        _plugins.RegisterBuiltIn(new SampleAcrAdapterPlugin());
        _plugins.DiscoverDefaultLocations(RepoRoot);
        PromeBinaryPluginLoader.DiscoverAndRegister(_plugins, RepoRoot);

        string? line;
        while ((line = await Console.In.ReadLineAsync()) != null)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var method = root.TryGetProperty("method", out var m) ? m.GetString() : null;
                var hasId = root.TryGetProperty("id", out var idEl);

                if (method == "notifications/initialized" || !hasId)
                    continue;

                object? result = method switch
                {
                    "initialize" => HandleInitialize(),
                    "ping" => new { },
                    "tools/list" => HandleToolsList(),
                    "tools/call" => await HandleToolCallAsync(root.GetProperty("params")),
                    _ => null,
                };

                if (result == null && method is not "initialize" and not "ping" and not "tools/list" and not "tools/call")
                {
                    WriteError(idEl, -32601, $"Method not found: {method}");
                    continue;
                }

                WriteResult(idEl, result!);
            }
            catch (Exception ex)
            {
                WriteError(null, -32603, ex.Message);
            }
        }

        return 0;
    }

    private static object HandleInitialize() => new
    {
        protocolVersion = "2024-11-05",
        capabilities = new { tools = new { listChanged = false } },
        serverInfo = new { name = "promesim-mcp", version = "1.1.0" },
        instructions = "PromeSim FFXIV offline rotation simulator & modular ACR optimization workbench. Call sim_list_adapters to verify loaded external ACR plugins and sim_get_human_feedback before optimizing.",
    };

    private static object HandleToolsList() => new
    {
        tools = new object[]
        {
            ToolDef("sim_list_adapters",
                "列出当前已加载的 ACR 适配器插件（优先使用 plugins/ 下的外部私有插件，未安装时回退内置 sample 插件）。",
                new { type = "object", properties = new { } }),

            ToolDef("sim_get_human_feedback",
                "读取当前激活基线、人类开发者最近的驳回批注与待审实验队列。AI 启动优化循环前必须先调用此工具。",
                new { type = "object", properties = new { suiteId = new { type = "string", description = "可选套件ID，默认 war_default" } } }),

            ToolDef("sim_read_live_player",
                "可选：通过本地卫月 MCP (DalamudMCP) 读取当前游戏内实机玩家等级、职业与副属性面板（技速/暴击/直击/信念/坚韧/武器间隔）。游戏未开时返回 available=false。",
                new { type = "object", properties = new { endpoint = new { type = "string", description = "可选覆盖端点，默认自动读取 DalamudMCP.json (http://127.0.0.1:18777/mcp)" } } }),

            ToolDef("sim_run_suite",
                "运行多场景基准套件（默认 war_default / pld_default / drk_default），自动对比当前基线并输出硬门禁 PASS/FAIL 与扣分诊断；可选落盘为 PendingReview 实验供人类在 Web 审阅。",
                new
                {
                    type = "object",
                    properties = new
                    {
                        job = new { type = "string", description = "职业缩写：WAR | PLD | DRK，默认 WAR" },
                        adapterId = new { type = "string", description = "可选 ACR 适配器 ID，留空时优先选外部插件，否则回退内置 sample" },
                        suiteId = new { type = "string", description = "套件ID，默认按职业自动选择 war_default / pld_default / drk_default" },
                        opener = new { type = "string", description = "起手方案名称（例如 default / lv100 / none）" },
                        enablePotion = new { type = "boolean", description = "是否开启爆发药，默认 true" },
                        prePullGapCloser = new { type = "boolean", description = "是否开启倒计时突进开怪，默认 false" },
                        reserveGapCloser = new { type = "boolean", description = "是否保留突进层数，默认 true" },
                        reservedGapCloserCharges = new { type = "integer", description = "保留突进层数 (0-3)，默认 1" },
                        buffRefreshLeftSec = new { type = "number", description = "常驻增伤续补剩余秒数，默认 15" },
                        skillSpeed = new { type = "integer", description = "技速，默认 420 (2.50s)" },
                        useDalamudStats = new { type = "boolean", description = "是否尝试从卫月 MCP 读取当前游戏实时面板" },
                        compareBaseline = new { type = "boolean", description = "是否与当前基线做硬门禁评估，默认 true" },
                        saveAsExperiment = new { type = "boolean", description = "是否保存为实验记录（同步出现在人类 Web 总控台），默认 false" },
                        experimentName = new { type = "string", description = "实验名称" },
                        authorNote = new { type = "string", description = "AI 改动说明与优化思路" },
                    },
                }),

            ToolDef("sim_diagnose",
                "对单个场景运行当前 ACR 适配器并输出确定性扣分诊断清单（裸打未连击、爆发不完整、常驻增伤断档、团辅边缘错失、卡GCD、量谱溢出及源码线索）。",
                new
                {
                    type = "object",
                    properties = new
                    {
                        job = new { type = "string", description = "WAR | PLD | DRK，默认 WAR" },
                        adapterId = new { type = "string", description = "可选适配器 ID" },
                        scenarioId = new { type = "string", description = "dummy_600 | raid_2gcd_600 | raid_3gcd_600，默认 raid_3gcd_600" },
                        opener = new { type = "string", description = "起手方案" },
                        enablePotion = new { type = "boolean", description = "默认 true" },
                        skillSpeed = new { type = "integer", description = "默认 420" },
                    },
                }),

            ToolDef("sim_optimize",
                "对指定场景运行 Beam Search 寻找理论最佳技能序列，并与当前 ACR 适配器同条件对比，返回 EP/s 差距与理论最优前 25 步。",
                new
                {
                    type = "object",
                    properties = new
                    {
                        job = new { type = "string", description = "WAR | PLD | DRK，默认 WAR" },
                        adapterId = new { type = "string", description = "可选适配器 ID" },
                        scenarioId = new { type = "string", description = "dummy_600 | raid_2gcd_600 | raid_3gcd_600，默认 raid_3gcd_600" },
                        durationSec = new { type = "integer", description = "搜索时长秒数 (60-240)，默认 180" },
                        skillSpeed = new { type = "integer", description = "默认 420" },
                        beamWidth = new { type = "integer", description = "默认 48" },
                    },
                }),

            ToolDef("sim_list_experiments",
                "列出人机共享实验账本中的所有实验记录及审批状态。",
                new { type = "object", properties = new { limit = new { type = "integer", description = "最多返回条数，默认 20" } } }),

            ToolDef("sim_get_brief",
                "生成面向 AI 的紧凑 Markdown 优化任务简报（含基线各场景成绩、Top 扣分项与人类历史驳回规则）。",
                new { type = "object", properties = new { experimentId = new { type = "string", description = "可选指定实验ID，默认当前基线" } } }),

            ToolDef("sim_replay_fflogs",
                "将脱敏 FFLogs 实战日志按毫秒时间戳回放进 PromeSim 内核，输出技能合法率与自身 Buff/层数状态机对齐准确率。",
                new
                {
                    type = "object",
                    properties = new
                    {
                        file = new { type = "string", description = "可选回放 JSON 路径，未填则自动取 data/fflogs 下第一个样本" },
                        toleranceMs = new { type = "integer", description = "冷却/帧抖动容差毫秒数，默认 120" },
                    },
                }),
        },
    };

    private static async Task<object> HandleToolCallAsync(JsonElement p)
    {
        var name = p.GetProperty("name").GetString() ?? string.Empty;
        var args = p.TryGetProperty("arguments", out var a) ? a : default;

        object payload = name switch
        {
            "sim_list_adapters" => new { adapters = _plugins.ListAdapters(), warnings = _plugins.Warnings },
            "sim_get_human_feedback" => _store.GetHumanFeedback(GetStr(args, "suiteId", null)),
            "sim_read_live_player" => await new DalamudMcpClient(GetStr(args, "endpoint", null)).ReadLivePlayerSnapshotAsync(),
            "sim_run_suite" => await RunSuiteToolAsync(args),
            "sim_diagnose" => RunDiagnoseTool(args),
            "sim_optimize" => RunOptimizeTool(args),
            "sim_list_experiments" => _store.ListAll().Take(GetInt(args, "limit", 20)).ToList(),
            "sim_get_brief" => new { brief = _store.BuildAiOptimizationBrief(GetStr(args, "experimentId", null)) },
            "sim_replay_fflogs" => RunReplayTool(args),
            _ => throw new InvalidOperationException($"Unknown tool: {name}"),
        };

        var text = JsonSerializer.Serialize(payload, JsonOpts);
        return new
        {
            content = new[] { new { type = "text", text } },
            isError = false,
        };
    }

    private static async Task<object> RunSuiteToolAsync(JsonElement args)
    {
        var jobKey = GetStr(args, "job", string.Empty)!.Trim().ToUpperInvariant();
        var adapterId = GetStr(args, "adapterId", null);
        var suiteArg = GetStr(args, "suiteId", string.Empty)!;
        var suiteId = !string.IsNullOrWhiteSpace(suiteArg)
            ? suiteArg
            : (!string.IsNullOrWhiteSpace(jobKey) ? $"{jobKey.ToLowerInvariant()}_default" : "war_default");
        var suite = LoadSuite(suiteId);
        if (string.IsNullOrWhiteSpace(jobKey))
            jobKey = string.IsNullOrWhiteSpace(suite.JobAbbreviation) ? "WAR" : suite.JobAbbreviation.ToUpperInvariant();

        var plugin = _plugins.Resolve(jobKey, adapterId);
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDir, jobKey);
        var statsSource = "Default";
        var baseStats = new PlayerStats { JobId = rules.JobId, SkillSpeed = GetInt(args, "skillSpeed", 420) };

        if (GetBool(args, "useDalamudStats", false))
        {
            var live = await new DalamudMcpClient().ReadLivePlayerSnapshotAsync();
            if (live.Available && live.LoggedIn)
            {
                baseStats = live.ToPlayerStats(baseStats);
                statsSource = $"DalamudMCP ({live.ClassJobName} Lv{live.EffectiveLevel})";
            }
        }

        var openerStr = GetStr(args, "opener", plugin.GetDefaultOpener(jobKey))!;
        var enablePot = GetBool(args, "enablePotion", true);
        var prePull = GetBool(args, "prePullGapCloser", GetBool(args, "prePullOnslaught", false));
        var reserve = GetBool(args, "reserveGapCloser", GetBool(args, "reserveOnslaught", true));
        var reservedCharges = GetInt(args, "reservedGapCloserCharges", GetInt(args, "onslaughtReservedCharges", 1));
        var refreshLeft = (float)GetDouble(args, "buffRefreshLeftSec", GetDouble(args, "surgingRefreshLeft", 15.0));

        var label = $"{plugin.DisplayName}-{jobKey} ({openerStr})";
        var driverOptions = new AcrDriverOptions
        {
            Label = label,
            Opener = openerStr,
            EnablePotion = enablePot,
            PrePullGapCloser = prePull,
            ReserveGapCloser = reserve,
            ReservedGapCloserCharges = reservedCharges,
            BuffRefreshLeftSec = refreshLeft,
        };

        var compareBaseline = GetBool(args, "compareBaseline", true);
        var baseline = compareBaseline ? _store.GetActiveBaseline(suite.SuiteId) : null;

        var runResult = BenchmarkSuiteRunner.RunSuite(
            suite,
            baseStats,
            rules,
            _snapshot,
            () => registry.CreateModule(jobKey),
            (_, mod) => plugin.CreateDriver(jobKey, mod, driverOptions),
            baseline?.Id,
            baseline?.Name,
            baseline?.Scenarios,
            baseline?.CompositeEpPerSecond);

        ExperimentRecord? saved = null;
        if (GetBool(args, "saveAsExperiment", false))
        {
            var repoInfo = plugin.InspectSourceRepo();
            var rec = new ExperimentRecord
            {
                Name = GetStr(args, "experimentName", $"AI-{DateTimeOffset.Now:MMdd-HHmm}")!,
                Author = "AI",
                Status = baseline == null ? "Baseline" : "PendingReview",
                SuiteId = suite.SuiteId,
                SuiteName = suite.Name,
                StatsSource = statsSource,
                Stats = baseStats,
                AcrLabel = label,
                AcrConfigSummary = $"adapter={plugin.AdapterId}, opener={openerStr}, pot={enablePot}, reserve={reserve}({reservedCharges}), refresh={refreshLeft}s",
                TargetGitCommit = repoInfo.Commit,
                TargetModifiedFiles = repoInfo.ModifiedFiles.ToList(),
                CompositeEpPerSecond = runResult.CompositeEpPerSecond,
                Scenarios = runResult.Scenarios.ToList(),
                TopDiagnostics = runResult.TopDiagnostics.ToList(),
                Gate = runResult.Gate,
                AuthorNote = GetStr(args, "authorNote", string.Empty)!,
            };
            saved = _store.SaveNew(rec);
        }

        return new
        {
            adapterId = plugin.AdapterId,
            adapterName = plugin.DisplayName,
            statsSource,
            suiteResult = runResult,
            savedExperimentId = saved?.Id,
            savedStatus = saved?.Status,
        };
    }

    private static object RunDiagnoseTool(JsonElement args)
    {
        var jobKey = GetStr(args, "job", "WAR")!.Trim().ToUpperInvariant();
        var adapterId = GetStr(args, "adapterId", null);
        var defaultSuite = $"{jobKey.ToLowerInvariant()}_default";
        var suite = LoadSuite(defaultSuite);
        var scId = GetStr(args, "scenarioId", "raid_3gcd_600")!;
        var sc = suite.Scenarios.FirstOrDefault(s => s.Id.Equals(scId, StringComparison.OrdinalIgnoreCase))
            ?? suite.Scenarios[0];

        var plugin = _plugins.Resolve(jobKey, adapterId);
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDir, jobKey);
        var stats = new PlayerStats { JobId = rules.JobId, SkillSpeed = GetInt(args, "skillSpeed", 420) };
        var encounter = sc.ToEncounter();
        var openerStr = GetStr(args, "opener", plugin.GetDefaultOpener(jobKey))!;

        var mod = registry.CreateModule(jobKey);
        var world = new SimWorld(stats, encounter, rules, _snapshot);
        var driver = plugin.CreateDriver(jobKey, mod, new AcrDriverOptions
        {
            Label = $"{plugin.DisplayName}-{jobKey} ({openerStr})",
            Opener = openerStr,
            EnablePotion = GetBool(args, "enablePotion", true),
        });
        var report = new SimulationEngine().Run(world, mod, driver, recordTimeline: true);
        var diags = RotationLossAnalyzer.Analyze(report, encounter, rules);

        return new
        {
            adapterId = plugin.AdapterId,
            scenarioId = sc.Id,
            scenarioName = sc.Name,
            effectivePotencyPerSecond = System.Math.Round(report.EffectivePotencyPerSecond, 2),
            totalEffectivePotency = System.Math.Round(report.TotalEffectivePotency, 1),
            raidBuffSharePct = System.Math.Round(report.RaidBuffEffectivePotencyShare, 1),
            gcdUptimePct = System.Math.Round(report.GcdUptimePercent, 2),
            totalClipMs = report.TotalClipMs,
            gaugeOvercapTotal = report.GaugeOvercapTotal,
            diagnostics = diags,
            first20Casts = report.Timeline.Take(20).Select(c => new
            {
                t = System.Math.Round(c.TimeMs / 1000.0, 2),
                c.Name,
                c.IsGcd,
                raw = c.RawPotency,
                ep = System.Math.Round(c.EffectivePotency, 1),
                c.GaugeAfter,
                c.InRaidBuff,
                c.ClipMs,
            }),
        };
    }

    private static object RunOptimizeTool(JsonElement args)
    {
        var jobKey = GetStr(args, "job", "WAR")!.Trim().ToUpperInvariant();
        var adapterId = GetStr(args, "adapterId", null);
        var defaultSuite = $"{jobKey.ToLowerInvariant()}_default";
        var suite = LoadSuite(defaultSuite);
        var scId = GetStr(args, "scenarioId", "raid_3gcd_600")!;
        var sc = suite.Scenarios.FirstOrDefault(s => s.Id.Equals(scId, StringComparison.OrdinalIgnoreCase))
            ?? suite.Scenarios[0];

        var durSec = System.Math.Clamp(GetInt(args, "durationSec", 180), 60, 240);
        var copySc = new SuiteScenarioSpec
        {
            Id = sc.Id,
            Name = $"{sc.Name} ({durSec}s 寻优窗口)",
            DurationSec = durSec,
            TargetCount = sc.TargetCount,
            EnablePartyBuffs = sc.EnablePartyBuffs,
            PartyBuffFirstSec = sc.PartyBuffFirstSec,
            PartyBuffPeriodSec = sc.PartyBuffPeriodSec,
            PartyBuffDurationSec = sc.PartyBuffDurationSec,
            Downtimes = sc.Downtimes,
        };

        var encounter = copySc.ToEncounter();
        var registry = JobRegistry.CreateDefault();
        var rules = JobRegistry.LoadRulePack(JobsDir, jobKey);
        var stats = new PlayerStats { JobId = rules.JobId, SkillSpeed = GetInt(args, "skillSpeed", 420) };
        var beam = System.Math.Clamp(GetInt(args, "beamWidth", 48), 16, 128);

        var opt = RotationOptimizer.SearchBestSequence(stats, encounter, rules, registry.CreateModule(jobKey), _snapshot, beamWidth: beam, maxSteps: durSec * 2);

        var plugin = _plugins.Resolve(jobKey, adapterId);
        var acrMod = registry.CreateModule(jobKey);
        var acrWorld = new SimWorld(stats, encounter, rules, _snapshot);
        var acrDriver = plugin.CreateDriver(jobKey, acrMod, new AcrDriverOptions { Opener = "none", EnablePotion = false });
        var acrReport = new SimulationEngine().Run(acrWorld, acrMod, acrDriver, recordTimeline: true);

        return new
        {
            adapterId = plugin.AdapterId,
            scenarioId = sc.Id,
            durationSec = durSec,
            evaluatedStates = opt.EvaluatedStates,
            elapsedMs = System.Math.Round(opt.Elapsed.TotalMilliseconds, 1),
            optimalEpPerSec = System.Math.Round(opt.BestReport.EffectivePotencyPerSecond, 2),
            acrEpPerSec = System.Math.Round(acrReport.EffectivePotencyPerSecond, 2),
            acrVsOptimalPct = System.Math.Round((acrReport.EffectivePotencyPerSecond / System.Math.Max(0.01, opt.BestReport.EffectivePotencyPerSecond) - 1.0) * 100.0, 2),
            optimalOpening25 = opt.BestReport.Timeline.Take(25).Select(c => new
            {
                t = System.Math.Round(c.TimeMs / 1000.0, 2),
                c.Name,
                c.IsGcd,
                ep = System.Math.Round(c.EffectivePotency, 1),
                c.InRaidBuff,
            }),
        };
    }

    private static object RunReplayTool(JsonElement args)
    {
        var fileArg = GetStr(args, "file", null);
        string path;
        if (!string.IsNullOrWhiteSpace(fileArg))
        {
            path = Path.IsPathRooted(fileArg) ? fileArg : Path.Combine(RepoRoot, fileArg);
        }
        else if (Directory.Exists(FflogsDir))
        {
            path = Directory.GetFiles(FflogsDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault()
                ?? throw new FileNotFoundException($"data/fflogs 目录下没有回放样本文件：{FflogsDir}");
        }
        else
        {
            throw new FileNotFoundException($"未找到 FFLogs 回放样本，请通过 file 参数指定路径。");
        }

        var ds = FflogsReplayDataset.LoadFromFile(path);
        var jobKey = string.IsNullOrWhiteSpace(ds.Metadata.Job) ? "WAR" : ds.Metadata.Job;
        var rules = JobRegistry.LoadRulePack(JobsDir, jobKey);
        var mod = JobRegistry.CreateDefault().CreateModule(jobKey);
        var opts = new FflogsReplayOptions { CooldownToleranceMs = GetInt(args, "toleranceMs", 120) };
        return FflogsReplayVerifier.Verify(ds, rules, mod, _snapshot, opts);
    }

    private static BenchmarkSuiteSpec LoadSuite(string suiteId)
    {
        var path = Path.Combine(SuitesDir, $"{suiteId}.json");
        if (!File.Exists(path))
            path = Path.Combine(SuitesDir, "war_default.json");
        return BenchmarkSuiteSpec.LoadFromFile(path);
    }

    private static object ToolDef(string name, string description, object inputSchema)
        => new { name, description, inputSchema };

    private static void WriteResult(JsonElement idEl, object result)
    {
        var resp = new { jsonrpc = "2.0", id = JsonSerializer.Deserialize<object>(idEl.GetRawText()), result };
        Console.Out.WriteLine(JsonSerializer.Serialize(resp, JsonOpts));
        Console.Out.Flush();
    }

    private static void WriteError(JsonElement? idEl, int code, string message)
    {
        object? idVal = idEl.HasValue ? JsonSerializer.Deserialize<object>(idEl.Value.GetRawText()) : null;
        var resp = new { jsonrpc = "2.0", id = idVal, error = new { code, message } };
        Console.Out.WriteLine(JsonSerializer.Serialize(resp, JsonOpts));
        Console.Out.Flush();
    }

    private static string? GetStr(JsonElement el, string prop, string? fallback)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : fallback;

    private static int GetInt(JsonElement el, string prop, int fallback)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var n)
            ? n
            : fallback;

    private static double GetDouble(JsonElement el, string prop, double fallback)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.TryGetDouble(out var n)
            ? n
            : fallback;

    private static bool GetBool(JsonElement el, string prop, bool fallback)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean()
            : fallback;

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
