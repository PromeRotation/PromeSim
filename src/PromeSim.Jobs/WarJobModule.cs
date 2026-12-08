using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 战士 (WAR, JobId=21) 战斗规则插件。
/// 数值全部读取自版本化 data/jobs/war.json（核验自客户端 sqpack），本类只承载战士专属机制状态机。
/// </summary>
public sealed class WarJobModule : IJobModule
{
    public const uint HeavySwing = 31;
    public const uint Maim = 37;
    public const uint StormsPath = 42;
    public const uint StormsEye = 45;
    public const uint Tomahawk = 46;
    public const uint Overpower = 41;
    public const uint MythrilTempest = 16462;
    public const uint InnerBeast = 49;
    public const uint FellCleave = 3549;
    public const uint SteelCyclone = 51;
    public const uint Decimate = 3550;
    public const uint InnerChaos = 16465;
    public const uint ChaoticCyclone = 16463;
    public const uint PrimalRend = 25753;
    public const uint PrimalRuination = 36925;

    public const uint Berserk = 38;
    public const uint InnerRelease = 7389;
    public const uint Infuriate = 52;
    public const uint Onslaught = 7386;
    public const uint Upheaval = 7387;
    public const uint Orogeny = 25752;
    public const uint PrimalWrath = 36924;
    public const uint Provoke = 7533;

    public const uint BuffSurgingTempest = 2677;
    public const uint BuffNascentChaos = 1897;
    public const uint BuffInnerRelease = 1177;
    public const uint BuffBerserk = 86;
    public const uint BuffInnerStrength = 2663;
    public const uint BuffPrimalRendReady = 2624;
    public const uint BuffPrimalRuinationReady = 3834;
    public const uint BuffBurgeoningFury = 3833;
    public const uint BuffPrimalWrathReady = 3901;

    public byte JobId => 21;
    public string JobAbbreviation => "WAR";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;
        world.PrimaryGaugeMax = 100;
        // 预先初始化常用多充能冷却组（满层开局）
        world.GetCooldownGroup(20, 60_000, 2);
        world.GetCooldownGroup(8, 30_000, ResolveEffectiveMaxCharges(world, Onslaught));
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is Berserk or InnerRelease)
        {
            if (lv >= 96 && world.HasSelfStatus(BuffPrimalWrathReady))
                return PrimalWrath;
            return lv >= 70 ? InnerRelease : Berserk;
        }

        if (rawActionId is InnerBeast or FellCleave)
        {
            // 实机验证：原初的混沌 (1897) 存在时，裂石飞环/原初之魂按键始终强制替换为狂魂（不以兽魂 >= 50 为变形前提；不足时由 CanExecute 拦截）。
            if (lv >= 80 && world.HasSelfStatus(BuffNascentChaos))
                return InnerChaos;
            return lv >= 54 ? FellCleave : InnerBeast;
        }

        if (rawActionId is SteelCyclone or Decimate)
        {
            if (lv >= 72 && world.HasSelfStatus(BuffNascentChaos))
                return ChaoticCyclone;
            return lv >= 60 ? Decimate : SteelCyclone;
        }

        if (rawActionId == PrimalRend && lv >= 100 && world.HasSelfStatus(BuffPrimalRuinationReady))
            return PrimalRuination;

        return rawActionId;
    }

    public int ResolveEffectiveMaxCharges(SimWorld world, uint actionId)
    {
        var rule = world.Rules.GetAction(actionId);
        return rule?.ResolveMaxCharges(world.Stats.Level) ?? 1;
    }

    public bool IsActionUnlocked(SimWorld world, uint actionId)
    {
        var lv = world.Stats.Level;
        if (world.Snapshot != null && world.Snapshot.Actions.TryGetValue(actionId, out var snapAction))
            return lv >= snapAction.ClassJobLevel;

        return actionId switch
        {
            HeavySwing => lv >= 1,
            Maim => lv >= 4,
            Berserk => lv >= 6,
            Overpower => lv >= 10,
            Tomahawk => lv >= 15,
            Provoke => lv >= 15,
            StormsPath => lv >= 26,
            InnerBeast => lv >= 35,
            MythrilTempest => lv >= 40,
            SteelCyclone => lv >= 45,
            StormsEye => lv >= 50,
            Infuriate => lv >= 50,
            FellCleave => lv >= 54,
            Decimate => lv >= 60,
            Onslaught => lv >= 62,
            Upheaval => lv >= 64,
            InnerRelease => lv >= 70,
            ChaoticCyclone => lv >= 72,
            InnerChaos => lv >= 80,
            Orogeny => lv >= 86,
            PrimalRend => lv >= 90,
            PrimalWrath => lv >= 96,
            PrimalRuination => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecute(SimWorld world, uint rawActionId, out string reason)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        if (!IsActionUnlocked(world, actionId))
        {
            reason = $"技能 {actionId} 未解锁";
            return false;
        }

        var rule = world.Rules.GetAction(actionId);
        if (rule == null)
        {
            reason = $"规则表未收录技能 {actionId}";
            return false;
        }

        if (rule.IsGcd)
        {
            if (world.GcdRemainMs > world.CooldownToleranceMs)
            {
                reason = $"GCD 冷却中 (剩余 {world.GcdRemainMs}ms)";
                return false;
            }
        }
        else
        {
            var maxChg = rule.ResolveMaxCharges(world.Stats.Level);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        switch (actionId)
        {
            case Infuriate:
                if (!world.InCombat)
                {
                    reason = "战嚎仅限战斗中使用";
                    return false;
                }
                break;

            case InnerBeast:
            case SteelCyclone:
                if (world.PrimaryGauge < 50)
                {
                    reason = "兽魂不足 50";
                    return false;
                }
                break;

            case FellCleave:
            case Decimate:
                if (world.PrimaryGauge < 50 && !world.HasSelfStatus(BuffInnerRelease))
                {
                    reason = "兽魂不足 50 且无解放";
                    return false;
                }
                break;

            case InnerChaos:
            case ChaoticCyclone:
                if (!world.HasSelfStatus(BuffNascentChaos) || world.PrimaryGauge < 50)
                {
                    reason = "缺少原初的混沌或兽魂不足";
                    return false;
                }
                break;

            case PrimalRend:
                if (!world.HasSelfStatus(BuffPrimalRendReady))
                {
                    reason = "缺少蛮荒崩裂预备";
                    return false;
                }
                break;

            case PrimalRuination:
                if (!world.HasSelfStatus(BuffPrimalRuinationReady))
                {
                    reason = "缺少尽毁预备";
                    return false;
                }
                break;

            case PrimalWrath:
                if (!world.HasSelfStatus(BuffPrimalWrathReady))
                {
                    reason = "缺少原初的怒震预备";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"WAR 规则表缺少技能 {actionId}");
        var lv = world.Stats.Level;

        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        double rawPotency = rule.ResolvePotency(lv, comboMatched);
        var guaranteedCrit = rule.GuaranteedCrit;
        var guaranteedDh = rule.GuaranteedDirectHit;

        // 狂暴（Lv6-69）：任意战技消耗 1 层并必暴直
        if (rule.IsGcd && world.HasSelfStatus(BuffBerserk))
        {
            guaranteedCrit = true;
            guaranteedDh = true;
            world.ConsumeSelfStatusStack(BuffBerserk);
        }

        // 通用数据驱动连击迁移（重劈/超压斧开连击，凶残裂续连击，暴风斩/碎/秘银终结，裂石/狂魂/蛮荒/尽毁/飞斧保留连击）
        world.UpdateComboState(rule, comboMatched);

        // 技能专属状态迁移与资源结算（FFLogs 实证：均在 Cast/Snapshot 提交，但位于本次伤害快照之后）
        switch (actionId)
        {
            case Maim:
                if (comboMatched && lv >= 35)
                    world.AddPrimaryGauge(10);
                break;

            case StormsPath:
                if (comboMatched && lv >= 35)
                    world.AddPrimaryGauge(20);
                break;

            case StormsEye:
                if (comboMatched)
                {
                    if (lv >= 35) world.AddPrimaryGauge(10);
                    var graceMs = rule.ComboStatusGrants?.FirstOrDefault(g => g.StatusId == BuffSurgingTempest)?.InitialGraceMs ?? 1610;
                    world.ApplySelfStatus(BuffSurgingTempest, "战场风暴", 30_000, extendExisting: true, maxDurationMs: 60_000, damageMultiplier: 1.10, initialGraceMs: graceMs);
                }
                break;

            case MythrilTempest:
                if (comboMatched)
                {
                    if (lv >= 74) world.AddPrimaryGauge(20);
                    var graceMs = rule.ComboStatusGrants?.FirstOrDefault(g => g.StatusId == BuffSurgingTempest)?.InitialGraceMs ?? 490;
                    world.ApplySelfStatus(BuffSurgingTempest, "战场风暴", 30_000, extendExisting: true, maxDurationMs: 60_000, damageMultiplier: 1.10, initialGraceMs: graceMs);
                }
                break;

            case InnerBeast:
            case SteelCyclone:
                world.AddPrimaryGauge(-50);
                break;

            case FellCleave:
            case Decimate:
                if (world.HasSelfStatus(BuffInnerRelease))
                {
                    guaranteedCrit = true;
                    guaranteedDh = true;
                    world.ConsumeSelfStatusStack(BuffInnerRelease);

                    // Lv96 特性 568：原初的解放内施放 3 次裂石飞环/地毁人亡 -> 原初的怒震预备（Cast 时刻立即生效）
                    if (lv >= 96)
                    {
                        var fury = world.GetSelfStatusStacks(BuffBurgeoningFury) + 1;
                        if (fury >= 3)
                        {
                            world.SelfStatuses.Remove(BuffBurgeoningFury);
                            world.ApplySelfStatus(BuffPrimalWrathReady, "原初的怒震预备", 30_000, stacks: 1);
                        }
                        else
                        {
                            world.ApplySelfStatus(BuffBurgeoningFury, "原初的搏动", 30_000, stacks: fury);
                        }
                    }
                }
                else
                {
                    world.AddPrimaryGauge(-50);
                }

                // Lv66 特性 157（FFLogs 实证：Cast 时刻立即缩短战嚎复唱 5 秒，绝非伤害落地后）
                if (lv >= 66)
                {
                    world.GetCooldownGroup(20, 60_000, 2).ReduceCooldown(world.NowMs, 5_000);
                }
                break;

            case InnerChaos:
            case ChaoticCyclone:
                // FFLogs 三样本 17/17 实证：解放期间施放狂魂仍固定消耗 50 兽魂、仅移除 1897 原初的混沌，不消耗 1177 解放层数也不叠 3833 原初的搏动。
                world.AddPrimaryGauge(-50);
                world.SelfStatuses.Remove(BuffNascentChaos);
                guaranteedCrit = true;
                guaranteedDh = true;
                if (lv >= 66)
                {
                    world.GetCooldownGroup(20, 60_000, 2).ReduceCooldown(world.NowMs, 5_000);
                }
                break;

            case PrimalRend:
                world.SelfStatuses.Remove(BuffPrimalRendReady);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffPrimalRuinationReady, "尽毁预备", 20_000, stacks: 1);
                break;

            case PrimalRuination:
                world.SelfStatuses.Remove(BuffPrimalRuinationReady);
                break;

            case PrimalWrath:
                world.SelfStatuses.Remove(BuffPrimalWrathReady);
                break;

            case Berserk:
                world.ApplySelfStatus(BuffBerserk, "狂暴", 15_000, stacks: 3);
                if (lv >= 40)
                    world.ExtendSelfStatusIfPresent(BuffSurgingTempest, 10_000, 60_000);
                break;

            case InnerRelease:
                world.ApplySelfStatus(BuffInnerRelease, "原初的解放", 15_000, stacks: 3);
                world.ApplySelfStatus(BuffInnerStrength, "原初的觉悟", 15_000, stacks: 1);
                world.ExtendSelfStatusIfPresent(BuffSurgingTempest, 10_000, 60_000);
                if (lv >= 90)
                    world.ApplySelfStatus(BuffPrimalRendReady, "蛮荒崩裂预备", 30_000, stacks: 1);
                break;

            case Infuriate:
                world.AddPrimaryGauge(50);
                if (lv >= 72)
                    world.ApplySelfStatus(BuffNascentChaos, "原初的混沌", 30_000, stacks: 1);
                break;
        }

        var recastMs = rule.IsGcd
            ? FfxivDamageMath.ComputeGcdMs(rule.BaseRecastMs, world.Stats.SkillSpeed, lv, 0.0, world.Snapshot)
            : rule.BaseRecastMs;

        return new ActionResolution(
            actionId,
            rule.Name,
            rule.IsGcd,
            rule.IsAoe,
            rule.AoeFalloffMultiplier,
            rawPotency,
            guaranteedCrit,
            guaranteedDh,
            rule.AnimationLockMs,
            rule.ApplicationDelayMs,
            rule.CastMs,
            rule.CooldownGroup,
            recastMs,
            rule.ResolveMaxCharges(lv));
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // FFLogs 三份 Lv100 日志实证：战士所有自身 Buff（战场风暴/解放/搏动/怒震预备/尽毁预备）与战嚎 -5s 均在 Cast (Snapshot) 时刻立即提交；
        // Damage Apply 阶段仅结算延迟伤害，不再二次减 CD。
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var targets = world.CurrentTargetCount;

        if (isGcdWindow)
        {
            if (targets >= 3)
            {
                TryAdd(world, list, ChaoticCyclone);
                TryAdd(world, list, PrimalRend);
                TryAdd(world, list, PrimalRuination);
                TryAdd(world, list, Decimate);
                TryAdd(world, list, world.LastComboActionId == Overpower ? MythrilTempest : Overpower);
                return list;
            }

            // 单体核心候选集（覆盖全部有意义的 GCD 决策分支）
            if (world.HasSelfStatus(BuffNascentChaos) && world.PrimaryGauge >= 50)
                TryAdd(world, list, InnerChaos);

            if (world.HasSelfStatus(BuffPrimalRendReady))
                TryAdd(world, list, PrimalRend);

            if (world.HasSelfStatus(BuffPrimalRuinationReady))
                TryAdd(world, list, PrimalRuination);

            if (world.HasSelfStatus(BuffInnerRelease) || world.PrimaryGauge >= 50)
                TryAdd(world, list, world.Stats.Level >= 54 ? FellCleave : InnerBeast);

            // 连击分支
            if (world.LastComboActionId == HeavySwing && world.NowMs < world.ComboExpiresAtMs)
            {
                TryAdd(world, list, Maim);
            }
            else if (world.LastComboActionId == Maim && world.NowMs < world.ComboExpiresAtMs)
            {
                TryAdd(world, list, StormsPath);
                TryAdd(world, list, StormsEye);
            }
            else
            {
                TryAdd(world, list, HeavySwing);
            }

            return list;
        }

        if (canWeaveOffGcd)
        {
            TryAdd(world, list, world.Stats.Level >= 70 ? InnerRelease : Berserk);
            if (world.HasSelfStatus(BuffPrimalWrathReady))
                TryAdd(world, list, PrimalWrath);
            TryAdd(world, list, targets >= 3 && world.Stats.Level >= 86 ? Orogeny : Upheaval);
            if (!world.HasSelfStatus(BuffNascentChaos) && world.PrimaryGauge <= 50)
                TryAdd(world, list, Infuriate);
            TryAdd(world, list, Onslaught);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        // 启发式估值：防止 Beam Search 在中途为了蝇头小利把所有解放/战嚎/红斩甩光
        double v = world.PrimaryGauge * 4.2;
        if (world.HasSelfStatus(BuffSurgingTempest))
            v += System.Math.Min(30_000, world.GetSelfStatusRemainMs(BuffSurgingTempest)) * 0.015;
        if (world.HasSelfStatus(BuffInnerRelease))
            v += world.GetSelfStatusStacks(BuffInnerRelease) * 950.0;
        if (world.HasSelfStatus(BuffPrimalRendReady))
            v += 1100.0;
        if (world.HasSelfStatus(BuffPrimalRuinationReady))
            v += 1250.0;
        if (world.HasSelfStatus(BuffPrimalWrathReady))
            v += 700.0;
        if (world.HasSelfStatus(BuffNascentChaos))
            v += 450.0;
        return v;
    }

    public double EstimateHorizonResourceValue(SimWorld world, EncounterLookahead lookahead)
    {
        if (lookahead.MsToFightEnd <= 0)
            return 0.0;

        var killDecay = System.Math.Clamp(lookahead.MsToFightEnd / 15_000.0, 0.0, 1.0);
        var dtEndMs = !lookahead.IsInDowntime && lookahead.MsToNextDowntime <= 18_000 && lookahead.NextDowntimeDurationMs >= 3_000
            ? world.NowMs + lookahead.MsToNextDowntime + lookahead.NextDowntimeDurationMs
            : long.MaxValue;

        double TimedFactor(uint statusId)
        {
            if (!world.SelfStatuses.TryGetValue(statusId, out var st) || st.ExpiresAtMs <= world.NowMs)
                return 0.0;
            if (dtEndMs < long.MaxValue && st.ExpiresAtMs <= dtEndMs + 1500)
                return System.Math.Clamp(lookahead.MsToNextDowntime / 10_000.0, 0.05, 1.0);
            return 1.0;
        }

        // 持久量谱可跨短上天保留，但临近击杀同样归零
        double v = world.PrimaryGauge * 4.2 * killDecay;
        if (world.HasSelfStatus(BuffSurgingTempest))
            v += System.Math.Min(30_000, world.GetSelfStatusRemainMs(BuffSurgingTempest)) * 0.015 * TimedFactor(BuffSurgingTempest);
        if (world.HasSelfStatus(BuffInnerRelease))
            v += world.GetSelfStatusStacks(BuffInnerRelease) * 950.0 * TimedFactor(BuffInnerRelease);
        if (world.HasSelfStatus(BuffPrimalRendReady))
            v += 1100.0 * TimedFactor(BuffPrimalRendReady);
        if (world.HasSelfStatus(BuffPrimalRuinationReady))
            v += 1250.0 * TimedFactor(BuffPrimalRuinationReady);
        if (world.HasSelfStatus(BuffPrimalWrathReady))
            v += 700.0 * TimedFactor(BuffPrimalWrathReady);
        if (world.HasSelfStatus(BuffNascentChaos))
            v += 450.0 * TimedFactor(BuffNascentChaos);

        var remainingGcds = (double)lookahead.MsToFightEnd / System.Math.Max(1500, world.BaseGcdMs);
        v = System.Math.Min(v * killDecay, remainingGcds * 650.0);

        if (lookahead.MsToFightEnd > 30_000
            && lookahead.CurrentRaidBuffRemainMs <= 0
            && lookahead.MsToNextRaidBuff > 0
            && lookahead.MsToNextRaidBuff <= 15_000
            && lookahead.MsToNextRaidBuff < lookahead.MsToNextDowntime)
        {
            v *= 1.08;
        }

        return v;
    }

    private void TryAdd(SimWorld world, List<uint> list, uint actionId)
    {
        if (CanExecute(world, actionId, out _))
            list.Add(actionId);
    }
}
