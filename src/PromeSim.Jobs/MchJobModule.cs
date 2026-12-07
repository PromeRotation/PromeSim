using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 机工士 (MCH, JobId=31) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/mch.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class MchJobModule : IJobModule
{
    public const uint RookAutoturret = 2864;
    public const uint SplitShot = 2866;
    public const uint SlugShot = 2868;
    public const uint SpreadShot = 2870;
    public const uint HotShot = 2872;
    public const uint CleanShot = 2873;
    public const uint GaussRound = 2874;
    public const uint Reassemble = 2876;
    public const uint Wildfire = 2878;
    public const uint Dismantle = 2887;
    public const uint Ricochet = 2890;
    public const uint HeatBlast = 7410;
    public const uint HeatedSplitShot = 7411;
    public const uint HeatedSlugShot = 7412;
    public const uint HeatedCleanShot = 7413;
    public const uint BarrelStabilizer = 7414;
    public const uint RookOverdrive = 7415;
    public const uint Flamethrower = 7418;
    public const uint AutoCrossbow = 16497;
    public const uint Drill = 16498;
    public const uint Bioblaster = 16499;
    public const uint AirAnchor = 16500;
    public const uint AutomatonQueen = 16501;
    public const uint QueenOverdrive = 16502;
    public const uint Detonator = 16766;
    public const uint Tactician = 16889;
    public const uint Hypercharge = 17209;
    public const uint Scattergun = 25786;
    public const uint ChainSaw = 25788;
    public const uint BlazingShot = 36978;
    public const uint DoubleCheck = 36979;
    public const uint Checkmate = 36980;
    public const uint Excavator = 36981;
    public const uint FullMetalField = 36982;

    public const uint SecondWind = 7541;
    public const uint ArmsLength = 7548;
    public const uint HeadGraze = 7551;
    public const uint Peloton = 7557;

    public const uint BuffReassemble = 851;
    public const uint DebuffDismantle = 860;
    public const uint DebuffWildfire = 861;
    public const uint BuffFlamethrower = 1205;
    public const uint DebuffBioblaster = 1866;
    public const uint BuffWildfireSelf = 1946;
    public const uint BuffTactician = 1951;
    public const uint BuffOverheated = 2688;
    public const uint BuffHypercharged = 3864;
    public const uint BuffExcavatorReady = 3865;
    public const uint BuffFullMetalMachinist = 3866;

    public byte JobId => 31;
    public string JobAbbreviation => "MCH";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;      // 枪管热度 0..100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0;    // 电能 0..100
        world.SetJobTimerMs("mch_robot", 0);
        world.SetJobTimerMs("mch_wf_timer", 0);
        world.SetJobInt("mch_wf_hits", 0);

        var lv = world.Stats.Level;
        world.GetCooldownGroup(5, 20_000, lv >= 94 ? 2 : 1);  // 钻头 / 毒菌冲击
        world.GetCooldownGroup(15, 30_000, lv >= 74 ? 3 : 2); // 虹吸弹 / 双将
        world.GetCooldownGroup(16, 30_000, lv >= 74 ? 3 : 2); // 弹射 / 将死
        world.GetCooldownGroup(18, 55_000, lv >= 84 ? 2 : 1); // 整备
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is SplitShot or HeatedSplitShot)
            return lv >= 54 ? HeatedSplitShot : SplitShot;

        if (rawActionId is SlugShot or HeatedSlugShot)
            return lv >= 60 ? HeatedSlugShot : SlugShot;

        if (rawActionId is CleanShot or HeatedCleanShot)
            return lv >= 64 ? HeatedCleanShot : CleanShot;

        if (rawActionId is SpreadShot or Scattergun)
            return lv >= 82 ? Scattergun : SpreadShot;

        if (rawActionId is HotShot or AirAnchor)
            return lv >= 76 ? AirAnchor : HotShot;

        if (rawActionId is HeatBlast or BlazingShot)
            return lv >= 68 ? BlazingShot : HeatBlast;

        if (rawActionId is GaussRound or DoubleCheck)
            return lv >= 92 ? DoubleCheck : GaussRound;

        if (rawActionId is Ricochet or Checkmate)
            return lv >= 92 ? Checkmate : Ricochet;

        if (rawActionId is RookAutoturret or AutomatonQueen)
            return lv >= 80 ? AutomatonQueen : RookAutoturret;

        if (rawActionId is RookOverdrive or QueenOverdrive)
            return lv >= 80 ? QueenOverdrive : RookOverdrive;

        if (rawActionId == ChainSaw && lv >= 96 && world.HasSelfStatus(BuffExcavatorReady))
            return Excavator;

        if (rawActionId == Wildfire && world.HasSelfStatus(BuffWildfireSelf))
            return Detonator;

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
            SplitShot => lv >= 1,
            SlugShot => lv >= 2,
            HotShot => lv >= 4,
            SecondWind => lv >= 8,
            Reassemble => lv >= 10,
            GaussRound => lv >= 15,
            SpreadShot => lv >= 18,
            Peloton => lv >= 20,
            HeadGraze => lv >= 24,
            CleanShot => lv >= 26,
            Hypercharge => lv >= 30,
            ArmsLength => lv >= 32,
            HeatBlast => lv >= 35,
            RookAutoturret or RookOverdrive => lv >= 40,
            Wildfire or Detonator => lv >= 45,
            Ricochet => lv >= 50,
            AutoCrossbow => lv >= 52,
            HeatedSplitShot => lv >= 54,
            Tactician => lv >= 56,
            Drill => lv >= 58,
            HeatedSlugShot => lv >= 60,
            Dismantle => lv >= 62,
            HeatedCleanShot => lv >= 64,
            BarrelStabilizer => lv >= 66,
            BlazingShot => lv >= 68,
            Flamethrower => lv >= 70,
            Bioblaster => lv >= 72,
            AirAnchor => lv >= 76,
            AutomatonQueen or QueenOverdrive => lv >= 80,
            Scattergun => lv >= 82,
            ChainSaw => lv >= 90,
            DoubleCheck or Checkmate => lv >= 92,
            Excavator => lv >= 96,
            FullMetalField => lv >= 100,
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

        var lv = world.Stats.Level;
        if (rule.IsGcd)
        {
            if (world.GcdRemainMs > world.CooldownToleranceMs)
            {
                reason = $"GCD 冷却中 (剩余 {world.GcdRemainMs}ms)";
                return false;
            }

            // 钻头 / 毒菌冲击 / 热弹 / 空气锚 / 回转飞锯 / 火焰喷射器 额外拥有独立冷却组
            if (rule.CooldownGroup != SimWorld.GcdCooldownGroup)
            {
                var ownRecastMs = ResolveOwnCooldownRecastMs(world, actionId, rule);
                var maxChg = rule.ResolveMaxCharges(lv);
                var cd = world.GetCooldownGroup(rule.CooldownGroup, ownRecastMs, maxChg);
                if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
                {
                    reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                    return false;
                }
            }
        }
        else
        {
            var recastMs = ResolveOwnCooldownRecastMs(world, actionId, rule);
            var maxChg = rule.ResolveMaxCharges(lv);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, recastMs, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        switch (actionId)
        {
            case HeatBlast:
            case BlazingShot:
            case AutoCrossbow:
                if (!world.HasSelfStatus(BuffOverheated))
                {
                    reason = "缺少过热状态";
                    return false;
                }
                break;

            case Excavator:
                if (!world.HasSelfStatus(BuffExcavatorReady))
                {
                    reason = "缺少掘地飞轮预备状态";
                    return false;
                }
                break;

            case FullMetalField:
                if (!world.HasSelfStatus(BuffFullMetalMachinist))
                {
                    reason = "缺少全金属爆发预备状态";
                    return false;
                }
                break;

            case Hypercharge:
                if (!world.HasSelfStatus(BuffHypercharged) && world.PrimaryGauge < 50)
                {
                    reason = $"枪管热度不足 50 且无超荷预备 (当前热度 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case BarrelStabilizer:
                if (!world.InCombat)
                {
                    reason = "枪管加热仅可在战斗中发动";
                    return false;
                }
                break;

            case RookAutoturret:
            case AutomatonQueen:
                if (world.SecondaryGauge < 50)
                {
                    reason = $"电能不足 50 (当前 {world.SecondaryGauge})";
                    return false;
                }
                if (world.GetJobTimerRemainMs("mch_robot") > 0)
                {
                    reason = "炮塔/自走人偶运转中";
                    return false;
                }
                break;

            case RookOverdrive:
            case QueenOverdrive:
                if (world.GetJobTimerRemainMs("mch_robot") <= 0)
                {
                    reason = "未设置炮塔或自走人偶";
                    return false;
                }
                break;

            case Detonator:
                if (!world.HasSelfStatus(BuffWildfireSelf))
                {
                    reason = "当前无激活的野火状态";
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
            ?? throw new InvalidOperationException($"未知机工士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = IsComboMatched(world, actionId, rule);
        double rawPotency = rule.ResolvePotency(lv, comboMatched);

        var guaranteedCrit = rule.GuaranteedCrit;
        var guaranteedDh = rule.GuaranteedDirectHit;
        List<DelayedPetHit>? petHits = null;

        // 战技独立冷却组扣除（钻头/毒菌冲击/空气锚/热弹/回转飞锯/火焰喷射器）
        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var ownRecastMs = ResolveOwnCooldownRecastMs(world, actionId, rule);
            var maxChg = rule.ResolveMaxCharges(lv);
            world.GetCooldownGroup(rule.CooldownGroup, ownRecastMs, maxChg)
                .ConsumeCharge(world.NowMs, ownRecastMs, maxChg);
        }

        var isWeaponSkill = rule.IsGcd && actionId != Flamethrower;
        if (isWeaponSkill)
        {
            // 过热 (2688, 5层): 每次战技消耗 1 层，单体战技威力 +20
            if (world.ConsumeSelfStatusStack(BuffOverheated) && !rule.IsAoe)
                rawPotency += 20.0;

            // 整备 (851): 必定暴击直击；全金属爆发不会消耗整备
            if (actionId != FullMetalField && world.HasSelfStatus(BuffReassemble))
            {
                world.SelfStatuses.Remove(BuffReassemble);
                guaranteedCrit = true;
                guaranteedDh = true;
            }

            // 野火 (861): 10s 内最多 6 次战技命中，每击在野火结束时通过 DelayedPetHit 引爆
            if (world.HasTargetStatus(DebuffWildfire))
            {
                var hits = world.GetJobInt("mch_wf_hits");
                if (hits < 6)
                {
                    world.SetJobInt("mch_wf_hits", hits + 1);
                    var remainMs = System.Math.Max(1, world.GetJobTimerRemainMs("mch_wf_timer"));
                    var perHitPot = lv >= 78 ? 240.0 : 100.0;
                    petHits ??= new List<DelayedPetHit>(1);
                    petHits.Add(new DelayedPetHit(remainMs, perHitPot, IsAoe: false, AoeFalloff: 1.0, Name: "野火引爆"));
                }
            }
        }

        switch (actionId)
        {
            case SplitShot:
            case HeatedSplitShot:
                if (lv >= 30)
                    world.AddPrimaryGauge(5);
                break;

            case SlugShot:
            case HeatedSlugShot:
                if (comboMatched && lv >= 30)
                    world.AddPrimaryGauge(5);
                break;

            case CleanShot:
            case HeatedCleanShot:
                if (comboMatched)
                {
                    if (lv >= 30)
                        world.AddPrimaryGauge(5);
                    if (lv >= 40)
                        AddBattery(world, 10);
                }
                break;

            case SpreadShot:
                if (lv >= 30)
                    world.AddPrimaryGauge(5);
                break;

            case Scattergun:
                world.AddPrimaryGauge(10);
                break;

            case HotShot:
                if (lv >= 40)
                    AddBattery(world, 20);
                break;

            case AirAnchor:
                AddBattery(world, 20);
                break;

            case Bioblaster:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffBioblaster, "毒菌冲击", 15_000, tickPotency: 50, snapMods);
                break;
            }

            case ChainSaw:
                AddBattery(world, 20);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffExcavatorReady, "掘地飞轮预备", 30_000, initialGraceMs: 600);
                break;

            case Excavator:
                world.SelfStatuses.Remove(BuffExcavatorReady);
                AddBattery(world, 20);
                break;

            case FullMetalField:
                world.SelfStatuses.Remove(BuffFullMetalMachinist);
                break;

            case HeatBlast:
            case BlazingShot:
            {
                // 虹吸弹/双将 (Grp15) 与 弹射/将死 (Grp16) 复唱时间缩短 15 秒
                var chargeCap = lv >= 74 ? 3 : 2;
                world.GetCooldownGroup(15, 30_000, chargeCap).ReduceCooldown(world.NowMs, 15_000);
                world.GetCooldownGroup(16, 30_000, chargeCap).ReduceCooldown(world.NowMs, 15_000);
                break;
            }

            case Flamethrower:
            {
                world.ApplySelfStatus(BuffFlamethrower, "火焰喷射器", 10_000);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(BuffFlamethrower, "火焰喷射器DoT", 9_000, tickPotency: 360, snapMods);
                break;
            }

            case Reassemble:
                world.ApplySelfStatus(BuffReassemble, "整备", 5_000, initialGraceMs: 300);
                break;

            case Hypercharge:
                if (world.HasSelfStatus(BuffHypercharged))
                    world.SelfStatuses.Remove(BuffHypercharged);
                else
                    world.AddPrimaryGauge(-50);
                world.ApplySelfStatus(BuffOverheated, "过热", 10_000, stacks: 5, initialGraceMs: 300);
                break;

            case BarrelStabilizer:
                world.ApplySelfStatus(BuffHypercharged, "超荷预备", 30_000, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffFullMetalMachinist, "全金属爆发预备", 30_000, initialGraceMs: 600);
                break;

            case Wildfire:
            {
                world.SetJobInt("mch_wf_hits", 0);
                world.SetJobTimerMs("mch_wf_timer", 10_000);
                world.ApplySelfStatus(BuffWildfireSelf, "野火", 10_000);
                world.TargetStatuses[DebuffWildfire] = new ActiveStatus
                {
                    StatusId = DebuffWildfire,
                    Name = "野火",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 10_000,
                    IsTargetDebuff = true,
                };
                break;
            }

            case Detonator:
                world.SelfStatuses.Remove(BuffWildfireSelf);
                world.TargetStatuses.Remove(DebuffWildfire);
                world.SetJobTimerMs("mch_wf_timer", 0);
                break;

            case RookAutoturret:
            {
                var spent = System.Math.Clamp(world.SecondaryGauge, 50, 100);
                world.SecondaryGauge = 0;
                world.SetJobTimerMs("mch_robot", 9_000);
                var scale = spent / 100.0;
                petHits ??= new List<DelayedPetHit>(6);
                petHits.Add(new DelayedPetHit(3_000, 70.0 * scale, Name: "炮塔·齐射"));
                petHits.Add(new DelayedPetHit(4_500, 70.0 * scale, Name: "炮塔·齐射"));
                petHits.Add(new DelayedPetHit(6_000, 70.0 * scale, Name: "炮塔·齐射"));
                petHits.Add(new DelayedPetHit(7_500, 70.0 * scale, Name: "炮塔·齐射"));
                petHits.Add(new DelayedPetHit(9_000, 70.0 * scale, Name: "炮塔·齐射"));
                petHits.Add(new DelayedPetHit(10_500, 320.0 * scale, Name: "炮塔·超负荷车式炮塔"));
                break;
            }

            case AutomatonQueen:
            {
                var spent = System.Math.Clamp(world.SecondaryGauge, 50, 100);
                world.SecondaryGauge = 0;
                world.SetJobTimerMs("mch_robot", 12_000);
                var scale = spent / 100.0;
                // sqpack 7.x 后式自走人偶：滚轮冲 240~480 + 铁臂拳 120~240 x5 + 打桩枪 340~680 + 王室对撞机 390~780 (Lv86+)
                petHits ??= new List<DelayedPetHit>(8);
                petHits.Add(new DelayedPetHit(5_000, 480.0 * scale, Name: "人偶·滚轮冲"));
                petHits.Add(new DelayedPetHit(6_500, 240.0 * scale, Name: "人偶·铁臂拳"));
                petHits.Add(new DelayedPetHit(8_000, 240.0 * scale, Name: "人偶·铁臂拳"));
                petHits.Add(new DelayedPetHit(9_500, 240.0 * scale, Name: "人偶·铁臂拳"));
                petHits.Add(new DelayedPetHit(11_000, 240.0 * scale, Name: "人偶·铁臂拳"));
                petHits.Add(new DelayedPetHit(12_500, 240.0 * scale, Name: "人偶·铁臂拳"));
                petHits.Add(new DelayedPetHit(14_500, 680.0 * scale, Name: "人偶·打桩枪"));
                if (lv >= 86)
                    petHits.Add(new DelayedPetHit(16_500, 780.0 * scale, Name: "人偶·王室对撞机"));
                break;
            }

            case RookOverdrive:
            case QueenOverdrive:
                world.SetJobTimerMs("mch_robot", 0);
                break;

            case Tactician:
                world.ApplySelfStatus(BuffTactician, "策动", 15_000);
                break;

            case Dismantle:
                world.TargetStatuses[DebuffDismantle] = new ActiveStatus
                {
                    StatusId = DebuffDismantle,
                    Name = "武装解除",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 10_000,
                    IsTargetDebuff = true,
                };
                break;
        }

        world.UpdateComboState(rule, comboMatched);

        var recastMs = actionId is HeatBlast or BlazingShot or AutoCrossbow
            ? 1_500
            : (rule.IsGcd ? world.BaseGcdMs : ResolveOwnCooldownRecastMs(world, actionId, rule));
        var maxCharges = rule.ResolveMaxCharges(lv);

        return new ActionResolution(
            EffectiveActionId: actionId,
            Name: rule.Name,
            IsGcd: rule.IsGcd,
            IsAoe: rule.IsAoe,
            AoeFalloff: rule.AoeFalloffMultiplier,
            RawPotency: rawPotency,
            GuaranteedCrit: guaranteedCrit,
            GuaranteedDirectHit: guaranteedDh,
            AnimationLockMs: rule.AnimationLockMs > 0 ? rule.AnimationLockMs : world.Rules.DefaultAnimationLockMs,
            ApplicationDelayMs: rule.ApplicationDelayMs,
            CastMs: rule.CastMs,
            CooldownGroup: rule.CooldownGroup,
            RecastMs: recastMs,
            MaxCharges: maxCharges,
            DelayedStatuses: null,
            DelayedPetHits: petHits);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // MCH 野火与后式自走人偶打击已在 Snapshot 入队。
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(10);
        var aoe = world.CurrentTargetCount >= 3;

        if (isGcdWindow)
        {
            if (world.HasSelfStatus(BuffOverheated))
            {
                var ohSkill = aoe ? AutoCrossbow : BlazingShot;
                if (CanExecute(world, ohSkill, out _)) list.Add(ohSkill);
            }

            if (CanExecute(world, FullMetalField, out _)) list.Add(FullMetalField);
            if (CanExecute(world, Excavator, out _)) list.Add(Excavator);

            var drillOrBio = aoe ? Bioblaster : Drill;
            if (CanExecute(world, drillOrBio, out _)) list.Add(drillOrBio);
            if (CanExecute(world, AirAnchor, out _)) list.Add(AirAnchor);
            if (CanExecute(world, ChainSaw, out _)) list.Add(ChainSaw);

            if (aoe)
            {
                if (CanExecute(world, Scattergun, out _)) list.Add(Scattergun);
            }
            else
            {
                if ((world.LastComboActionId is SlugShot or HeatedSlugShot) && world.NowMs < world.ComboExpiresAtMs)
                    list.Add(HeatedCleanShot);
                else if ((world.LastComboActionId is SplitShot or HeatedSplitShot) && world.NowMs < world.ComboExpiresAtMs)
                    list.Add(HeatedSlugShot);
                else
                    list.Add(HeatedSplitShot);
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, BarrelStabilizer, out _)) list.Add(BarrelStabilizer);
            if (!world.HasSelfStatus(BuffWildfireSelf) && CanExecute(world, Wildfire, out _)) list.Add(Wildfire);
            if (!world.HasSelfStatus(BuffOverheated) && CanExecute(world, Hypercharge, out _)) list.Add(Hypercharge);
            if (CanExecute(world, AutomatonQueen, out _)) list.Add(AutomatonQueen);
            if (!world.HasSelfStatus(BuffReassemble) && CanExecute(world, Reassemble, out _)) list.Add(Reassemble);
            if (CanExecute(world, DoubleCheck, out _)) list.Add(DoubleCheck);
            if (CanExecute(world, Checkmate, out _)) list.Add(Checkmate);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 8.0;     // 50 热度 ≈ 超荷爆发增益
        val += world.SecondaryGauge * 31.4;        // 100 电能 ≈ 自走人偶 3140 威
        if (world.HasSelfStatus(BuffHypercharged)) val += 400.0;
        if (world.HasSelfStatus(BuffFullMetalMachinist)) val += 900.0;
        if (world.HasSelfStatus(BuffExcavatorReady)) val += 660.0;
        if (world.HasSelfStatus(BuffReassemble)) val += 350.0;
        val += world.GetSelfStatusStacks(BuffOverheated) * 140.0;
        return val;
    }

    private static bool IsComboMatched(SimWorld world, uint actionId, JobActionRule rule)
    {
        if (rule.ComboFromId == 0 || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
            return false;

        return actionId switch
        {
            SlugShot or HeatedSlugShot => world.LastComboActionId is SplitShot or HeatedSplitShot,
            CleanShot or HeatedCleanShot => world.LastComboActionId is SlugShot or HeatedSlugShot,
            _ => world.LastComboActionId == rule.ComboFromId,
        };
    }

    private static int ResolveOwnCooldownRecastMs(SimWorld world, uint actionId, JobActionRule rule)
    {
        if (actionId == Tactician)
            return world.Stats.Level >= 88 ? 90_000 : 120_000;

        // 钻头 / 毒菌冲击 / 热弹 / 空气锚 / 回转飞锯 受技速缩放
        if (actionId is Drill or Bioblaster or HotShot or AirAnchor or ChainSaw)
            return FfxivDamageMath.ComputeGcdMs(rule.BaseRecastMs, world.Stats.SkillSpeed, world.Stats.Level, world.GetTotalHastePercent(), world.Snapshot);

        return rule.BaseRecastMs;
    }

    private static void AddBattery(SimWorld world, int delta)
    {
        if (delta == 0)
            return;

        if (delta > 0)
        {
            var next = world.SecondaryGauge + delta;
            if (next > 100)
            {
                world.GaugeOvercapTotal += next - 100;
                world.SecondaryGauge = 100;
            }
            else
            {
                world.SecondaryGauge = next;
            }
        }
        else
        {
            world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge + delta);
        }
    }
}
