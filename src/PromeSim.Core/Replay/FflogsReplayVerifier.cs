using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Core.Replay;

/// <summary>
/// 通用 FFLogs 实机日志回放校验器：适用于任何实现了 IJobModule 的职业（WAR/DRK/PLD/GNB/BST 等）。
/// 将脱敏 FFLogs 施法流按精确毫秒时间戳喂入 SimulationEngine，逐条验证技能合法性、量谱与连击状态，并与日志中的自身 Buff/层数变更流逐事件比对。
/// </summary>
public static class FflogsReplayVerifier
{
    public static FflogsReplayReport Verify(
        FflogsReplayDataset dataset,
        JobRulePack rules,
        IJobModule jobModule,
        GameDataSnapshot? snapshot = null,
        FflogsReplayOptions? options = null)
    {
        options ??= new FflogsReplayOptions();

        // 根据日志中位 GCD 推导等效技速（扣除职业固有加速如武僧 20%/忍者 15%/蝰蛇 15%/武士 13%，避免虚高技速）
        var level = dataset.Metadata.Level > 0 ? dataset.Metadata.Level : 100;
        var intrinsicHaste = GetIntrinsicJobHastePercent(jobModule.JobAbbreviation, level);
        var sks = InferSkillSpeedForGcd(dataset.Metadata.MeasuredMedianGcdMs, level, intrinsicHaste, snapshot);

        var stats = new PlayerStats
        {
            Level = level,
            JobId = dataset.Metadata.JobId != 0 ? dataset.Metadata.JobId : rules.JobId,
            SkillSpeed = sks,
            NetworkLockTaxMs = 0,
            IncludeAutoAttacks = false,
        };

        var encounter = new EncounterProfile
        {
            Name = string.IsNullOrWhiteSpace(dataset.Metadata.EncounterName)
                ? dataset.Metadata.Label
                : dataset.Metadata.EncounterName,
            DurationMs = System.Math.Max(dataset.Metadata.DurationMs, dataset.Casts.Count > 0 ? dataset.Casts[^1].TimeMs + 5_000 : 60_000),
            PrePullCountdownMs = 0,
        };

        var world = new SimWorld(stats, encounter, rules, snapshot)
        {
            CooldownToleranceMs = options.CooldownToleranceMs,
        };

        var engine = new SimulationEngine();
        var session = engine.CreateReplaySession(world, jobModule);
        if (options.InitialGauge > 0)
            world.PrimaryGauge = options.InitialGauge;

        // 将 casts 与 keyBuffEvents 按时间戳归并排序：同毫秒时刻先执行 cast，再校验 buff 事件
        var casts = dataset.Casts
            .OrderBy(c => c.TimeMs)
            .ThenBy(c => c.PacketId ?? 0)
            .ToList();

        var buffEvents = dataset.KeyBuffEvents
            .Where(b => (b.IsSelfBuff || (b.StatusId == 1178 && b.EventType.Equals("removebuff", StringComparison.OrdinalIgnoreCase)))
                && (options.TrackStatusIds == null || options.TrackStatusIds.Contains(b.StatusId)))
            .OrderBy(b => b.TimeMs)
            .ThenBy(b => GetBuffEventOrder(b.EventType))
            .ToList();

        var castViolations = new List<ReplayCastViolation>();
        var buffMismatches = new List<ReplayBuffMismatch>();
        var perStatusStats = new Dictionary<uint, StatusCounter>();

        int legalCasts = 0;
        int uncomboedCount = 0;
        int maxGaugeReached = world.PrimaryGauge;
        int totalBuffChecks = 0;
        int matchedBuffChecks = 0;

        int ci = 0;
        int bi = 0;

        while (ci < casts.Count || bi < buffEvents.Count)
        {
            // 允许 5ms 内的 FFLogs 施法/Buff 乱序包先结算施法，再核对 Buff
            bool runCastNext = ci < casts.Count && (bi >= buffEvents.Count || casts[ci].TimeMs <= buffEvents[bi].TimeMs + 5);

            if (runCastNext)
            {
                var cast = casts[ci++];
                var outcome = session.ExecuteRecordedAction(
                    new RecordedActionEvent(cast.TimeMs, cast.ActionId, cast.Name, cast.IsGcd, cast.IsItem),
                    recordTimeline: true,
                    forceOnViolation: true);

                if (outcome.Legal)
                {
                    legalCasts++;
                }
                else
                {
                    castViolations.Add(new ReplayCastViolation(
                        cast.TimeMs,
                        cast.ActionId,
                        cast.Name,
                        outcome.Reason,
                        outcome.GaugeBefore));
                }

                if (outcome.GaugeAfter > maxGaugeReached)
                    maxGaugeReached = outcome.GaugeAfter;

                if (!cast.IsItem)
                {
                    var rule = rules.GetAction(outcome.EffectiveActionId);
                    if (rule is { ComboFromId: > 0 } && !outcome.ComboMatched)
                        uncomboedCount++;
                }
            }
            else
            {
                var ev = buffEvents[bi++];
                session.AdvanceTo(ev.TimeMs);

                // 外部 Boss 伤害击破至黑之夜 (1178) 护盾（自身或队友目标）：自然到期前破盾赋予暗技 (HasDarkArts)
                if (ev.StatusId == 1178 && ev.EventType.Equals("removebuff", StringComparison.OrdinalIgnoreCase))
                {
                    if (!ev.IsSelfBuff)
                    {
                        if (world.LastUsedAtMs.TryGetValue(7393, out var lastTbnMs) && (ev.TimeMs - lastTbnMs) < 6750)
                            world.HasDarkArts = true;
                        continue;
                    }

                    if (world.HasSelfStatus(1178))
                    {
                        var remain = world.GetSelfStatusRemainMs(1178);
                        world.SelfStatuses.Remove(1178);
                        if (remain > 250)
                            world.HasDarkArts = true;
                    }
                }

                // 外部 Boss 伤害击破护盾/减伤反击（与至黑之夜同理，离线回放无法预知 Boss 何时出伤，按日志 removebuff 同步）
                if (ev.IsSelfBuff && ev.EventType.Equals("removebuff", StringComparison.OrdinalIgnoreCase))
                {
                    if (ev.StatusId is 1898 or 168) // GNB 残暴弹护盾 / BLM 魔罩
                    {
                        world.SelfStatuses.Remove(ev.StatusId);
                    }
                    else if (ev.StatusId == 3686 && world.HasSelfStatus(3686)) // PCT 坦培拉涂层破盾 -60s CD
                    {
                        var remain = world.GetSelfStatusRemainMs(3686);
                        world.SelfStatuses.Remove(3686);
                        if (remain > 250 && world.Cooldowns.TryGetValue(22, out var coatCd))
                            coatCd.ReduceCooldown(world.NowMs, 60_000);
                    }
                    else if (ev.StatusId == 3687 && world.HasSelfStatus(3687)) // PCT 油性坦培拉破盾 -30s CD
                    {
                        var remain = world.GetSelfStatusRemainMs(3687);
                        world.SelfStatuses.Remove(3687);
                        if (remain > 250 && world.Cooldowns.TryGetValue(22, out var grassaCd))
                            grassaCd.ReduceCooldown(world.NowMs, 30_000);
                    }
                    else if (ev.StatusId == 3853 && world.HasSelfStatus(3853)) // SAM 天眼通受击 +10 剑气
                    {
                        var remain = world.GetSelfStatusRemainMs(3853);
                        world.SelfStatuses.Remove(3853);
                        if (remain > 250)
                            world.AddPrimaryGauge(10);
                    }
                }

                if (!perStatusStats.TryGetValue(ev.StatusId, out var counter))
                {
                    counter = new StatusCounter(ev.StatusId, ev.Name);
                    perStatusStats[ev.StatusId] = counter;
                }

                totalBuffChecks++;
                counter.Total++;

                var (matched, expectedDesc, actualDesc, durationDelta) = EvaluateBuffEvent(world, session, ev, options);

                // 同步服务端真实概率触发（仅在完成 Buff 核对后同步，确保后续依赖该 Proc 的实机施法不被误判非法）
                if (!matched && ev.IsSelfBuff
                    && ev.EventType.Equals("applybuff", StringComparison.OrdinalIgnoreCase)
                    && ev.StatusId is 1234 or 1235 or 3861 or 2693 or 2694 or 1820)
                {
                    var dur = ev.DurationMs is > 0 ? ev.DurationMs.Value : 30_000;
                    world.ApplySelfStatus(ev.StatusId, ev.Name, dur);
                }
                if (durationDelta.HasValue)
                {
                    counter.MaxDurationDeltaMs = counter.MaxDurationDeltaMs.HasValue
                        ? System.Math.Max(counter.MaxDurationDeltaMs.Value, durationDelta.Value)
                        : durationDelta.Value;
                }

                if (matched)
                {
                    matchedBuffChecks++;
                    counter.Matched++;
                }
                else
                {
                    buffMismatches.Add(new ReplayBuffMismatch(
                        ev.TimeMs,
                        ev.EventType,
                        ev.StatusId,
                        ev.Name,
                        expectedDesc,
                        actualDesc));
                }
            }
        }

        var simReport = session.Finish($"FFLogsReplay:{dataset.Metadata.ReportCode}#f{dataset.Metadata.FightId}");

        var totalCasts = casts.Count;
        var illegalCasts = totalCasts - legalCasts;
        var castRate = totalCasts == 0 ? 100.0 : System.Math.Round((double)legalCasts / totalCasts * 100.0, 2);
        var buffRate = totalBuffChecks == 0 ? 100.0 : System.Math.Round((double)matchedBuffChecks / totalBuffChecks * 100.0, 2);

        var statusSummaries = perStatusStats.Values
            .OrderBy(s => s.StatusId)
            .Select(s => new StatusAlignmentSummary(
                s.StatusId,
                s.Name,
                s.Total,
                s.Matched,
                s.Total == 0 ? 100.0 : System.Math.Round((double)s.Matched / s.Total * 100.0, 2),
                s.MaxDurationDeltaMs.HasValue ? System.Math.Round(s.MaxDurationDeltaMs.Value, 1) : null))
            .ToList();

        return new FflogsReplayReport(
            dataset.Metadata.Label,
            dataset.Metadata.ReportCode,
            dataset.Metadata.FightId,
            dataset.Metadata.EncounterName,
            dataset.Metadata.Job,
            level,
            dataset.Metadata.DurationMs,
            dataset.Metadata.MeasuredMedianGcdMs,
            totalCasts,
            legalCasts,
            illegalCasts,
            castRate,
            totalBuffChecks,
            matchedBuffChecks,
            buffRate,
            uncomboedCount,
            world.GaugeOvercapTotal,
            maxGaugeReached,
            System.Math.Round(simReport.EffectivePotencyPerSecond, 2),
            statusSummaries,
            castViolations,
            buffMismatches);
    }

    private static (bool Matched, string Expected, string Actual, double? DurationDeltaMs) EvaluateBuffEvent(
        SimWorld world,
        SimReplaySession session,
        FflogsBuffEventRecord ev,
        FflogsReplayOptions options)
    {
        var hasNow = world.HasSelfStatus(ev.StatusId);
        var stacksNow = world.GetSelfStatusStacks(ev.StatusId);
        var remainNow = world.GetSelfStatusRemainMs(ev.StatusId);

        switch (ev.EventType)
        {
            case "applybuff":
            case "refreshbuff":
            {
                if (hasNow)
                {
                    double? durDelta = null;
                    if (ev.DurationMs is > 0)
                        durDelta = System.Math.Abs(remainNow - ev.DurationMs.Value);
                    return (true, "Active", $"Active(stacks={stacksNow}, remain={remainNow}ms)", durDelta);
                }

                if (session.HasPendingDelayedStatus(ev.StatusId, options.BuffApplyToleranceMs))
                    return (true, "Active(delayed)", "PendingWithinTolerance", 0);

                return (false, "Active", "Absent", null);
            }

            case "applybuffstack":
            case "removebuffstack":
            {
                var expectedStacks = ev.Stacks ?? 1;
                if (hasNow && stacksNow == expectedStacks)
                    return (true, $"Stacks={expectedStacks}", $"Stacks={stacksNow}", null);
                return (false, $"Stacks={expectedStacks}", hasNow ? $"Stacks={stacksNow}" : "Absent", null);
            }

            case "removebuff":
            {
                if (!hasNow || remainNow <= options.BuffExpiryToleranceMs)
                    return (true, "Absent", hasNow ? $"Expiring(remain={remainNow}ms)" : "Absent", null);
                return (false, "Absent", $"Active(stacks={stacksNow}, remain={remainNow}ms)", null);
            }

            default:
                return (true, ev.EventType, "Skipped", null);
        }
    }

    private static int GetBuffEventOrder(string eventType) => eventType switch
    {
        "removebuff" => 1,
        "applybuff" => 2,
        "refreshbuff" => 3,
        "applybuffstack" => 4,
        "removebuffstack" => 5,
        _ => 6,
    };

    private static double GetIntrinsicJobHastePercent(string jobAbbr, int level) => jobAbbr.ToUpperInvariant() switch
    {
        "MNK" when level >= 76 => 20.0,
        "MNK" when level >= 40 => 15.0,
        "NIN" when level >= 45 => 15.0,
        "VPR" when level >= 40 => 15.0,
        "SAM" when level >= 78 => 13.0,
        "SAM" when level >= 18 => 10.0,
        _ => 0.0,
    };

    private static int InferSkillSpeedForGcd(double measuredMedianGcdMs, int level, double intrinsicHaste, GameDataSnapshot? snapshot)
    {
        var lc = FfxivDamageMath.ResolveLevelConstants(level, snapshot);
        var baseGcdAtMinSks = FfxivDamageMath.ComputeGcdMs(2500, lc.Sub, level, intrinsicHaste, snapshot);
        if (measuredMedianGcdMs <= 0 || measuredMedianGcdMs >= baseGcdAtMinSks - 5)
            return lc.Sub;

        // 粗略反解满足 ComputeGcdMs <= measuredMedianGcdMs 的最小技速
        for (var sks = lc.Sub; sks <= lc.Sub + 3000; sks += 10)
        {
            if (FfxivDamageMath.ComputeGcdMs(2500, sks, level, intrinsicHaste, snapshot) <= measuredMedianGcdMs)
                return sks;
        }
        return lc.Sub;
    }

    private sealed class StatusCounter(uint statusId, string name)
    {
        public uint StatusId { get; } = statusId;
        public string Name { get; } = name;
        public int Total { get; set; }
        public int Matched { get; set; }
        public double? MaxDurationDeltaMs { get; set; }
    }
}
