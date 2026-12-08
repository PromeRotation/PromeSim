namespace PromeSim.Core.Engine;

public sealed record DelayedStatusGrant(
    uint StatusId,
    string Name,
    long DurationMs,
    int Stacks = 0,
    bool ExtendExisting = false,
    long MaxDurationMs = 0,
    double DamageMultiplier = 1.0,
    double CritRateBonus = 0.0,
    double DirectHitRateBonus = 0.0,
    bool IsRaidBuff = false,
    long DelayMs = 0,
    long InitialGraceMs = 0);

public sealed record DelayedPetHit(
    long DelayMs,
    double RawPotency,
    bool IsAoe = false,
    double AoeFalloff = 0.0,
    string Name = "分身攻击");

public readonly record struct ActionResolution(
    uint EffectiveActionId,
    string Name,
    bool IsGcd,
    bool IsAoe,
    double AoeFalloff,
    double RawPotency,
    bool GuaranteedCrit,
    bool GuaranteedDirectHit,
    int AnimationLockMs,
    int ApplicationDelayMs,
    int CastMs,
    byte CooldownGroup,
    int RecastMs,
    int MaxCharges,
    IReadOnlyList<DelayedStatusGrant>? DelayedStatuses = null,
    IReadOnlyList<DelayedPetHit>? DelayedPetHits = null);

/// <summary>
/// 职业战斗规则插件接口：所有职业特殊机制（量谱、连击、技能变形、减 CD、必暴直条件）均通过此接口扩展，不污染 DES 内核。
/// </summary>
public interface IJobModule
{
    byte JobId { get; }
    string JobAbbreviation { get; }

    void Initialize(SimWorld world);

    uint ResolveAdjustedActionId(SimWorld world, uint rawActionId);

    int ResolveEffectiveMaxCharges(SimWorld world, uint actionId);

    bool IsActionUnlocked(SimWorld world, uint actionId);

    bool CanExecute(SimWorld world, uint rawActionId, out string reason);

    /// <summary>在 Snapshot 时刻结算资源、连击、冷却、必暴直与 Buff 消耗，返回用于计算期望威力的技能解析结果。</summary>
    ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId);

    /// <summary>在 Application 时刻（伤害/效果实际命中）触发后续状态或减 CD（如原初的搏动叠层、战嚎 -5s 等）。</summary>
    void OnActionApplied(SimWorld world, ActionResolution resolved);

    /// <summary>每 3s Server Tick 回调（可选，供白魔百合计时、诗人战歌、黑魔灵极冰回蓝等周期职业机制使用）。</summary>
    void OnServerTick(SimWorld world) { }

    /// <summary>返回技能在热键栏上是否处于高亮/连击就绪状态（供外部 ACR 的 IsActionHighlighted 查询）。</summary>
    bool IsActionHighlighted(SimWorld world, uint rawActionId)
    {
        var resolved = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(resolved);
        if (rule == null) return false;
        if (rule.ComboFromId != 0)
            return world.LastComboActionId == rule.ComboFromId && world.NowMs < world.ComboExpiresAtMs;
        return CanExecute(world, rawActionId, out _);
    }

    /// <summary>返回技能在停手/Boss 不可选中期间是否仍可释放（如画画、结印、打坐、爆发药等无目标准备动作）。</summary>
    bool CanExecuteDuringDowntime(SimWorld world, uint rawActionId)
    {
        var resolved = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(resolved);
        return rule is { CanUseWithoutTarget: true };
    }

    /// <summary>返回当前合法候选技能（供 Beam Search 寻优器展开分支）。</summary>
    IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd);

    /// <summary>返回停手/上天期间可执行的准备动作候选（如画家画画、结印、打坐等）。</summary>
    IReadOnlyList<uint> GetDowntimeCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var all = GetCandidateActions(world, isGcdWindow, canWeaveOffGcd);
        if (all.Count == 0)
            return all;

        var list = new List<uint>(all.Count);
        foreach (var id in all)
        {
            if (CanExecuteDuringDowntime(world, id))
                list.Add(id);
        }
        return list;
    }

    /// <summary>计算剩余资源/Buff 的启发式折算威力（供 Beam Search 减少地平线效应）。</summary>
    double EstimateRemainingResourceValue(SimWorld world);

    /// <summary>时间视野感知的残值估值：在击杀前平滑归零、上天前衰减即将过期的限时状态、团辅前适度保留爆发。</summary>
    double EstimateHorizonResourceValue(SimWorld world, EncounterLookahead lookahead)
    {
        if (lookahead.MsToFightEnd <= 0)
            return 0.0;

        var baseVal = EstimateRemainingResourceValue(world);
        if (baseVal <= 0)
            return 0.0;

        var killDecay = System.Math.Clamp(lookahead.MsToFightEnd / 15_000.0, 0.0, 1.0);
        var remainingGcds = (double)lookahead.MsToFightEnd / System.Math.Max(1500, world.BaseGcdMs);
        var val = System.Math.Min(baseVal * killDecay, remainingGcds * 650.0);

        if (!lookahead.IsInDowntime && lookahead.MsToNextDowntime <= 15_000 && lookahead.NextDowntimeDurationMs >= 3_000)
        {
            var downtimeEndMs = world.NowMs + lookahead.MsToNextDowntime + lookahead.NextDowntimeDurationMs;
            var hasExpiringProc = false;
            foreach (var st in world.SelfStatuses.Values)
            {
                if (!st.IsRaidBuff && st.StatusId != SimWorld.PotionStatusId && st.ExpiresAtMs > world.NowMs && st.ExpiresAtMs <= downtimeEndMs + 1_000)
                {
                    hasExpiringProc = true;
                    break;
                }
            }

            if (hasExpiringProc)
            {
                var dtFactor = 0.30 + 0.70 * System.Math.Clamp(lookahead.MsToNextDowntime / 12_000.0, 0.0, 1.0);
                val *= dtFactor;
            }
        }

        if (lookahead.MsToFightEnd > 30_000
            && lookahead.CurrentRaidBuffRemainMs <= 0
            && lookahead.MsToNextRaidBuff > 0
            && lookahead.MsToNextRaidBuff <= 15_000
            && lookahead.MsToNextRaidBuff < lookahead.MsToNextDowntime)
        {
            val *= 1.08;
        }

        return val;
    }

    /// <summary>通用且顺序无关的搜索状态哈希（覆盖全部 21 个职业的量谱、连击、关键大招冷却与自 Buff）。</summary>
    long ComputeSearchStateHash(SimWorld world)
    {
        unchecked
        {
            long h = 17;
            h = h * 31 + (world.NowMs / 500);
            h = h * 31 + (world.IsGcdActive ? 1 : 0);
            h = h * 31 + (world.IsBossTargetable ? 1 : 0);
            h = h * 31 + world.LastComboActionId;
            h = h * 31 + world.JobComboStage;
            h = h * 31 + (world.PrimaryGauge / 5);
            h = h * 31 + world.SecondaryGauge;
            h = h * 31 + (world.Mp / 1000);
            h = h * 31 + (world.HasDarkArts ? 1 : 0);
            h = h * 31 + (world.IsDarksideActive ? 1 : 0);
            h = h * 31 + (world.PotionReadyAtMs <= world.NowMs ? 1 : 0);

            long statusXor = 0;
            foreach (var st in world.SelfStatuses.Values)
            {
                if (st.IsRaidBuff || st.ExpiresAtMs <= world.NowMs)
                    continue;
                long remainBucket = (st.ExpiresAtMs - world.NowMs) / 4000;
                long item = st.StatusId * 131L + st.Stacks * 17L + remainBucket;
                statusXor ^= (item * 2654435761L);
            }
            h = h * 31 + statusXor;

            long intXor = 0;
            foreach (var kv in world.JobInts)
            {
                long item = StringComparer.OrdinalIgnoreCase.GetHashCode(kv.Key) * 397L ^ kv.Value;
                intXor ^= (item * 2246822519L);
            }
            h = h * 31 + intXor;

            long cdXor = 0;
            foreach (var cd in world.Cooldowns.Values)
            {
                if (cd.GroupId == SimWorld.GcdCooldownGroup || cd.RecastPerChargeMs < 15_000)
                    continue;
                long remainBucket = cd.GetCooldownRemainMs(world.NowMs) / 5000;
                long avail = cd.GetAvailableWholeCharges(world.NowMs);
                long item = cd.GroupId * 1009L + avail * 37L + remainBucket;
                cdXor ^= (item * 3266489917L);
            }
            h = h * 31 + cdXor;

            return h;
        }
    }

    /// <summary>分桶标识：区分“已交大招”和“保留大招/处于团辅”，防止短视剪枝过早淘汰提前开爆发或攒资源的分支。</summary>
    int ComputeBurstBucket(SimWorld world)
    {
        int onCd = 0;
        foreach (var cd in world.Cooldowns.Values)
        {
            if (cd.GroupId != SimWorld.GcdCooldownGroup && cd.RecastPerChargeMs >= 55_000)
            {
                if (cd.GetAvailableWholeCharges(world.NowMs) < cd.MaxCharges || cd.GetCooldownRemainMs(world.NowMs) > 0)
                    onCd++;
            }
        }

        var bucket = System.Math.Clamp(onCd, 0, 4);
        if (world.IsInRaidBuffWindow() || world.HasSelfStatus(SimWorld.PotionStatusId))
            bucket += 10;
        return bucket;
    }
}
