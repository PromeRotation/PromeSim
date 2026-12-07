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

    /// <summary>返回当前合法候选技能（供 Beam Search 寻优器展开分支）。</summary>
    IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd);

    /// <summary>计算剩余资源/Buff 的启发式折算威力（供 Beam Search 减少地平线效应）。</summary>
    double EstimateRemainingResourceValue(SimWorld world);
}
