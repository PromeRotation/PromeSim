using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 舞者 (DNC, JobId=38) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/dnc.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class DncJobModule : IJobModule
{
    public const uint Cascade = 15989;
    public const uint Fountain = 15990;
    public const uint ReverseCascade = 15991;
    public const uint Fountainfall = 15992;
    public const uint Windmill = 15993;
    public const uint Bladeshower = 15994;
    public const uint RisingWindmill = 15995;
    public const uint Bloodshower = 15996;
    public const uint StandardStep = 15997;
    public const uint TechnicalStep = 15998;
    public const uint Emboite = 15999;
    public const uint Entrechat = 16000;
    public const uint Jete = 16001;
    public const uint Pirouette = 16002;
    public const uint StandardFinish = 16003;
    public const uint TechnicalFinish = 16004;
    public const uint SaberDance = 16005;
    public const uint ClosedPosition = 16006;
    public const uint FanDance = 16007;
    public const uint FanDanceII = 16008;
    public const uint FanDanceIII = 16009;
    public const uint EnAvant = 16010;
    public const uint Devilment = 16011;
    public const uint ShieldSamba = 16012;
    public const uint Flourish = 16013;
    public const uint Improvisation = 16014;
    public const uint CuringWaltz = 16015;
    public const uint SingleStandardFinish = 16191;
    public const uint DoubleStandardFinish = 16192;
    public const uint SingleTechnicalFinish = 16193;
    public const uint DoubleTechnicalFinish = 16194;
    public const uint TripleTechnicalFinish = 16195;
    public const uint QuadrupleTechnicalFinish = 16196;
    public const uint Ending = 18073;
    public const uint ImprovisedFinish = 25789;
    public const uint Tillana = 25790;
    public const uint FanDanceIV = 25791;
    public const uint StarfallDance = 25792;
    public const uint LastDance = 36983;
    public const uint FinishingMove = 36984;
    public const uint DanceOfTheDawn = 36985;

    public const uint SecondWind = 7541;
    public const uint ArmsLength = 7548;
    public const uint HeadGraze = 7551;
    public const uint Peloton = 7557;

    public const uint BuffStandardStep = 1818;
    public const uint BuffTechnicalStep = 1819;
    public const uint BuffThreefoldFanDance = 1820;
    public const uint BuffStandardFinish = 1821;
    public const uint BuffTechnicalFinish = 1822;
    public const uint BuffClosedPosition = 1823;
    public const uint BuffDevilment = 1825;
    public const uint BuffShieldSamba = 1826;
    public const uint BuffImprovisation = 1827;
    public const uint BuffEsprit = 1847;
    public const uint BuffTechnicalEsprit = 1848;
    public const uint BuffSilkenSymmetry = 2693;
    public const uint BuffSilkenFlow = 2694;
    public const uint BuffFlourishingFinish = 2698;
    public const uint BuffFourfoldFanDance = 2699;
    public const uint BuffFlourishingStarfall = 2700;
    public const uint BuffFlourishingSymmetry = 3017;
    public const uint BuffFlourishingFlow = 3018;
    public const uint BuffLastDanceReady = 3867;
    public const uint BuffFinishingMoveReady = 3868;
    public const uint BuffDanceOfTheDawnReady = 3869;

    public byte JobId => 38;
    public string JobAbbreviation => "DNC";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;      // 伶俐 0..100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0;    // 幻扇 0..4
        ClearDanceState(world);
        world.SetJobInt("dnc_sym_p", 0);
        world.SetJobInt("dnc_flow_p", 0);
        world.SetJobInt("dnc_feather_p", 0);
        world.SetJobInt("dnc_fd3_p", 0);
        world.SetJobInt("dnc_esprit_tick", 0);

        var lv = world.Stats.Level;
        world.GetCooldownGroup(7, 30_000, 1);                             // 标准舞步 / 结束动作
        world.GetCooldownGroup(20, 120_000, 1);                           // 技巧舞步
        world.GetCooldownGroup(15, 30_000, lv >= 78 ? 3 : lv >= 68 ? 2 : 1); // 前冲步
        if (lv >= 60)
            world.ApplySelfStatus(BuffClosedPosition, "闭式舞姿", 3_600_000); // 开怪前已指定舞伴
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        SyncDanceExpiry(world);
        var lv = world.Stats.Level;
        var dancing = world.GetJobInt("dnc_dancing") != 0;

        if (dancing)
        {
            if (rawActionId is Cascade or Windmill)
                return Emboite;
            if (rawActionId is Fountain or Bladeshower)
                return Entrechat;
            if (rawActionId is ReverseCascade or RisingWindmill)
                return Jete;
            if (rawActionId is Fountainfall or Bloodshower)
                return Pirouette;

            if (rawActionId == StandardStep && world.HasSelfStatus(BuffStandardStep))
            {
                return world.GetJobInt("dnc_done") switch
                {
                    >= 2 => DoubleStandardFinish,
                    1 => SingleStandardFinish,
                    _ => StandardFinish,
                };
            }

            if (rawActionId == TechnicalStep && world.HasSelfStatus(BuffTechnicalStep))
            {
                return world.GetJobInt("dnc_done") switch
                {
                    >= 4 => QuadrupleTechnicalFinish,
                    3 => TripleTechnicalFinish,
                    2 => DoubleTechnicalFinish,
                    1 => SingleTechnicalFinish,
                    _ => TechnicalFinish,
                };
            }
        }
        else
        {
            if (rawActionId == StandardStep && lv >= 96 && world.HasSelfStatus(BuffFinishingMoveReady))
                return FinishingMove;

            if (rawActionId == TechnicalStep && lv >= 82 && world.HasSelfStatus(BuffFlourishingFinish))
                return Tillana;

            if (rawActionId == SaberDance && lv >= 100 && world.HasSelfStatus(BuffDanceOfTheDawnReady))
                return DanceOfTheDawn;
        }

        if (rawActionId == ClosedPosition && world.HasSelfStatus(BuffClosedPosition))
            return Ending;

        if (rawActionId == Improvisation && world.HasSelfStatus(BuffImprovisation))
            return ImprovisedFinish;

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
            Cascade => lv >= 1,
            Fountain => lv >= 2,
            SecondWind => lv >= 8,
            Windmill or StandardStep or Emboite or Entrechat or Jete or Pirouette
                or StandardFinish or SingleStandardFinish or DoubleStandardFinish => lv >= 15,
            ReverseCascade or Peloton => lv >= 20,
            HeadGraze => lv >= 24,
            Bladeshower => lv >= 25,
            FanDance => lv >= 30,
            ArmsLength => lv >= 32,
            RisingWindmill => lv >= 35,
            Fountainfall => lv >= 40,
            Bloodshower => lv >= 45,
            FanDanceII or EnAvant => lv >= 50,
            CuringWaltz => lv >= 52,
            ShieldSamba => lv >= 56,
            ClosedPosition or Ending => lv >= 60,
            Devilment => lv >= 62,
            FanDanceIII => lv >= 66,
            TechnicalStep or TechnicalFinish or SingleTechnicalFinish or DoubleTechnicalFinish
                or TripleTechnicalFinish or QuadrupleTechnicalFinish => lv >= 70,
            Flourish => lv >= 72,
            SaberDance => lv >= 76,
            Improvisation or ImprovisedFinish => lv >= 80,
            Tillana => lv >= 82,
            FanDanceIV => lv >= 86,
            StarfallDance => lv >= 90,
            LastDance => lv >= 92,
            FinishingMove => lv >= 96,
            DanceOfTheDawn => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecute(SimWorld world, uint rawActionId, out string reason)
    {
        SyncDanceExpiry(world);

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

        var dancing = world.GetJobInt("dnc_dancing") != 0;
        if (dancing && !IsAllowedWhileDancing(actionId))
        {
            reason = $"跳舞模式中无法发动 {rule.Name}";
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
            case Emboite:
            case Entrechat:
            case Jete:
            case Pirouette:
                if (!dancing)
                {
                    reason = "未处于跳舞模式";
                    return false;
                }
                break;

            case StandardFinish:
            case SingleStandardFinish:
            case DoubleStandardFinish:
                if (!world.HasSelfStatus(BuffStandardStep))
                {
                    reason = "未处于标准舞步状态";
                    return false;
                }
                break;

            case TechnicalFinish:
            case SingleTechnicalFinish:
            case DoubleTechnicalFinish:
            case TripleTechnicalFinish:
            case QuadrupleTechnicalFinish:
                if (!world.HasSelfStatus(BuffTechnicalStep))
                {
                    reason = "未处于技巧舞步状态";
                    return false;
                }
                break;

            case ReverseCascade:
            case RisingWindmill:
                if (!world.HasSelfStatus(BuffSilkenSymmetry) && !world.HasSelfStatus(BuffFlourishingSymmetry))
                {
                    reason = "缺少对称投掷状态";
                    return false;
                }
                break;

            case Fountainfall:
            case Bloodshower:
                if (!world.HasSelfStatus(BuffSilkenFlow) && !world.HasSelfStatus(BuffFlourishingFlow))
                {
                    reason = "缺少非对称投掷状态";
                    return false;
                }
                break;

            case SaberDance:
                if (world.PrimaryGauge < 50)
                {
                    reason = $"伶俐不足 50 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case DanceOfTheDawn:
                if (world.PrimaryGauge < 50 || !world.HasSelfStatus(BuffDanceOfTheDawnReady))
                {
                    reason = $"拂晓舞需要 50 伶俐且处于预备状态 (当前伶俐 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case Tillana:
                if (!world.HasSelfStatus(BuffFlourishingFinish))
                {
                    reason = "缺少提拉纳预备状态";
                    return false;
                }
                break;

            case StarfallDance:
                if (!world.HasSelfStatus(BuffFlourishingStarfall))
                {
                    reason = "缺少流星舞预备状态";
                    return false;
                }
                break;

            case LastDance:
                if (!world.HasSelfStatus(BuffLastDanceReady))
                {
                    reason = "缺少落幕舞预备状态";
                    return false;
                }
                break;

            case FinishingMove:
                if (!world.HasSelfStatus(BuffFinishingMoveReady))
                {
                    reason = "缺少结束动作预备状态";
                    return false;
                }
                break;

            case FanDance:
            case FanDanceII:
                if (world.SecondaryGauge < 1)
                {
                    reason = "缺少幻扇";
                    return false;
                }
                break;

            case FanDanceIII:
                if (!world.HasSelfStatus(BuffThreefoldFanDance))
                {
                    reason = "缺少扇舞·急预备状态";
                    return false;
                }
                break;

            case FanDanceIV:
                if (!world.HasSelfStatus(BuffFourfoldFanDance))
                {
                    reason = "缺少扇舞·终状态";
                    return false;
                }
                break;

            case Flourish:
                if (!world.InCombat)
                {
                    reason = "百花争艳仅可在战斗中发动";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        SyncDanceExpiry(world);

        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知舞者技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        double rawPotency = rule.ResolvePotency(lv, comboMatched);

        // 标准舞步 / 结束动作 (Grp7, 30s) 与 技巧舞步 (Grp20, 120s) 扣除独立冷却组
        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var ownRecastMs = ResolveOwnCooldownRecastMs(world, actionId, rule);
            var maxChg = rule.ResolveMaxCharges(lv);
            world.GetCooldownGroup(rule.CooldownGroup, ownRecastMs, maxChg)
                .ConsumeCharge(world.NowMs, ownRecastMs, maxChg);
        }

        var hasEspritBuff = lv >= 76 && (world.HasSelfStatus(BuffEsprit) || world.HasSelfStatus(BuffTechnicalEsprit));

        switch (actionId)
        {
            case Cascade:
                if (hasEspritBuff)
                    world.AddPrimaryGauge(5);
                if (lv >= 20 && ToggleDeterministicHalf(world, "dnc_sym_p"))
                    world.ApplySelfStatus(BuffSilkenSymmetry, "对称投掷", 30_000, initialGraceMs: 600);
                break;

            case Fountain:
                if (hasEspritBuff)
                    world.AddPrimaryGauge(5);
                if (comboMatched && lv >= 40 && ToggleDeterministicHalf(world, "dnc_flow_p"))
                    world.ApplySelfStatus(BuffSilkenFlow, "非对称投掷", 30_000, initialGraceMs: 600);
                break;

            case Windmill:
                if (hasEspritBuff)
                    world.AddPrimaryGauge(5);
                if (lv >= 35 && ToggleDeterministicHalf(world, "dnc_sym_p"))
                    world.ApplySelfStatus(BuffSilkenSymmetry, "对称投掷", 30_000, initialGraceMs: 600);
                break;

            case Bladeshower:
                if (hasEspritBuff)
                    world.AddPrimaryGauge(5);
                if (comboMatched && lv >= 45 && ToggleDeterministicHalf(world, "dnc_flow_p"))
                    world.ApplySelfStatus(BuffSilkenFlow, "非对称投掷", 30_000, initialGraceMs: 600);
                break;

            case ReverseCascade:
            case RisingWindmill:
                if (world.HasSelfStatus(BuffSilkenSymmetry))
                    world.SelfStatuses.Remove(BuffSilkenSymmetry);
                else
                    world.SelfStatuses.Remove(BuffFlourishingSymmetry);
                if (hasEspritBuff)
                    world.AddPrimaryGauge(lv >= 84 ? 10 : 5);
                if (lv >= 30 && ToggleDeterministicHalf(world, "dnc_feather_p"))
                    AddFeather(world, 1);
                break;

            case Fountainfall:
            case Bloodshower:
                if (world.HasSelfStatus(BuffSilkenFlow))
                    world.SelfStatuses.Remove(BuffSilkenFlow);
                else
                    world.SelfStatuses.Remove(BuffFlourishingFlow);
                if (hasEspritBuff)
                    world.AddPrimaryGauge(lv >= 84 ? 10 : 5);
                if (lv >= 30 && ToggleDeterministicHalf(world, "dnc_feather_p"))
                    AddFeather(world, 1);
                break;

            case StandardStep:
                world.ApplySelfStatus(BuffStandardStep, "标准舞步", 15_000);
                world.SetJobInt("dnc_dancing", 1);
                world.SetJobInt("dnc_done", 0);
                world.SetJobInt("dnc_step0", 1);
                world.SetJobInt("dnc_step1", 2);
                world.SetJobInt("dnc_step2", 0);
                world.SetJobInt("dnc_step3", 0);
                world.SetJobInt("dnc_next", 1);
                break;

            case TechnicalStep:
                world.ApplySelfStatus(BuffTechnicalStep, "技巧舞步", 15_000);
                world.SetJobInt("dnc_dancing", 1);
                world.SetJobInt("dnc_done", 0);
                world.SetJobInt("dnc_step0", 1);
                world.SetJobInt("dnc_step1", 2);
                world.SetJobInt("dnc_step2", 3);
                world.SetJobInt("dnc_step3", 4);
                world.SetJobInt("dnc_next", 1);
                break;

            case Emboite:
                AdvanceDanceStep(world, 1);
                break;

            case Entrechat:
                AdvanceDanceStep(world, 2);
                break;

            case Jete:
                AdvanceDanceStep(world, 3);
                break;

            case Pirouette:
                AdvanceDanceStep(world, 4);
                break;

            case StandardFinish:
            case SingleStandardFinish:
            case DoubleStandardFinish:
            {
                var steps = actionId == DoubleStandardFinish ? 2 : actionId == SingleStandardFinish ? 1 : 0;
                world.SelfStatuses.Remove(BuffStandardStep);
                ClearDanceState(world);
                if (steps >= 1)
                {
                    var mult = steps >= 2 ? 1.05 : 1.02;
                    world.ApplySelfStatus(BuffStandardFinish, "标准舞步结束", 60_000, damageMultiplier: mult, isRaidBuff: false, initialGraceMs: 600);
                    if (lv >= 76)
                        world.ApplySelfStatus(BuffEsprit, "伶俐", 60_000, initialGraceMs: 600);
                }
                if (lv >= 92)
                    world.ApplySelfStatus(BuffLastDanceReady, "落幕舞预备", 30_000, initialGraceMs: 600);
                break;
            }

            case FinishingMove:
                world.SelfStatuses.Remove(BuffFinishingMoveReady);
                world.ApplySelfStatus(BuffStandardFinish, "标准舞步结束", 60_000, damageMultiplier: 1.05, isRaidBuff: false, initialGraceMs: 600);
                if (lv >= 76)
                    world.ApplySelfStatus(BuffEsprit, "伶俐", 60_000, initialGraceMs: 600);
                if (lv >= 92)
                    world.ApplySelfStatus(BuffLastDanceReady, "落幕舞预备", 30_000, initialGraceMs: 600);
                break;

            case TechnicalFinish:
            case SingleTechnicalFinish:
            case DoubleTechnicalFinish:
            case TripleTechnicalFinish:
            case QuadrupleTechnicalFinish:
            {
                var steps = actionId switch
                {
                    QuadrupleTechnicalFinish => 4,
                    TripleTechnicalFinish => 3,
                    DoubleTechnicalFinish => 2,
                    SingleTechnicalFinish => 1,
                    _ => 0,
                };
                world.SelfStatuses.Remove(BuffTechnicalStep);
                ClearDanceState(world);
                if (steps >= 1)
                {
                    var bonus = steps switch
                    {
                        4 => 0.05,
                        3 => 0.03,
                        2 => 0.02,
                        _ => 0.01,
                    };
                    world.ApplySelfStatus(BuffTechnicalFinish, "技巧舞步结束", 20_000, damageMultiplier: 1.0 + bonus, isRaidBuff: true, initialGraceMs: 600);
                    if (lv >= 76)
                        world.ApplySelfStatus(BuffTechnicalEsprit, "伶俐", 20_000, initialGraceMs: 600);
                }
                if (lv >= 82)
                    world.ApplySelfStatus(BuffFlourishingFinish, "提拉纳预备", 30_000, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffDanceOfTheDawnReady, "拂晓舞预备", 30_000, initialGraceMs: 600);
                break;
            }

            case Tillana:
                world.SelfStatuses.Remove(BuffFlourishingFinish);
                world.AddPrimaryGauge(50);
                break;

            case SaberDance:
                world.AddPrimaryGauge(-50);
                break;

            case DanceOfTheDawn:
                world.SelfStatuses.Remove(BuffDanceOfTheDawnReady);
                world.AddPrimaryGauge(-50);
                break;

            case StarfallDance:
                world.SelfStatuses.Remove(BuffFlourishingStarfall);
                break;

            case LastDance:
                world.SelfStatuses.Remove(BuffLastDanceReady);
                break;

            case FanDance:
            case FanDanceII:
                world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 1);
                if (lv >= 66 && ToggleDeterministicHalf(world, "dnc_fd3_p"))
                    world.ApplySelfStatus(BuffThreefoldFanDance, "扇舞·急预备", 30_000, initialGraceMs: 600);
                break;

            case FanDanceIII:
                world.SelfStatuses.Remove(BuffThreefoldFanDance);
                break;

            case FanDanceIV:
                world.SelfStatuses.Remove(BuffFourfoldFanDance);
                break;

            case Devilment:
                world.ApplySelfStatus(
                    BuffDevilment,
                    "进攻之探戈",
                    20_000,
                    critRateBonus: 0.20,
                    directHitRateBonus: 0.20,
                    isRaidBuff: true);
                if (lv >= 90)
                    world.ApplySelfStatus(BuffFlourishingStarfall, "流星舞预备", 20_000);
                break;

            case Flourish:
                world.ApplySelfStatus(BuffFlourishingSymmetry, "对称投掷·百花争艳", 30_000, initialGraceMs: 600);
                world.ApplySelfStatus(BuffFlourishingFlow, "非对称投掷·百花争艳", 30_000, initialGraceMs: 600);
                world.ApplySelfStatus(BuffThreefoldFanDance, "扇舞·急预备", 30_000, initialGraceMs: 600);
                if (lv >= 86)
                    world.ApplySelfStatus(BuffFourfoldFanDance, "扇舞·终", 30_000, initialGraceMs: 600);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffFinishingMoveReady, "结束动作预备", 30_000, initialGraceMs: 600);
                break;

            case ClosedPosition:
                world.ApplySelfStatus(BuffClosedPosition, "闭式舞姿", 3_600_000);
                break;

            case Ending:
                world.SelfStatuses.Remove(BuffClosedPosition);
                break;

            case ShieldSamba:
                world.ApplySelfStatus(BuffShieldSamba, "防守之桑巴", 15_000);
                break;

            case Improvisation:
                world.ApplySelfStatus(BuffImprovisation, "即兴表演", 15_000);
                break;

            case ImprovisedFinish:
                world.SelfStatuses.Remove(BuffImprovisation);
                break;
        }

        world.UpdateComboState(rule, comboMatched);

        var recastMs = actionId switch
        {
            Emboite or Entrechat or Jete or Pirouette => 1_000,
            StandardStep or TechnicalStep
                or StandardFinish or SingleStandardFinish or DoubleStandardFinish
                or TechnicalFinish or SingleTechnicalFinish or DoubleTechnicalFinish
                or TripleTechnicalFinish or QuadrupleTechnicalFinish => 1_500,
            _ => rule.IsGcd ? world.BaseGcdMs : ResolveOwnCooldownRecastMs(world, actionId, rule),
        };
        var maxCharges = rule.ResolveMaxCharges(lv);

        return new ActionResolution(
            EffectiveActionId: actionId,
            Name: rule.Name,
            IsGcd: rule.IsGcd,
            IsAoe: rule.IsAoe,
            AoeFalloff: rule.AoeFalloffMultiplier,
            RawPotency: rawPotency,
            GuaranteedCrit: rule.GuaranteedCrit,
            GuaranteedDirectHit: rule.GuaranteedDirectHit,
            AnimationLockMs: rule.AnimationLockMs > 0 ? rule.AnimationLockMs : world.Rules.DefaultAnimationLockMs,
            ApplicationDelayMs: rule.ApplicationDelayMs,
            CastMs: rule.CastMs,
            CooldownGroup: rule.CooldownGroup,
            RecastMs: recastMs,
            MaxCharges: maxCharges);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // DNC 舞步、伶俐与幻扇触发均已在 Snapshot 结算。
    }

    public void OnServerTick(SimWorld world)
    {
        SyncDanceExpiry(world);
        if (world.Stats.Level < 76)
            return;

        // 确定性舞伴/小队伶俐产出：标准舞伴每 6s +5 伶俐，技巧舞步期间每 3s +10 伶俐
        if (world.HasSelfStatus(BuffEsprit))
        {
            var tick = world.GetJobInt("dnc_esprit_tick") + 1;
            if (tick >= 2)
            {
                world.SetJobInt("dnc_esprit_tick", 0);
                world.AddPrimaryGauge(5);
            }
            else
            {
                world.SetJobInt("dnc_esprit_tick", tick);
            }
        }

        if (world.HasSelfStatus(BuffTechnicalEsprit))
        {
            world.AddPrimaryGauge(10);
        }
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        SyncDanceExpiry(world);
        var list = new List<uint>(12);
        var dancing = world.GetJobInt("dnc_dancing") != 0;

        if (dancing)
        {
            if (isGcdWindow)
            {
                var next = world.GetJobInt("dnc_next");
                if (next is >= 1 and <= 4)
                {
                    uint stepAction = next switch
                    {
                        1 => Emboite,
                        2 => Entrechat,
                        3 => Jete,
                        _ => Pirouette,
                    };
                    if (CanExecute(world, stepAction, out _)) list.Add(stepAction);
                }
                else
                {
                    if (world.HasSelfStatus(BuffTechnicalStep) && CanExecute(world, TechnicalStep, out _))
                        list.Add(TechnicalStep);
                    else if (world.HasSelfStatus(BuffStandardStep) && CanExecute(world, StandardStep, out _))
                        list.Add(StandardStep);
                }
            }
            return list;
        }

        var aoe = world.CurrentTargetCount >= 3;
        if (isGcdWindow)
        {
            if (CanExecute(world, DanceOfTheDawn, out _)) list.Add(DanceOfTheDawn);
            if (CanExecute(world, FinishingMove, out _)) list.Add(FinishingMove);
            if (CanExecute(world, TechnicalStep, out _)) list.Add(TechnicalStep);
            if (CanExecute(world, StandardStep, out _)) list.Add(StandardStep);
            if (CanExecute(world, Tillana, out _)) list.Add(Tillana);
            if (CanExecute(world, StarfallDance, out _)) list.Add(StarfallDance);
            if (CanExecute(world, LastDance, out _)) list.Add(LastDance);
            if (CanExecute(world, SaberDance, out _)) list.Add(SaberDance);

            var flowSkill = aoe ? Bloodshower : Fountainfall;
            var symSkill = aoe ? RisingWindmill : ReverseCascade;
            if (CanExecute(world, flowSkill, out _)) list.Add(flowSkill);
            if (CanExecute(world, symSkill, out _)) list.Add(symSkill);

            if (aoe)
            {
                if (world.LastComboActionId == Windmill && world.NowMs < world.ComboExpiresAtMs)
                    list.Add(Bladeshower);
                else
                    list.Add(Windmill);
            }
            else
            {
                if (world.LastComboActionId == Cascade && world.NowMs < world.ComboExpiresAtMs)
                    list.Add(Fountain);
                else
                    list.Add(Cascade);
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, Devilment, out _)) list.Add(Devilment);
            if (CanExecute(world, Flourish, out _)) list.Add(Flourish);
            if (CanExecute(world, FanDanceIV, out _)) list.Add(FanDanceIV);
            if (CanExecute(world, FanDanceIII, out _)) list.Add(FanDanceIII);

            var fdSkill = aoe ? FanDanceII : FanDance;
            if (CanExecute(world, fdSkill, out _)) list.Add(fdSkill);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 10.8;  // 50 伶俐 ≈ 剑舞 540 威
        val += world.SecondaryGauge * 290.0;     // 1 幻扇 ≈ 扇舞序 180 + 50% 扇舞急 110
        if (world.HasSelfStatus(BuffDanceOfTheDawnReady)) val += 500.0;
        if (world.HasSelfStatus(BuffFlourishingFinish)) val += 600.0;
        if (world.HasSelfStatus(BuffFlourishingStarfall)) val += 650.0;
        if (world.HasSelfStatus(BuffLastDanceReady)) val += 320.0;
        if (world.HasSelfStatus(BuffFinishingMoveReady)) val += 600.0;
        if (world.HasSelfStatus(BuffFourfoldFanDance)) val += 460.0;
        if (world.HasSelfStatus(BuffThreefoldFanDance)) val += 220.0;
        if (world.HasSelfStatus(BuffSilkenFlow) || world.HasSelfStatus(BuffFlourishingFlow)) val += 140.0;
        if (world.HasSelfStatus(BuffSilkenSymmetry) || world.HasSelfStatus(BuffFlourishingSymmetry)) val += 100.0;
        return val;
    }

    private static bool IsAllowedWhileDancing(uint actionId) => actionId is
        Emboite or Entrechat or Jete or Pirouette
        or StandardFinish or SingleStandardFinish or DoubleStandardFinish
        or TechnicalFinish or SingleTechnicalFinish or DoubleTechnicalFinish
        or TripleTechnicalFinish or QuadrupleTechnicalFinish
        or EnAvant or CuringWaltz or ShieldSamba
        or SecondWind or ArmsLength or HeadGraze or Peloton;

    private static int ResolveOwnCooldownRecastMs(SimWorld world, uint actionId, JobActionRule rule)
    {
        if (actionId == ShieldSamba)
            return world.Stats.Level >= 88 ? 90_000 : 120_000;
        return rule.BaseRecastMs;
    }

    private static void ClearDanceState(SimWorld world)
    {
        world.SetJobInt("dnc_dancing", 0);
        world.SetJobInt("dnc_done", 0);
        world.SetJobInt("dnc_next", 0);
        world.SetJobInt("dnc_step0", 0);
        world.SetJobInt("dnc_step1", 0);
        world.SetJobInt("dnc_step2", 0);
        world.SetJobInt("dnc_step3", 0);
    }

    private static void SyncDanceExpiry(SimWorld world)
    {
        if (world.GetJobInt("dnc_dancing") != 0
            && !world.HasSelfStatus(BuffStandardStep)
            && !world.HasSelfStatus(BuffTechnicalStep))
        {
            ClearDanceState(world);
        }
    }

    private static void AdvanceDanceStep(SimWorld world, int stepValue)
    {
        var expected = world.GetJobInt("dnc_next");
        if (expected == 0 || stepValue != expected)
            return;

        var done = world.GetJobInt("dnc_done") + 1;
        world.SetJobInt("dnc_done", done);
        var total = world.HasSelfStatus(BuffTechnicalStep) ? 4 : 2;
        if (done >= total)
        {
            world.SetJobInt("dnc_next", 0);
        }
        else
        {
            var nextStep = done switch
            {
                1 => world.GetJobInt("dnc_step1"),
                2 => world.GetJobInt("dnc_step2"),
                3 => world.GetJobInt("dnc_step3"),
                _ => 0,
            };
            world.SetJobInt("dnc_next", nextStep);
        }
    }

    private static bool ToggleDeterministicHalf(SimWorld world, string key)
    {
        var cur = world.GetJobInt(key);
        if (cur == 0)
        {
            world.SetJobInt(key, 1);
            return false;
        }
        world.SetJobInt(key, 0);
        return true;
    }

    private static void AddFeather(SimWorld world, int delta)
    {
        if (delta <= 0)
            return;

        var next = world.SecondaryGauge + delta;
        if (next > 4)
        {
            world.GaugeOvercapTotal += next - 4;
            world.SecondaryGauge = 4;
        }
        else
        {
            world.SecondaryGauge = next;
        }
    }
}
