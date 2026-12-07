namespace PromeSim.Core.Engine;

public sealed record DowntimeWindow(long StartMs, long EndMs, string Label = "Boss 不可选中");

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

/// <summary>
/// 副本时间轴配置：支持倒计时、Boss 上天/停手窗口、多目标阶段与 2 分钟团辅窗口。
/// </summary>
public sealed class EncounterProfile
{
    public string Name { get; init; } = "标准木桩 (6m30s)";
    public long DurationMs { get; init; } = 390_000;
    public long PrePullCountdownMs { get; init; } = 5_000;
    public long ServerTickOffsetMs { get; init; } = 1_500;
    public float TargetDistanceMeters { get; init; } = 1.5f;
    public List<DowntimeWindow> Downtimes { get; init; } = new();
    public List<TargetCountSegment> TargetCounts { get; init; } = [new(0, 1)];
    public List<PartyBuffSpec> PartyBuffs { get; init; } = new();

    public bool IsBossTargetable(long timeMs)
    {
        foreach (var dt in Downtimes)
        {
            if (timeMs >= dt.StartMs && timeMs < dt.EndMs)
                return false;
        }

        return true;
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
