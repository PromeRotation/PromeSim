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

public sealed record BeamSearchResult(
    SimReport BestReport,
    IReadOnlyList<DriverActionRequest> BestSequence,
    int EvaluatedStates,
    TimeSpan Elapsed);

/// <summary>
/// 多核并行寻优器：提供两类寻优能力：
/// 1) ParameterSweeper：并行扫描技速档位 × ACR 参数/QT 组合 × 副本轴，找实战最优配置。
/// 2) BeamSearchOptimizer：按状态哈希剪枝的束搜索，在合法动作空间里自动发现理论最佳技能序列。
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

    /// <summary>
    /// 序列级束搜索（Beam Search）：逐步推进每个 GCD 窗口并展开合法 GCD + 0~2 次能力技分支，搜索理论最高期望威力循环。
    /// </summary>
    public static BeamSearchResult SearchBestSequence(
        PlayerStats stats,
        EncounterProfile encounter,
        JobRulePack rules,
        IJobModule jobModule,
        GameDataSnapshot? snapshot = null,
        int beamWidth = 48,
        int maxSteps = 220)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var rootWorld = new SimWorld(stats, encounter, rules, snapshot);
        jobModule.Initialize(rootWorld);
        rootWorld.InCombat = true;
        rootWorld.NowMs = 0;
        rootWorld.NextExpectedGcdReadyMs = 0;

        var beam = new List<BeamNode> { new(rootWorld, new List<DriverActionRequest>(), 0.0) };
        var evaluated = 0;
        BeamNode bestCompleted = beam[0];

        for (var step = 0; step < maxSteps && beam.Count > 0; step++)
        {
            var nextMap = new Dictionary<long, BeamNode>();

            foreach (var node in beam)
            {
                if (node.World.NowMs >= encounter.DurationMs)
                {
                    if (node.Score > bestCompleted.Score)
                        bestCompleted = node;
                    continue;
                }

                // 推进当前世界到下一个合法决策时间点（跳过上天停手）
                var baseWorld = node.World.CloneForBranch();
                AdvanceWorldToNextDecision(baseWorld, encounter);
                if (baseWorld.NowMs >= encounter.DurationMs)
                {
                    var finishedScore = baseWorld.TotalEffectivePotency;
                    if (finishedScore > bestCompleted.Score)
                        bestCompleted = new BeamNode(baseWorld, node.Actions, finishedScore);
                    continue;
                }

                var gcdRemain = baseWorld.GcdRemainMs;
                var isGcdReady = gcdRemain <= 0;
                var minLockMs = rules.DefaultAnimationLockMs + stats.NetworkLockTaxMs;
                var maxOgcdsInGcd = baseWorld.LastGcdAnimationLockMs > rules.DefaultAnimationLockMs + 200 ? 1 : 2;
                var canWeave = !isGcdReady && gcdRemain >= minLockMs && baseWorld.OgcdsUsedInCurrentGcd < maxOgcdsInGcd;

                var candidates = jobModule.GetCandidateActions(baseWorld, isGcdReady, canWeave);

                // 在能力技窗口，允许“不插能力技、直接等下一个 GCD”作为关键分支（用来测试延后能力技进团辅）
                if (!isGcdReady)
                {
                    var waitWorld = baseWorld.CloneForBranch();
                    waitWorld.NowMs = System.Math.Min(encounter.DurationMs, waitWorld.NowMs + gcdRemain);
                    waitWorld.PruneExpiredStatuses();
                    ApplyPartyBuffsAt(waitWorld, encounter);
                    var score = waitWorld.TotalEffectivePotency + jobModule.EstimateRemainingResourceValue(waitWorld);
                    InsertIntoBeam(nextMap, new BeamNode(waitWorld, node.Actions, score));
                    evaluated++;
                }

                foreach (var actionId in candidates)
                {
                    var branch = baseWorld.CloneForBranch();
                    if (!TryStepSingleAction(branch, jobModule, actionId))
                        continue;

                    evaluated++;
                    var seq = new List<DriverActionRequest>(node.Actions.Count + 1);
                    seq.AddRange(node.Actions);
                    seq.Add(new DriverActionRequest(actionId, IsItem: false, IsGcd: isGcdReady));

                    var score = branch.TotalEffectivePotency + jobModule.EstimateRemainingResourceValue(branch);
                    var nextNode = new BeamNode(branch, seq, score);
                    if (branch.NowMs >= encounter.DurationMs && score > bestCompleted.Score)
                        bestCompleted = nextNode;

                    InsertIntoBeam(nextMap, nextNode);
                }
            }

            beam = nextMap.Values
                .OrderByDescending(n => n.Score)
                .Take(beamWidth)
                .ToList();

            if (beam.Count > 0 && beam[0].World.TotalEffectivePotency > bestCompleted.World.TotalEffectivePotency)
                bestCompleted = beam[0];
        }

        // 用完整 DES 引擎精确重放搜出的最优序列，得到包含平 A、伤害延迟与完整时间轴的标准报告
        var replayWorld = new SimWorld(stats, encounter, rules, snapshot);
        var replayDriver = new SequenceRotationDriver("BeamSearch-Optimal", bestCompleted.Actions);
        var fullReport = new SimulationEngine().Run(replayWorld, jobModule, replayDriver, recordTimeline: true);
        sw.Stop();

        return new BeamSearchResult(fullReport, bestCompleted.Actions, evaluated, sw.Elapsed);
    }

    private static void AdvanceWorldToNextDecision(SimWorld world, EncounterProfile encounter)
    {
        if (world.AnimationLockUntilMs > world.NowMs)
            world.NowMs = world.AnimationLockUntilMs;

        // 跳过 Boss 上天停手
        foreach (var dt in encounter.Downtimes)
        {
            if (world.NowMs >= dt.StartMs && world.NowMs < dt.EndMs)
            {
                world.NowMs = dt.EndMs;
            }
        }

        world.PruneExpiredStatuses();
        ApplyPartyBuffsAt(world, encounter);
    }

    private static void ApplyPartyBuffsAt(SimWorld world, EncounterProfile encounter)
    {
        foreach (var buff in encounter.PartyBuffs)
        {
            if (world.NowMs < buff.FirstApplyMs)
                continue;

            var elapsed = world.NowMs - buff.FirstApplyMs;
            var cycleIndex = elapsed / buff.PeriodMs;
            var windowStart = buff.FirstApplyMs + cycleIndex * buff.PeriodMs;
            var windowEnd = windowStart + buff.DurationMs;
            if (world.NowMs >= windowStart && world.NowMs < windowEnd)
            {
                if (buff.StatusId == 1221)
                {
                    world.TargetStatuses[buff.StatusId] = new ActiveStatus
                    {
                        StatusId = buff.StatusId,
                        Name = buff.Name,
                        AppliedAtMs = windowStart,
                        ExpiresAtMs = windowEnd,
                        DamageMultiplier = buff.DamageMultiplier,
                        CritRateBonus = buff.CritRateBonus,
                        DirectHitRateBonus = buff.DirectHitRateBonus,
                        IsRaidBuff = true,
                        IsTargetDebuff = true,
                    };
                }
                else
                {
                    world.SelfStatuses[buff.StatusId] = new ActiveStatus
                    {
                        StatusId = buff.StatusId,
                        Name = buff.Name,
                        AppliedAtMs = windowStart,
                        ExpiresAtMs = windowEnd,
                        DamageMultiplier = buff.DamageMultiplier,
                        CritRateBonus = buff.CritRateBonus,
                        DirectHitRateBonus = buff.DirectHitRateBonus,
                        IsRaidBuff = true,
                    };
                }
            }
        }
    }

    private static bool TryStepSingleAction(SimWorld world, IJobModule jobModule, uint actionId)
    {
        if (!jobModule.CanExecute(world, actionId, out _))
            return false;

        var preMods = world.CollectDamageModifiers(false, false);
        var res = jobModule.ResolveAndCommitSnapshot(world, actionId);
        var lockMs = res.AnimationLockMs + world.Stats.NetworkLockTaxMs;
        if (res.IsGcd)
        {
            var gcdGroup = world.GetCooldownGroup(SimWorld.GcdCooldownGroup, res.RecastMs, 1);
            gcdGroup.ConsumeCharge(world.NowMs, res.RecastMs, 1);
            world.OgcdsUsedInCurrentGcd = 0;
            world.LastGcdAnimationLockMs = res.AnimationLockMs;
            world.GcdCount++;
        }
        else
        {
            var cdGroup = world.GetCooldownGroup(res.CooldownGroup, res.RecastMs, res.MaxCharges);
            cdGroup.ConsumeCharge(world.NowMs, res.RecastMs, res.MaxCharges);
            world.OgcdCount++;
            world.OgcdsUsedInCurrentGcd++;
        }

        world.AnimationLockUntilMs = world.NowMs + lockMs;
        world.LastUsedAtMs[actionId] = world.NowMs;
        world.LastUsedAtMs[res.EffectiveActionId] = world.NowMs;

        var mods = new DamageModifiers(
            preMods.DamageMultiplier,
            preMods.CritRateBonus,
            preMods.DirectHitRateBonus,
            res.GuaranteedCrit,
            res.GuaranteedDirectHit);
        if (res.RawPotency > 0)
        {
            var ep = FfxivDamageMath.ComputeEffectivePotency(
                res.RawPotency,
                world.Stats,
                mods,
                world.CurrentTargetCount,
                res.IsAoe,
                res.AoeFalloff,
                world.Snapshot);
            world.TotalRawPotency += res.RawPotency;
            world.TotalEffectivePotency += ep;
        }

        if (res.DelayedStatuses is { Count: > 0 })
        {
            foreach (var ds in res.DelayedStatuses)
                world.ApplyDelayedStatus(ds);
        }

        jobModule.OnActionApplied(world, res);
        world.NowMs = world.AnimationLockUntilMs;
        return true;
    }

    private static void InsertIntoBeam(Dictionary<long, BeamNode> bucket, BeamNode candidate)
    {
        var key = ComputeStateHash(candidate.World);
        if (!bucket.TryGetValue(key, out var existing) || candidate.Score > existing.Score)
        {
            bucket[key] = candidate;
        }
    }

    private static long ComputeStateHash(SimWorld w)
    {
        unchecked
        {
            long h = 17;
            h = h * 31 + (w.NowMs / 500);
            h = h * 31 + w.LastComboActionId;
            h = h * 31 + (w.PrimaryGauge / 10);
            h = h * 31 + (w.HasSelfStatus(2677) ? 1 : 0);
            h = h * 31 + w.GetSelfStatusStacks(1177);
            h = h * 31 + (w.HasSelfStatus(1897) ? 1 : 0);
            h = h * 31 + (w.HasSelfStatus(2624) ? 1 : 0);
            h = h * 31 + (w.HasSelfStatus(3834) ? 1 : 0);
            h = h * 31 + (w.HasSelfStatus(3901) ? 1 : 0);
            h = h * 31 + (w.IsGcdActive ? 1 : 0);
            // 关键大招冷却分桶，避免误把有爆发和无爆发的状态合并
            if (w.Cooldowns.TryGetValue(12, out var ir))
                h = h * 31 + (ir.GetCooldownRemainMs(w.NowMs) / 5000);
            if (w.Cooldowns.TryGetValue(20, out var inf))
                h = h * 31 + inf.GetAvailableWholeCharges(w.NowMs);
            if (w.Cooldowns.TryGetValue(9, out var uph))
                h = h * 31 + (uph.GetCooldownRemainMs(w.NowMs) / 5000);
            return h;
        }
    }

    private sealed record BeamNode(SimWorld World, List<DriverActionRequest> Actions, double Score);
}
