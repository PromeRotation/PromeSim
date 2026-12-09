using System.Numerics;
using System.Text;
using Dalamud.Game.ClientState.Objects.Enums;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.Logging;
using FFXIVClientStructs.FFXIV.Client.Game;
using PromeRotation.Data;
using PromeRotation.Helpers;
using PromeRotation.LogSystem;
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

namespace PromeSim.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;
    private static int _skipped;

    public static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        _ = SimHostScope.Current;

        var root = ResolveRepoRoot();
        var rules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "WAR");
        var snapPath = Path.Combine(root, "data", "snapshots", "latest.json");
        var snapshot = File.Exists(snapPath) ? LuminaSnapshotExtractor.LoadSnapshot(snapPath) : null;

        Run("FfxivDamageMath: Lv100 GCD truncation & SkS tiers", () =>
        {
            AssertEqual(2500, FfxivDamageMath.ComputeGcdMs(2500, 420, 100, 0, snapshot), "SkS 420 should be 2500ms");
            AssertTrue(FfxivDamageMath.ComputeGcdMs(2500, 610, 100, 0, snapshot) < 2500, "SkS 610 should be < 2500ms");
            AssertTrue(FfxivDamageMath.ComputeGcdMs(2500, 1120, 100, 0, snapshot) <= 2430, "SkS 1120 should be <= 2430ms");
        });

        Run("FfxivDamageMath: Guaranteed Crit+DH overflow bonus scales with party crit/DH buffs", () =>
        {
            var stats = new PlayerStats { Level = 100, CriticalHit = 2850, DirectHit = 1350 };
            var noBuff = FfxivDamageMath.ComputeEffectivePotency(700, stats, new DamageModifiers(1.0, 0.0, 0.0, true, true), snapshot: snapshot);
            var withCritDhBuff = FfxivDamageMath.ComputeEffectivePotency(700, stats, new DamageModifiers(1.0, 0.10, 0.20, true, true), snapshot: snapshot);
            var normalHit = FfxivDamageMath.ComputeEffectivePotency(700, stats, new DamageModifiers(1.0, 0.0, 0.0, false, false), snapshot: snapshot);

            AssertTrue(noBuff > normalHit * 1.4, "Guaranteed Crit+DH must greatly exceed normal expected potency");
            AssertTrue(withCritDhBuff > noBuff * 1.09, "Guaranteed Crit+DH must gain overflow damage from party Crit+DH buffs");
        });

        Run("DES Engine: Double weaving inside 2.50s GCD has zero clip", () =>
        {
            var stats = new PlayerStats { SkillSpeed = 420, NetworkLockTaxMs = 50, IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(15_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var seq = new List<DriverActionRequest>
            {
                new(WarJobModule.HeavySwing, false, true),
                new(WarJobModule.Infuriate, false, false),
                new(WarJobModule.Upheaval, false, false),
                new(WarJobModule.Maim, false, true),
            };
            var rep = new SimulationEngine().Run(world, new WarJobModule(), new SequenceRotationDriver("DoubleWeave", seq));
            AssertEqual(0L, rep.TotalClipMs, "Clean double-weave inside 2.50s GCD should have 0 clip");
        });

        Run("DES Engine: 3s ServerTick DoT preserves snapshot buffs after buff expires", () =>
        {
            var stats = new PlayerStats { IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(12_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var mods = new DamageModifiers(1.50, 0.0, 0.0, false, false);
            world.TargetStatuses[99999] = new ActiveStatus
            {
                StatusId = 99999,
                Name = "TestDoT",
                AppliedAtMs = 0,
                ExpiresAtMs = 10_000,
                DotTickPotency = 100,
                DotSnapshotModifiers = mods,
                IsTargetDebuff = true,
            };
            var rep = new SimulationEngine().Run(world, new WarJobModule(), new SequenceRotationDriver("Empty", Array.Empty<DriverActionRequest>()));
            AssertTrue(rep.DotEffectivePotency > 300, $"Expected >= 3 boosted DoT ticks, got {rep.DotEffectivePotency:F1}");
        });

        Run("WarJobModule: Inner Release -> 3x Fell Cleave -> Primal Wrath -> Primal Rend -> Primal Ruination + Infuriate -5s", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(30_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var seq = new List<DriverActionRequest>
            {
                new(WarJobModule.HeavySwing, false, true),
                new(WarJobModule.Infuriate, false, false),
                new(WarJobModule.Maim, false, true),
                new(WarJobModule.StormsEye, false, true),
                new(WarJobModule.InnerRelease, false, false),
                new(WarJobModule.FellCleave, false, true),
                new(WarJobModule.FellCleave, false, true),
                new(WarJobModule.FellCleave, false, true),
                new(WarJobModule.FellCleave, false, true),
                new(WarJobModule.PrimalWrath, false, false),
                new(WarJobModule.PrimalRend, false, true),
                new(WarJobModule.PrimalRuination, false, true),
            };
            var rep = new SimulationEngine().Run(world, new WarJobModule(), new SequenceRotationDriver("WarBurstChain", seq));
            AssertTrue(rep.Timeline.Any(c => c.ActionId == WarJobModule.InnerChaos), "1st Fell Cleave under Nascent Chaos must morph into Inner Chaos");
            AssertTrue(rep.Timeline.Any(c => c.ActionId == WarJobModule.PrimalWrath), "Primal Wrath must fire after 3 IR Fell Cleaves");
            AssertTrue(rep.Timeline.Any(c => c.ActionId == WarJobModule.PrimalRuination), "Primal Ruination must fire after Primal Rend");
            AssertTrue(rep.Timeline.Any(c => c.ActionId == WarJobModule.FellCleave && c.GuaranteedCritDh), "IR Fell Cleave must be guaranteed Crit+DH");
        });

        Run("WarJobModule: Level-sync Onslaught max charges (Lv80=2, Lv100=3)", () =>
        {
            var mod = new WarJobModule();
            var w80 = new SimWorld(new PlayerStats { Level = 80 }, EncounterProfile.StandardDummy(10_000), rules, snapshot);
            var w100 = new SimWorld(new PlayerStats { Level = 100 }, EncounterProfile.StandardDummy(10_000), rules, snapshot);
            AssertEqual(2, mod.ResolveEffectiveMaxCharges(w80, WarJobModule.Onslaught), "Lv80 Onslaught max charges must be 2");
            AssertEqual(3, mod.ResolveEffectiveMaxCharges(w100, WarJobModule.Onslaught), "Lv100 Onslaught max charges must be 3");
        });

        Run("AcrPluginRegistry & Sample Adapter: WAR/PLD/DRK simulation + 16-way parallel bit-identical isolation", () =>
        {
            var plugins = new AcrPluginRegistry();
            plugins.RegisterBuiltIn(new SampleAcrAdapterPlugin());

            var resolvedWar = plugins.Resolve("WAR");
            AssertEqual("sample", resolvedWar.AdapterId, "Built-in sample adapter must resolve when no external plugin is installed");

            // 验证热重载在无外部插件目录时安全保留内置 sample 适配器并填充 LoadedAtUtc
            var emptyRoot = Path.Combine(Path.GetTempPath(), $"promesim_empty_plugins_{Guid.NewGuid():N}");
            Directory.CreateDirectory(emptyRoot);
            try
            {
                var reload = plugins.ReloadExternalPlugins(emptyRoot);
                AssertEqual(0, reload.LoadedExternalCount, "Empty plugin root should load 0 external plugins");
                AssertTrue(reload.Adapters.Any(a => a.AdapterId == "sample" && a.LoadedAtUtc.HasValue), "Reload must keep built-in sample adapter with LoadedAtUtc");
            }
            finally
            {
                if (Directory.Exists(emptyRoot)) Directory.Delete(emptyRoot, true);
            }

            var stats = new PlayerStats { Level = 100, SkillSpeed = 420 };
            var encounter = EncounterProfile.StandardTwoMinuteRaid(240_000);
            var candidates = Enumerable.Range(0, 16)
                .Select(i => ($"Run-{i}", new AcrDriverOptions { Label = $"Run-{i}", EnablePotion = true }, stats))
                .ToList();

            var results = RotationOptimizer.SweepParallel(
                candidates,
                encounter,
                rules,
                snapshot,
                () => new WarJobModule(),
                cfg => plugins.CreateDriver("WAR", new WarJobModule(), cfg, "sample"));

            var firstEp = results[0].Report.TotalEffectivePotency;
            AssertTrue(results[0].Report.GcdUptimePercent >= 95.0, $"Expected >=95% GCD uptime on Sample-WAR, got {results[0].Report.GcdUptimePercent:F2}%");
            foreach (var r in results)
            {
                AssertTrue(System.Math.Abs(r.Report.TotalEffectivePotency - firstEp) < 1e-6,
                    $"Parallel isolation mismatch: {r.Report.TotalEffectivePotency} vs {firstEp}");
            }

            // 校验 PLD / DRK 示例驱动同样可完整跑完 10 分钟默认套件
            var pldRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "PLD");
            var pldSuite = BenchmarkSuiteSpec.LoadFromFile(Path.Combine(root, "data", "suites", "pld_default.json"));
            var pldRes = BenchmarkSuiteRunner.RunSuite(
                pldSuite,
                new PlayerStats { Level = 100, JobId = 19, SkillSpeed = 420 },
                pldRules,
                snapshot,
                () => new PldJobModule(),
                (_, mod) => plugins.CreateDriver("PLD", mod, new AcrDriverOptions { EnablePotion = true }, "sample"));
            AssertTrue(pldRes.CompositeEpPerSecond > 300, $"Sample PLD suite EP/s unexpectedly low: {pldRes.CompositeEpPerSecond:F2}");

            var drkRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "DRK");
            var drkSuite = BenchmarkSuiteSpec.LoadFromFile(Path.Combine(root, "data", "suites", "drk_default.json"));
            var drkRes = BenchmarkSuiteRunner.RunSuite(
                drkSuite,
                new PlayerStats { Level = 100, JobId = 32, SkillSpeed = 420 },
                drkRules,
                snapshot,
                () => new DrkJobModule(),
                (_, mod) => plugins.CreateDriver("DRK", mod, new AcrDriverOptions { EnablePotion = true }, "sample"));
            AssertTrue(drkRes.CompositeEpPerSecond > 300, $"Sample DRK suite EP/s unexpectedly low: {drkRes.CompositeEpPerSecond:F2}");
        });

        Run("PatchDiffEngine: Detects recast change between snapshots (works offline without local sqpack)", () =>
        {
            var baseSnap = snapshot ?? BuildSyntheticSnapshot();
            var modified = new GameDataSnapshot { GameBuildVersion = "8.0.0" };
            foreach (var kv in baseSnap.Actions)
            {
                modified.Actions[kv.Key] = new ActionRecord
                {
                    Id = kv.Value.Id,
                    Name = kv.Value.Name,
                    ClassJobId = kv.Value.ClassJobId,
                    ClassJobLevel = kv.Value.ClassJobLevel,
                    Cast100ms = kv.Value.Cast100ms,
                    Recast100ms = kv.Key == 52 ? (ushort)550 : kv.Value.Recast100ms,
                    CooldownGroup = kv.Value.CooldownGroup,
                    MaxCharges = kv.Value.MaxCharges,
                    Range = kv.Value.Range,
                    ActionComboId = kv.Value.ActionComboId,
                    Description = kv.Value.Description,
                };
            }

            var diff = SnapshotDiffEngine.Compare(baseSnap, modified);
            AssertEqual(1, diff.ActionChanges.Count, "Diff must detect exactly 1 modified action");
            AssertEqual(52u, diff.ActionChanges[0].ActionId, "Diff must pinpoint Infuriate (52)");
        });

        Run("LossAnalyzer + Default 10m Suite (Dummy + 2GCD/3GCD 120s Raid) + Hard Gate", () =>
        {
            var suite = BenchmarkSuiteSpec.LoadFromFile(Path.Combine(root, "data", "suites", "war_default.json"));
            AssertEqual(3, suite.Scenarios.Count, "Default suite must have 3 scenarios");
            AssertEqual(600, suite.Scenarios[0].DurationSec, "Dummy scenario must be 600s");
            AssertEqual(5.0, suite.Scenarios[1].PartyBuffFirstSec, "2GCD raid scenario must start at 5.0s");
            AssertEqual(7.5, suite.Scenarios[2].PartyBuffFirstSec, "3GCD raid scenario must start at 7.5s");

            var stats = new PlayerStats { Level = 100, SkillSpeed = 420 };

            // 1. 故意构造裸打暴风斩与不完整解放序列，验证 LossAnalyzer 确定性检出
            var brokenWorld = new SimWorld(stats, EncounterProfile.StandardDummy(40_000), rules, snapshot);
            var brokenSeq = new List<DriverActionRequest>
            {
                new(WarJobModule.HeavySwing, false, true),
                new(WarJobModule.Maim, false, true),
                new(WarJobModule.StormsEye, false, true),
                new(WarJobModule.InnerRelease, false, false),
                new(WarJobModule.FellCleave, false, true),
                new(WarJobModule.StormsPath, false, true),
            };
            var brokenRep = new SimulationEngine().Run(brokenWorld, new WarJobModule(), new SequenceRotationDriver("BrokenSeq", brokenSeq));
            var brokenDiags = RotationLossAnalyzer.Analyze(brokenRep, brokenWorld.Encounter, rules);
            AssertTrue(brokenDiags.Any(d => d.Code == "UNCOMBOED_GCD"), "LossAnalyzer must detect UNCOMBOED_GCD");
            AssertTrue(brokenDiags.Any(d => d.Code == "INNER_RELEASE_INCOMPLETE"), "LossAnalyzer must detect INNER_RELEASE_INCOMPLETE");

            // 2. 验证硬门禁 PASS（有药 vs 无药基线）与 FAIL（反向退化）
            var samplePlugin = new SampleAcrAdapterPlugin();
            var withPotRun = BenchmarkSuiteRunner.RunSuite(
                suite, stats, rules, snapshot, () => new WarJobModule(),
                (_, mod) => samplePlugin.CreateDriver("WAR", mod, new AcrDriverOptions { EnablePotion = true }));
            var noPotRun = BenchmarkSuiteRunner.RunSuite(
                suite, stats, rules, snapshot, () => new WarJobModule(),
                (_, mod) => samplePlugin.CreateDriver("WAR", mod, new AcrDriverOptions { EnablePotion = false }));

            var passRun = BenchmarkSuiteRunner.RunSuite(
                suite, stats, rules, snapshot, () => new WarJobModule(),
                (_, mod) => samplePlugin.CreateDriver("WAR", mod, new AcrDriverOptions { EnablePotion = true }),
                "base-nopot", "NoPot", noPotRun.Scenarios, noPotRun.CompositeEpPerSecond);
            AssertTrue(passRun.Gate != null && passRun.Gate.Passed, "Higher EP/s candidate must pass hard gate");
            AssertTrue(passRun.Gate!.CompositeDeltaPct > 0.5, $"Expected positive composite gain, got {passRun.Gate.CompositeDeltaPct}%");

            var failRun = BenchmarkSuiteRunner.RunSuite(
                suite, stats, rules, snapshot, () => new WarJobModule(),
                (_, mod) => samplePlugin.CreateDriver("WAR", mod, new AcrDriverOptions { EnablePotion = false }),
                "base-pot", "WithPot", withPotRun.Scenarios, withPotRun.CompositeEpPerSecond);
            AssertTrue(failRun.Gate != null && !failRun.Gate.Passed, "Regressing candidate must fail hard gate");
        });

        Run("ExperimentStore: Save, Reject with Human Note, Approve/Promote Baseline, Build AI Brief", () =>
        {
            var tmpDir = Path.Combine(Path.GetTempPath(), $"promesim_exp_test_{Guid.NewGuid():N}");
            try
            {
                var store = new ExperimentStore(tmpDir);
                var e1 = store.SaveNew(new ExperimentRecord { Name = "InitBase", Author = "Human", Status = "Baseline", CompositeEpPerSecond = 480.0 });
                var e2 = store.SaveNew(new ExperimentRecord { Name = "AiBad", Author = "AI", Status = "PendingReview", CompositeEpPerSecond = 482.0 });
                var e3 = store.SaveNew(new ExperimentRecord { Name = "AiGood", Author = "AI", Status = "PendingReview", CompositeEpPerSecond = 488.0 });

                store.Reject(e2.Id, "不许把最后 1 层突进交光");
                store.ApproveAndPromoteBaseline(e3.Id, "实测机制友好，晋升基线");

                var fb = store.GetHumanFeedback();
                AssertEqual(e3.Id, fb.ActiveBaseline?.Id, "e3 must become active baseline");
                AssertEqual(1, fb.RecentRejected.Count, "e2 must appear in recent rejected feedback");
                var brief = store.BuildAiOptimizationBrief();
                AssertTrue(brief.Contains("不许把最后 1 层突进交光"), "AI brief must include human rejection constraint");
                AssertEqual("Approved", store.GetById(e1.Id)?.Status, "Previous baseline must demote to Approved");
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        });

        Run("Snapshot vs Commit: First StormsEye does not buff itself, IR extends immediately, Upheaval snapshots +10%", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, NetworkLockTaxMs = 50, IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(20_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var seq = new List<DriverActionRequest>
            {
                new(WarJobModule.HeavySwing, false, true),
                new(WarJobModule.Maim, false, true),
                new(WarJobModule.StormsEye, false, true),
                new(WarJobModule.InnerRelease, false, false),
                new(WarJobModule.Upheaval, false, false),
            };
            var rep = new SimulationEngine().Run(world, new WarJobModule(), new SequenceRotationDriver("StormsEyeTiming", seq));
            var eye = rep.Timeline.Single(c => c.ActionId == WarJobModule.StormsEye);
            var uph = rep.Timeline.Single(c => c.ActionId == WarJobModule.Upheaval);

            var expectedUnbuffedEye = FfxivDamageMath.ComputeEffectivePotency(500, stats, new DamageModifiers(1.0, 0, 0, false, false), snapshot: snapshot);
            var expectedBuffedUph = FfxivDamageMath.ComputeEffectivePotency(420, stats, new DamageModifiers(1.10, 0, 0, false, false), snapshot: snapshot);

            AssertTrue(!eye.ActiveBuffSummary.Contains("战场风暴"), "First StormsEye snapshot must NOT include Surging Tempest");
            AssertTrue(System.Math.Abs(eye.EffectivePotency - expectedUnbuffedEye) < 1e-4, $"First StormsEye EP must be unbuffed ({expectedUnbuffedEye:F2} vs {eye.EffectivePotency:F2})");
            AssertTrue(uph.ActiveBuffSummary.Contains("战场风暴"), "Upheaval weaved after StormsEye+IR must snapshot Surging Tempest before 1650ms hit");
            AssertTrue(System.Math.Abs(uph.EffectivePotency - expectedBuffedUph) < 1e-4, $"Upheaval EP must include +10% Surging Tempest ({expectedBuffedUph:F2} vs {uph.EffectivePotency:F2})");
            AssertTrue(world.GetSelfStatusRemainMs(WarJobModule.BuffSurgingTempest) > 25_000, "InnerRelease must have extended Surging Tempest by +10s immediately");
        });

        Run("WarJobModule: NascentChaos forces InnerChaos morph even <50 gauge, and InnerChaos inside IR preserves IR/Fury stacks", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(30_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var mod = new WarJobModule();
            mod.Initialize(world);
            world.InCombat = true;
            world.NowMs = 0;

            world.ApplySelfStatus(WarJobModule.BuffInnerRelease, "原初的解放", 15_000, stacks: 3);
            world.ApplySelfStatus(WarJobModule.BuffNascentChaos, "原初的混沌", 30_000, stacks: 1);
            world.PrimaryGauge = 30;

            AssertEqual(WarJobModule.InnerChaos, mod.ResolveAdjustedActionId(world, WarJobModule.FellCleave), "NascentChaos must morph FellCleave to InnerChaos even below 50 gauge");
            AssertTrue(!mod.CanExecute(world, WarJobModule.FellCleave, out _), "Under NascentChaos with <50 gauge, FellCleave/InnerChaos must be blocked even during InnerRelease");

            world.PrimaryGauge = 50;
            AssertTrue(mod.CanExecute(world, WarJobModule.FellCleave, out _), "With 50 gauge + NascentChaos, InnerChaos must be executable");
            var res = mod.ResolveAndCommitSnapshot(world, WarJobModule.FellCleave);
            AssertEqual(WarJobModule.InnerChaos, res.EffectiveActionId, "Resolved action must be InnerChaos");
            AssertEqual(0, world.PrimaryGauge, "InnerChaos inside IR must still spend 50 Beast Gauge");
            AssertTrue(!world.HasSelfStatus(WarJobModule.BuffNascentChaos), "InnerChaos must consume NascentChaos");
            AssertEqual(3, world.GetSelfStatusStacks(WarJobModule.BuffInnerRelease), "InnerChaos must NOT consume InnerRelease stacks");
            AssertEqual(0, world.GetSelfStatusStacks(WarJobModule.BuffBurgeoningFury), "InnerChaos must NOT add Burgeoning Fury stacks");
        });

        Run("Core Combo Engine: Non-combo spenders & Tomahawk preserve combo; Overpower breaks single-target combo", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(30_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var mod = new WarJobModule();
            var session = new SimulationEngine().CreateReplaySession(world, mod);

            world.PrimaryGauge = 50;
            world.ApplySelfStatus(WarJobModule.BuffPrimalRendReady, "蛮荒崩裂预备", 30_000, stacks: 1);

            session.ExecuteRecordedAction(new RecordedActionEvent(0, WarJobModule.HeavySwing, "重劈", true, false));
            session.ExecuteRecordedAction(new RecordedActionEvent(2500, WarJobModule.Tomahawk, "飞斧", true, false));
            var maim = session.ExecuteRecordedAction(new RecordedActionEvent(5000, WarJobModule.Maim, "凶残裂", true, false));
            AssertTrue(maim.ComboMatched, "Tomahawk must NOT break HeavySwing -> Maim combo");
            AssertEqual(340.0, maim.RawPotency, "Comboed Maim must deal 340 potency");

            session.ExecuteRecordedAction(new RecordedActionEvent(7500, WarJobModule.FellCleave, "裂石飞环", true, false));
            session.ExecuteRecordedAction(new RecordedActionEvent(10000, WarJobModule.PrimalRend, "蛮荒崩裂", true, false));
            session.ExecuteRecordedAction(new RecordedActionEvent(12500, WarJobModule.PrimalRuination, "尽毁", true, false));
            var path = session.ExecuteRecordedAction(new RecordedActionEvent(15000, WarJobModule.StormsPath, "暴风斩", true, false));
            AssertTrue(path.ComboMatched, "FellCleave + PrimalRend + PrimalRuination must NOT break Maim -> StormsPath combo");
            AssertEqual(500.0, path.RawPotency, "Comboed StormsPath must deal 500 potency");

            session.ExecuteRecordedAction(new RecordedActionEvent(17500, WarJobModule.HeavySwing, "重劈", true, false));
            session.ExecuteRecordedAction(new RecordedActionEvent(20000, WarJobModule.Overpower, "超压斧", true, false));
            var brokenMaim = session.ExecuteRecordedAction(new RecordedActionEvent(22500, WarJobModule.Maim, "凶残裂", true, false));
            AssertTrue(!brokenMaim.ComboMatched, "Overpower must overwrite/break HeavySwing -> Maim combo");
            AssertEqual(190.0, brokenMaim.RawPotency, "Uncomboed Maim must deal 190 potency");
        });

        Run("Infuriate -5s triggers on Cast (not Damage Apply) & Potion uses 600ms lock + 624ms delayed Buff 49", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, NetworkLockTaxMs = 50, IncludeAutoAttacks = false };
            var encounter = EncounterProfile.StandardDummy(70_000);
            var world = new SimWorld(stats, encounter, rules, snapshot);
            var mod = new WarJobModule();
            var session = new SimulationEngine().CreateReplaySession(world, mod);

            session.ExecuteRecordedAction(new RecordedActionEvent(1000, SimWorld.DefaultPotionItemId, "爆发药", false, true));
            AssertEqual(1650L, world.AnimationLockUntilMs, "7.x Potion animation lock must be 600ms + 50ms tax");
            session.AdvanceTo(1500);
            AssertTrue(!world.HasSelfStatus(SimWorld.PotionStatusId), "Buff 49 must NOT be active before 624ms delay");
            session.AdvanceTo(1624);
            AssertTrue(world.HasSelfStatus(SimWorld.PotionStatusId), "Buff 49 must activate at +624ms");

            session.ExecuteRecordedAction(new RecordedActionEvent(2000, WarJobModule.Infuriate, "战嚎", false, false));
            session.ExecuteRecordedAction(new RecordedActionEvent(2500, WarJobModule.InnerChaos, "狂魂", true, false));
            session.ExecuteRecordedAction(new RecordedActionEvent(3200, WarJobModule.Infuriate, "战嚎", false, false));
            world.PrimaryGauge = 50;
            world.SelfStatuses.Remove(WarJobModule.BuffNascentChaos);
            session.ExecuteRecordedAction(new RecordedActionEvent(52500, WarJobModule.FellCleave, "裂石飞环", true, false));
            session.AdvanceTo(52800);
            AssertTrue(mod.CanExecute(world, WarJobModule.Infuriate, out var infReason), $"Infuriate must be ready before FellCleave damage lands ({infReason})");
        });

        Run("PldJobModule: FoF +25%, Divine Might priority over Requiescat, Blade Combo -> Blade of Honor, Circle of Scorn DoT", () =>
        {
            var pldRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "PLD");
            var mod = new PldJobModule();
            var w = new SimWorld(new PlayerStats { Level = 100, JobId = 19, SkillSpeed = 420 }, EncounterProfile.StandardDummy(60_000), pldRules, snapshot);
            var engine = new SimulationEngine();
            var seq = new SequenceRotationDriver("PLD-Core",
            [
                new(PldJobModule.FastBlade, false, true),
                new(PldJobModule.RiotBlade, false, true),
                new(PldJobModule.RoyalAuthority, false, true),
                new(PldJobModule.FightOrFlight, false, false),
                new(PldJobModule.Imperator, false, false),
                new(PldJobModule.HolySpirit, false, true),
                new(PldJobModule.Confiteor, false, true),
                new(PldJobModule.CircleOfScorn, false, false),
                new(PldJobModule.BladeOfFaith, false, true),
                new(PldJobModule.BladeOfTruth, false, true),
                new(PldJobModule.BladeOfValor, false, true),
                new(PldJobModule.BladeOfHonor, false, false),
                new(PldJobModule.GoringBlade, false, true),
                new(PldJobModule.Atonement, false, true),
                new(PldJobModule.Supplication, false, true),
                new(PldJobModule.Sepulchre, false, true),
            ]);
            var rep = engine.Run(w, mod, seq, recordTimeline: true);
            AssertTrue(rep.Timeline.Any(e => e.ActionId == PldJobModule.BladeOfHonor), "PLD must unlock and cast Blade of Honor after Blade of Valor");
            AssertTrue(rep.Timeline.Any(e => e.ActionId == PldJobModule.Sepulchre), "PLD must complete Atonement -> Supplication -> Sepulchre");
            AssertTrue(rep.DotEffectivePotency > 0, "Circle of Scorn must tick DoT damage");
            var hs = rep.Timeline.First(e => e.ActionId == PldJobModule.HolySpirit);
            AssertEqual(500.0, hs.RawPotency, "Holy Spirit with both Divine Might & Requiescat must consume Divine Might (500p) first");
        });

        Run("DrkJobModule: Darkside +10%, Delirium Scarlet 3-step, Living Shadow -> Disesteem + Pet Hits, Salted Earth DoT", () =>
        {
            var drkRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "DRK");
            var mod = new DrkJobModule();
            var w = new SimWorld(new PlayerStats { Level = 100, JobId = 32, SkillSpeed = 420 }, EncounterProfile.StandardDummy(60_000), drkRules, snapshot);
            var engine = new SimulationEngine();
            var seq = new SequenceRotationDriver("DRK-Core",
            [
                new(DrkJobModule.HardSlash, false, true),
                new(DrkJobModule.EdgeOfShadow, false, false),
                new(DrkJobModule.SyphonStrike, false, true),
                new(DrkJobModule.LivingShadow, false, false),
                new(DrkJobModule.Souleater, false, true),
                new(DrkJobModule.Delirium, false, false),
                new(DrkJobModule.SaltedEarth, false, false),
                new(DrkJobModule.ScarletDelirium, false, true),
                new(DrkJobModule.Shadowbringer, false, false),
                new(DrkJobModule.Comeuppance, false, true),
                new(DrkJobModule.SaltAndDarkness, false, false),
                new(DrkJobModule.Torcleaver, false, true),
                new(DrkJobModule.Disesteem, false, true),
            ]);
            var rep = engine.Run(w, mod, seq, recordTimeline: true);
            AssertTrue(rep.Timeline.Any(e => e.ActionId == DrkJobModule.Torcleaver), "DRK must complete Scarlet Delirium -> Comeuppance -> Torcleaver");
            AssertTrue(rep.Timeline.Any(e => e.ActionId == DrkJobModule.Disesteem), "DRK must unlock and cast Disesteem after Living Shadow");
            AssertTrue(rep.Timeline.Any(e => e.ActionId == DrkJobModule.SaltAndDarkness), "DRK must cast Salt and Darkness while Salted Earth active");
            AssertTrue(rep.DotEffectivePotency > 0, "Salted Earth must tick DoT damage");
            AssertTrue(rep.TotalRawPotency > rep.Timeline.Sum(e => e.RawPotency) + 2000, "Living Shadow pet hits (2450p) must contribute to total raw potency");
        });

        Run("All 21 FFXIV Combat Jobs: JobRegistry + RulePack + Default Suite + 120s DES Smoke Parity", () =>
        {
            var allReg = JobRegistry.CreateDefault();
            AssertEqual(21, allReg.RegisteredJobs.Count, "JobRegistry must register all 21 FFXIV 7.x combat jobs");

            var samplePlugin = new SampleAcrAdapterPlugin();
            var engine = new SimulationEngine();
            var jobsDir = Path.Combine(root, "data", "jobs");
            var suitesDir = Path.Combine(root, "data", "suites");

            foreach (var jobKey in allReg.RegisteredJobs)
            {
                var jobRules = JobRegistry.LoadRulePack(jobsDir, jobKey);
                AssertTrue(jobRules.Actions.Count >= 20, $"{jobKey}: expected >=20 actions in rule pack, got {jobRules.Actions.Count}");

                var suitePath = Path.Combine(suitesDir, $"{jobKey.ToLowerInvariant()}_default.json");
                AssertTrue(File.Exists(suitePath), $"{jobKey}: missing default suite {suitePath}");
                var jobSuite = BenchmarkSuiteSpec.LoadFromFile(suitePath);
                AssertEqual(3, jobSuite.Scenarios.Count, $"{jobKey}: default suite must contain 3 scenarios");

                var mod = allReg.CreateModule(jobKey);
                var stats = new PlayerStats { Level = 100, JobId = jobRules.JobId, SkillSpeed = 420 };
                var enc = EncounterProfile.StandardTwoMinuteRaid(120_000);
                var w = new SimWorld(stats, enc, jobRules, snapshot);
                var drv = samplePlugin.CreateDriver(jobKey, mod, new AcrDriverOptions { EnablePotion = true });
                var rep = engine.Run(w, mod, drv, recordTimeline: true);

                AssertTrue(rep.GcdCount >= 30, $"{jobKey}: expected >=30 GCDs in 120s sim, got {rep.GcdCount}");
                AssertTrue(rep.EffectivePotencyPerSecond >= 150.0, $"{jobKey}: EP/s unexpectedly low ({rep.EffectivePotencyPerSecond:F2})");
                AssertTrue(rep.GcdUptimePercent >= 85.0, $"{jobKey}: GCD uptime unexpectedly low ({rep.GcdUptimePercent:F2}%)");
            }
        });

        Run("HostShim Issue #1 APIs: Helpers, ActionManager.Combo thread-local projection, Lumina, ECommons, Svc", () =>
        {
            var w = new SimWorld(new PlayerStats { Level = 100, JobId = 34, SkillSpeed = 420 }, EncounterProfile.StandardDummy(30_000), rules, snapshot);
            w.NowMs = 5_000;
            w.LastComboActionId = 7477;
            w.ComboExpiresAtMs = 20_000;
            w.SelfStatuses[1234] = new ActiveStatus { StatusId = 1234, Name = "TestBuff", AppliedAtMs = 0, ExpiresAtMs = 15_000, Stacks = 2 };

            using (SimHostScope.Enter(w, new WarJobModule()))
            {
                AssertTrue(ActionHelper.IsUnlocked(WarJobModule.HeavySwing), "ActionHelper.IsUnlocked must work");
                AssertTrue(!ActionHelper.IsActionRecharging(0f, 1f, 2), "0s cooldown is not recharging");
                AssertTrue(ActionHelper.IsActionRecharging(10f, 1f, 2), "1/2 charges with >0.05s cd must be recharging");
                ActionHelper.UseActionLocation(WarJobModule.Onslaught, 2ul, Vector3.Zero);
                AssertTrue(w.RecentlyUsed(WarJobModule.Onslaught, 100), "UseActionLocation must record LastUsedAtMs");

                AssertTrue(StatusHelper.HasStatus(PromeRotation.Core.Core.Me, 1234), "StatusHelper.HasStatus must match self status");
                AssertEqual(100.0f, PartyHelper.GetHpPercent(PromeRotation.Core.Core.Me), "PartyHelper.GetHpPercent must return 100%");
                AssertTrue(!TargetHelper.TargetHasInvincibilityStatus(PromeRotation.Core.Core.Target), "Targetable boss must not be invincible");
                AssertTrue(TargetHelper.GetMostCanTargetObjects(WarJobModule.Overpower, 1, 0f) != null, "GetMostCanTargetObjects(1) must return target");
                AssertTrue(TargetHelper.GetMostCanTargetObjects(WarJobModule.Overpower, 3, 0f) == null, "GetMostCanTargetObjects(3) on ST must return null");

                PromeSettings.Instance.QuickToggles["qt_test"] = true;
                AssertTrue(w.QtStates["qt_test"], "PromeSettings.QuickToggles must alias World.QtStates");
                PromeSettings.Instance.ClearQts();
                AssertEqual(0, w.QtStates.Count, "ClearQts must clear QtStates");
                AssertTrue(PromeSettings.HasAttackableTarget(), "HasAttackableTarget must reflect target state");
                AssertEqual(0, PromeBattleData.ImmobilizingStatuses.Count, "PromeBattleData must provide empty sets");

                AssertTrue(ExcelActionHelper.GetActionName(WarJobModule.HeavySwing, false).Length > 0, "GetActionName(uint,bool) must resolve");
                AssertEqual("SAM", ExcelJobHelper.GetJobNameById(34), "ExcelJobHelper.GetJobNameById(34) must return SAM");
                PluginLog.Log("test");
                PluginLog.Debug("test");

                unsafe
                {
                    var am = ActionManager.Instance();
                    AssertEqual(7477u, am->Combo.Action, "ActionManager.Combo.Action must project LastComboActionId");
                    AssertTrue(System.Math.Abs(am->Combo.Timer - 15.0f) < 0.01f, "ActionManager.Combo.Timer must project remaining seconds");
                }

                using var sub = PromeRotation.Plugin.Instance.LogSystem.Events.Subscribe<LogSystemActionEffectEvent>(_ => { });

                var sheet = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
                AssertEqual(WarJobModule.HeavySwing, sheet.GetRow(WarJobModule.HeavySwing).RowId, "ExcelSheet.GetRow must resolve");

                AssertEqual(ObjectKind.Pc, PromeRotation.Core.Core.Me!.ObjectKind, "Me.ObjectKind must be Pc");
                AssertEqual("Player", PromeRotation.Core.Core.Me!.Name.TextValue, "Me.Name must be SeString");
                AssertEqual(0u, Svc.ClientState.MapId, "Svc.ClientState.MapId must be accessible");
                _ = Svc.Objects.Length;
            }

            // 验证多线程并发时 ActionManager.Instance()->Combo 互不串态
            Parallel.For(0, 8, idx =>
            {
                var tw = new SimWorld(new PlayerStats { Level = 100, JobId = 34 }, EncounterProfile.StandardDummy(10_000), rules, snapshot)
                {
                    NowMs = 1_000,
                    LastComboActionId = (uint)(7000 + idx),
                    ComboExpiresAtMs = 11_000,
                };
                using var _ = SimHostScope.Enter(tw, new WarJobModule());
                unsafe
                {
                    var am = ActionManager.Instance();
                    AssertEqual((uint)(7000 + idx), am->Combo.Action, "ActionManager.Combo must be thread-isolated");
                }
            });
        });

        Run("LossAnalyzer Issue #2: Generic hints by default on non-WAR jobs & configurable per-adapter map", () =>
        {
            var samRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "SAM");
            var samEnc = EncounterProfile.StandardTwoMinuteRaid(60_000);
            var samWorld = new SimWorld(new PlayerStats { Level = 100, JobId = 34, SkillSpeed = 420 }, samEnc, samRules, snapshot);
            var gekkoRule = samRules.Actions.Values.FirstOrDefault(a => a.ComboFromId != 0 && a.ComboPotencyByLevel != null);
            AssertTrue(gekkoRule != null, "SAM must have combo GCD rule");

            var badSeq = new List<DriverActionRequest>
            {
                new(gekkoRule!.Id, false, true),
                new(7487, false, false),
            };
            var rep = new SimulationEngine().Run(samWorld, new SamJobModule(), new SequenceRotationDriver("SamBroken", badSeq), recordTimeline: true);
            rep = rep with { TotalClipMs = 600, GaugeOvercapTotal = 20 };

            var genericDiags = RotationLossAnalyzer.Analyze(rep, samEnc, samRules);
            AssertTrue(genericDiags.Count >= 3, "Expected UNCOMBOED_GCD, GCD_CLIP, GAUGE_OVERCAP");
            foreach (var d in genericDiags)
            {
                AssertTrue(!d.SuggestedSourceHint!.Contains("WAR", StringComparison.OrdinalIgnoreCase), $"Default hint must not leak WAR: {d.SuggestedSourceHint}");
                AssertTrue(!d.SuggestedSourceHint!.Contains(".cs", StringComparison.OrdinalIgnoreCase), $"Default hint must not hardcode .cs file: {d.SuggestedSourceHint}");
            }
            var overcap = genericDiags.Single(d => d.Code == "GAUGE_OVERCAP");
            AssertTrue(!overcap.Summary.Contains("兽魂"), $"SAM overcap summary must not say 兽魂: {overcap.Summary}");

            var customHints = new Dictionary<string, string> { ["UNCOMBOED_GCD"] = "SamComboResolver.cs" };
            var customDiags = RotationLossAnalyzer.Analyze(rep, samEnc, samRules, customHints);
            AssertEqual("SamComboResolver.cs", customDiags.Single(d => d.Code == "UNCOMBOED_GCD").SuggestedSourceHint, "Configured hint must override generic fallback");
            AssertTrue(!customDiags.Single(d => d.Code == "GCD_CLIP").SuggestedSourceHint!.Contains(".cs"), "Unconfigured code must fall back to generic hint");
        });

        // 本地若存在 data/fflogs 样本则顺带执行实战日志回放校验；公开仓库无本地日志时自动跳过不报错
        var fflogsDir = Path.Combine(root, "data", "fflogs");
        if (Directory.Exists(fflogsDir) && Directory.GetFiles(fflogsDir, "*.json").Length > 0)
        {
            Run("Optional Local FFLogs Replay Regression: All present samples achieve 100% Cast Parity", () =>
            {
                var jobRegistry = JobRegistry.CreateDefault();
                foreach (var file in Directory.GetFiles(fflogsDir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    var ds = FflogsReplayDataset.LoadFromFile(file);
                    var jobKey = string.IsNullOrWhiteSpace(ds.Metadata.Job) ? "WAR" : ds.Metadata.Job;
                    var jobRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), jobKey);
                    var rep = FflogsReplayVerifier.Verify(ds, jobRules, jobRegistry.CreateModule(jobKey), snapshot);
                    AssertEqual(0, rep.IllegalCasts, $"{Path.GetFileName(file)}: expected 0 illegal casts, first={rep.CastViolations.FirstOrDefault()}");
                }
            });
        }
        else
        {
            _skipped++;
            Console.WriteLine("[SKIP] Optional Local FFLogs Replay Regression (no local data/fflogs/*.json present)");
        }

        Run("EncounterProfile: Delayed periodic buffs across downtime, WithDurationMs & GetLookahead", () =>
        {
            var enc = new EncounterProfile
            {
                Id = "test_dt",
                Name = "Test DT",
                DurationMs = 200_000,
                Downtimes = [new DowntimeWindow(115_000, 140_000, "Jump")],
                Phases = [new EncounterPhase(0, 115_000, "P1", 1.0), new EncounterPhase(140_000, 200_000, "P2", 1.25, true)],
                PartyBuffs = [new PartyBuffSpec(1878, "占卜", 5_000, 120_000, 20_000, DamageMultiplier: 1.06)],
                ExplicitPartyBuffs = [new ExplicitPartyBuffWindow(1185, "义结金兰", 6_000, 26_000, DamageMultiplier: 1.05)],
                DelayPeriodicPartyBuffsAcrossDowntime = true,
                PeriodicBuffDelayAfterDowntimeMs = 2_500,
            };

            var windows = enc.ExpandPartyBuffWindows();
            // 5s, then 125s falls in [115s,140s) -> delayed to 142.5s
            var divWindows = windows.Where(w => w.StatusId == 1878).ToList();
            AssertEqual(2, divWindows.Count, "Expected 2 Divination windows");
            AssertEqual(5_000L, divWindows[0].StartMs, "1st Divination at 5s");
            AssertEqual(142_500L, divWindows[1].StartMs, "2nd Divination delayed to 142.5s");
            AssertTrue(windows.Any(w => w.StatusId == 1185 && w.StartMs == 6_000), "Explicit buff preserved");

            var laBefore = enc.GetLookahead(100_000);
            AssertEqual(15_000L, laBefore.MsToNextDowntime, "Lookahead MsToNextDowntime");
            AssertEqual(25_000L, laBefore.NextDowntimeDurationMs, "Lookahead NextDowntimeDurationMs");
            AssertEqual(100_000L, laBefore.MsToFightEnd, "Lookahead MsToFightEnd");

            var laP2 = enc.GetLookahead(150_000);
            AssertEqual(1.25, laP2.CurrentDamageWeight, "P2 DamageWeight");

            var shortened = enc.WithDurationMs(130_000);
            AssertEqual(130_000L, shortened.DurationMs, "WithDurationMs updates duration");
            AssertEqual(130_000L, shortened.Downtimes[0].EndMs, "WithDurationMs clamps downtime end");
            AssertEqual(1, shortened.Phases.Count, "WithDurationMs drops out-of-range P2");
        });

        Run("DES Engine: Phase DamageWeight & Downtime ClearsTargetDebuffs", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var enc = new EncounterProfile
            {
                DurationMs = 20_000,
                Downtimes = [new DowntimeWindow(10_000, 12_000, "Jump", DowntimeKind.Untargetable, ClearsTargetDebuffs: true)],
                Phases =
                [
                    new EncounterPhase(0, 5_000, "P1-Normal", DamageWeight: 1.0),
                    new EncounterPhase(5_000, 10_000, "P1-Locked", DamageWeight: 0.0),
                ],
            };
            var world = new SimWorld(stats, enc, rules, snapshot);
            world.TargetStatuses[88888] = new ActiveStatus
            {
                StatusId = 88888,
                Name = "TestDot",
                AppliedAtMs = 0,
                ExpiresAtMs = 19_000,
                DotTickPotency = 100,
                DotSnapshotModifiers = new DamageModifiers(1.0, 0, 0, false, false),
                IsTargetDebuff = true,
            };

            var rep = new SimulationEngine().Run(world, new WarJobModule(), new SequenceRotationDriver("Idle", Array.Empty<DriverActionRequest>()));
            // ServerTick at 1.5s and 4.5s are in P1-Normal (2 ticks), 7.5s is in P1-Locked (0 weight), 10s clears TargetStatuses -> no ticks after 12s.
            AssertTrue(rep.DotEffectivePotency > 150 && rep.DotEffectivePotency < 290, $"Expected 2 DoT ticks before lock/clear, got {rep.DotEffectivePotency:F1}");
        });

        Run("DES Engine + PCT: Untargetable allows Motifs, CutsceneStun blocks Motifs", () =>
        {
            var pctRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "PCT");
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var seq = new List<DriverActionRequest>
            {
                new(PctJobModule.FireInRed, false, true),
                new(PctJobModule.LivingMuse, false, false), // consumes Pom canvas so CreatureMotif becomes executable during downtime
                new(PctJobModule.CreatureMotif, false, true),
                new(PctJobModule.FireInRed, false, true),
            };

            var encUntargetable = new EncounterProfile
            {
                DurationMs = 20_000,
                Downtimes = [new DowntimeWindow(2_000, 9_000, "Jump", DowntimeKind.Untargetable)],
            };
            var mod1 = new PctJobModule();
            var rep1 = new SimulationEngine().Run(
                new SimWorld(stats, encUntargetable, pctRules, snapshot),
                mod1,
                new SequenceRotationDriver("PCT-Untargetable", seq, jobModule: mod1));
            var motif1 = rep1.Timeline.FirstOrDefault(c => c.ActionId == PctJobModule.WingMotif || c.ActionId == PctJobModule.PomMotif);
            AssertTrue(motif1 != null && motif1.TimeMs >= 2_000 && motif1.TimeMs < 9_000, "Motif should cast during Untargetable downtime");

            var encCutscene = new EncounterProfile
            {
                DurationMs = 20_000,
                Downtimes = [new DowntimeWindow(2_000, 9_000, "Cutscene", DowntimeKind.CutsceneStun)],
            };
            var mod2 = new PctJobModule();
            var rep2 = new SimulationEngine().Run(
                new SimWorld(stats, encCutscene, pctRules, snapshot),
                mod2,
                new SequenceRotationDriver("PCT-Cutscene", seq, jobModule: mod2));
            var motif2 = rep2.Timeline.FirstOrDefault(c => c.ActionId == PctJobModule.WingMotif || c.ActionId == PctJobModule.PomMotif);
            AssertTrue(motif2 != null && motif2.TimeMs >= 9_000, "Motif must wait until CutsceneStun ends");
        });

        Run("EncounterTimelineCodec: Cactbot .txt, JSON round-trip & FFLogs Replay extraction", () =>
        {
            const string cactbot = """
                hideall "--Reset--"
                0.0 "--sync--" InCombat { inGameCombat: "1" }
                145.0 "Boss Jump --untargetable--"
                165.0 "Boss Land --targetable--"
                310.0 "Cutscene Transition --untargetable--"
                325.0 "Phase 3 --targetable--"
                480.0 "Enrage"
                """;
            var parsed = EncounterTimelineCodec.ParseCactbotTimeline(cactbot, "Test Raid");
            AssertEqual(480.0, parsed.DurationSec, "Cactbot enrage duration");
            AssertEqual(2, parsed.Downtimes.Count, "Cactbot downtimes count");
            AssertEqual("Untargetable", parsed.Downtimes[0].Kind, "1st downtime kind");
            AssertEqual("CutsceneStun", parsed.Downtimes[1].Kind, "2nd downtime cutscene kind");

            var roundTrip = EncounterTimelineCodec.FromEncounter(EncounterTimelineCodec.ToEncounter(parsed));
            AssertEqual(parsed.Downtimes.Count, roundTrip.Downtimes.Count, "JSON round-trip downtimes");

            var sampleReplay = Path.Combine(root, "data", "fflogs", "6NLCJDp2gknxRT1B_f1_s10.json");
            if (File.Exists(sampleReplay))
            {
                var ds = FflogsReplayDataset.LoadFromFile(sampleReplay);
                var fromReplay = EncounterTimelineCodec.FromFflogsReplayDataset(ds, inferDowntimeGapSec: 8.0);
                AssertTrue(fromReplay.DurationSec > 400, "Replay timeline duration should match fight");
            }
        });

        Run("FflogsEncounterExtractor: Synthetic raw events -> downtimes, target counts & raid buffs", () =>
        {
            const long baseTs = 1_000_000;
            var enemyJson = System.Text.Json.JsonDocument.Parse("""
                [
                  {"type":"targetabilityupdate","timestamp":1100000,"targetID":100,"targetInstance":0,"targetable":0},
                  {"type":"targetabilityupdate","timestamp":1120000,"targetID":100,"targetInstance":0,"targetable":1},
                  {"type":"targetabilityupdate","timestamp":1150000,"targetID":101,"targetInstance":0,"targetable":1},
                  {"type":"death","timestamp":1170000,"targetID":101,"targetInstance":0}
                ]
                """).RootElement.EnumerateArray().ToList();

            var buffJson = System.Text.Json.JsonDocument.Parse("""
                [
                  {"type":"applybuff","timestamp":1007500,"targetID":1,"ability":{"guid":1878}},
                  {"type":"removebuff","timestamp":1027500,"targetID":1,"ability":{"guid":1878}}
                ]
                """).RootElement.EnumerateArray().ToList();

            var debuffJson = System.Text.Json.JsonDocument.Parse("""
                [
                  {"type":"applydebuff","timestamp":1008000,"targetID":100,"ability":{"guid":1221}},
                  {"type":"removedebuff","timestamp":1028000,"targetID":100,"ability":{"guid":1221}}
                ]
                """).RootElement.EnumerateArray().ToList();

            var doc = FflogsEncounterExtractor.ExtractFromRawEvents(
                "Synthetic Boss",
                "TESTCODE",
                1,
                isKill: true,
                baseTs,
                baseTs + 300_000,
                enemyJson,
                buffJson,
                debuffJson,
                preferredTargetActorId: 100);

            AssertEqual(1, doc.Downtimes.Count, "Expected 1 downtime window");
            AssertEqual(100.0, doc.Downtimes[0].StartSec, "Downtime start");
            AssertEqual(120.0, doc.Downtimes[0].EndSec, "Downtime end");
            AssertTrue(doc.TargetCounts.Any(t => t.TargetCount == 2 && System.Math.Abs(t.StartSec - 150.0) < 0.1), "Expected 2-target segment at 150s");
            AssertEqual(2, doc.ExplicitPartyBuffs.Count, "Expected Divination + Chain Stratagem");
        });

        Run("FflogsEncounterExtractor: 100xxxx GUIDs, targetInstance normalization & implicit phase end", () =>
        {
            const long baseTs = 2_000_000;
            var enemyJson = System.Text.Json.JsonDocument.Parse("""
                [
                  {"type":"targetabilityupdate","timestamp":2198800,"targetID":105,"targetInstance":1,"targetable":0},
                  {"type":"targetabilityupdate","timestamp":2209200,"targetID":113,"targetable":1},
                  {"type":"targetabilityupdate","timestamp":2429000,"targetID":115,"targetable":1},
                  {"type":"targetabilityupdate","timestamp":2429000,"targetID":116,"targetable":1}
                ]
                """).RootElement.EnumerateArray().ToList();

            var buffJson = System.Text.Json.JsonDocument.Parse("""
                [
                  {"type":"applybuff","timestamp":2007000,"targetID":1,"ability":{"guid":1001878}},
                  {"type":"removebuff","timestamp":2027000,"targetID":1,"ability":{"guid":1001878}},
                  {"type":"applybuff","timestamp":2007000,"targetID":2,"ability":{"guid":1003887}},
                  {"type":"removebuff","timestamp":2022000,"targetID":2,"ability":{"guid":1003887}}
                ]
                """).RootElement.EnumerateArray().ToList();

            var debuffJson = System.Text.Json.JsonDocument.Parse("""
                [
                  {"type":"applydebuff","timestamp":2008000,"targetID":105,"ability":{"guid":1001221}},
                  {"type":"removedebuff","timestamp":2028000,"targetID":105,"ability":{"guid":1001221}}
                ]
                """).RootElement.EnumerateArray().ToList();

            var implicitEnds = new Dictionary<(int TargetId, int InstanceId), long>
            {
                [(113, 1)] = 383_000L,
            };

            var docNoActor = FflogsEncounterExtractor.ExtractFromRawEvents(
                "Dancing Mad",
                "DMU",
                21,
                isKill: true,
                baseTs,
                baseTs + 1_074_000,
                enemyJson,
                buffJson,
                debuffJson,
                bossActorIds: new HashSet<int> { 105, 113, 115, 116 },
                friendlyActorId: null,
                implicitEndRelMsByTarget: implicitEnds);

            AssertEqual(2, docNoActor.Downtimes.Count, "Expected P1->P2 and P2->P3 downtimes");
            AssertEqual(198.8, docNoActor.Downtimes[0].StartSec, "P1->P2 downtime start");
            AssertEqual(209.2, docNoActor.Downtimes[0].EndSec, "P1->P2 downtime end");
            AssertEqual(383.0, docNoActor.Downtimes[1].StartSec, "P2->P3 implicit downtime start");
            AssertEqual(429.0, docNoActor.Downtimes[1].EndSec, "P2->P3 implicit downtime end");
            AssertTrue(docNoActor.TargetCounts.Any(t => t.TargetCount == 2 && System.Math.Abs(t.StartSec - 429.0) < 0.1), "P3 dual-boss target count = 2");
            AssertTrue(!docNoActor.TargetCounts.Any(t => t.TargetCount > 2), "Must never inflate target count above 2");
            AssertEqual(2, docNoActor.ExplicitPartyBuffs.Count, "Single-target Balance excluded when friendlyActorId is null");

            var docActor2 = FflogsEncounterExtractor.ExtractFromRawEvents(
                "Dancing Mad",
                "DMU",
                21,
                isKill: true,
                baseTs,
                baseTs + 1_074_000,
                enemyJson,
                buffJson,
                debuffJson,
                bossActorIds: new HashSet<int> { 105, 113, 115, 116 },
                friendlyActorId: 2,
                implicitEndRelMsByTarget: implicitEnds);
            AssertTrue(docActor2.ExplicitPartyBuffs.Any(b => b.StatusId == 3887), "Single-target Balance included for targetID=2");
        });

        Run("Ultimates: KnownUltimateCatalog, Level-sync stats & EncounterProfile metadata round-trip", () =>
        {
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1073, out var ucob) && ucob.Level == 70 && ucob.DutyKey == "ucob", "UCOB Lv70");
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1074, out var uwu) && uwu.Level == 70 && uwu.DutyKey == "uwu", "UWU Lv70");
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1075, out var tea) && tea.Level == 80 && tea.DutyKey == "tea", "TEA Lv80");
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1076, out var dsr) && dsr.Level == 90 && dsr.DutyKey == "dsr", "DSR Lv90");
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1077, out var top) && top.Level == 90 && top.DutyKey == "top", "TOP Lv90");
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1079, out var fru) && fru.Level == 100 && fru.DutyKey == "fru", "FRU Lv100");
            AssertTrue(KnownUltimateCatalog.TryGetByEncounterId(1085, out var dmu) && dmu.Level == 100 && dmu.DutyKey == "dmu", "DMU Lv100");

            foreach (var lv in new[] { 70, 80, 90, 100 })
            {
                var st = PlayerStats.CreateDefaultForLevel(lv, rules.JobId);
                AssertEqual(lv, st.Level, $"Stats level {lv}");
                AssertEqual(2500, FfxivDamageMath.ComputeGcdMs(2500, st.SkillSpeed, lv, 0, snapshot), $"Base GCD at Lv{lv} should be 2500ms");
            }

            var doc = new EncounterTimelineDocument
            {
                Id = "test_tea",
                Name = "Test TEA",
                Level = 80,
                DutyKey = "tea",
                DutyName = "亚历山大绝境战",
                Category = "Ultimate",
                DurationSec = 900,
            };
            var enc = EncounterTimelineCodec.ToEncounter(doc).WithDurationMs(880_000);
            AssertEqual(80, enc.Level, "WithDurationMs preserves Level");
            AssertEqual("tea", enc.DutyKey, "WithDurationMs preserves DutyKey");
            var rt = EncounterTimelineCodec.FromEncounter(enc);
            AssertEqual(80, rt.Level, "FromEncounter preserves Level");
            AssertEqual("Ultimate", rt.Category, "FromEncounter preserves Category");
        });

        Run("RotationOptimizer Step2: Kill-time dump & Pre-downtime anti-ghosting (WAR)", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var encKill = EncounterProfile.StandardTwoMinuteRaid(60_000);
            var optKill = RotationOptimizer.SearchBestSequence(
                stats,
                encKill,
                rules,
                new WarJobModule(),
                snapshot,
                new BeamSearchOptions(BeamWidth: 32, MaxSteps: 0, EnablePotion: false));
            AssertTrue(optKill.BestReport.TotalEffectivePotency > 20_000, $"Expected high 60s potency, got {optKill.BestReport.TotalEffectivePotency:F1}");
            var lastCast = optKill.BestReport.Timeline[^1];
            AssertTrue(lastCast.TimeMs <= 60_000, "Last cast must be within fight duration");

            var encDt = new EncounterProfile
            {
                DurationMs = 70_000,
                Downtimes = [new DowntimeWindow(30_000, 50_000, "Jump", DowntimeKind.Untargetable)],
            };
            var optDt = RotationOptimizer.SearchBestSequence(
                stats,
                encDt,
                rules,
                new WarJobModule(),
                snapshot,
                new BeamSearchOptions(BeamWidth: 32, MaxSteps: 0, EnablePotion: false));
            AssertTrue(!optDt.BestReport.Timeline.Any(c => c.TimeMs >= 30_000 && c.TimeMs < 50_000), "WAR must not cast during Untargetable downtime");
            var preJumpCasts = optDt.BestReport.Timeline.Where(c => c.TimeMs < 30_000).ToList();
            AssertTrue(preJumpCasts.Count > 10, "Should execute full pre-jump rotation");
        });

        Run("RotationOptimizer Step2: Downtime Prep (PCT paints Motifs during Untargetable)", () =>
        {
            var pctRules = JobRegistry.LoadRulePack(Path.Combine(root, "data", "jobs"), "PCT");
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var enc = new EncounterProfile
            {
                DurationMs = 55_000,
                Downtimes = [new DowntimeWindow(20_000, 35_000, "P1->P2 Jump", DowntimeKind.Untargetable)],
            };
            var optPct = RotationOptimizer.SearchBestSequence(
                stats,
                enc,
                pctRules,
                new PctJobModule(),
                snapshot,
                new BeamSearchOptions(BeamWidth: 32, MaxSteps: 0, EnableDowntimePrep: true));
            var motifInDt = optPct.BestReport.Timeline.Any(c =>
                c.TimeMs >= 20_000 && c.TimeMs < 35_000 &&
                c.ActionId is PctJobModule.PomMotif or PctJobModule.WingMotif or PctJobModule.ClawMotif or PctJobModule.MawMotif or PctJobModule.HammerMotif or PctJobModule.StarrySkyMotif);
            AssertTrue(motifInDt, "PCT Beam Search should automatically paint Motif during Untargetable downtime");
        });

        Run("RotationOptimizer Step2: HP-Lock (DamageWeight=0) avoids wasting burst", () =>
        {
            var stats = new PlayerStats { Level = 100, SkillSpeed = 420, IncludeAutoAttacks = false };
            var enc = new EncounterProfile
            {
                DurationMs = 70_000,
                Phases =
                [
                    new EncounterPhase(0, 20_000, "P1", 1.0),
                    new EncounterPhase(20_000, 35_000, "HP-Lock", 0.0),
                    new EncounterPhase(35_000, 70_000, "P2", 1.0),
                ],
            };
            var optLock = RotationOptimizer.SearchBestSequence(
                stats,
                enc,
                rules,
                new WarJobModule(),
                snapshot,
                new BeamSearchOptions(BeamWidth: 32, MaxSteps: 0));
            var zeroPhaseEp = optLock.BestReport.Timeline.Where(c => c.TimeMs >= 20_000 && c.TimeMs < 35_000).Sum(c => c.EffectivePotency);
            AssertEqual(0.0, zeroPhaseEp, "HP-Lock phase must yield 0 EP");
            var postLockBurst = optLock.BestReport.Timeline.Any(c => c.TimeMs >= 35_000 && c.ActionId is WarJobModule.PrimalRend or WarJobModule.PrimalRuination);
            AssertTrue(postLockBurst, "High-potency finishers should land in active damage phases");
        });

        Run("FflogsDamageExtractor: Pairs calculateddamage snapshot, separates auto-attacks & classifies Raidwide/Tankbuster", () =>
        {
            const long baseTs = 1_000_000;
            var party = new Dictionary<int, (string Job, bool IsTank)>
            {
                [1] = ("Warrior", true),
                [2] = ("DarkKnight", true),
                [3] = ("Scholar", false),
                [4] = ("Astrologian", false),
                [5] = ("Pictomancer", false),
                [6] = ("Samurai", false),
            };

            var rawEvents = new List<System.Text.Json.JsonElement>();
            // 1. Magic Raidwide hitting 6 targets (snapshot 10.0s, hit 10.8s)
            foreach (var tid in party.Keys)
            {
                rawEvents.Add(System.Text.Json.JsonDocument.Parse(
                    $$$"""{"type":"calculateddamage","timestamp":{{{baseTs + 10_000}}},"targetID":{{{tid}}},"packetID":500,"ability":{"guid":47783,"name":"Test Raidwide","type":1024}}""").RootElement);
                rawEvents.Add(System.Text.Json.JsonDocument.Parse(
                    $$$"""{"type":"damage","timestamp":{{{baseTs + 10_800}}},"targetID":{{{tid}}},"packetID":500,"amount":95000,"absorbed":15000,"unmitigatedAmount":165000,"multiplier":0.67,"ability":{"guid":47783,"name":"Test Raidwide","type":1024}}""").RootElement);
            }

            // 2. Magic Tankbuster on Tank 1 (snapshot 19.6s, hit 20.4s)
            rawEvents.Add(System.Text.Json.JsonDocument.Parse(
                $$$"""{"type":"calculateddamage","timestamp":{{{baseTs + 19_600}}},"targetID":1,"packetID":600,"ability":{"guid":50401,"name":"Test Tankbuster","type":1024}}""").RootElement);
            rawEvents.Add(System.Text.Json.JsonDocument.Parse(
                $$$"""{"type":"damage","timestamp":{{{baseTs + 20_400}}},"targetID":1,"packetID":600,"amount":120000,"absorbed":80000,"unmitigatedAmount":980000,"multiplier":0.20,"ability":{"guid":50401,"name":"Test Tankbuster","type":1024}}""").RootElement);

            // 3. 12 Physical Auto-Attacks on Tank 1 (separated into AutoAttacks profile)
            for (var i = 0; i < 12; i++)
            {
                rawEvents.Add(System.Text.Json.JsonDocument.Parse(
                    $$$"""{"type":"damage","timestamp":{{{baseTs + 3_000 + i * 3_000}}},"targetID":1,"amount":52000,"unmitigatedAmount":85000,"multiplier":0.61,"ability":{"guid":49746,"name":"攻击","type":128}}""").RootElement);
            }

            var dmgDoc = FflogsDamageExtractor.ExtractFromRawEvents("Dancing Mad", "TEST", 21, 1085, baseTs, baseTs + 120_000, party, rawEvents);
            AssertEqual(100, dmgDoc.Level, "DMU level");
            AssertEqual(12, dmgDoc.AutoAttacks.TotalHits, "Auto-attack hits separated");
            AssertEqual(2, dmgDoc.Events.Count, "Expected 2 mechanic events (Raidwide + Tankbuster)");
            AssertEqual("Raidwide", dmgDoc.Events[0].Category, "1st event is Raidwide");
            AssertEqual(10.0, dmgDoc.Events[0].SnapshotSec, "1st event exact snapshot timestamp");
            AssertEqual(165_000, dmgDoc.Events[0].NonTankRawDamage, "Raidwide NonTankRawDamage");
            AssertEqual("Tankbuster", dmgDoc.Events[1].Category, "2nd event is Tankbuster");
            AssertEqual(19.6, dmgDoc.Events[1].SnapshotSec, "Tankbuster exact snapshot timestamp");
            AssertEqual(980_000, dmgDoc.Events[1].TankRawDamage, "Tankbuster TankRawDamage");
        });

        Run("MitigationCatalog: Load data/mitigation_skills.json, 21-job normalization & level sync", () =>
        {
            var skillsPath = Path.Combine(root, "data", "mitigation_skills.json");
            var catalog = MitigationCatalog.LoadFromFile(skillsPath);
            AssertTrue(catalog.Skills.Count >= 80, $"Expected >= 80 skills, got {catalog.Skills.Count}");
            AssertEqual("AST", MitigationCatalog.NormalizeJobCode("Astrologian"), "Astrologian -> AST");
            AssertEqual("DRK", MitigationCatalog.NormalizeJobCode("DarkKnight"), "DarkKnight -> DRK");

            AssertTrue(catalog.TryGetSkill("sge_pneuma", out var pneuma) && pneuma.ActionId == 24318u, "SGE Pneuma must use verified ActionId 24318");

            var warSlot = new PartyMemberSlot(0, "WAR", "Tank", "MT(WAR)");
            var lv70Skills = catalog.GetSkillsForMember(warSlot, 70);
            AssertTrue(lv70Skills.Any(s => s.Key == "war_vengeance"), "Lv70 WAR should have Vengeance");
            AssertTrue(lv70Skills.Any(s => s.Key == "war_raw_intuition"), "Lv70 WAR should have Raw Intuition");
            AssertTrue(lv70Skills.Any(s => s.Key == "tank_reprisal_lv22" && s.DurationSec == 10.0), "Lv70 Tank should have 10s Reprisal");
            AssertTrue(!lv70Skills.Any(s => s.Key == "war_damnation"), "Lv70 WAR must not have Lv92 Damnation");

            var lv100Skills = catalog.GetSkillsForMember(warSlot, 100);
            AssertTrue(lv100Skills.Any(s => s.Key == "war_damnation"), "Lv100 WAR should have Damnation");
            AssertTrue(lv100Skills.Any(s => s.Key == "war_bloodwhetting"), "Lv100 WAR should have Bloodwhetting");
            AssertTrue(lv100Skills.Any(s => s.Key == "tank_reprisal" && s.DurationSec == 15.0), "Lv100 Tank should have 15s Reprisal");
            AssertTrue(!lv100Skills.Any(s => s.Key == "war_vengeance"), "Lv100 WAR must replace Vengeance with Damnation");
        });

        Run("MitigationSolver: Multi-wave Double-Dip & Early-Cast CD lookahead", () =>
        {
            var catalog = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var timeline = new EncounterDamageTimeline
            {
                Id = "syn_early_dip",
                Name = "Synthetic Early-Cast & Double-Dip",
                Level = 100,
                DurationSec = 130.0,
                PartyJobs = ["BRD", "WHM"],
                Events =
                [
                    new BossDamageEvent
                    {
                        SnapshotSec = 20.0,
                        HitSec = 20.8,
                        AbilityId = 1,
                        AbilityName = "Wave A",
                        DamageType = nameof(DamageAttribute.Magic),
                        Category = nameof(BossDamageCategory.Raidwide),
                        HitCount = 1,
                        UniqueTargets = 1,
                        NonTankTargets = 1,
                        NonTankRawDamage = 195_000,
                    },
                    new BossDamageEvent
                    {
                        SnapshotSec = 29.0,
                        HitSec = 29.8,
                        AbilityId = 2,
                        AbilityName = "Wave B",
                        DamageType = nameof(DamageAttribute.Magic),
                        Category = nameof(BossDamageCategory.Raidwide),
                        HitCount = 1,
                        UniqueTargets = 1,
                        NonTankTargets = 1,
                        NonTankRawDamage = 195_000,
                    },
                    new BossDamageEvent
                    {
                        SnapshotSec = 106.0,
                        HitSec = 106.8,
                        AbilityId = 3,
                        AbilityName = "Wave C",
                        DamageType = nameof(DamageAttribute.Magic),
                        Category = nameof(BossDamageCategory.Raidwide),
                        HitCount = 1,
                        UniqueTargets = 1,
                        NonTankTargets = 1,
                        NonTankRawDamage = 205_000,
                    },
                ],
            };

            var res = MitigationSolver.Solve(timeline, catalog, null, new MitigationSolveOptions
            {
                PartyJobs = ["BRD", "WHM"],
                SquishyMaxHp = 210_000,
                SafetyMarginPct = 0.15,
            });

            var firstTroub = res.Casts.FirstOrDefault(c => c.SkillKey == "brd_troubadour" && c.CastSec < 30.0);
            AssertTrue(firstTroub != null, "Expected Troubadour cast before 30s");
            AssertTrue(firstTroub!.CoveredCheckpointCount >= 2, $"Expected Troubadour to double-dip Wave A + B, covered={firstTroub.CoveredCheckpointCount}");
            AssertTrue(firstTroub.CastSec <= 16.05, $"Expected early Troubadour <= 16.0s for 106s Wave C (90s CD), actual={firstTroub.CastSec:F2}s");
            AssertTrue(res.Casts.Any(c => c.SkillKey == "brd_troubadour" && c.CastSec >= 100.0 && c.CastSec <= 106.0), "Expected 2nd Troubadour on 106s Wave C");
            AssertEqual(0, res.Summary.RaidLethalCount, "All 3 waves must survive");
        });

        Run("MitigationSolver: StackGroup deduplication & Downtime target-debuff exclusion", () =>
        {
            var catalog = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var timeline = new EncounterDamageTimeline
            {
                Id = "syn_stack_dt",
                Name = "Synthetic StackGroup + Downtime",
                Level = 100,
                DurationSec = 90.0,
                PartyJobs = ["WAR", "DRK"],
                Events =
                [
                    new BossDamageEvent
                    {
                        SnapshotSec = 25.0,
                        HitSec = 25.8,
                        AbilityId = 10,
                        AbilityName = "Post-Downtime Hit",
                        DamageType = nameof(DamageAttribute.Magic),
                        Category = nameof(BossDamageCategory.Raidwide),
                        HitCount = 6,
                        UniqueTargets = 6,
                        NonTankTargets = 6,
                        NonTankRawDamage = 195_000,
                    },
                ],
            };

            var enc = new EncounterProfile
            {
                DurationMs = 90_000,
                Downtimes = [new DowntimeWindow(10_000, 23_000, "Boss Jump", DowntimeKind.Untargetable)],
            };

            var res = MitigationSolver.Solve(timeline, catalog, enc, new MitigationSolveOptions
            {
                PartyJobs = ["WAR", "DRK"],
                SquishyMaxHp = 210_000,
                SafetyMarginPct = 0.15,
            });

            var reprisals = res.Casts.Where(c => c.SkillKey == "tank_reprisal").ToList();
            AssertTrue(reprisals.Count <= 1, $"Two tanks must not stack Reprisal on the same wave, got {reprisals.Count}");
            foreach (var rep in reprisals)
            {
                AssertTrue(rep.CastSec < 10.0 || rep.CastSec >= 23.0, $"Target debuff Reprisal must not be cast during downtime [10,23), got {rep.CastSec:F2}s");
            }
        });

        Run("MitigationSolver: Real DMU (dmu_nl8j_f21) end-to-end survival & performance", () =>
        {
            var dmgPath = Path.Combine(root, "data", "damage", "dmu_nl8j_f21.damage.json");
            var encPath = Path.Combine(root, "data", "encounters", "dmu_nl8j_f21.json");
            var skillsPath = Path.Combine(root, "data", "mitigation_skills.json");

            var dmg = EncounterDamageTimeline.LoadJsonFile(dmgPath);
            var enc = EncounterTimelineCodec.ToEncounter(EncounterTimelineCodec.LoadJsonFile(encPath));
            var catalog = MitigationCatalog.LoadFromFile(skillsPath);

            var res = MitigationSolver.Solve(dmg, catalog, enc);
            AssertTrue(res.Summary.ElapsedMs < 1500.0, $"Solver should be fast (<1500ms), got {res.Summary.ElapsedMs:F1}ms");
            AssertEqual(0, res.Summary.RaidLethalCount, $"DMU raid must have 0 lethal waves, got {res.Summary.RaidLethalCount}");
            AssertTrue(res.Summary.TankLethalCount <= 1, $"DMU tankbusters should have <= 1 lethal wave, got {res.Summary.TankLethalCount}");
            AssertTrue(res.Summary.MultiWaveDoubleDipCount > 0, "Expected multi-wave double-dip casts in DMU");

            var forsaken236 = res.Checkpoints.FirstOrDefault(c => c.Line == "Raid" && System.Math.Abs(c.SnapshotSec - 236.6) < 0.5);
            AssertTrue(forsaken236 != null, "Expected 236.6s Forsaken checkpoint");
            AssertEqual("Safe", forsaken236!.Status, $"236.6s Forsaken must be Safe, got {forsaken236.Status}");
        });

        Run("BossSkillCatalogAggregator: Cross-log union, partial/RNG detection & 7-Ultimate catalog integrity", () =>
        {
            var syn1 = new EncounterDamageTimeline
            {
                Id = "syn_a", DutyKey = "ucob", DutyName = "Test", Level = 70, DurationSec = 600,
                Events =
                [
                    new BossDamageEvent { SnapshotSec = 10, HitSec = 10.8, AbilityId = 1, AbilityName = "Shared AOE", NonTankRawDamage = 12000 },
                ],
            };
            var syn2 = new EncounterDamageTimeline
            {
                Id = "syn_b", DutyKey = "ucob", DutyName = "Test", Level = 70, DurationSec = 650,
                Events =
                [
                    new BossDamageEvent { SnapshotSec = 10, HitSec = 10.8, AbilityId = 1, AbilityName = "Shared AOE", NonTankRawDamage = 12500 },
                    new BossDamageEvent { SnapshotSec = 620, HitSec = 620.8, AbilityId = 2, AbilityName = "Slow Kill Enrage", NonTankRawDamage = 18000 },
                ],
            };
            var synCat = BossSkillCatalogAggregator.BuildFromTimelines([syn1, syn2]);
            AssertEqual(1, synCat.Duties.Count, "Single duty group");
            AssertEqual(2, synCat.Duties[0].TotalUniqueSkills, "Union of 2 skills");
            AssertEqual(1, synCat.Duties[0].PartialOrRngSkillsCount, "1 partial/slow-kill skill");
            AssertEqual("syn_b", synCat.Duties[0].RecommendedLogId, "Most complete log recommended");
            AssertTrue(synCat.Duties[0].MissingSkillsByLog["syn_a"].Contains("Slow Kill Enrage"), "Missing skill tracked per log");

            var catPath = Path.Combine(root, "data", "damage", "ultimate_boss_skills.json");
            AssertTrue(File.Exists(catPath), "ultimate_boss_skills.json must exist");
            var realCat = UltimateBossSkillCatalog.LoadJsonFile(catPath);
            AssertEqual(7, realCat.Duties.Count, "Expected all 7 Ultimates in catalog");
            foreach (var d in realCat.Duties)
            {
                AssertEqual(4, d.LogCount, $"{d.DutyKey} should have 4 clear logs");
                AssertTrue(d.TotalUniqueSkills >= 30, $"{d.DutyKey} should have >=30 unique skills, got {d.TotalUniqueSkills}");
            }
        });

        Run("MitigationSolver: Tankbuster strategies (MtInvuln, SwapMtFirst, SwapStFirst, BothMit)", () =>
        {
            var catalog = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var timeline = new EncounterDamageTimeline
            {
                Id = "syn_tb_strat",
                Name = "Synthetic 2-Hit Tankbuster",
                Level = 100,
                DurationSec = 60.0,
                PartyJobs = ["DRK", "WAR", "AST"],
                Events =
                [
                    new BossDamageEvent
                    {
                        SnapshotSec = 16.0,
                        HitSec = 16.8,
                        AbilityId = 101,
                        AbilityName = "Dual Cleave",
                        DamageType = nameof(DamageAttribute.Physical),
                        Category = nameof(BossDamageCategory.Tankbuster),
                        HitCount = 1,
                        UniqueTargets = 1,
                        TankTargets = 1,
                        TankRawDamage = 550_000,
                    },
                    new BossDamageEvent
                    {
                        SnapshotSec = 19.2,
                        HitSec = 20.0,
                        AbilityId = 101,
                        AbilityName = "Dual Cleave",
                        DamageType = nameof(DamageAttribute.Physical),
                        Category = nameof(BossDamageCategory.Tankbuster),
                        HitCount = 1,
                        UniqueTargets = 1,
                        TankTargets = 1,
                        TankRawDamage = 550_000,
                    },
                ],
            };

            // 1. MtInvuln: both hits assigned to MT(DRK), MT uses Living Dead, 0 ST personal mits
            var invulnRes = MitigationSolver.Solve(timeline, catalog, null, new MitigationSolveOptions
            {
                PartyJobs = ["DRK", "WAR", "AST"],
                TankbusterOverrides = [new TankbusterClusterOverride(1, nameof(TankbusterStrategy.MtInvuln))],
            });
            var invulnTbs = invulnRes.Checkpoints.Where(c => c.Line == "Tank").ToList();
            AssertEqual(2, invulnTbs.Count, "MtInvuln has 2 tank hits");
            AssertTrue(invulnTbs.All(t => t.TankAssignee == "MT(DRK)"), "MtInvuln assigns both hits to MT(DRK)");
            AssertTrue(invulnRes.Casts.Any(c => c.SkillKey == "drk_living_dead"), "MtInvuln schedules Living Dead");
            AssertEqual(0, invulnRes.Summary.TankLethalCount, "MtInvuln 0 lethal");

            // 2. SwapMtFirst: hit 1 -> MT(DRK), hit 2 -> ST(WAR), no invulns
            var swapMtRes = MitigationSolver.Solve(timeline, catalog, null, new MitigationSolveOptions
            {
                PartyJobs = ["DRK", "WAR", "AST"],
                TankbusterOverrides = [new TankbusterClusterOverride(1, nameof(TankbusterStrategy.SwapMtFirst))],
            });
            var swapMtTbs = swapMtRes.Checkpoints.Where(c => c.Line == "Tank").OrderBy(c => c.SnapshotSec).ToList();
            AssertEqual("MT(DRK)", swapMtTbs[0].TankAssignee, "SwapMtFirst hit 1 -> MT(DRK)");
            AssertEqual("ST(WAR)", swapMtTbs[1].TankAssignee, "SwapMtFirst hit 2 -> ST(WAR)");
            AssertTrue(!swapMtRes.Casts.Any(c => c.Category == "TankInvuln"), "SwapMtFirst must not use Invuln");
            AssertEqual(0, swapMtRes.Summary.TankLethalCount, "SwapMtFirst 0 lethal");

            // 3. SwapStFirst: hit 1 -> ST(WAR), hit 2 -> MT(DRK), no invulns
            var swapStRes = MitigationSolver.Solve(timeline, catalog, null, new MitigationSolveOptions
            {
                PartyJobs = ["DRK", "WAR", "AST"],
                TankbusterOverrides = [new TankbusterClusterOverride(1, nameof(TankbusterStrategy.SwapStFirst))],
            });
            var swapStTbs = swapStRes.Checkpoints.Where(c => c.Line == "Tank").OrderBy(c => c.SnapshotSec).ToList();
            AssertEqual("ST(WAR)", swapStTbs[0].TankAssignee, "SwapStFirst hit 1 -> ST(WAR)");
            AssertEqual("MT(DRK)", swapStTbs[1].TankAssignee, "SwapStFirst hit 2 -> MT(DRK)");
            AssertTrue(!swapStRes.Casts.Any(c => c.Category == "TankInvuln"), "SwapStFirst must not use Invuln");
            AssertEqual(0, swapStRes.Summary.TankLethalCount, "SwapStFirst 0 lethal");

            // 4. BothMit: 4 tank checkpoints (MT+ST on each hit)
            var bothRes = MitigationSolver.Solve(timeline, catalog, null, new MitigationSolveOptions
            {
                PartyJobs = ["DRK", "WAR", "AST"],
                TankbusterOverrides = [new TankbusterClusterOverride(1, nameof(TankbusterStrategy.BothMit))],
            });
            AssertEqual(4, bothRes.Checkpoints.Count(c => c.Line == "Tank"), "BothMit emits MT+ST for both hits");
            AssertTrue(!bothRes.Casts.Any(c => c.Category == "TankInvuln"), "BothMit must not use Invuln");
            AssertEqual(0, bothRes.Summary.TankLethalCount, "BothMit 0 lethal");
        });

        Run("MitigationSolver: Auto Tank LB3, BothInvuln & FFLogs raw calibration (all 7 recommended Ultimate clears = 0 Lethal)", () =>
        {
            var skills = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var bossCat = UltimateBossSkillCatalog.LoadJsonFile(Path.Combine(root, "data", "damage", "ultimate_boss_skills.json"));

            foreach (var duty in bossCat.Duties)
            {
                var dmgPath = Path.Combine(root, "data", "damage", $"{duty.RecommendedLogId}.damage.json");
                var encPath = Path.Combine(root, "data", "encounters", $"{duty.RecommendedLogId}.json");
                var dmg = EncounterDamageTimeline.LoadJsonFile(dmgPath);
                var enc = File.Exists(encPath) ? EncounterTimelineCodec.ToEncounter(EncounterTimelineCodec.LoadJsonFile(encPath)) : null;

                var res = MitigationSolver.Solve(dmg, skills, enc);
                AssertEqual(0, res.Summary.RaidLethalCount, $"{duty.DutyKey} ({duty.RecommendedLogId}) Raid must have 0 lethal, got {res.Summary.RaidLethalCount}");
                AssertEqual(0, res.Summary.TankLethalCount, $"{duty.DutyKey} ({duty.RecommendedLogId}) Tank must have 0 lethal, got {res.Summary.TankLethalCount}");

                if (duty.DutyKey == "fru")
                {
                    AssertTrue(res.Casts.Any(c => c.SkillKey == "tank_lb3"), "FRU should auto-schedule Tank LB3 for Pandora's Box");
                }
                if (duty.DutyKey == "dmu")
                {
                    var forsaken = res.Checkpoints.FirstOrDefault(c => c.Line == "Raid" && c.Label.Contains("Forsaken") && c.RawDamage >= 400_000);
                    AssertTrue(forsaken != null && forsaken.EffectiveRawDamage == forsaken.RawDamage, "Genuine heavy DMU Forsaken must NOT be watered down");
                }
            }
        });

        Run("39. FflogsDamageExtractor pairs applydebuff + removedebuff on tankbusters and ignores Damage Down", () =>
        {
            var party = new Dictionary<int, (string Job, bool IsTank)>
            {
                [10] = ("Warrior", true),
                [20] = ("DarkKnight", true),
                [30] = ("Astrologian", false),
            };
            using var dmgDoc = System.Text.Json.JsonDocument.Parse("""
            [
              { "type": "calculateddamage", "timestamp": 10000, "targetID": 10, "packetID": 1, "ability": { "guid": 9001, "name": "Thunder III", "type": 1024 } },
              { "type": "damage", "timestamp": 10800, "targetID": 10, "packetID": 1, "ability": { "guid": 9001, "name": "Thunder III", "type": 1024 }, "amount": 140000, "unmitigatedAmount": 540000, "multiplier": 0.5 }
            ]
            """);
            using var debuffDoc = System.Text.Json.JsonDocument.Parse("""
            [
              { "type": "applydebuff", "timestamp": 10850, "targetID": 10, "ability": { "guid": 1002911, "name": "Damage Down" } },
              { "type": "applydebuff", "timestamp": 10900, "targetID": 10, "ability": { "guid": 1002998, "name": "Lightning Resistance Down II" } },
              { "type": "removedebuff", "timestamp": 14900, "targetID": 10, "ability": { "guid": 1002998, "name": "Lightning Resistance Down II" } },
              { "type": "applydebuff", "timestamp": 10920, "targetID": 10, "ability": { "guid": 1000811, "name": "死而不僵" } }
            ]
            """);
            var dmgEvents = dmgDoc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
            var debEvents = debuffDoc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
            var tl = FflogsDamageExtractor.ExtractFromRawEvents("Test", "TEST1", 1, 0, 0, 60_000, party, dmgEvents, debEvents);
            AssertEqual(1, tl.Events.Count, "Expected 1 TB event");
            var ev = tl.Events[0];
            AssertTrue(ev.InflictsTankVuln, "Expected InflictsTankVuln = true");
            AssertEqual("Magic", ev.TankVulnType, "Lightning Resistance Down II should map to Magic");
            AssertEqual("Lightning Resistance Down II", ev.TankVulnName, "Exact debuff name");
            AssertEqual(4.0, ev.TankVulnDurationSec, "Expected 4.0s duration");
            AssertEqual(1, ev.PrimaryTankSlot, "Expected tank slot 1");
        });

        Run("40. MitigationSolver mandatory tank-swap on 2-hit vuln TB when invulns are on CD", () =>
        {
            var skills = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var tl = new EncounterDamageTimeline
            {
                Id = "vuln_swap_test",
                Name = "Vuln Swap Test",
                Level = 100,
                DurationSec = 180,
                PartyJobs = new List<string> { "WAR", "DRK", "AST", "SCH", "SAM", "RPR", "BRD", "PCT" },
                Events = new List<BossDamageEvent>
                {
                    // Cluster 1 consumes WAR invuln (>1.85x HP), Cluster 2 consumes DRK invuln (>1.85x HP)
                    new() { SnapshotSec = 20, HitSec = 20.8, AbilityName = "Heavy1", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 900_000 },
                    new() { SnapshotSec = 23, HitSec = 23.8, AbilityName = "Heavy1", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 900_000 },
                    new() { SnapshotSec = 60, HitSec = 60.8, AbilityName = "Heavy2", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 900_000 },
                    new() { SnapshotSec = 63, HitSec = 63.8, AbilityName = "Heavy2", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 900_000 },
                    // Cluster 3: both invulns on CD, InflictsTankVuln=true (4s Magic) -> MUST swap!
                    new() { SnapshotSec = 100, HitSec = 100.8, AbilityName = "Thunder III", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 480_000, InflictsTankVuln = true, TankVulnType = "Magic", TankVulnName = "Lightning Resistance Down II", TankVulnDurationSec = 4.0 },
                    new() { SnapshotSec = 103, HitSec = 103.8, AbilityName = "Thunder III", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 480_000, InflictsTankVuln = true, TankVulnType = "Magic", TankVulnName = "Lightning Resistance Down II", TankVulnDurationSec = 4.0 },
                }
            };
            var res = MitigationSolver.Solve(tl, skills);
            AssertEqual(0, res.Summary.TankLethalCount, "Mandatory swap should yield 0 tank lethal");
            var cl3 = res.TankClusters.First(c => c.ClusterId == 3);
            AssertTrue(cl3.RequiresSwapOrInvuln, "Cluster 3 must require swap or invuln");
            AssertTrue(cl3.AppliedStrategy is "SwapMtFirst" or "SwapStFirst", $"Expected Swap strategy when invulns on CD, got {cl3.AppliedStrategy}");
            var cl3Hits = res.Checkpoints.Where(c => c.Line == "Tank" && c.TankClusterId == 3).OrderBy(c => c.HitSec).ToList();
            AssertEqual(2, cl3Hits.Count, "Cluster 3 should have 2 hits");
            AssertTrue(cl3Hits[0].TankAssignee != cl3Hits[1].TankAssignee, "Hit 1 and Hit 2 must hit different tanks");
            AssertTrue(cl3Hits.All(h => !h.IsVulnViolation), "Expected 0 vuln violations");
        });

        Run("41. MitigationSolver manual MtMit override on 2-hit vuln TB flags Lethal vuln violation", () =>
        {
            var skills = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var tl = new EncounterDamageTimeline
            {
                Id = "vuln_violation_test",
                Name = "Vuln Violation Test",
                Level = 100,
                DurationSec = 60,
                PartyJobs = new List<string> { "WAR", "DRK", "AST", "SCH", "SAM", "RPR", "BRD", "PCT" },
                Events = new List<BossDamageEvent>
                {
                    new() { SnapshotSec = 20, HitSec = 20.8, AbilityName = "Thunder III", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 420_000, InflictsTankVuln = true, TankVulnType = "Magic", TankVulnName = "Lightning Resistance Down II", TankVulnDurationSec = 4.0 },
                    new() { SnapshotSec = 23, HitSec = 23.8, AbilityName = "Thunder III", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 420_000, InflictsTankVuln = true, TankVulnType = "Magic", TankVulnName = "Lightning Resistance Down II", TankVulnDurationSec = 4.0 },
                }
            };
            var opts = new MitigationSolveOptions
            {
                TankbusterOverrides = new List<TankbusterClusterOverride> { new(1, nameof(TankbusterStrategy.MtMit)) }
            };
            var res = MitigationSolver.Solve(tl, skills, options: opts);
            var hits = res.Checkpoints.Where(c => c.Line == "Tank").OrderBy(c => c.HitSec).ToList();
            AssertEqual(2, hits.Count, "2 hits");
            AssertTrue(!hits[0].IsVulnViolation, "Hit 1 has no prior vuln");
            AssertTrue(hits[1].IsVulnViolation && hits[1].Status == "Lethal", "Hit 2 under MtMit must be flagged Lethal vuln violation");
        });

        Run("42. MitigationSolver handles 15s vuln + 3 follow-ups and cross-cluster vuln routing", () =>
        {
            var skills = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var tl = new EncounterDamageTimeline
            {
                Id = "dsr_style_vuln_test",
                Name = "DSR Style Vuln Test",
                Level = 90,
                DurationSec = 120,
                PartyJobs = new List<string> { "WAR", "DRK", "AST", "SCH", "SAM", "RPR", "BRD", "PCT" },
                Events = new List<BossDamageEvent>
                {
                    // Cluster 1: Heavenly Heel (15s Physical vuln) + 3x Ascalon's Might (Physical)
                    new() { SnapshotSec = 20, HitSec = 20.8, AbilityName = "Heavenly Heel", DamageType = "Physical", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 185_000, InflictsTankVuln = true, TankVulnType = "Physical", TankVulnName = "Slashing Resistance Down", TankVulnDurationSec = 15.0 },
                    new() { SnapshotSec = 23, HitSec = 23.8, AbilityName = "Ascalon's Might", DamageType = "Physical", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 165_000 },
                    new() { SnapshotSec = 25, HitSec = 25.8, AbilityName = "Ascalon's Might", DamageType = "Physical", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 165_000 },
                    new() { SnapshotSec = 27, HitSec = 27.8, AbilityName = "Ascalon's Might", DamageType = "Physical", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 165_000 },
                    // Cluster 2: at 40s (MT vuln expired at 35.8s, clean) + cross-cluster test with 30s vuln at 50s -> 70s single hit
                    new() { SnapshotSec = 50, HitSec = 50.8, AbilityName = "Long Vuln Buster", DamageType = "Physical", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 180_000, InflictsTankVuln = true, TankVulnType = "Physical", TankVulnName = "Physical Vulnerability Up", TankVulnDurationSec = 30.0 },
                    new() { SnapshotSec = 70, HitSec = 70.8, AbilityName = "Followup Single Buster", DamageType = "Physical", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 180_000 },
                }
            };
            var opts = new MitigationSolveOptions
            {
                TankbusterOverrides = new List<TankbusterClusterOverride> { new(1, nameof(TankbusterStrategy.SwapMtFirst)) }
            };
            var res = MitigationSolver.Solve(tl, skills, options: opts);
            var cl1Hits = res.Checkpoints.Where(c => c.Line == "Tank" && c.TankClusterId == 1).OrderBy(c => c.HitSec).ToList();
            AssertEqual(4, cl1Hits.Count, "Cluster 1 has 4 hits");
            AssertTrue(cl1Hits[0].TankAssignee != cl1Hits[1].TankAssignee, "ST must take Ascalon #1");
            AssertEqual(cl1Hits[1].TankAssignee, cl1Hits[2].TankAssignee, "ST must keep Ascalon #2 while MT still has 15s vuln");
            AssertEqual(cl1Hits[1].TankAssignee, cl1Hits[3].TankAssignee, "ST must keep Ascalon #3 while MT still has 15s vuln");
            AssertTrue(res.Checkpoints.Where(c => c.Line == "Tank").All(h => !h.IsVulnViolation), "Cross-cluster routing must avoid all vuln violations");
        });

        Run("43. Continuous Tank HP & consumable shield tracking on 3-hit Hyperdrive-style sequence", () =>
        {
            var skills = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            // 仅 WAR + GNB + SAM/RPR/BRD/PCT (无治疗单奶/单盾)，强制 GNB 硬吃 3 连击，验证血量连续掉血且单盾不重复吸收
            var noHealTl = new EncounterDamageTimeline
            {
                Id = "continuous_tank_hp_test",
                Name = "Continuous Tank HP Test",
                Level = 100,
                DurationSec = 60,
                PartyJobs = new List<string> { "WAR", "GNB", "SAM", "RPR", "BRD", "PCT" },
                Events = new List<BossDamageEvent>
                {
                    new() { SnapshotSec = 20.0, HitSec = 20.8, AbilityName = "Hyperdrive", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 320_000 },
                    new() { SnapshotSec = 22.1, HitSec = 22.9, AbilityName = "Hyperdrive", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 320_000 },
                    new() { SnapshotSec = 24.2, HitSec = 25.0, AbilityName = "Hyperdrive", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 320_000 },
                }
            };
            var stMitRes = MitigationSolver.Solve(noHealTl, skills, options: new MitigationSolveOptions
            {
                TankbusterOverrides = new List<TankbusterClusterOverride> { new(1, nameof(TankbusterStrategy.StMit)) }
            });
            var hits = stMitRes.Checkpoints.Where(c => c.Line == "Tank").OrderBy(c => c.HitSec).ToList();
            AssertEqual(3, hits.Count, "Expected 3 hits");
            AssertTrue(hits[0].HpBefore == stMitRes.Summary.TankMaxHp, "Hit 1 starts at full HP");
            AssertTrue(hits[1].HpBefore < stMitRes.Summary.TankMaxHp, $"Hit 2 must NOT reset to full HP (got {hits[1].HpBefore} vs max {stMitRes.Summary.TankMaxHp})");
            AssertTrue(hits[2].HpBefore < stMitRes.Summary.TankMaxHp, $"Hit 3 must NOT reset to full HP (got {hits[2].HpBefore} vs max {stMitRes.Summary.TankMaxHp})");
            // 大星云 16% 盾只应被 Hit 1 一次性消耗完，Hit 2 不应再次白嫖完整护盾
            AssertTrue(hits[0].ShieldAbsorbed > 0 && hits[1].ShieldAbsorbed == 0, $"One-shot shield must be consumed on Hit 1 (h0={hits[0].ShieldAbsorbed}, h1={hits[1].ShieldAbsorbed})");

            // 完整 8 人阵容下 Auto 应对高总量 3 连击自动安全通关（无敌或叠减伤+段间抬血）
            var fullTl = new EncounterDamageTimeline
            {
                Id = "continuous_tank_hp_full_test",
                Name = "Continuous Tank HP Full Party",
                Level = 100,
                DurationSec = 60,
                PartyJobs = new List<string> { "WAR", "GNB", "WHM", "SCH", "SAM", "RPR", "BRD", "PCT" },
                Events = new List<BossDamageEvent>
                {
                    new() { SnapshotSec = 20.0, HitSec = 20.8, AbilityName = "Hyperdrive", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 550_000 },
                    new() { SnapshotSec = 22.1, HitSec = 22.9, AbilityName = "Hyperdrive", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 550_000 },
                    new() { SnapshotSec = 24.2, HitSec = 25.0, AbilityName = "Hyperdrive", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 550_000 },
                }
            };
            var fullRes = MitigationSolver.Solve(fullTl, skills);
            AssertEqual(0, fullRes.Summary.TankLethalCount, "Full party Auto must survive 3-hit Hyperdrive");
        });

        Run("44. Multi-hit Invuln keeps Hit 2 HpBefore=1 and schedules post-Invuln heal after final hit", () =>
        {
            var skills = MitigationCatalog.LoadFromFile(Path.Combine(root, "data", "mitigation_skills.json"));
            var tl = new EncounterDamageTimeline
            {
                Id = "multi_invuln_heal_timing",
                Name = "Multi Invuln Heal Timing",
                Level = 100,
                DurationSec = 60,
                PartyJobs = new List<string> { "DRK", "GNB", "WHM", "SCH", "SAM", "RPR", "BRD", "PCT" },
                Events = new List<BossDamageEvent>
                {
                    new() { SnapshotSec = 16.1, HitSec = 16.9, AbilityName = "Revolting Ruin III", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 880_000 },
                    new() { SnapshotSec = 19.3, HitSec = 20.1, AbilityName = "Revolting Ruin III", DamageType = "Magic", Category = "Tankbuster", HitCount = 1, UniqueTargets = 1, TankTargets = 1, TankRawDamage = 910_000 },
                }
            };
            var res = MitigationSolver.Solve(tl, skills, options: new MitigationSolveOptions
            {
                TankbusterOverrides = new List<TankbusterClusterOverride> { new(1, nameof(TankbusterStrategy.MtInvuln)) }
            });
            var hits = res.Checkpoints.Where(c => c.Line == "Tank").OrderBy(c => c.HitSec).ToList();
            AssertEqual(2, hits.Count, "Expected 2 hits");
            AssertEqual(1, hits[0].HpAfter, "Hit 1 invuln leaves 1 HP");
            AssertTrue(hits[1].HpBefore < res.Summary.TankMaxHp && hits[1].HpBefore < 25_000, $"Hit 2 must NOT reset to full HP (got {hits[1].HpBefore})");
            var postInvulnHeals = res.Casts.Where(c => c.Reason.Contains("无敌后单保抬血")).ToList();
            AssertEqual(1, postInvulnHeals.Count, "Should schedule post-invuln heal once after final hit");
            AssertTrue(postInvulnHeals[0].CastSec >= hits[1].HitSec, $"Post-invuln heal must be after Hit 2 ({hits[1].HitSec}s), got {postInvulnHeals[0].CastSec}s");
        });

        Console.WriteLine($"\n=== PUBLIC TEST SUMMARY: {_passed} passed, {_failed} failed, {_skipped} skipped ===");
        return _failed == 0 ? 0 : 1;
    }

    private static GameDataSnapshot BuildSyntheticSnapshot()
    {
        var snap = new GameDataSnapshot { GameBuildVersion = "7.x-synthetic" };
        snap.Actions[52] = new ActionRecord
        {
            Id = 52,
            Name = "战嚎",
            ClassJobId = 21,
            ClassJobLevel = 50,
            Recast100ms = 600,
            CooldownGroup = 20,
            MaxCharges = 2,
        };
        return snap;
    }

    private static void Run(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name} :: {ex.Message}");
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static void AssertEqual<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{message} (expected={expected}, actual={actual})");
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
