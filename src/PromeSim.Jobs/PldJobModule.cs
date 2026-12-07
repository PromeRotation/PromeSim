using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 骑士 (PLD, JobId=19) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/pld.json)，经 Lv100 FFLogs 实战日志回放校准。
/// </summary>
public sealed class PldJobModule : IJobModule
{
    public const uint FastBlade = 9;
    public const uint RiotBlade = 15;
    public const uint RageOfHalone = 21;
    public const uint RoyalAuthority = 3539;
    public const uint TotalEclipse = 7381;
    public const uint Prominence = 16457;
    public const uint ShieldBash = 16;
    public const uint ShieldLob = 24;
    public const uint GoringBlade = 3538;
    public const uint Atonement = 16460;
    public const uint Supplication = 36918;
    public const uint Sepulchre = 36919;
    public const uint HolySpirit = 7384;
    public const uint HolyCircle = 16458;
    public const uint Confiteor = 16459;
    public const uint BladeOfFaith = 25748;
    public const uint BladeOfTruth = 25749;
    public const uint BladeOfValor = 25750;
    public const uint BladeOfHonor = 36922;

    public const uint FightOrFlight = 20;
    public const uint CircleOfScorn = 23;
    public const uint SpiritsWithin = 29;
    public const uint Expiacion = 25747;
    public const uint Intervene = 16461;
    public const uint Requiescat = 7383;
    public const uint Imperator = 36921;
    public const uint IronWill = 28;
    public const uint ReleaseIronWill = 32065;
    public const uint Provoke = 7533;
    public const uint Rampart = 7531;

    public const uint BuffFightOrFlight = 76;
    public const uint BuffIronWill = 79;
    public const uint DebuffCircleOfScorn = 248;
    public const uint BuffRequiescat = 1368;
    public const uint BuffAtonementReady = 1902;
    public const uint BuffDivineMight = 2673;
    public const uint BuffConfiteorReady = 3019;
    public const uint BuffSupplicationReady = 3827;
    public const uint BuffSepulchreReady = 3828;
    public const uint BuffBladeOfHonorReady = 3831;
    public const uint BuffGoringBladeReady = 3847;

    public byte JobId => 19;
    public string JobAbbreviation => "PLD";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 100; // 忠义值开局满值
        world.PrimaryGaugeMax = 100;
        world.JobComboStage = 0;  // 0=无宝剑连, 1=待信念, 2=待真理, 3=待英勇
        world.GetCooldownGroup(10, 30_000, 2); // 调停 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is RageOfHalone or RoyalAuthority)
            return lv >= 60 ? RoyalAuthority : RageOfHalone;

        if (rawActionId is SpiritsWithin or Expiacion)
            return lv >= 86 ? Expiacion : SpiritsWithin;

        if (rawActionId is Requiescat or Imperator)
        {
            if (lv >= 100 && world.HasSelfStatus(BuffBladeOfHonorReady))
                return BladeOfHonor;
            return lv >= 96 ? Imperator : Requiescat;
        }

        if (rawActionId == Atonement)
        {
            if (world.HasSelfStatus(BuffSepulchreReady))
                return Sepulchre;
            if (world.HasSelfStatus(BuffSupplicationReady))
                return Supplication;
            return Atonement;
        }

        if (rawActionId == Confiteor && lv >= 90)
        {
            return world.JobComboStage switch
            {
                1 => BladeOfFaith,
                2 => BladeOfTruth,
                3 => BladeOfValor,
                _ => Confiteor,
            };
        }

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
            FastBlade => lv >= 1,
            FightOrFlight => lv >= 2,
            RiotBlade => lv >= 4,
            TotalEclipse => lv >= 6,
            IronWill or ReleaseIronWill or ShieldBash => lv >= 10,
            ShieldLob or Provoke => lv >= 15,
            RageOfHalone => lv >= 26,
            SpiritsWithin => lv >= 30,
            Prominence => lv >= 40,
            CircleOfScorn => lv >= 50,
            GoringBlade => lv >= 54,
            RoyalAuthority => lv >= 60,
            HolySpirit => lv >= 64,
            Intervene => lv >= 66,
            Requiescat => lv >= 68,
            HolyCircle => lv >= 72,
            Atonement or Supplication or Sepulchre => lv >= 76,
            Confiteor => lv >= 80,
            Expiacion => lv >= 86,
            BladeOfFaith or BladeOfTruth or BladeOfValor => lv >= 90,
            Imperator => lv >= 96,
            BladeOfHonor => lv >= 100,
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
            case GoringBlade:
                if (!world.HasSelfStatus(BuffGoringBladeReady))
                {
                    reason = "缺少沥血剑预备";
                    return false;
                }
                break;

            case Atonement:
                if (!world.HasSelfStatus(BuffAtonementReady))
                {
                    reason = "缺少赎罪剑预备";
                    return false;
                }
                break;

            case Supplication:
                if (!world.HasSelfStatus(BuffSupplicationReady))
                {
                    reason = "缺少祈告剑预备";
                    return false;
                }
                break;

            case Sepulchre:
                if (!world.HasSelfStatus(BuffSepulchreReady))
                {
                    reason = "缺少葬送剑预备";
                    return false;
                }
                break;

            case HolySpirit:
            case HolyCircle:
                if (world.Mp < 1000)
                {
                    reason = $"MP 不足 1000 (当前 {world.Mp})";
                    return false;
                }
                break;

            case Confiteor:
                if (!world.HasSelfStatus(BuffConfiteorReady) || world.Mp < 1000)
                {
                    reason = "缺少悔罪预备或 MP 不足 1000";
                    return false;
                }
                break;

            case BladeOfFaith:
                if (world.JobComboStage != 1 || world.Mp < 1000)
                {
                    reason = "未处于信念之剑连击阶段或 MP 不足";
                    return false;
                }
                break;

            case BladeOfTruth:
                if (world.JobComboStage != 2 || world.Mp < 1000)
                {
                    reason = "未处于真理之剑连击阶段或 MP 不足";
                    return false;
                }
                break;

            case BladeOfValor:
                if (world.JobComboStage != 3 || world.Mp < 1000)
                {
                    reason = "未处于英勇之剑连击阶段或 MP 不足";
                    return false;
                }
                break;

            case BladeOfHonor:
                if (!world.HasSelfStatus(BuffBladeOfHonorReady))
                {
                    reason = "缺少荣耀之剑预备";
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
            ?? throw new InvalidOperationException($"未知骑士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        var rawPotency = rule.ResolvePotency(lv, comboMatched);
        var castMs = rule.CastMs;
        List<DelayedStatusGrant>? delayedStatuses = null;

        switch (actionId)
        {
            case RiotBlade:
                if (comboMatched && lv >= 58)
                    world.AddMp(1000);
                break;

            case RoyalAuthority:
                if (comboMatched)
                {
                    if (lv >= 76)
                        world.ApplySelfStatus(BuffAtonementReady, "赎罪剑预备", 30_000, initialGraceMs: 600);
                    if (lv >= 64)
                        world.ApplySelfStatus(BuffDivineMight, "神圣魔法效果提高", 30_000, initialGraceMs: 600);
                }
                break;

            case Prominence:
                if (comboMatched && lv >= 72)
                {
                    world.AddMp(1000);
                    world.ApplySelfStatus(BuffDivineMight, "神圣魔法效果提高", 30_000, initialGraceMs: 600);
                }
                break;

            case GoringBlade:
                world.SelfStatuses.Remove(BuffGoringBladeReady);
                break;

            case Atonement:
                world.SelfStatuses.Remove(BuffAtonementReady);
                world.AddMp(400);
                world.ApplySelfStatus(BuffSupplicationReady, "祈告剑预备", 30_000, initialGraceMs: 600);
                break;

            case Supplication:
                world.SelfStatuses.Remove(BuffSupplicationReady);
                world.AddMp(400);
                world.ApplySelfStatus(BuffSepulchreReady, "葬送剑预备", 30_000, initialGraceMs: 600);
                break;

            case Sepulchre:
                world.SelfStatuses.Remove(BuffSepulchreReady);
                world.AddMp(400);
                break;

            case HolySpirit:
                world.AddMp(-1000);
                // 官方 sqpack 规则：神圣魔法效果提高与安魂祈祷并存时，优先消耗神圣魔法效果提高
                if (world.HasSelfStatus(BuffDivineMight))
                {
                    world.SelfStatuses.Remove(BuffDivineMight);
                    castMs = 0;
                    rawPotency = lv >= 94 ? 500 : lv >= 84 ? 450 : 400;
                }
                else if (world.HasSelfStatus(BuffRequiescat))
                {
                    world.ConsumeSelfStatusStack(BuffRequiescat);
                    castMs = 0;
                    rawPotency = lv >= 94 ? 700 : lv >= 84 ? 650 : 600;
                }
                break;

            case HolyCircle:
                world.AddMp(-1000);
                if (world.HasSelfStatus(BuffDivineMight))
                {
                    world.SelfStatuses.Remove(BuffDivineMight);
                    castMs = 0;
                    rawPotency = 250;
                }
                else if (world.HasSelfStatus(BuffRequiescat))
                {
                    world.ConsumeSelfStatusStack(BuffRequiescat);
                    castMs = 0;
                    rawPotency = 350;
                }
                break;

            case Confiteor:
                world.AddMp(-1000);
                world.SelfStatuses.Remove(BuffConfiteorReady);
                if (world.ConsumeSelfStatusStack(BuffRequiescat))
                    rawPotency = lv >= 94 ? 1000 : 920;
                world.JobComboStage = lv >= 90 ? 1 : 0;
                break;

            case BladeOfFaith:
                world.AddMp(-1000);
                if (world.ConsumeSelfStatusStack(BuffRequiescat))
                    rawPotency = lv >= 94 ? 760 : 720;
                world.JobComboStage = 2;
                break;

            case BladeOfTruth:
                world.AddMp(-1000);
                if (world.ConsumeSelfStatusStack(BuffRequiescat))
                    rawPotency = lv >= 94 ? 880 : 820;
                world.JobComboStage = 3;
                break;

            case BladeOfValor:
                world.AddMp(-1000);
                if (world.ConsumeSelfStatusStack(BuffRequiescat))
                    rawPotency = lv >= 94 ? 1000 : 920;
                world.JobComboStage = 0;
                if (lv >= 100)
                    world.ApplySelfStatus(BuffBladeOfHonorReady, "荣耀之剑预备", 30_000, initialGraceMs: 600);
                break;

            case BladeOfHonor:
                world.SelfStatuses.Remove(BuffBladeOfHonorReady);
                break;

            case FightOrFlight:
                world.ApplySelfStatus(BuffFightOrFlight, "战逃反应", 20_000, damageMultiplier: 1.25, initialGraceMs: 600);
                if (lv >= 54)
                    world.ApplySelfStatus(BuffGoringBladeReady, "沥血剑预备", 30_000, initialGraceMs: 600);
                break;

            case Requiescat:
            case Imperator:
                world.JobComboStage = 0;
                world.ApplySelfStatus(BuffRequiescat, "安魂祈祷", 30_000, stacks: 4, initialGraceMs: 600);
                if (lv >= 80)
                    world.ApplySelfStatus(BuffConfiteorReady, "悔罪预备", 30_000, initialGraceMs: 600);
                break;

            case SpiritsWithin:
            case Expiacion:
                if (lv >= 58)
                    world.AddMp(500);
                break;

            case CircleOfScorn:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffCircleOfScorn, "厄运流转DoT", 15_000, tickPotency: 30, snapMods);
                break;
            }
        }

        // 基础 1-2-3 与 AOE 连击状态迁移（赎罪连、宝剑连、沥血、圣灵均不打断基础连击）
        world.UpdateComboState(rule, comboMatched);

        var recastMs = rule.IsGcd ? world.BaseGcdMs : rule.BaseRecastMs;
        var maxCharges = rule.ResolveMaxCharges(lv);

        return new ActionResolution(
            EffectiveActionId: actionId,
            Name: rule.Name,
            IsGcd: rule.IsGcd,
            IsAoe: rule.IsAoe,
            AoeFalloff: rule.AoeFalloffMultiplier,
            RawPotency: rawPotency,
            GuaranteedCrit: false,
            GuaranteedDirectHit: false,
            AnimationLockMs: rule.AnimationLockMs > 0 ? rule.AnimationLockMs : world.Rules.DefaultAnimationLockMs,
            ApplicationDelayMs: rule.ApplicationDelayMs,
            CastMs: castMs,
            CooldownGroup: rule.CooldownGroup,
            RecastMs: recastMs,
            MaxCharges: maxCharges,
            DelayedStatuses: delayedStatuses);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // PLD 全部状态与 DoT 均在 Snapshot 提交，无需额外命中后置回调。
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        if (isGcdWindow)
        {
            if (CanExecute(world, Confiteor, out _)) list.Add(Confiteor);
            if (CanExecute(world, GoringBlade, out _)) list.Add(GoringBlade);
            if (CanExecute(world, Atonement, out _)) list.Add(Atonement);
            if (world.HasSelfStatus(BuffDivineMight) && CanExecute(world, HolySpirit, out _)) list.Add(HolySpirit);

            if (world.LastComboActionId == RiotBlade && world.NowMs < world.ComboExpiresAtMs)
                list.Add(RoyalAuthority);
            else if (world.LastComboActionId == FastBlade && world.NowMs < world.ComboExpiresAtMs)
                list.Add(RiotBlade);
            else
                list.Add(FastBlade);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, FightOrFlight, out _)) list.Add(FightOrFlight);
            if (CanExecute(world, Requiescat, out _)) list.Add(Requiescat);
            if (CanExecute(world, SpiritsWithin, out _)) list.Add(SpiritsWithin);
            if (CanExecute(world, CircleOfScorn, out _)) list.Add(CircleOfScorn);
            if (CanExecute(world, Intervene, out _)) list.Add(Intervene);
        }
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = 0;
        if (world.HasSelfStatus(BuffBladeOfHonorReady)) val += 1000;
        if (world.HasSelfStatus(BuffGoringBladeReady)) val += 400;
        if (world.HasSelfStatus(BuffConfiteorReady)) val += 650;
        val += world.GetSelfStatusStacks(BuffRequiescat) * 380;
        if (world.HasSelfStatus(BuffSepulchreReady)) val += 220;
        else if (world.HasSelfStatus(BuffSupplicationReady)) val += 360;
        else if (world.HasSelfStatus(BuffAtonementReady)) val += 460;
        if (world.HasSelfStatus(BuffDivineMight)) val += 180;
        return val;
    }
}
