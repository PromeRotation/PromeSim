namespace PromeSim.Core.Engine;

public enum DowntimeKind
{
    Untargetable = 0,
    CutsceneStun = 1,
}

public sealed record DowntimeWindow(
    long StartMs,
    long EndMs,
    string Label = "Boss 不可选中",
    DowntimeKind Kind = DowntimeKind.Untargetable,
    bool ClearsTargetDebuffs = true);

public sealed record EncounterPhase(
    long StartMs,
    long EndMs,
    string Name = "Phase",
    double DamageWeight = 1.0,
    bool ClearsTargetDebuffsOnStart = false);

public sealed record TargetCountSegment(long StartMs, int TargetCount);

public sealed record PartyBuffSpec(
    uint StatusId,
    string Name,
    long FirstApplyMs,
    long PeriodMs,
    long DurationMs,
    double DamageMultiplier = 1.0,
    double CritRateBonus = 0.0,
    double DirectHitRateBonus = 0.0);

public sealed record ExplicitPartyBuffWindow(
    uint StatusId,
    string Name,
    long StartMs,
    long EndMs,
    double DamageMultiplier = 1.0,
    double CritRateBonus = 0.0,
    double DirectHitRateBonus = 0.0,
    bool IsTargetDebuff = false);

public readonly record struct EncounterLookahead(
    long MsToFightEnd,
    long MsToNextDowntime,
    long NextDowntimeDurationMs,
    DowntimeKind NextDowntimeKind,
    long MsToNextRaidBuff,
    long CurrentRaidBuffRemainMs,
    double CurrentDamageWeight,
    bool IsInDowntime,
    DowntimeKind CurrentDowntimeKind);

/// <summary>
/// 副本时间轴配置：支持倒计时、Boss 上天/停手窗口、多目标阶段、阶段伤害权重与显式/周期团辅窗口。
/// </summary>
public sealed class EncounterProfile
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = "标准木桩 (6m30s)";
    public string Source { get; init; } = "Preset";
    public int Level { get; init; } = 100;
    public string DutyKey { get; init; } = string.Empty;
    public string DutyName { get; init; } = string.Empty;
    public string Category { get; init; } = "Custom";
    public long DurationMs { get; init; } = 390_000;
    public long PrePullCountdownMs { get; init; } = 5_000;
    public long ServerTickOffsetMs { get; init; } = 1_500;
    public float TargetDistanceMeters { get; init; } = 1.5f;
    public List<DowntimeWindow> Downtimes { get; init; } = new();
    public List<EncounterPhase> Phases { get; init; } = new();
    public List<TargetCountSegment> TargetCounts { get; init; } = [new(0, 1)];
    public List<PartyBuffSpec> PartyBuffs { get; init; } = new();
    public List<ExplicitPartyBuffWindow> ExplicitPartyBuffs { get; init; } = new();
    public bool DelayPeriodicPartyBuffsAcrossDowntime { get; init; } = false;
    public long PeriodicBuffDelayAfterDowntimeMs { get; init; } = 2_500;

    public DowntimeWindow? GetActiveDowntime(long timeMs)
    {
        foreach (var dt in Downtimes)
        {
            if (timeMs >= dt.StartMs && timeMs < dt.EndMs)
                return dt;
        }

        return null;
    }

    public bool IsBossTargetable(long timeMs) => GetActiveDowntime(timeMs) == null;

    public bool IsPlayerActionable(long timeMs)
    {
        var dt = GetActiveDowntime(timeMs);
        return dt == null || dt.Kind != DowntimeKind.CutsceneStun;
    }

    public double GetDamageWeight(long timeMs)
    {
        if (Phases.Count == 0)
            return 1.0;

        double? weight = null;
        foreach (var phase in Phases)
        {
            if (timeMs >= phase.StartMs && timeMs < phase.EndMs)
                weight = phase.DamageWeight;
        }

        return weight ?? 1.0;
    }

    public int GetTargetCount(long timeMs)
    {
        if (!IsBossTargetable(timeMs))
            return 0;

        var count = 1;
        foreach (var seg in TargetCounts)
        {
            if (timeMs >= seg.StartMs)
                count = seg.TargetCount;
        }

        return System.Math.Max(1, count);
    }

    public IReadOnlyList<ExplicitPartyBuffWindow> ExpandPartyBuffWindows()
    {
        var result = new List<ExplicitPartyBuffWindow>();

        foreach (var eb in ExplicitPartyBuffs)
        {
            var start = System.Math.Max(0, eb.StartMs);
            var end = System.Math.Min(DurationMs, eb.EndMs);
            if (end > start)
            {
                result.Add(eb with
                {
                    StartMs = start,
                    EndMs = end,
                    IsTargetDebuff = eb.IsTargetDebuff || eb.StatusId is 1221 or 638,
                });
            }
        }

        foreach (var buff in PartyBuffs)
        {
            if (buff.PeriodMs <= 0 || buff.DurationMs <= 0)
                continue;

            var t = System.Math.Max(0, buff.FirstApplyMs);
            var isDebuff = buff.StatusId is 1221 or 638;
            while (t < DurationMs)
            {
                if (DelayPeriodicPartyBuffsAcrossDowntime)
                {
                    while (true)
                    {
                        var dt = GetActiveDowntime(t);
                        if (dt == null)
                            break;
                        var shifted = dt.EndMs + System.Math.Max(0, PeriodicBuffDelayAfterDowntimeMs);
                        if (shifted <= t)
                            break;
                        t = shifted;
                    }
                }

                if (t >= DurationMs)
                    break;

                var end = System.Math.Min(DurationMs, t + buff.DurationMs);
                if (end > t)
                {
                    result.Add(new ExplicitPartyBuffWindow(
                        buff.StatusId,
                        buff.Name,
                        t,
                        end,
                        buff.DamageMultiplier,
                        buff.CritRateBonus,
                        buff.DirectHitRateBonus,
                        isDebuff));
                }

                t += buff.PeriodMs;
            }
        }

        result.Sort(static (a, b) =>
        {
            var cmp = a.StartMs.CompareTo(b.StartMs);
            return cmp != 0 ? cmp : a.StatusId.CompareTo(b.StatusId);
        });

        return result;
    }

    public EncounterLookahead GetLookahead(long timeMs)
    {
        var clampedNow = System.Math.Max(0, timeMs);
        var msToFightEnd = System.Math.Max(0, DurationMs - clampedNow);
        var activeDt = GetActiveDowntime(clampedNow);
        var isInDowntime = activeDt != null;
        var currentDtKind = activeDt?.Kind ?? DowntimeKind.Untargetable;

        long msToNextDt = long.MaxValue;
        long nextDtDur = 0;
        var nextDtKind = DowntimeKind.Untargetable;
        foreach (var dt in Downtimes)
        {
            if (dt.StartMs > clampedNow && dt.EndMs > dt.StartMs)
            {
                var delta = dt.StartMs - clampedNow;
                if (delta < msToNextDt)
                {
                    msToNextDt = delta;
                    nextDtDur = dt.EndMs - dt.StartMs;
                    nextDtKind = dt.Kind;
                }
            }
        }

        long msToNextBuff = long.MaxValue;
        long currentBuffRemain = 0;
        foreach (var win in ExpandPartyBuffWindows())
        {
            if (clampedNow >= win.StartMs && clampedNow < win.EndMs)
            {
                currentBuffRemain = System.Math.Max(currentBuffRemain, win.EndMs - clampedNow);
            }
            else if (win.StartMs > clampedNow)
            {
                var delta = win.StartMs - clampedNow;
                if (delta < msToNextBuff)
                    msToNextBuff = delta;
            }
        }

        return new EncounterLookahead(
            MsToFightEnd: msToFightEnd,
            MsToNextDowntime: msToNextDt,
            NextDowntimeDurationMs: nextDtDur,
            NextDowntimeKind: nextDtKind,
            MsToNextRaidBuff: msToNextBuff,
            CurrentRaidBuffRemainMs: currentBuffRemain,
            CurrentDamageWeight: GetDamageWeight(clampedNow),
            IsInDowntime: isInDowntime,
            CurrentDowntimeKind: currentDtKind);
    }

    public EncounterProfile WithDurationMs(long newDurationMs)
    {
        var clampedDur = System.Math.Max(1_000L, newDurationMs);

        var downtimes = Downtimes
            .Where(d => d.StartMs < clampedDur && d.EndMs > d.StartMs)
            .Select(d => d with
            {
                StartMs = System.Math.Max(0, d.StartMs),
                EndMs = System.Math.Min(clampedDur, d.EndMs),
            })
            .Where(d => d.EndMs > d.StartMs)
            .ToList();

        var phases = Phases
            .Where(p => p.StartMs < clampedDur && p.EndMs > p.StartMs)
            .Select(p => p with
            {
                StartMs = System.Math.Max(0, p.StartMs),
                EndMs = System.Math.Min(clampedDur, p.EndMs),
            })
            .Where(p => p.EndMs > p.StartMs)
            .ToList();

        var targets = TargetCounts
            .Where(t => t.StartMs < clampedDur)
            .Select(t => t with { StartMs = System.Math.Max(0, t.StartMs) })
            .ToList();
        if (targets.Count == 0)
            targets.Add(new TargetCountSegment(0, 1));

        var explicitBuffs = ExplicitPartyBuffs
            .Where(b => b.StartMs < clampedDur && b.EndMs > b.StartMs)
            .Select(b => b with
            {
                StartMs = System.Math.Max(0, b.StartMs),
                EndMs = System.Math.Min(clampedDur, b.EndMs),
            })
            .Where(b => b.EndMs > b.StartMs)
            .ToList();

        return new EncounterProfile
        {
            Id = Id,
            Name = Name,
            Source = Source,
            Level = Level,
            DutyKey = DutyKey,
            DutyName = DutyName,
            Category = Category,
            DurationMs = clampedDur,
            PrePullCountdownMs = PrePullCountdownMs,
            ServerTickOffsetMs = ServerTickOffsetMs,
            TargetDistanceMeters = TargetDistanceMeters,
            Downtimes = downtimes,
            Phases = phases,
            TargetCounts = targets,
            PartyBuffs = PartyBuffs.ToList(),
            ExplicitPartyBuffs = explicitBuffs,
            DelayPeriodicPartyBuffsAcrossDowntime = DelayPeriodicPartyBuffsAcrossDowntime,
            PeriodicBuffDelayAfterDowntimeMs = PeriodicBuffDelayAfterDowntimeMs,
        };
    }

    public static EncounterProfile StandardDummy(long durationMs = 390_000) => new()
    {
        Name = $"木桩 ({durationMs / 1000}s)",
        DurationMs = durationMs,
        PrePullCountdownMs = 5_000,
    };

    /// <summary>
    /// 典型 8 人高难 2 分钟团辅对齐轴（例：占卜 6% + 义结金兰 5% + 战斗连祷 10% 暴 + 战斗之声 20% 直 + 连环计 10% 暴）。
    /// </summary>
    public static EncounterProfile StandardTwoMinuteRaid(long durationMs = 450_000) => new()
    {
        Name = $"标准2分钟团辅本 ({durationMs / 1000}s)",
        DurationMs = durationMs,
        PrePullCountdownMs = 5_000,
        PartyBuffs =
        [
            new(1878, "占卜", 7_000, 120_000, 20_000, DamageMultiplier: 1.06),
            new(1185, "义结金兰", 7_000, 120_000, 20_000, DamageMultiplier: 1.05),
            new(786, "战斗连祷", 7_000, 120_000, 20_000, CritRateBonus: 0.10),
            new(141, "战斗之声", 7_000, 120_000, 20_000, DirectHitRateBonus: 0.20),
            new(1221, "连环计", 7_500, 120_000, 20_000, CritRateBonus: 0.10),
        ],
    };

    /// <summary>
    /// 带转场停手的典型绝本/零式压力轴：2:25-2:45 与 5:10-5:25 Boss 上天，考验攒资源与爆发对齐。
    /// </summary>
    public static EncounterProfile DowntimeRaid(long durationMs = 450_000) => new()
    {
        Name = $"含上天停手2分钟本 ({durationMs / 1000}s)",
        DurationMs = durationMs,
        PrePullCountdownMs = 5_000,
        Downtimes =
        [
            new(145_000, 165_000, "P1→P2 转场上天"),
            new(310_000, 325_000, "运动会上天"),
        ],
        PartyBuffs =
        [
            new(1878, "占卜", 7_000, 120_000, 20_000, DamageMultiplier: 1.06),
            new(1185, "义结金兰", 7_000, 120_000, 20_000, DamageMultiplier: 1.05),
            new(786, "战斗连祷", 7_000, 120_000, 20_000, CritRateBonus: 0.10),
            new(141, "战斗之声", 7_000, 120_000, 20_000, DirectHitRateBonus: 0.20),
        ],
    };
}
