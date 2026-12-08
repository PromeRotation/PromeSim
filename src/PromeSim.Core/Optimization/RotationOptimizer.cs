using System.Collections.Concurrent;
using PromeSim.Core.Data;
using PromeSim.Core.Drivers;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Core.Optimization;

public sealed record SweepCandidate<TConfig>(
    string Label,
    TConfig Config,
    PlayerStats Stats,
    SimReport Report);

public sealed record BeamSearchOptions(
    int BeamWidth = 48,
    int MaxSteps = 0,
    bool EnablePotion = false,
    bool EnableDowntimePrep = true,
    bool EnableBucketedDiversity = true,
    bool ParallelExpand = true);

public sealed record BeamSearchResult(
    SimReport BestReport,
    IReadOnlyList<DriverActionRequest> BestSequence,
    int EvaluatedStates,
    TimeSpan Elapsed);

/// <summary>
/// 多核并行寻优器：提供两类寻优能力：
/// 1) ParameterSweeper：并行扫描技速档位 × ACR 参数/QT 组合 × 副本轴，找实战最优配置。
/// 2) BeamSearchOptimizer：时间视野感知 + 分桶多样性剪枝的束搜索，自动发现上天前泄资源、击杀前收尾与上天准备动作序列。
/// </summary>
public static class RotationOptimizer
{
    public static IReadOnlyList<SweepCandidate<TConfig>> SweepParallel<TConfig>(
        IReadOnlyList<(string Label, TConfig Config, PlayerStats Stats)> candidates,
        EncounterProfile encounter,
        JobRulePack rules,
        GameDataSnapshot? snapshot,
        Func<IJobModule> jobModuleFactory,
        Func<TConfig, IRotationDriver> driverFactory)
    {
        var results = new ConcurrentBag<SweepCandidate<TConfig>>();
        var engine = new SimulationEngine();

        Parallel.ForEach(candidates, item =>
        {
            var world = new SimWorld(item.Stats, encounter, rules, snapshot);
            var module = jobModuleFactory();
            var driver = driverFactory(item.Config);
            var report = engine.Run(world, module, driver, recordTimeline: false);
            results.Add(new SweepCandidate<TConfig>(item.Label, item.Config, item.Stats, report));
        });

        return results.OrderByDescending(r => r.Report.EffectivePotencyPerSecond).ToList();
    }

    public static BeamSearchResult SearchBestSequence(
        PlayerStats stats,
        EncounterProfile encounter,
        JobRulePack rules,
        IJobModule jobModule,
        GameDataSnapshot? snapshot = null,
        int beamWidth = 48,
        int maxSteps = 220)
        => SearchBestSequence(
            stats,
            encounter,
            rules,
            jobModule,
            snapshot,
            new BeamSearchOptions(BeamWidth: beamWidth, MaxSteps: maxSteps));

    /// <summary>
    /// 时间视野感知序列级束搜索（Beam Search）：
    /// 建模 3s DoT Tick、ApplicationDelayMs 防吞伤害、阶段权重、上天无目标准备动作、爆发药与分桶多样性剪枝。
    /// </summary>
    public static BeamSearchResult SearchBestSequence(
        PlayerStats stats,
        EncounterProfile encounter,
        JobRulePack rules,
        IJobModule jobModule,
        GameDataSnapshot? snapshot,
        BeamSearchOptions options)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var beamWidth = System.Math.Clamp(options.BeamWidth, 4, 256);
        var maxSteps = options.MaxSteps > 0
            ? options.MaxSteps
            : (int)(encounter.DurationMs / 700) + 160;

        var raidBuffWindows = encounter.ExpandPartyBuffWindows();
        var rootWorld = new SimWorld(stats, encounter, rules, snapshot);
        jobModule.Initialize(rootWorld);
        rootWorld.InCombat = true;
        rootWorld.NowMs = 0;
        rootWorld.NextExpectedGcdReadyMs = 0;
        ApplyPartyBuffsAt(rootWorld, raidBuffWindows);

        var rootLookahead = encounter.GetLookahead(0);
        var rootScore = jobModule.EstimateHorizonResourceValue(rootWorld, rootLookahead);
        var beam = new List<BeamNode>
        {
            new(rootWorld, new List<DriverActionRequest>(), rootScore, jobModule.ComputeSearchStateHash(rootWorld), jobModule.ComputeBurstBucket(rootWorld)),
        };

        var totalEvaluated = 0;
        BeamNode? bestCompleted = null;
        BeamNode bestAny = beam[0];

        for (var step = 0; step < maxSteps && beam.Count > 0; step++)
        {
            var mergedMap = new Dictionary<long, BeamNode>();
            var stepEvaluated = 0;

            void ExpandNode(BeamNode node, Dictionary<long, BeamNode> localMap, ref int localEval)
            {
                if (node.World.NowMs >= encounter.DurationMs)
                    return;

                var baseWorld = node.World.CloneForBranch();
                AdvanceWorldToNextDecision(baseWorld, encounter, jobModule, raidBuffWindows, options.EnableDowntimePrep);
                if (baseWorld.NowMs >= encounter.DurationMs)
                {
                    var doneNode = new BeamNode(
                        baseWorld,
                        node.Actions,
                        baseWorld.TotalEffectivePotency,
                        jobModule.ComputeSearchStateHash(baseWorld),
                        jobModule.ComputeBurstBucket(baseWorld));
                    InsertIntoBeam(localMap, doneNode);
                    localEval++;
                    return;
                }

                var inDowntime = !baseWorld.IsBossTargetable;
                var gcdRemain = baseWorld.GcdRemainMs;
                var isGcdReady = gcdRemain <= 0;
                var minLockMs = rules.DefaultAnimationLockMs + stats.NetworkLockTaxMs;
                var maxOgcdsInGcd = baseWorld.LastGcdAnimationLockMs > rules.DefaultAnimationLockMs + 200 ? 1 : 2;
                var canWeave = !isGcdReady && gcdRemain >= minLockMs && baseWorld.OgcdsUsedInCurrentGcd < maxOgcdsInGcd;

                if (inDowntime)
                {
                    var activeDt = encounter.GetActiveDowntime(baseWorld.NowMs);
                    if (activeDt == null)
                        return;

                    var dtCandidates = options.EnableDowntimePrep && activeDt.Kind == DowntimeKind.Untargetable
                        ? jobModule.GetDowntimeCandidateActions(baseWorld, isGcdReady, canWeave)
                        : Array.Empty<uint>();

                    // 总是提供一条“跳过剩余上天直接落地”分支，防止上天内无动作可做或不想画画时卡死
                    var skipWorld = baseWorld.CloneForBranch();
                    var skipTarget = System.Math.Min(encounter.DurationMs, activeDt.EndMs);
                    AdvanceWorldTime(skipWorld, encounter, jobModule, raidBuffWindows, skipTarget);
                    var skipLookahead = encounter.GetLookahead(skipWorld.NowMs);
                    var skipScore = skipWorld.TotalEffectivePotency + jobModule.EstimateHorizonResourceValue(skipWorld, skipLookahead);
                    InsertIntoBeam(localMap, new BeamNode(
                        skipWorld,
                        node.Actions,
                        skipScore,
                        jobModule.ComputeSearchStateHash(skipWorld),
                        jobModule.ComputeBurstBucket(skipWorld)));
                    localEval++;

                    if (dtCandidates.Count == 0 && !isGcdReady && baseWorld.NowMs + gcdRemain < activeDt.EndMs)
                    {
                        var waitGcdWorld = baseWorld.CloneForBranch();
                        AdvanceWorldTime(waitGcdWorld, encounter, jobModule, raidBuffWindows, waitGcdWorld.NowMs + gcdRemain);
                        var nextDtCands = jobModule.GetDowntimeCandidateActions(waitGcdWorld, isGcdWindow: true, canWeaveOffGcd: false);
                        if (nextDtCands.Count > 0)
                        {
                            var la = encounter.GetLookahead(waitGcdWorld.NowMs);
                            var sc = waitGcdWorld.TotalEffectivePotency + jobModule.EstimateHorizonResourceValue(waitGcdWorld, la);
                            InsertIntoBeam(localMap, new BeamNode(
                                waitGcdWorld,
                                node.Actions,
                                sc,
                                jobModule.ComputeSearchStateHash(waitGcdWorld),
                                jobModule.ComputeBurstBucket(waitGcdWorld)));
                            localEval++;
                        }
                    }

                    foreach (var actionId in dtCandidates)
                    {
                        var branch = baseWorld.CloneForBranch();
                        if (!TryStepSingleAction(branch, encounter, jobModule, raidBuffWindows, actionId, isItem: false))
                            continue;

                        localEval++;
                        var seq = new List<DriverActionRequest>(node.Actions.Count + 1);
                        seq.AddRange(node.Actions);
                        seq.Add(new DriverActionRequest(actionId, IsItem: false, IsGcd: isGcdReady));

                        var la = encounter.GetLookahead(branch.NowMs);
                        var sc = branch.TotalEffectivePotency + jobModule.EstimateHorizonResourceValue(branch, la);
                        InsertIntoBeam(localMap, new BeamNode(
                            branch,
                            seq,
                            sc,
                            jobModule.ComputeSearchStateHash(branch),
                            jobModule.ComputeBurstBucket(branch)));
                    }

                    return;
                }

                // 正常可攻击窗口
                var candidates = jobModule.GetCandidateActions(baseWorld, isGcdReady, canWeave);
                var lookahead = encounter.GetLookahead(baseWorld.NowMs);

                // 在能力技窗口，允许“不插能力技、直接等下一个 GCD”作为关键分支（延后能力技进团辅/避开锁血）
                if (!isGcdReady)
                {
                    var waitWorld = baseWorld.CloneForBranch();
                    var waitTarget = System.Math.Min(encounter.DurationMs, waitWorld.NowMs + gcdRemain);
                    AdvanceWorldTime(waitWorld, encounter, jobModule, raidBuffWindows, waitTarget);
                    var waitLa = encounter.GetLookahead(waitWorld.NowMs);
                    var waitScore = waitWorld.TotalEffectivePotency + jobModule.EstimateHorizonResourceValue(waitWorld, waitLa);
                    InsertIntoBeam(localMap, new BeamNode(
                        waitWorld,
                        node.Actions,
                        waitScore,
                        jobModule.ComputeSearchStateHash(waitWorld),
                        jobModule.ComputeBurstBucket(waitWorld)));
                    localEval++;
                }

                // 爆发药候选（仅在团辅临近/团辅中/收尾爆发窗口分支）
                if (options.EnablePotion
                    && canWeave
                    && baseWorld.NowMs >= baseWorld.PotionReadyAtMs
                    && (lookahead.CurrentRaidBuffRemainMs > 0 || lookahead.MsToNextRaidBuff <= 5_000 || lookahead.MsToFightEnd <= 32_000))
                {
                    var potBranch = baseWorld.CloneForBranch();
                    if (TryStepSingleAction(potBranch, encounter, jobModule, raidBuffWindows, SimWorld.DefaultPotionItemId, isItem: true))
                    {
                        localEval++;
                        var seq = new List<DriverActionRequest>(node.Actions.Count + 1);
                        seq.AddRange(node.Actions);
                        seq.Add(new DriverActionRequest(SimWorld.DefaultPotionItemId, IsItem: true, IsGcd: false));

                        var la = encounter.GetLookahead(potBranch.NowMs);
                        var sc = potBranch.TotalEffectivePotency + jobModule.EstimateHorizonResourceValue(potBranch, la);
                        InsertIntoBeam(localMap, new BeamNode(
                            potBranch,
                            seq,
                            sc,
                            jobModule.ComputeSearchStateHash(potBranch),
                            jobModule.ComputeBurstBucket(potBranch)));
                    }
                }

                foreach (var actionId in candidates)
                {
                    var branch = baseWorld.CloneForBranch();
                    if (!TryStepSingleAction(branch, encounter, jobModule, raidBuffWindows, actionId, isItem: false))
                        continue;

                    localEval++;
                    var seq = new List<DriverActionRequest>(node.Actions.Count + 1);
                    seq.AddRange(node.Actions);
                    seq.Add(new DriverActionRequest(actionId, IsItem: false, IsGcd: isGcdReady));

                    var la = encounter.GetLookahead(branch.NowMs);
                    var sc = branch.TotalEffectivePotency + jobModule.EstimateHorizonResourceValue(branch, la);
                    InsertIntoBeam(localMap, new BeamNode(
                        branch,
                        seq,
                        sc,
                        jobModule.ComputeSearchStateHash(branch),
                        jobModule.ComputeBurstBucket(branch)));
                }
            }

            if (options.ParallelExpand && beam.Count >= 16)
            {
                var sync = new object();
                Parallel.ForEach(
                    beam,
                    () => (Map: new Dictionary<long, BeamNode>(), Eval: 0),
                    (node, _, local) =>
                    {
                        var map = local.Map;
                        var ev = local.Eval;
                        ExpandNode(node, map, ref ev);
                        return (map, ev);
                    },
                    local =>
                    {
                        lock (sync)
                        {
                            stepEvaluated += local.Eval;
                            foreach (var kv in local.Map)
                                InsertIntoBeam(mergedMap, kv.Value);
                        }
                    });
            }
            else
            {
                foreach (var node in beam)
                    ExpandNode(node, mergedMap, ref stepEvaluated);
            }

            totalEvaluated += stepEvaluated;

            var activeNext = new List<BeamNode>(mergedMap.Count);
            foreach (var n in mergedMap.Values)
            {
                if (n.World.TotalEffectivePotency > bestAny.World.TotalEffectivePotency)
                    bestAny = n;

                if (n.World.NowMs >= encounter.DurationMs)
                {
                    if (bestCompleted == null || n.World.TotalEffectivePotency > bestCompleted.World.TotalEffectivePotency)
                        bestCompleted = n;
                }
                else
                {
                    activeNext.Add(n);
                }
            }

            if (activeNext.Count == 0)
                break;

            beam = SelectBeamWithDiversity(activeNext, beamWidth, options.EnableBucketedDiversity);
        }

        var chosen = bestCompleted ?? bestAny;

        // 用完整 DES 引擎精确重放搜出的最优序列，得到包含平 A、伤害延迟与完整时间轴的标准报告
        var replayWorld = new SimWorld(stats, encounter, rules, snapshot);
        var replayDriver = new SequenceRotationDriver("BeamSearch-Optimal", chosen.Actions, jobModule: jobModule);
        var fullReport = new SimulationEngine().Run(replayWorld, jobModule, replayDriver, recordTimeline: true);
        sw.Stop();

        return new BeamSearchResult(fullReport, chosen.Actions, totalEvaluated, sw.Elapsed);
    }

    private static List<BeamNode> SelectBeamWithDiversity(List<BeamNode> candidates, int beamWidth, bool enableBuckets)
    {
        if (candidates.Count <= beamWidth)
            return candidates.OrderByDescending(n => n.Score).ThenBy(n => n.StateHash).ToList();

        if (!enableBuckets)
            return candidates.OrderByDescending(n => n.Score).ThenBy(n => n.StateHash).Take(beamWidth).ToList();

        var selected = new List<BeamNode>(beamWidth);
        var usedHashes = new HashSet<long>(beamWidth);
        var perBucketQuota = System.Math.Max(2, beamWidth / 5);

        foreach (var group in candidates.GroupBy(c => c.BurstBucket).OrderBy(g => g.Key))
        {
            foreach (var item in group.OrderByDescending(n => n.Score).ThenBy(n => n.StateHash).Take(perBucketQuota))
            {
                if (selected.Count >= beamWidth)
                    break;
                if (usedHashes.Add(item.StateHash))
                    selected.Add(item);
            }
        }

        if (selected.Count < beamWidth)
        {
            foreach (var item in candidates.OrderByDescending(n => n.Score).ThenBy(n => n.StateHash))
            {
                if (selected.Count >= beamWidth)
                    break;
                if (usedHashes.Add(item.StateHash))
                    selected.Add(item);
            }
        }

        return selected;
    }

    private static void AdvanceWorldToNextDecision(
        SimWorld world,
        EncounterProfile encounter,
        IJobModule jobModule,
        IReadOnlyList<ExplicitPartyBuffWindow> raidBuffWindows,
        bool enableDowntimePrep)
    {
        if (world.AnimationLockUntilMs > world.NowMs)
        {
            AdvanceWorldTime(world, encounter, jobModule, raidBuffWindows, System.Math.Min(encounter.DurationMs, world.AnimationLockUntilMs));
        }

        while (world.NowMs < encounter.DurationMs)
        {
            var dt = encounter.GetActiveDowntime(world.NowMs);
            if (dt == null)
                break;

            if (dt.Kind == DowntimeKind.CutsceneStun || !enableDowntimePrep)
            {
                AdvanceWorldTime(world, encounter, jobModule, raidBuffWindows, System.Math.Min(encounter.DurationMs, dt.EndMs));
                continue;
            }

            // Untargetable 窗口：若当前或等完当前 GCD 后存在可执行的准备动作，则停在窗口内展开分支；否则直接跳过
            var gcdRemain = world.GcdRemainMs;
            var isGcdReady = gcdRemain <= 0;
            var minLockMs = world.Rules.DefaultAnimationLockMs + world.Stats.NetworkLockTaxMs;
            var maxOgcds = world.LastGcdAnimationLockMs > world.Rules.DefaultAnimationLockMs + 200 ? 1 : 2;
            var canWeave = !isGcdReady && gcdRemain >= minLockMs && world.OgcdsUsedInCurrentGcd < maxOgcds;
            if (jobModule.GetDowntimeCandidateActions(world, isGcdReady, canWeave).Count > 0)
                break;

            if (!isGcdReady && world.NowMs + gcdRemain < dt.EndMs)
            {
                var nextGcdAt = System.Math.Min(encounter.DurationMs, world.NowMs + gcdRemain);
                AdvanceWorldTime(world, encounter, jobModule, raidBuffWindows, nextGcdAt);
                if (jobModule.GetDowntimeCandidateActions(world, isGcdWindow: true, canWeaveOffGcd: false).Count > 0)
                    break;
            }

            AdvanceWorldTime(world, encounter, jobModule, raidBuffWindows, System.Math.Min(encounter.DurationMs, dt.EndMs));
        }
    }

    private static void AdvanceWorldTime(
        SimWorld world,
        EncounterProfile encounter,
        IJobModule jobModule,
        IReadOnlyList<ExplicitPartyBuffWindow> raidBuffWindows,
        long targetMs)
    {
        var clampedTarget = System.Math.Min(encounter.DurationMs, targetMs);
        if (clampedTarget <= world.NowMs)
        {
            world.PruneExpiredStatuses();
            ApplyPartyBuffsAt(world, raidBuffWindows);
            return;
        }

        var fromMs = world.NowMs;

        // 收集区间 (fromMs, clampedTarget] 内的停手/转场清除点与 3s ServerTick
        foreach (var dt in encounter.Downtimes)
        {
            if (dt.ClearsTargetDebuffs && dt.StartMs > fromMs && dt.StartMs <= clampedTarget)
            {
                ProcessServerTicksInRange(world, encounter, jobModule, fromMs, dt.StartMs);
                world.NowMs = dt.StartMs;
                world.TargetStatuses.Clear();
                fromMs = dt.StartMs;
            }
        }

        foreach (var ph in encounter.Phases)
        {
            if (ph.ClearsTargetDebuffsOnStart && ph.StartMs > fromMs && ph.StartMs <= clampedTarget)
            {
                ProcessServerTicksInRange(world, encounter, jobModule, fromMs, ph.StartMs);
                world.NowMs = ph.StartMs;
                world.TargetStatuses.Clear();
                fromMs = ph.StartMs;
            }
        }

        ProcessServerTicksInRange(world, encounter, jobModule, fromMs, clampedTarget);
        world.NowMs = clampedTarget;
        world.PruneExpiredStatuses();
        ApplyPartyBuffsAt(world, raidBuffWindows);
    }

    private static void ProcessServerTicksInRange(
        SimWorld world,
        EncounterProfile encounter,
        IJobModule jobModule,
        long fromExclusiveMs,
        long toInclusiveMs)
    {
        if (toInclusiveMs <= fromExclusiveMs)
            return;

        var offset = encounter.ServerTickOffsetMs;
        long firstTick;
        if (fromExclusiveMs < offset)
        {
            firstTick = offset;
        }
        else
        {
            var k = (fromExclusiveMs - offset) / 3000 + 1;
            firstTick = offset + k * 3000;
        }

        for (var tickMs = firstTick; tickMs <= toInclusiveMs; tickMs += 3000)
        {
            world.NowMs = tickMs;
            world.PruneExpiredStatuses();
            world.AddMp(200);
            jobModule.OnServerTick(world);

            if (encounter.IsBossTargetable(tickMs))
            {
                var weight = encounter.GetDamageWeight(tickMs);
                if (weight > 0)
                {
                    foreach (var st in world.TargetStatuses.Values)
                    {
                        if (st.ExpiresAtMs <= tickMs || st.DotTickPotency <= 0 || st.DotSnapshotModifiers == null)
                            continue;

                        var ep = FfxivDamageMath.ComputeEffectivePotency(
                            st.DotTickPotency,
                            world.Stats,
                            st.DotSnapshotModifiers.Value,
                            targetCount: 1,
                            isAoe: false,
                            snapshot: world.Snapshot) * weight;

                        world.DotEffectivePotency += ep;
                        world.TotalEffectivePotency += ep;
                        world.TotalRawPotency += st.DotTickPotency;
                    }
                }
            }
        }
    }

    private static void ApplyPartyBuffsAt(SimWorld world, IReadOnlyList<ExplicitPartyBuffWindow> raidBuffWindows)
    {
        foreach (var win in raidBuffWindows)
        {
            if (world.NowMs < win.StartMs || world.NowMs >= win.EndMs)
                continue;

            if (win.IsTargetDebuff || win.StatusId is 1221 or 638)
            {
                world.TargetStatuses[win.StatusId] = new ActiveStatus
                {
                    StatusId = win.StatusId,
                    Name = win.Name,
                    AppliedAtMs = win.StartMs,
                    ExpiresAtMs = win.EndMs,
                    DamageMultiplier = win.DamageMultiplier,
                    CritRateBonus = win.CritRateBonus,
                    DirectHitRateBonus = win.DirectHitRateBonus,
                    IsRaidBuff = true,
                    IsTargetDebuff = true,
                };
            }
            else
            {
                world.SelfStatuses[win.StatusId] = new ActiveStatus
                {
                    StatusId = win.StatusId,
                    Name = win.Name,
                    AppliedAtMs = win.StartMs,
                    ExpiresAtMs = win.EndMs,
                    DamageMultiplier = win.DamageMultiplier,
                    CritRateBonus = win.CritRateBonus,
                    DirectHitRateBonus = win.DirectHitRateBonus,
                    IsRaidBuff = true,
                };
            }
        }
    }

    private static bool TryStepSingleAction(
        SimWorld world,
        EncounterProfile encounter,
        IJobModule jobModule,
        IReadOnlyList<ExplicitPartyBuffWindow> raidBuffWindows,
        uint actionId,
        bool isItem)
    {
        var startMs = world.NowMs;

        if (isItem)
        {
            if (startMs + world.CooldownToleranceMs < world.PotionReadyAtMs)
                return false;

            var lockMsPot = world.Stats.PotionAnimationLockMs + world.Stats.NetworkLockTaxMs;
            world.AnimationLockUntilMs = startMs + lockMsPot;
            world.PotionReadyAtMs = startMs + world.Stats.PotionCooldownMs;
            world.LastUsedAtMs[actionId] = startMs;
            world.OgcdCount++;
            world.OgcdsUsedInCurrentGcd++;

            var applyAt = startMs + world.Stats.PotionApplicationDelayMs;
            world.SelfStatuses[SimWorld.PotionStatusId] = new ActiveStatus
            {
                StatusId = SimWorld.PotionStatusId,
                Name = "爆发药",
                AppliedAtMs = applyAt,
                ExpiresAtMs = applyAt + world.Stats.PotionDurationMs,
                DamageMultiplier = world.Stats.PotionDamageMultiplier,
                IsRaidBuff = false,
            };

            AdvanceWorldTime(world, encounter, jobModule, raidBuffWindows, world.AnimationLockUntilMs);
            return true;
        }

        if (!encounter.IsPlayerActionable(startMs))
            return false;

        if (!encounter.IsBossTargetable(startMs) && !jobModule.CanExecuteDuringDowntime(world, actionId))
            return false;

        if (!jobModule.CanExecute(world, actionId, out _))
            return false;

        var preMods = world.CollectDamageModifiers(false, false);
        var res = jobModule.ResolveAndCommitSnapshot(world, actionId);
        var lockMs = res.AnimationLockMs + world.Stats.NetworkLockTaxMs;

        if (res.IsGcd)
        {
            var gcdGroup = world.GetCooldownGroup(SimWorld.GcdCooldownGroup, res.RecastMs, 1);
            gcdGroup.ConsumeCharge(startMs, res.RecastMs, 1);
            gcdGroup.LastActionId = res.EffectiveActionId;
            world.LastGcdActionId = res.EffectiveActionId;
            world.OgcdsUsedInCurrentGcd = 0;
            world.LastGcdAnimationLockMs = res.AnimationLockMs;
            world.GcdCount++;
        }
        else
        {
            var cdGroup = world.GetCooldownGroup(res.CooldownGroup, res.RecastMs, res.MaxCharges);
            cdGroup.ConsumeCharge(startMs, res.RecastMs, res.MaxCharges);
            cdGroup.LastActionId = res.EffectiveActionId;
            world.OgcdCount++;
            world.OgcdsUsedInCurrentGcd++;
        }

        if (res.CastMs > 0)
        {
            world.CastStartMs = startMs;
            world.CastEndMs = startMs + res.CastMs;
            world.CastingActionId = res.EffectiveActionId;
            world.AnimationLockUntilMs = System.Math.Max(startMs + lockMs, world.CastEndMs + 100);
        }
        else
        {
            world.AnimationLockUntilMs = startMs + lockMs;
        }

        world.LastUsedAtMs[actionId] = startMs;
        world.LastUsedAtMs[res.EffectiveActionId] = startMs;

        var mods = new DamageModifiers(
            preMods.DamageMultiplier,
            preMods.CritRateBonus,
            preMods.DirectHitRateBonus,
            res.GuaranteedCrit,
            res.GuaranteedDirectHit);

        // 防吞伤害 & 阶段权重：仅在 ApplicationDelayMs 落地时 Boss 仍在场且未锁血才计入威力
        var hitMs = startMs + res.ApplicationDelayMs;
        if (res.RawPotency > 0 && hitMs <= encounter.DurationMs && encounter.IsBossTargetable(hitMs))
        {
            var hitWeight = encounter.GetDamageWeight(hitMs);
            if (hitWeight > 0)
            {
                var hitTargets = encounter.GetTargetCount(hitMs);
                var ep = FfxivDamageMath.ComputeEffectivePotency(
                    res.RawPotency,
                    world.Stats,
                    mods,
                    hitTargets,
                    res.IsAoe,
                    res.AoeFalloff,
                    world.Snapshot) * hitWeight;
                world.TotalRawPotency += res.RawPotency;
                world.TotalEffectivePotency += ep;
            }
        }

        if (res.DelayedStatuses is { Count: > 0 })
        {
            foreach (var ds in res.DelayedStatuses)
                world.ApplyDelayedStatus(ds);
        }

        if (res.DelayedPetHits is { Count: > 0 })
        {
            foreach (var petHit in res.DelayedPetHits)
            {
                var petHitMs = startMs + petHit.DelayMs;
                if (petHitMs <= encounter.DurationMs && encounter.IsBossTargetable(petHitMs))
                {
                    var petWeight = encounter.GetDamageWeight(petHitMs);
                    if (petWeight > 0)
                    {
                        var petMods = CollectModifiersAtTime(world, raidBuffWindows, petHitMs);
                        var ep = FfxivDamageMath.ComputeEffectivePotency(
                            petHit.RawPotency,
                            world.Stats,
                            petMods,
                            encounter.GetTargetCount(petHitMs),
                            petHit.IsAoe,
                            petHit.AoeFalloff,
                            world.Snapshot) * petWeight;
                        world.TotalRawPotency += petHit.RawPotency;
                        world.TotalEffectivePotency += ep;
                    }
                }
            }
        }

        jobModule.OnActionApplied(world, res);
        AdvanceWorldTime(world, encounter, jobModule, raidBuffWindows, world.AnimationLockUntilMs);
        return true;
    }

    private static DamageModifiers CollectModifiersAtTime(
        SimWorld world,
        IReadOnlyList<ExplicitPartyBuffWindow> raidBuffWindows,
        long timeMs)
    {
        var dmgMult = 1.0;
        var critBonus = 0.0;
        var dhBonus = 0.0;

        if (world.SelfStatuses.TryGetValue(SimWorld.PotionStatusId, out var pot) && pot.ExpiresAtMs > timeMs)
            dmgMult *= pot.DamageMultiplier;

        foreach (var win in raidBuffWindows)
        {
            if (timeMs >= win.StartMs && timeMs < win.EndMs)
            {
                dmgMult *= win.DamageMultiplier;
                critBonus += win.CritRateBonus;
                dhBonus += win.DirectHitRateBonus;
            }
        }

        return new DamageModifiers(dmgMult, critBonus, dhBonus, false, false);
    }

    private static void InsertIntoBeam(Dictionary<long, BeamNode> bucket, BeamNode candidate)
    {
        if (!bucket.TryGetValue(candidate.StateHash, out var existing) || candidate.Score > existing.Score)
        {
            bucket[candidate.StateHash] = candidate;
        }
    }

    private sealed record BeamNode(
        SimWorld World,
        List<DriverActionRequest> Actions,
        double Score,
        long StateHash,
        int BurstBucket);
}
