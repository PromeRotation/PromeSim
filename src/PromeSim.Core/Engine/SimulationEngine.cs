using PromeSim.Core.Math;

namespace PromeSim.Core.Engine;

internal enum SimEventKind
{
    PartyBuffApply = 1,
    ServerTick = 2,
    DelayedStatusApply = 3,
    ActionApply = 4,
    AutoAttack = 5,
    CombatStart = 6,
    PrePullAction = 7,
    DecisionPoint = 8,
    PetAttack = 9,
    PhaseTransition = 10,
    DowntimeStart = 11,
}

internal sealed record SimEvent(
    long TimeMs,
    SimEventKind Kind,
    object? Payload = null);

internal sealed record PendingActionApply(
    ActionResolution Resolution,
    DamageModifiers SnapshotModifiers,
    int TargetCount,
    bool InRaidBuff,
    long SnapshotTimeMs);

public sealed record RecordedActionEvent(
    long TimeMs,
    uint ActionId,
    string Name,
    bool IsGcd,
    bool IsItem);

public sealed record RecordedActionOutcome(
    RecordedActionEvent Event,
    bool Legal,
    string Reason,
    uint EffectiveActionId,
    int GaugeBefore,
    int GaugeAfter,
    bool ComboMatched,
    double RawPotency,
    double EffectivePotency,
    bool GuaranteedCritDh);

/// <summary>
/// 真实时间戳回放会话：复用与 SimulationEngine 完全一致的快照/提交/延迟生效状态机，供任意职业的 FFLogs 实机日志回放校验器驱动。
/// </summary>
public sealed class SimReplaySession
{
    private readonly PriorityQueue<SimEvent, (long TimeMs, int Priority, long Seq)> _queue = new();
    private readonly List<(long TimeMs, DelayedStatusGrant Grant)> _pendingDelayedStatuses = new();
    private long _seq;
    private long _nextMpTickMs = 3000;

    public SimWorld World { get; }
    public IJobModule JobModule { get; }

    internal SimReplaySession(SimWorld world, IJobModule jobModule)
    {
        World = world;
        JobModule = jobModule;
        JobModule.Initialize(World);
        World.NowMs = 0;
        World.InCombat = true;
        World.CombatStartMs = 0;
    }

    private void Enqueue(long timeMs, SimEventKind kind, object? payload = null)
    {
        _queue.Enqueue(new SimEvent(timeMs, kind, payload), (timeMs, (int)kind, ++_seq));
    }

    public bool HasPendingDelayedStatus(uint statusId, long withinMs)
    {
        foreach (var (t, g) in _pendingDelayedStatuses)
        {
            if (g.StatusId == statusId && t >= World.NowMs && t - World.NowMs <= withinMs)
                return true;
        }
        return false;
    }

    public void AdvanceTo(long targetTimeMs)
    {
        while (_queue.TryPeek(out var next, out _) && next.TimeMs <= targetTimeMs)
        {
            _queue.Dequeue();
            World.NowMs = next.TimeMs;
            World.PruneExpiredStatuses();
            switch (next.Kind)
            {
                case SimEventKind.DelayedStatusApply:
                {
                    var grant = (DelayedStatusGrant)next.Payload!;
                    _pendingDelayedStatuses.RemoveAll(x => x.TimeMs == next.TimeMs && ReferenceEquals(x.Grant, grant));
                    World.ApplyDelayedStatus(grant);
                    break;
                }
                case SimEventKind.ActionApply:
                {
                    var pending = (PendingActionApply)next.Payload!;
                    SimulationEngine.ApplyPendingDamageInternal(World, JobModule, pending);
                    break;
                }
            }
        }

        while (_nextMpTickMs <= targetTimeMs)
        {
            World.NowMs = _nextMpTickMs;
            World.PruneExpiredStatuses();
            if (World.InCombat)
            {
                World.AddMp(200);
                JobModule.OnServerTick(World);
            }
            _nextMpTickMs += 3000;
        }
        if (targetTimeMs > World.NowMs)
            World.NowMs = targetTimeMs;
        World.PruneExpiredStatuses();
    }

    public RecordedActionOutcome ExecuteRecordedAction(
        RecordedActionEvent ev,
        bool recordTimeline = true,
        bool forceOnViolation = true)
    {
        AdvanceTo(ev.TimeMs);
        if (ev.TimeMs >= 0 && !World.InCombat)
        {
            World.InCombat = true;
            World.CombatStartMs = 0;
        }

        var gaugeBefore = World.PrimaryGauge;
        if (ev.IsItem)
        {
            var legalItem = World.NowMs + World.CooldownToleranceMs >= World.PotionReadyAtMs;
            var reasonItem = legalItem
                ? "OK"
                : $"爆发药冷却中 (剩余 {World.PotionReadyAtMs - World.NowMs}ms)";

            if (legalItem || forceOnViolation)
            {
                SimulationEngine.CommitPotionInternal(
                    World,
                    ev.ActionId,
                    ev.Name,
                    (t, kind, payload) =>
                    {
                        if (kind == SimEventKind.DelayedStatusApply && payload is DelayedStatusGrant g)
                            _pendingDelayedStatuses.Add((t, g));
                        Enqueue(t, kind, payload);
                    },
                    recordTimeline);
            }

            return new RecordedActionOutcome(
                ev,
                legalItem,
                reasonItem,
                ev.ActionId,
                gaugeBefore,
                World.PrimaryGauge,
                ComboMatched: false,
                RawPotency: 0,
                EffectivePotency: 0,
                GuaranteedCritDh: false);
        }

        var legal = JobModule.CanExecute(World, ev.ActionId, out var reason);
        var resolvedId = JobModule.ResolveAdjustedActionId(World, ev.ActionId);
        var rule = World.Rules.GetAction(resolvedId);

        if (rule == null)
        {
            return new RecordedActionOutcome(
                ev,
                Legal: false,
                Reason: reason,
                EffectiveActionId: resolvedId,
                GaugeBefore: gaugeBefore,
                GaugeAfter: World.PrimaryGauge,
                ComboMatched: false,
                RawPotency: 0,
                EffectivePotency: 0,
                GuaranteedCritDh: false);
        }

        var comboMatched = rule.ComboFromId != 0
            && World.LastComboActionId == rule.ComboFromId
            && World.NowMs < World.ComboExpiresAtMs + World.CooldownToleranceMs;

        if (!legal && !forceOnViolation)
        {
            return new RecordedActionOutcome(
                ev,
                Legal: false,
                Reason: reason,
                EffectiveActionId: resolvedId,
                GaugeBefore: gaugeBefore,
                GaugeAfter: World.PrimaryGauge,
                ComboMatched: comboMatched,
                RawPotency: 0,
                EffectivePotency: 0,
                GuaranteedCritDh: false);
        }

        var (res, expectedEp) = SimulationEngine.CommitActionInternal(
            World,
            JobModule,
            ev.ActionId,
            (t, kind, payload) =>
            {
                if (kind == SimEventKind.DelayedStatusApply && payload is DelayedStatusGrant g)
                    _pendingDelayedStatuses.Add((t, g));
                Enqueue(t, kind, payload);
            },
            recordTimeline);

        // FFLogs 的有读条法术（如圣灵预读）在咏唱完成时记录 cast，而 GCD 早在 CastMs 前开读时即已启动。
        if (res.IsGcd && res.CastMs > 0)
        {
            var gcdGroup = World.GetCooldownGroup(SimWorld.GcdCooldownGroup, res.RecastMs, 1);
            gcdGroup.FullRechargeAtMs = World.NowMs - res.CastMs + res.RecastMs;
            World.CastEndMs = World.NowMs;
        }

        return new RecordedActionOutcome(
            ev,
            legal,
            reason,
            res.EffectiveActionId,
            gaugeBefore,
            World.PrimaryGauge,
            comboMatched,
            res.RawPotency,
            expectedEp,
            res.GuaranteedCrit && res.GuaranteedDirectHit);
    }

    public SimReport Finish(string driverName)
    {
        AdvanceTo(World.Encounter.DurationMs);
        return World.BuildReport(driverName);
    }
}

/// <summary>
/// 确定性离散事件仿真引擎（DES）：基于优先队列在精确毫秒节点推进战斗，完整建模快照/生效延迟、动画锁、卡 GCD、3s Tick 与团辅对齐。
/// </summary>
public sealed class SimulationEngine
{
    public const int DefaultQueueWindowMs = 500;
    public const int DefaultWeaveSafetyBufferMs = 600;

    public SimReplaySession CreateReplaySession(SimWorld world, IJobModule jobModule)
        => new(world, jobModule);

    public SimReport Run(
        SimWorld world,
        IJobModule jobModule,
        IRotationDriver driver,
        bool recordTimeline = true)
    {
        var queue = new PriorityQueue<SimEvent, (long TimeMs, int Priority, long Seq)>();
        long seq = 0;
        long nextIdleWakeupAtMs = long.MinValue;

        void Enqueue(long timeMs, SimEventKind kind, object? payload = null)
        {
            if (timeMs > world.Encounter.DurationMs)
                return;
            queue.Enqueue(new SimEvent(timeMs, kind, payload), (timeMs, (int)kind, ++seq));
        }

        void ScheduleIdleWakeup(long targetMs)
        {
            if (targetMs > world.NowMs && targetMs <= world.Encounter.DurationMs && targetMs > nextIdleWakeupAtMs)
            {
                nextIdleWakeupAtMs = targetMs;
                Enqueue(targetMs, SimEventKind.DecisionPoint);
            }
        }

        jobModule.Initialize(world);
        driver.Initialize(world);

        // 1. 排入倒计时动作与 0ms 开怪事件
        foreach (var pre in driver.GetPrePullActions(world))
        {
            var t = System.Math.Max(-world.Encounter.PrePullCountdownMs, pre.TriggerAtMs);
            if (t < 0)
                Enqueue(t, SimEventKind.PrePullAction, pre);
        }

        Enqueue(0, SimEventKind.CombatStart);

        // 2. 排入 3s Server Tick（用于 DoT 与 MP 自然回复）
        for (long t = world.Encounter.ServerTickOffsetMs; t <= world.Encounter.DurationMs; t += 3000)
        {
            Enqueue(t, SimEventKind.ServerTick);
        }

        // 3. 排入副本团辅周期与显式时间轴窗口
        foreach (var win in world.Encounter.ExpandPartyBuffWindows())
        {
            if (win.StartMs >= 0 && win.StartMs < world.Encounter.DurationMs)
            {
                Enqueue(win.StartMs, SimEventKind.PartyBuffApply, win);
                // 团辅开启瞬间给决策器一次唤醒机会，便于对齐能力技
                Enqueue(win.StartMs, SimEventKind.DecisionPoint);
            }
        }

        // 4. 排入副本上天开始与落地恢复节点
        foreach (var dt in world.Encounter.Downtimes)
        {
            if (dt.StartMs >= 0 && dt.StartMs < world.Encounter.DurationMs)
                Enqueue(dt.StartMs, SimEventKind.DowntimeStart, dt);
            if (dt.EndMs > 0 && dt.EndMs < world.Encounter.DurationMs)
                Enqueue(dt.EndMs, SimEventKind.DecisionPoint);
        }

        // 4b. 排入阶段切换节点（处理转场清除目标 DoT/Debuff）
        foreach (var phase in world.Encounter.Phases)
        {
            if (phase.ClearsTargetDebuffsOnStart && phase.StartMs > 0 && phase.StartMs < world.Encounter.DurationMs)
                Enqueue(phase.StartMs, SimEventKind.PhaseTransition, phase);
        }

        // 5. 排入平 A 周期（开怪起每 WeaponDelayMs 一次）
        if (world.Stats.IncludeAutoAttacks && world.Stats.WeaponDelayMs > 0)
        {
            Enqueue(0, SimEventKind.AutoAttack);
        }

        while (queue.TryDequeue(out var ev, out _))
        {
            if (ev.TimeMs > world.Encounter.DurationMs)
                break;

            world.NowMs = ev.TimeMs;
            world.PruneExpiredStatuses();

            switch (ev.Kind)
            {
                case SimEventKind.PartyBuffApply:
                {
                    var win = (ExplicitPartyBuffWindow)ev.Payload!;
                    var durMs = win.EndMs - win.StartMs;
                    if (durMs <= 0)
                        break;

                    if (win.IsTargetDebuff || win.StatusId is 1221 or 638) // 连环计 / 夺取 为目标易伤/暴击 Debuff
                    {
                        world.TargetStatuses[win.StatusId] = new ActiveStatus
                        {
                            StatusId = win.StatusId,
                            Name = win.Name,
                            AppliedAtMs = world.NowMs,
                            ExpiresAtMs = world.NowMs + durMs,
                            DamageMultiplier = win.DamageMultiplier,
                            CritRateBonus = win.CritRateBonus,
                            DirectHitRateBonus = win.DirectHitRateBonus,
                            IsRaidBuff = true,
                            IsTargetDebuff = true,
                        };
                    }
                    else
                    {
                        world.ApplySelfStatus(
                            win.StatusId,
                            win.Name,
                            durMs,
                            damageMultiplier: win.DamageMultiplier,
                            critRateBonus: win.CritRateBonus,
                            directHitRateBonus: win.DirectHitRateBonus,
                            isRaidBuff: true);
                    }
                    break;
                }

                case SimEventKind.DowntimeStart:
                {
                    var dt = (DowntimeWindow)ev.Payload!;
                    if (dt.ClearsTargetDebuffs)
                        world.TargetStatuses.Clear();
                    if (dt.Kind == DowntimeKind.Untargetable && driver.SupportsDowntimeActions && world.InCombat)
                    {
                        var wakeAt = System.Math.Max(world.NowMs, world.AnimationLockUntilMs);
                        if (wakeAt < dt.EndMs && wakeAt < world.Encounter.DurationMs)
                            Enqueue(wakeAt, SimEventKind.DecisionPoint);
                    }
                    break;
                }

                case SimEventKind.PhaseTransition:
                {
                    var phase = (EncounterPhase)ev.Payload!;
                    if (phase.ClearsTargetDebuffsOnStart)
                        world.TargetStatuses.Clear();
                    break;
                }

                case SimEventKind.ServerTick:
                {
                    if (world.InCombat)
                    {
                        world.AddMp(200);
                        ProcessDotTicks(world);
                        jobModule.OnServerTick(world);
                        if (world.IsBossTargetable && world.GcdRemainMs <= 0 && world.AnimationLockRemainMs <= 0 && !world.IsCasting)
                            Enqueue(world.NowMs, SimEventKind.DecisionPoint);
                    }
                    else
                    {
                        world.AddMp(600);
                    }
                    break;
                }

                case SimEventKind.PetAttack:
                {
                    if (world.InCombat && world.IsBossTargetable)
                    {
                        var weight = world.Encounter.GetDamageWeight(world.NowMs);
                        if (weight <= 0)
                            break;

                        var petHit = (DelayedPetHit)ev.Payload!;
                        var petMods = world.CollectDamageModifiers(false, false, includePersonalBuffs: false);
                        var ep = FfxivDamageMath.ComputeEffectivePotency(
                            petHit.RawPotency,
                            world.Stats,
                            petMods,
                            world.CurrentTargetCount,
                            petHit.IsAoe,
                            petHit.AoeFalloff,
                            world.Snapshot) * weight;
                        world.TotalRawPotency += petHit.RawPotency;
                        world.TotalEffectivePotency += ep;
                        if (world.IsInRaidBuffWindow())
                            world.RaidBuffEffectivePotency += ep;
                    }
                    break;
                }

                case SimEventKind.AutoAttack:
                {
                    if (world.InCombat && world.IsBossTargetable && !world.IsCasting)
                    {
                        var weight = world.Encounter.GetDamageWeight(world.NowMs);
                        if (weight > 0)
                        {
                            var mods = world.CollectDamageModifiers(false, false);
                            var ep = FfxivDamageMath.ComputeEffectivePotency(
                                world.Stats.AutoAttackPotency,
                                world.Stats,
                                mods,
                                targetCount: 1,
                                isAoe: false,
                                snapshot: world.Snapshot) * weight;
                            world.AutoAttackEffectivePotency += ep;
                            world.TotalEffectivePotency += ep;
                            world.TotalRawPotency += world.Stats.AutoAttackPotency;
                            if (world.IsInRaidBuffWindow())
                                world.RaidBuffEffectivePotency += ep;
                        }
                    }
                    Enqueue(world.NowMs + world.Stats.WeaponDelayMs, SimEventKind.AutoAttack);
                    break;
                }

                case SimEventKind.DelayedStatusApply:
                {
                    var grant = (DelayedStatusGrant)ev.Payload!;
                    world.ApplyDelayedStatus(grant);
                    break;
                }

                case SimEventKind.ActionApply:
                {
                    var pending = (PendingActionApply)ev.Payload!;
                    ApplyPendingDamageInternal(world, jobModule, pending);
                    break;
                }

                case SimEventKind.PrePullAction:
                {
                    var pre = (ScheduledPrePullAction)ev.Payload!;
                    if (world.NowMs >= world.AnimationLockUntilMs)
                    {
                        ExecuteRequest(world, jobModule, new DriverActionRequest(pre.ActionId, pre.IsItem, IsGcd: false), Enqueue, recordTimeline);
                    }
                    break;
                }

                case SimEventKind.CombatStart:
                {
                    world.InCombat = true;
                    world.CombatStartMs = 0;
                    world.NextExpectedGcdReadyMs = System.Math.Max(0, world.AnimationLockUntilMs);
                    driver.OnCombatStart(world);
                    if (world.AnimationLockRemainMs > 0)
                        Enqueue(world.AnimationLockUntilMs, SimEventKind.DecisionPoint);
                    else
                        TryMakeDecision(world, jobModule, driver, Enqueue, ScheduleIdleWakeup, recordTimeline);
                    break;
                }

                case SimEventKind.DecisionPoint:
                {
                    if (world.InCombat)
                        TryMakeDecision(world, jobModule, driver, Enqueue, ScheduleIdleWakeup, recordTimeline);
                    break;
                }
            }
        }

        return world.BuildReport(driver.Name);
    }

    private static void TryMakeDecision(
        SimWorld world,
        IJobModule jobModule,
        IRotationDriver driver,
        Action<long, SimEventKind, object?> enqueue,
        Action<long> scheduleIdleWakeup,
        bool recordTimeline)
    {
        if (!world.InCombat || !world.Encounter.IsPlayerActionable(world.NowMs))
            return;

        if (!world.IsBossTargetable && !driver.SupportsDowntimeActions)
            return;

        if (world.AnimationLockRemainMs > 0 || world.IsCasting)
            return;

        var gcdRemain = world.GcdRemainMs;
        var isGcdReady = gcdRemain <= 0;
        var minLockMs = world.Rules.DefaultAnimationLockMs + world.Stats.NetworkLockTaxMs;
        var maxOgcdsInGcd = world.LastGcdAnimationLockMs > world.Rules.DefaultAnimationLockMs + 200 ? 1 : 2;
        var canWeaveOffGcd = !isGcdReady && gcdRemain >= minLockMs && world.OgcdsUsedInCurrentGcd < maxOgcdsInGcd;

        // 最多连续重试 4 次（跳过起手序列中条件已失效的动作，防止丢失整个 GCD 决策窗口）
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var req = driver.DecideNextAction(world, isGcdReady, canWeaveOffGcd);
            if (req == null)
            {
                if (!isGcdReady)
                    enqueue(world.NowMs + gcdRemain, SimEventKind.DecisionPoint, null);
                else if (world.IsBossTargetable)
                    scheduleIdleWakeup(world.NowMs + 200);
                return;
            }

            if (ExecuteRequest(world, jobModule, req.Value, enqueue, recordTimeline))
                return;
        }

        if (!isGcdReady)
            enqueue(world.NowMs + gcdRemain, SimEventKind.DecisionPoint, null);
        else if (world.IsBossTargetable)
            scheduleIdleWakeup(world.NowMs + 200);
    }

    private static bool ExecuteRequest(
        SimWorld world,
        IJobModule jobModule,
        DriverActionRequest request,
        Action<long, SimEventKind, object?> enqueue,
        bool recordTimeline)
    {
        if (!world.Encounter.IsPlayerActionable(world.NowMs))
            return false;

        if (!world.IsBossTargetable && !request.IsItem && !jobModule.CanExecuteDuringDowntime(world, request.ActionId))
            return false;

        if (request.IsItem)
        {
            if (world.NowMs + world.CooldownToleranceMs < world.PotionReadyAtMs)
                return false;

            CommitPotionInternal(world, request.ActionId, "爆发药", enqueue, recordTimeline);
            ScheduleNextDecisionAfterAction(world, isGcd: false, enqueue);
            return true;
        }

        if (!jobModule.CanExecute(world, request.ActionId, out _))
            return false;

        var (res, _) = CommitActionInternal(world, jobModule, request.ActionId, enqueue, recordTimeline);
        ScheduleNextDecisionAfterAction(world, res.IsGcd, enqueue);
        return true;
    }

    internal static void CommitPotionInternal(
        SimWorld world,
        uint itemId,
        string displayName,
        Action<long, SimEventKind, object?> enqueue,
        bool recordTimeline)
    {
        var lockMs = world.Stats.PotionAnimationLockMs + world.Stats.NetworkLockTaxMs;
        world.AnimationLockUntilMs = world.NowMs + lockMs;
        world.PotionReadyAtMs = world.NowMs + world.Stats.PotionCooldownMs;
        world.LastUsedAtMs[itemId] = world.NowMs;
        world.OgcdCount++;
        world.OgcdsUsedInCurrentGcd++;

        var grant = new DelayedStatusGrant(
            SimWorld.PotionStatusId,
            "爆发药",
            world.Stats.PotionDurationMs,
            DamageMultiplier: world.Stats.PotionDamageMultiplier,
            IsRaidBuff: false,
            DelayMs: world.Stats.PotionApplicationDelayMs);

        if (grant.DelayMs <= 0)
        {
            world.ApplyDelayedStatus(grant);
        }
        else
        {
            enqueue(world.NowMs + grant.DelayMs, SimEventKind.DelayedStatusApply, grant);
        }

        if (recordTimeline)
        {
            world.Timeline.Add(new SimCastRecord(
                world.NowMs,
                itemId,
                string.IsNullOrWhiteSpace(displayName) ? "爆发药" : displayName,
                IsGcd: false,
                IsItem: true,
                RawPotency: 0,
                EffectivePotency: 0,
                ClipMs: 0,
                TargetCount: world.CurrentTargetCount,
                GaugeAfter: world.PrimaryGauge,
                GuaranteedCritDh: false,
                InRaidBuff: world.IsInRaidBuffWindow(),
                ActiveBuffSummary: world.FormatActiveBuffSummary()));
        }
    }

    internal static (ActionResolution Resolution, double ExpectedEp) CommitActionInternal(
        SimWorld world,
        IJobModule jobModule,
        uint rawActionId,
        Action<long, SimEventKind, object?> enqueue,
        bool recordTimeline)
    {
        // FFXIV 精确服务端时序：先对本次伤害快照当前已生效的 Buff，再在 Cast 时刻 (dt=0ms) 提交本次动作新挂的 Buff/量谱/连击/减 CD。
        var preMods = world.CollectDamageModifiers(false, false);
        var inRaidBuff = world.IsInRaidBuffWindow();
        var snapshotBuffSummary = world.FormatActiveBuffSummary();

        var res = jobModule.ResolveAndCommitSnapshot(world, rawActionId);
        var effectiveLock = res.AnimationLockMs + world.Stats.NetworkLockTaxMs;

        long clipMs = 0;
        if (res.IsGcd)
        {
            if (world.InCombat && world.IsBossTargetable && world.NextExpectedGcdReadyMs > 0 && world.NowMs > world.NextExpectedGcdReadyMs)
            {
                // 只统计非上天停手期间的卡 GCD 漂移
                if (world.Encounter.IsBossTargetable(world.NextExpectedGcdReadyMs))
                {
                    clipMs = world.NowMs - world.NextExpectedGcdReadyMs;
                    world.TotalClipMs += clipMs;
                }
            }

            var gcdGroup = world.GetCooldownGroup(SimWorld.GcdCooldownGroup, res.RecastMs, 1);
            gcdGroup.ConsumeCharge(world.NowMs, res.RecastMs, 1);
            gcdGroup.LastActionId = res.EffectiveActionId;
            world.LastGcdActionId = res.EffectiveActionId;
            if (world.IsBossTargetable)
                world.ActiveGcdTimeMs += System.Math.Min(res.RecastMs, System.Math.Max(0, world.Encounter.DurationMs - world.NowMs));
            world.NextExpectedGcdReadyMs = world.NowMs + res.RecastMs;
            world.OgcdsUsedInCurrentGcd = 0;
            world.LastGcdAnimationLockMs = res.AnimationLockMs;
            world.GcdCount++;
        }
        else
        {
            var cdGroup = world.GetCooldownGroup(res.CooldownGroup, res.RecastMs, res.MaxCharges);
            cdGroup.ConsumeCharge(world.NowMs, res.RecastMs, res.MaxCharges);
            cdGroup.LastActionId = res.EffectiveActionId;
            world.OgcdCount++;
            world.OgcdsUsedInCurrentGcd++;
        }

        if (res.CastMs > 0)
        {
            world.CastStartMs = world.NowMs;
            world.CastEndMs = world.NowMs + res.CastMs;
            world.CastingActionId = res.EffectiveActionId;
            world.AnimationLockUntilMs = System.Math.Max(world.NowMs + effectiveLock, world.CastEndMs + 100);
        }
        else
        {
            world.AnimationLockUntilMs = world.NowMs + effectiveLock;
        }
        world.LastUsedAtMs[rawActionId] = world.NowMs;
        world.LastUsedAtMs[res.EffectiveActionId] = world.NowMs;

        var mods = new DamageModifiers(
            preMods.DamageMultiplier,
            preMods.CritRateBonus,
            preMods.DirectHitRateBonus,
            res.GuaranteedCrit,
            res.GuaranteedDirectHit);
        var targets = world.CurrentTargetCount;
        var phaseWeight = world.Encounter.GetDamageWeight(world.NowMs);
        var expectedEp = res.RawPotency > 0 && phaseWeight > 0
            ? FfxivDamageMath.ComputeEffectivePotency(
                res.RawPotency,
                world.Stats,
                mods,
                targets,
                res.IsAoe,
                res.AoeFalloff,
                world.Snapshot) * phaseWeight
            : 0.0;

        if (recordTimeline)
        {
            world.Timeline.Add(new SimCastRecord(
                world.NowMs,
                res.EffectiveActionId,
                res.Name,
                res.IsGcd,
                IsItem: false,
                res.RawPotency,
                expectedEp,
                clipMs,
                targets,
                world.PrimaryGauge,
                res.GuaranteedCrit && res.GuaranteedDirectHit,
                inRaidBuff,
                snapshotBuffSummary));
        }

        if (res.DelayedStatuses is { Count: > 0 })
        {
            foreach (var ds in res.DelayedStatuses)
            {
                var delay = ds.DelayMs > 0 ? ds.DelayMs : res.ApplicationDelayMs;
                if (delay <= 0)
                    world.ApplyDelayedStatus(ds);
                else
                    enqueue(world.NowMs + delay, SimEventKind.DelayedStatusApply, ds);
            }
        }

        var pending = new PendingActionApply(res, mods, targets, inRaidBuff, world.NowMs);
        if (res.ApplicationDelayMs <= 0)
        {
            ApplyPendingDamageInternal(world, jobModule, pending);
        }
        else
        {
            enqueue(world.NowMs + res.ApplicationDelayMs, SimEventKind.ActionApply, pending);
        }

        if (res.DelayedPetHits is { Count: > 0 })
        {
            foreach (var hit in res.DelayedPetHits)
                enqueue(world.NowMs + hit.DelayMs, SimEventKind.PetAttack, hit);
        }

        return (res, expectedEp);
    }

    private static void ScheduleNextDecisionAfterAction(
        SimWorld world,
        bool isGcd,
        Action<long, SimEventKind, object?> enqueue)
    {
        if (!world.InCombat)
            return;

        // 动画锁结束瞬间可以检查是否插入能力技（或在卡 GCD 情况下立即打下一个 GCD）
        var lockEnd = world.AnimationLockUntilMs;
        var gcdReady = world.NowMs + world.GcdRemainMs;
        enqueue(lockEnd, SimEventKind.DecisionPoint, null);
        if (gcdReady > lockEnd)
        {
            enqueue(gcdReady, SimEventKind.DecisionPoint, null);
        }
    }

    internal static void ApplyPendingDamageInternal(SimWorld world, IJobModule jobModule, PendingActionApply pending)
    {
        // 如果伤害延迟命中时 Boss 已经上天不可选中，伤害吞掉（贴近真实高难机制）
        if (pending.Resolution.RawPotency > 0 && !world.Encounter.IsBossTargetable(world.NowMs))
            return;

        if (pending.Resolution.RawPotency > 0)
        {
            var weight = world.Encounter.GetDamageWeight(world.NowMs);
            if (weight > 0)
            {
                var ep = FfxivDamageMath.ComputeEffectivePotency(
                    pending.Resolution.RawPotency,
                    world.Stats,
                    pending.SnapshotModifiers,
                    pending.TargetCount,
                    pending.Resolution.IsAoe,
                    pending.Resolution.AoeFalloff,
                    world.Snapshot) * weight;

                world.TotalRawPotency += pending.Resolution.RawPotency;
                world.TotalEffectivePotency += ep;
                if (pending.InRaidBuff)
                    world.RaidBuffEffectivePotency += ep;
            }
        }

        jobModule.OnActionApplied(world, pending.Resolution);
    }

    private static void ProcessDotTicks(SimWorld world)
    {
        if (!world.IsBossTargetable)
            return;

        var weight = world.Encounter.GetDamageWeight(world.NowMs);
        if (weight <= 0)
            return;

        foreach (var st in world.TargetStatuses.Values)
        {
            if (st.ExpiresAtMs <= world.NowMs || st.DotTickPotency <= 0 || st.DotSnapshotModifiers == null)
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
