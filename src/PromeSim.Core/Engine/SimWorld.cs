using PromeSim.Core.Data;
using PromeSim.Core.Math;

namespace PromeSim.Core.Engine;

public sealed class CooldownGroupState
{
    public byte GroupId { get; init; }
    public int MaxCharges { get; set; } = 1;
    public int RecastPerChargeMs { get; set; } = 2500;
    public uint LastActionId { get; set; }
    /// <summary>当前下一次“满充能完成”的绝对时间点；若 &lt;= NowMs 表示已满充能。</summary>
    public long FullRechargeAtMs { get; set; } = long.MinValue / 4;

    public CooldownGroupState Clone() => new()
    {
        GroupId = GroupId,
        MaxCharges = MaxCharges,
        RecastPerChargeMs = RecastPerChargeMs,
        LastActionId = LastActionId,
        FullRechargeAtMs = FullRechargeAtMs,
    };

    public double GetCurrentCharges(long nowMs, int toleranceMs = 0)
    {
        var effectiveNow = nowMs + toleranceMs;
        if (RecastPerChargeMs <= 0)
            return MaxCharges;

        if (FullRechargeAtMs <= effectiveNow)
            return MaxCharges;

        var remainTotal = FullRechargeAtMs - effectiveNow;
        var missingCharges = (double)remainTotal / RecastPerChargeMs;
        return System.Math.Clamp(MaxCharges - missingCharges, 0.0, MaxCharges);
    }

    public int GetAvailableWholeCharges(long nowMs, int toleranceMs = 0)
        => (int)System.Math.Floor(GetCurrentCharges(nowMs, toleranceMs) + 1e-6);

    public long GetCooldownRemainMs(long nowMs)
    {
        if (GetAvailableWholeCharges(nowMs) >= 1)
            return 0;

        var totalMissing = FullRechargeAtMs - nowMs;
        var excess = totalMissing - (long)(MaxCharges - 1) * RecastPerChargeMs;
        return System.Math.Max(0, excess);
    }

    public long GetRecastElapsedMs(long nowMs)
    {
        if (FullRechargeAtMs <= nowMs)
            return 0;

        var totalDuration = (long)MaxCharges * RecastPerChargeMs;
        var startMs = FullRechargeAtMs - totalDuration;
        return System.Math.Max(0, nowMs - startMs);
    }

    public bool IsActive(long nowMs) => FullRechargeAtMs > nowMs;

    public void ConsumeCharge(long nowMs, int recastPerChargeMs, int maxCharges)
    {
        RecastPerChargeMs = System.Math.Max(1, recastPerChargeMs);
        MaxCharges = System.Math.Max(1, maxCharges);

        if (MaxCharges <= 1)
        {
            FullRechargeAtMs = nowMs + RecastPerChargeMs;
            return;
        }

        var currentFull = System.Math.Max(nowMs, FullRechargeAtMs);
        FullRechargeAtMs = currentFull + RecastPerChargeMs;
    }

    public void ReduceCooldown(long nowMs, long reduceMs)
    {
        if (FullRechargeAtMs <= nowMs || reduceMs <= 0)
            return;

        FullRechargeAtMs = System.Math.Max(nowMs, FullRechargeAtMs - reduceMs);
    }
}

public sealed class ActiveStatus
{
    public uint StatusId { get; init; }
    public string Name { get; set; } = string.Empty;
    public long AppliedAtMs { get; set; }
    public long ExpiresAtMs { get; set; }
    public int Stacks { get; set; }
    public double DamageMultiplier { get; set; } = 1.0;
    public double CritRateBonus { get; set; }
    public double DirectHitRateBonus { get; set; }
    public double HastePercent { get; set; }
    public bool IsRaidBuff { get; set; }
    public bool IsTargetDebuff { get; set; }
    public double DotTickPotency { get; set; }
    public DamageModifiers? DotSnapshotModifiers { get; set; }

    public ActiveStatus Clone() => new()
    {
        StatusId = StatusId,
        Name = Name,
        AppliedAtMs = AppliedAtMs,
        ExpiresAtMs = ExpiresAtMs,
        Stacks = Stacks,
        DamageMultiplier = DamageMultiplier,
        CritRateBonus = CritRateBonus,
        DirectHitRateBonus = DirectHitRateBonus,
        HastePercent = HastePercent,
        IsRaidBuff = IsRaidBuff,
        IsTargetDebuff = IsTargetDebuff,
        DotTickPotency = DotTickPotency,
        DotSnapshotModifiers = DotSnapshotModifiers,
    };
}

public sealed record SimCastRecord(
    long TimeMs,
    uint ActionId,
    string Name,
    bool IsGcd,
    bool IsItem,
    double RawPotency,
    double EffectivePotency,
    long ClipMs,
    int TargetCount,
    int GaugeAfter,
    bool GuaranteedCritDh,
    bool InRaidBuff,
    string ActiveBuffSummary);

public sealed record SkillSummary(
    uint ActionId,
    string Name,
    int Count,
    double TotalRawPotency,
    double TotalEffectivePotency,
    double SharePercent);

public sealed record SimReport(
    string DriverName,
    string EncounterName,
    int Level,
    int SkillSpeed,
    int GcdMs,
    long DurationMs,
    double TotalRawPotency,
    double TotalEffectivePotency,
    double EffectivePotencyPerSecond,
    double AutoAttackEffectivePotency,
    double DotEffectivePotency,
    int GcdCount,
    int OgcdCount,
    long TotalClipMs,
    double GcdUptimePercent,
    double RaidBuffEffectivePotencyShare,
    int GaugeOvercapTotal,
    IReadOnlyList<SimCastRecord> Timeline,
    IReadOnlyList<SkillSummary> Breakdown);

/// <summary>
/// 单次仿真的完整隔离状态容器：零全局静态依赖，支持深拷贝（供 Beam Search 探索分支）。
/// </summary>
public sealed class SimWorld
{
    public const byte GcdCooldownGroup = 58;
    public const uint PotionStatusId = 49;
    public const uint DefaultPotionItemId = 1_045_995; // 刚力之宝药 HQ (45995 + 1000000)

    public long NowMs { get; set; }
    public bool InCombat { get; set; }
    public long CombatStartMs { get; set; }
    public long AnimationLockUntilMs { get; set; } = long.MinValue / 4;
    public long CastStartMs { get; set; } = long.MinValue / 4;
    public long CastEndMs { get; set; } = long.MinValue / 4;
    public uint CastingActionId { get; set; }
    public int OgcdsUsedInCurrentGcd { get; set; }
    public int LastGcdAnimationLockMs { get; set; } = 600;
    public uint LastGcdActionId { get; set; }
    public long NextExpectedGcdReadyMs { get; set; }
    /// <summary>冷却/连击判定容差（默认 0ms 严格仿真；实机 FFLogs 回放时可设为 ~120ms 吸收客户端/服务端帧量化抖动）。</summary>
    public int CooldownToleranceMs { get; set; }

    public uint LastComboActionId { get; set; }
    public long ComboExpiresAtMs { get; set; } = long.MinValue / 4;

    public int PrimaryGauge { get; set; }
    public int PrimaryGaugeMax { get; set; } = 100;
    public int SecondaryGauge { get; set; }
    public int JobComboStage { get; set; }
    public long DarksideExpiresAtMs { get; set; } = long.MinValue / 4;
    public long ShadowExpiresAtMs { get; set; } = long.MinValue / 4;
    public bool HasDarkArts { get; set; }
    public int Mp { get; set; } = 10_000;
    public int MaxMp { get; set; } = 10_000;
    public int GaugeOvercapTotal { get; set; }

    public long PotionReadyAtMs { get; set; } = long.MinValue / 4;
    public uint BestPotionItemId { get; set; } = DefaultPotionItemId;

    public Dictionary<byte, CooldownGroupState> Cooldowns { get; } = new();
    public Dictionary<uint, ActiveStatus> SelfStatuses { get; } = new();
    public Dictionary<uint, ActiveStatus> TargetStatuses { get; } = new();
    public Dictionary<uint, long> LastUsedAtMs { get; } = new();
    public Dictionary<string, bool> QtStates { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> JobInts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, long> JobTimers { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool OpenerHasBeenExecuted { get; set; }

    public double TotalRawPotency { get; set; }
    public double TotalEffectivePotency { get; set; }
    public double AutoAttackEffectivePotency { get; set; }
    public double DotEffectivePotency { get; set; }
    public double RaidBuffEffectivePotency { get; set; }
    public int GcdCount { get; set; }
    public int OgcdCount { get; set; }
    public long TotalClipMs { get; set; }
    public long ActiveGcdTimeMs { get; set; }
    public List<SimCastRecord> Timeline { get; } = new();

    public PlayerStats Stats { get; }
    public EncounterProfile Encounter { get; }
    public JobRulePack Rules { get; }
    public GameDataSnapshot? Snapshot { get; }

    public SimWorld(PlayerStats stats, EncounterProfile encounter, JobRulePack rules, GameDataSnapshot? snapshot = null)
    {
        Stats = stats;
        Encounter = encounter;
        Rules = rules;
        Snapshot = snapshot;
        NowMs = -encounter.PrePullCountdownMs;
        Cooldowns[GcdCooldownGroup] = new CooldownGroupState
        {
            GroupId = GcdCooldownGroup,
            MaxCharges = 1,
            RecastPerChargeMs = BaseGcdMs,
            FullRechargeAtMs = long.MinValue / 4,
        };
    }

    public int BaseGcdMs => FfxivDamageMath.ComputeGcdMs(2500, Stats.SkillSpeed, Stats.Level, GetTotalHastePercent(), Snapshot);

    public double GetTotalHastePercent()
    {
        var haste = 0.0;
        foreach (var st in SelfStatuses.Values)
        {
            if (st.ExpiresAtMs > NowMs && st.HastePercent > 0)
                haste += st.HastePercent;
        }
        return System.Math.Clamp(haste, 0.0, 40.0);
    }

    public int GetJobInt(string key, int fallback = 0)
        => JobInts.TryGetValue(key, out var val) ? val : fallback;

    public void SetJobInt(string key, int value) => JobInts[key] = value;

    public int AddJobInt(string key, int delta, int min = 0, int max = int.MaxValue, bool trackOvercap = false)
    {
        var cur = GetJobInt(key, 0);
        var raw = cur + delta;
        if (trackOvercap && delta > 0 && raw > max)
            GaugeOvercapTotal += (raw - max);
        var clamped = System.Math.Clamp(raw, min, max);
        JobInts[key] = clamped;
        return clamped;
    }

    public long GetJobTimerRemainMs(string key)
        => JobTimers.TryGetValue(key, out var exp) ? System.Math.Max(0, exp - NowMs) : 0;

    public void SetJobTimerMs(string key, long durationMs)
        => JobTimers[key] = durationMs <= 0 ? long.MinValue / 4 : NowMs + durationMs;

    public void ExtendJobTimerMs(string key, long addMs, long maxDurationMs)
    {
        var curRemain = GetJobTimerRemainMs(key);
        var nextRemain = System.Math.Min(maxDurationMs, curRemain + addMs);
        JobTimers[key] = NowMs + nextRemain;
    }

    public bool IsCasting => CastingActionId != 0 && NowMs < CastEndMs;

    public long AnimationLockRemainMs => System.Math.Max(0, AnimationLockUntilMs - NowMs);

    public long GcdRemainMs => GetCooldownGroup(GcdCooldownGroup, BaseGcdMs, 1).GetCooldownRemainMs(NowMs);

    public long GcdElapsedMs => GetCooldownGroup(GcdCooldownGroup, BaseGcdMs, 1).GetRecastElapsedMs(NowMs);

    public bool IsGcdActive => GetCooldownGroup(GcdCooldownGroup, BaseGcdMs, 1).IsActive(NowMs);

    public bool IsBossTargetable => Encounter.IsBossTargetable(NowMs);

    public int CurrentTargetCount => Encounter.GetTargetCount(NowMs);

    public CooldownGroupState GetCooldownGroup(byte groupId, int recastMs, int maxCharges)
    {
        if (!Cooldowns.TryGetValue(groupId, out var state))
        {
            state = new CooldownGroupState
            {
                GroupId = groupId,
                MaxCharges = System.Math.Max(1, maxCharges),
                RecastPerChargeMs = System.Math.Max(1, recastMs),
                FullRechargeAtMs = long.MinValue / 4,
            };
            Cooldowns[groupId] = state;
        }
        else
        {
            state.MaxCharges = System.Math.Max(1, maxCharges);
            if (recastMs > 0)
                state.RecastPerChargeMs = recastMs;
        }

        return state;
    }

    public void PruneExpiredStatuses()
    {
        PruneDict(SelfStatuses, NowMs);
        PruneDict(TargetStatuses, NowMs);
        if (LastComboActionId != 0 && NowMs >= ComboExpiresAtMs)
        {
            LastComboActionId = 0;
        }
    }

    private static void PruneDict(Dictionary<uint, ActiveStatus> dict, long nowMs)
    {
        if (dict.Count == 0)
            return;

        List<uint>? expired = null;
        foreach (var kv in dict)
        {
            if (kv.Value.ExpiresAtMs <= nowMs)
            {
                expired ??= new List<uint>();
                expired.Add(kv.Key);
            }
        }

        if (expired != null)
        {
            foreach (var id in expired)
                dict.Remove(id);
        }
    }

    public bool HasSelfStatus(uint statusId) => SelfStatuses.TryGetValue(statusId, out var st) && st.ExpiresAtMs > NowMs;

    public int GetSelfStatusStacks(uint statusId) => SelfStatuses.TryGetValue(statusId, out var st) && st.ExpiresAtMs > NowMs ? st.Stacks : 0;

    public long GetSelfStatusRemainMs(uint statusId) => SelfStatuses.TryGetValue(statusId, out var st) && st.ExpiresAtMs > NowMs ? st.ExpiresAtMs - NowMs : 0;

    public bool HasTargetStatus(uint statusId) => TargetStatuses.TryGetValue(statusId, out var st) && st.ExpiresAtMs > NowMs;

    public long GetTargetStatusRemainMs(uint statusId) => TargetStatuses.TryGetValue(statusId, out var st) && st.ExpiresAtMs > NowMs ? st.ExpiresAtMs - NowMs : 0;

    public void ApplySelfStatus(
        uint statusId,
        string name,
        long durationMs,
        int stacks = 0,
        bool extendExisting = false,
        long maxDurationMs = 0,
        double damageMultiplier = 1.0,
        double critRateBonus = 0.0,
        double directHitRateBonus = 0.0,
        bool isRaidBuff = false,
        long initialGraceMs = 0)
    {
        if (extendExisting && SelfStatuses.TryGetValue(statusId, out var existing) && existing.ExpiresAtMs > NowMs)
        {
            var newRemain = (existing.ExpiresAtMs - NowMs) + durationMs;
            if (maxDurationMs > 0)
                newRemain = System.Math.Min(newRemain, maxDurationMs);
            existing.ExpiresAtMs = NowMs + newRemain;
            existing.DamageMultiplier = damageMultiplier;
            return;
        }

        var cappedDur = maxDurationMs > 0 ? System.Math.Min(durationMs, maxDurationMs) : durationMs;
        SelfStatuses[statusId] = new ActiveStatus
        {
            StatusId = statusId,
            Name = name,
            AppliedAtMs = NowMs,
            ExpiresAtMs = NowMs + cappedDur + System.Math.Max(0, initialGraceMs),
            Stacks = stacks,
            DamageMultiplier = damageMultiplier,
            CritRateBonus = critRateBonus,
            DirectHitRateBonus = directHitRateBonus,
            IsRaidBuff = isRaidBuff,
        };
    }

    public void ApplyDelayedStatus(DelayedStatusGrant grant)
    {
        ApplySelfStatus(
            grant.StatusId,
            grant.Name,
            grant.DurationMs,
            stacks: grant.Stacks,
            extendExisting: grant.ExtendExisting,
            maxDurationMs: grant.MaxDurationMs,
            damageMultiplier: grant.DamageMultiplier,
            critRateBonus: grant.CritRateBonus,
            directHitRateBonus: grant.DirectHitRateBonus,
            isRaidBuff: grant.IsRaidBuff,
            initialGraceMs: grant.InitialGraceMs);
    }

    /// <summary>
    /// 通用数据驱动连击状态迁移：根据 JobActionRule 的 StartsCombo / ComboFromId / BreaksCombo / ComboWindowMs 更新连击，供所有职业复用。
    /// </summary>
    public void UpdateComboState(JobActionRule rule, bool comboMatched)
    {
        if (!rule.IsGcd)
            return;

        var windowMs = rule.ComboWindowMs > 0 ? rule.ComboWindowMs : 30_000;
        if (rule.StartsCombo)
        {
            LastComboActionId = rule.Id;
            ComboExpiresAtMs = NowMs + windowMs;
            return;
        }

        if (rule.ComboFromId != 0)
        {
            if (comboMatched && !rule.BreaksCombo)
            {
                LastComboActionId = rule.Id;
                ComboExpiresAtMs = NowMs + windowMs;
            }
            else
            {
                LastComboActionId = 0;
            }
            return;
        }

        if (rule.BreaksCombo)
        {
            LastComboActionId = 0;
        }
    }

    public void ExtendSelfStatusIfPresent(uint statusId, long extraMs, long maxDurationMs)
    {
        if (SelfStatuses.TryGetValue(statusId, out var existing) && existing.ExpiresAtMs > NowMs)
        {
            var newRemain = System.Math.Min((existing.ExpiresAtMs - NowMs) + extraMs, maxDurationMs);
            existing.ExpiresAtMs = NowMs + newRemain;
        }
    }

    public bool ConsumeSelfStatusStack(uint statusId)
    {
        if (!SelfStatuses.TryGetValue(statusId, out var st) || st.ExpiresAtMs <= NowMs)
            return false;

        if (st.Stacks <= 1)
        {
            SelfStatuses.Remove(statusId);
        }
        else
        {
            st.Stacks--;
        }

        return true;
    }

    public bool IsDarksideActive => DarksideExpiresAtMs > NowMs;
    public long DarksideRemainMs => DarksideExpiresAtMs > NowMs ? DarksideExpiresAtMs - NowMs : 0;
    public long ShadowRemainMs => ShadowExpiresAtMs > NowMs ? ShadowExpiresAtMs - NowMs : 0;

    public void AddMp(int delta)
    {
        if (delta == 0)
            return;
        Mp = System.Math.Clamp(Mp + delta, 0, MaxMp);
    }

    public void ExtendDarkside(long addMs, long maxMs = 60_000)
    {
        var currentRemain = DarksideRemainMs;
        var nextRemain = System.Math.Min(maxMs, currentRemain + addMs);
        DarksideExpiresAtMs = NowMs + nextRemain;
    }

    public void ApplyTargetDot(
        uint statusId,
        string name,
        long durationMs,
        double tickPotency,
        DamageModifiers snapshotModifiers)
    {
        TargetStatuses[statusId] = new ActiveStatus
        {
            StatusId = statusId,
            Name = name,
            AppliedAtMs = NowMs,
            ExpiresAtMs = NowMs + durationMs,
            IsTargetDebuff = true,
            DotTickPotency = tickPotency,
            DotSnapshotModifiers = snapshotModifiers,
        };
    }

    public void AddPrimaryGauge(int delta)
    {
        if (delta == 0)
            return;

        if (delta > 0)
        {
            var next = PrimaryGauge + delta;
            if (next > PrimaryGaugeMax)
            {
                GaugeOvercapTotal += next - PrimaryGaugeMax;
                PrimaryGauge = PrimaryGaugeMax;
            }
            else
            {
                PrimaryGauge = next;
            }
        }
        else
        {
            PrimaryGauge = System.Math.Max(0, PrimaryGauge + delta);
        }
    }

    public bool IsInRaidBuffWindow()
    {
        foreach (var st in SelfStatuses.Values)
        {
            if (st.IsRaidBuff && st.ExpiresAtMs > NowMs)
                return true;
        }

        foreach (var st in TargetStatuses.Values)
        {
            if (st.IsRaidBuff && st.ExpiresAtMs > NowMs)
                return true;
        }

        return false;
    }

    public DamageModifiers CollectDamageModifiers(bool guaranteedCrit, bool guaranteedDh, bool includePersonalBuffs = true)
    {
        var dmgMult = 1.0;
        var critBonus = 0.0;
        var dhBonus = 0.0;

        if (includePersonalBuffs && DarksideExpiresAtMs > NowMs)
            dmgMult *= 1.10;

        foreach (var st in SelfStatuses.Values)
        {
            if (st.ExpiresAtMs <= NowMs)
                continue;
            if (!includePersonalBuffs && !st.IsRaidBuff && st.StatusId != PotionStatusId)
                continue;
            dmgMult *= st.DamageMultiplier;
            critBonus += st.CritRateBonus;
            dhBonus += st.DirectHitRateBonus;
        }

        foreach (var st in TargetStatuses.Values)
        {
            if (st.ExpiresAtMs <= NowMs)
                continue;
            dmgMult *= st.DamageMultiplier;
            critBonus += st.CritRateBonus;
            dhBonus += st.DirectHitRateBonus;
        }

        return new DamageModifiers(dmgMult, critBonus, dhBonus, guaranteedCrit, guaranteedDh);
    }

    public string FormatActiveBuffSummary()
    {
        var names = new List<string>();
        if (DarksideExpiresAtMs > NowMs)
            names.Add("暗黑");
        if (ShadowExpiresAtMs > NowMs)
            names.Add("掠影");
        foreach (var st in SelfStatuses.Values)
        {
            if (st.ExpiresAtMs > NowMs && (st.DamageMultiplier > 1.0001 || st.CritRateBonus > 0 || st.DirectHitRateBonus > 0 || st.IsRaidBuff || st.StatusId is 1177 or 1897 or 2663 or 76 or 1368 or 3836 or 742 or 3837 or 3831))
                names.Add(st.Name);
        }

        foreach (var st in TargetStatuses.Values)
        {
            if (st.ExpiresAtMs > NowMs && st.IsRaidBuff)
                names.Add(st.Name);
        }

        return names.Count == 0 ? "-" : string.Join(",", names);
    }

    public bool RecentlyUsed(uint actionId, int withinMs)
    {
        return LastUsedAtMs.TryGetValue(actionId, out var lastMs) && (NowMs - lastMs) <= withinMs;
    }

    public SimWorld CloneForBranch(bool includeTimeline = false)
    {
        var copy = new SimWorld(Stats, Encounter, Rules, Snapshot)
        {
            NowMs = NowMs,
            InCombat = InCombat,
            CombatStartMs = CombatStartMs,
            AnimationLockUntilMs = AnimationLockUntilMs,
            CastStartMs = CastStartMs,
            CastEndMs = CastEndMs,
            CastingActionId = CastingActionId,
            OgcdsUsedInCurrentGcd = OgcdsUsedInCurrentGcd,
            LastGcdAnimationLockMs = LastGcdAnimationLockMs,
            NextExpectedGcdReadyMs = NextExpectedGcdReadyMs,
            CooldownToleranceMs = CooldownToleranceMs,
            LastComboActionId = LastComboActionId,
            ComboExpiresAtMs = ComboExpiresAtMs,
            PrimaryGauge = PrimaryGauge,
            PrimaryGaugeMax = PrimaryGaugeMax,
            SecondaryGauge = SecondaryGauge,
            JobComboStage = JobComboStage,
            DarksideExpiresAtMs = DarksideExpiresAtMs,
            ShadowExpiresAtMs = ShadowExpiresAtMs,
            HasDarkArts = HasDarkArts,
            Mp = Mp,
            MaxMp = MaxMp,
            GaugeOvercapTotal = GaugeOvercapTotal,
            PotionReadyAtMs = PotionReadyAtMs,
            BestPotionItemId = BestPotionItemId,
            OpenerHasBeenExecuted = OpenerHasBeenExecuted,
            TotalRawPotency = TotalRawPotency,
            TotalEffectivePotency = TotalEffectivePotency,
            AutoAttackEffectivePotency = AutoAttackEffectivePotency,
            DotEffectivePotency = DotEffectivePotency,
            RaidBuffEffectivePotency = RaidBuffEffectivePotency,
            GcdCount = GcdCount,
            OgcdCount = OgcdCount,
            TotalClipMs = TotalClipMs,
            ActiveGcdTimeMs = ActiveGcdTimeMs,
            LastGcdActionId = LastGcdActionId,
        };

        copy.Cooldowns.Clear();
        foreach (var kv in Cooldowns)
            copy.Cooldowns[kv.Key] = kv.Value.Clone();
        foreach (var kv in SelfStatuses)
            copy.SelfStatuses[kv.Key] = kv.Value.Clone();
        foreach (var kv in TargetStatuses)
            copy.TargetStatuses[kv.Key] = kv.Value.Clone();
        foreach (var kv in LastUsedAtMs)
            copy.LastUsedAtMs[kv.Key] = kv.Value;
        foreach (var kv in QtStates)
            copy.QtStates[kv.Key] = kv.Value;
        foreach (var kv in JobInts)
            copy.JobInts[kv.Key] = kv.Value;
        foreach (var kv in JobTimers)
            copy.JobTimers[kv.Key] = kv.Value;

        if (includeTimeline)
            copy.Timeline.AddRange(Timeline);

        return copy;
    }

    public SimReport BuildReport(string driverName)
    {
        var durationSec = System.Math.Max(0.001, Encounter.DurationMs / 1000.0);
        var uptimeEligibleMs = Encounter.DurationMs - Encounter.Downtimes.Sum(d => System.Math.Max(0, System.Math.Min(Encounter.DurationMs, d.EndMs) - System.Math.Max(0, d.StartMs)));
        var gcdUptime = uptimeEligibleMs <= 0 ? 0.0 : System.Math.Min(100.0, (double)ActiveGcdTimeMs / uptimeEligibleMs * 100.0);
        var raidShare = TotalEffectivePotency <= 0 ? 0.0 : RaidBuffEffectivePotency / TotalEffectivePotency * 100.0;

        var breakdown = Timeline
            .GroupBy(c => (c.ActionId, c.Name))
            .Select(g =>
            {
                var eff = g.Sum(x => x.EffectivePotency);
                return new SkillSummary(
                    g.Key.ActionId,
                    g.Key.Name,
                    g.Count(),
                    g.Sum(x => x.RawPotency),
                    eff,
                    TotalEffectivePotency <= 0 ? 0.0 : eff / TotalEffectivePotency * 100.0);
            })
            .OrderByDescending(s => s.TotalEffectivePotency)
            .ToList();

        return new SimReport(
            driverName,
            Encounter.Name,
            Stats.Level,
            Stats.SkillSpeed,
            BaseGcdMs,
            Encounter.DurationMs,
            TotalRawPotency,
            TotalEffectivePotency,
            TotalEffectivePotency / durationSec,
            AutoAttackEffectivePotency,
            DotEffectivePotency,
            GcdCount,
            OgcdCount,
            TotalClipMs,
            gcdUptime,
            raidShare,
            GaugeOvercapTotal,
            Timeline.AsReadOnly(),
            breakdown);
    }
}
