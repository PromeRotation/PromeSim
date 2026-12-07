using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 占星术士 (AST, JobId=33) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/ast.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class AstJobModule : IJobModule
{
    public const uint Malefic = 3596;
    public const uint MaleficII = 3598;
    public const uint MaleficIII = 7442;
    public const uint MaleficIV = 16555;
    public const uint FallMalefic = 25871;
    public const uint Combust = 3599;
    public const uint CombustII = 3608;
    public const uint CombustIII = 16554;
    public const uint Gravity = 3615;
    public const uint GravityII = 25872;
    public const uint Macrocosmos = 25874;

    public const uint Benefic = 3594;
    public const uint BeneficII = 3610;
    public const uint AspectedBenefic = 3595;
    public const uint Helios = 3600;
    public const uint AspectedHelios = 3601;
    public const uint HeliosConjunction = 37030;
    public const uint Ascend = 3603;

    public const uint Divination = 16552;
    public const uint Oracle = 37029;
    public const uint Lightspeed = 3606;
    public const uint AstralDraw = 37017;
    public const uint UmbralDraw = 37018;
    public const uint PlayI = 37019;
    public const uint PlayII = 37020;
    public const uint PlayIII = 37021;
    public const uint MinorArcana = 37022;
    public const uint TheBalance = 37023;
    public const uint TheArrow = 37024;
    public const uint TheSpire = 37025;
    public const uint TheSpear = 37026;
    public const uint TheBole = 37027;
    public const uint TheEwer = 37028;
    public const uint LordOfCrowns = 7444;
    public const uint LadyOfCrowns = 7445;
    public const uint EarthlyStar = 7439;
    public const uint StellarDetonation = 8324;
    public const uint EssentialDignity = 3614;
    public const uint Synastry = 3612;
    public const uint CollectiveUnconscious = 3613;
    public const uint CelestialOpposition = 16553;
    public const uint CelestialIntersection = 16556;
    public const uint Horoscope = 16557;
    public const uint NeutralSect = 16559;
    public const uint Exaltation = 25873;
    public const uint Microcosmos = 25875;
    public const uint SunSign = 37031;

    public const uint LucidDreaming = 7562;
    public const uint Swiftcast = 7561;
    public const uint Surecast = 7559;
    public const uint Esuna = 7568;
    public const uint Rescue = 7571;

    public const uint DebuffCombust = 838;
    public const uint DebuffCombustII = 843;
    public const uint DebuffCombustIII = 1881;
    public const uint BuffDivination = 1878;
    public const uint BuffDivining = 3893;
    public const uint BuffLightspeed = 841;
    public const uint BuffTheBalance = 3887;
    public const uint BuffTheSpear = 3889;
    public const uint BuffEarthlyDominance = 1224;
    public const uint BuffGiantDominance = 1248;
    public const uint BuffMacrocosmos = 2718;
    public const uint BuffNeutralSect = 1892;
    public const uint BuffSunSignReady = 3895;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffSwiftcast = 167;
    public const uint BuffSurecast = 160;

    public const string KeyCard1 = "ast_card1"; // 0=无, 1=太阳神之衡, 2=战争神之枪
    public const string KeyCard2 = "ast_card2"; // 0=无, 1=放浪神之箭, 2=世界树之干
    public const string KeyCard3 = "ast_card3"; // 0=无, 1=建筑神之塔, 2=河流神之瓶
    public const string KeyMinor = "ast_minor"; // 0=无, 1=王冠之领主, 2=王冠之贵妇

    public byte JobId => 33;
    public string JobAbbreviation => "AST";

    public void Initialize(SimWorld world)
    {
        var lv = world.Stats.Level;
        // 占星开怪前已预抽星极抽卡（太阳神之衡 + 放浪神之箭 + 建筑神之塔 + 王冠之领主），战中首次抽卡为灵极抽卡
        world.PrimaryGauge = lv >= 30 ? 1 : 0;
        world.PrimaryGaugeMax = 1;
        world.SecondaryGauge = 0;
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.SetJobInt(KeyCard1, lv >= 30 ? 1 : 0);
        world.SetJobInt(KeyCard2, lv >= 30 ? 1 : 0);
        world.SetJobInt(KeyCard3, lv >= 30 ? 1 : 0);
        world.SetJobInt(KeyMinor, lv >= 70 ? 1 : 0);

        var lsRecast = lv >= 68 ? 60_000 : 90_000;
        world.GetCooldownGroup(19, lsRecast, 2); // 光速 2 层
        world.GetCooldownGroup(11, 40_000, ResolveEffectiveMaxCharges(world, EssentialDignity));
        world.GetCooldownGroup(10, 30_000, ResolveEffectiveMaxCharges(world, CelestialIntersection));
        world.GetCooldownGroup(23, 180_000, 1);  // 大宇宙 180s
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is Malefic or MaleficII or MaleficIII or MaleficIV or FallMalefic)
        {
            return lv switch
            {
                >= 82 => FallMalefic,
                >= 72 => MaleficIV,
                >= 64 => MaleficIII,
                >= 54 => MaleficII,
                _ => Malefic,
            };
        }

        if (rawActionId is Combust or CombustII or CombustIII)
        {
            return lv switch
            {
                >= 72 => CombustIII,
                >= 46 => CombustII,
                _ => Combust,
            };
        }

        if (rawActionId is Gravity or GravityII)
            return lv >= 82 ? GravityII : Gravity;

        if (rawActionId is AspectedHelios or HeliosConjunction)
            return lv >= 96 ? HeliosConjunction : AspectedHelios;

        if (rawActionId is AstralDraw or UmbralDraw)
            return world.PrimaryGauge == 1 ? UmbralDraw : AstralDraw;

        if (rawActionId == PlayI)
        {
            return world.GetJobInt(KeyCard1) switch
            {
                1 => TheBalance,
                2 => TheSpear,
                _ => PlayI,
            };
        }

        if (rawActionId == PlayII)
        {
            return world.GetJobInt(KeyCard2) switch
            {
                1 => TheArrow,
                2 => TheBole,
                _ => PlayII,
            };
        }

        if (rawActionId == PlayIII)
        {
            return world.GetJobInt(KeyCard3) switch
            {
                1 => TheSpire,
                2 => TheEwer,
                _ => PlayIII,
            };
        }

        if (rawActionId == MinorArcana)
        {
            return world.GetJobInt(KeyMinor) switch
            {
                1 => LordOfCrowns,
                2 => LadyOfCrowns,
                _ => MinorArcana,
            };
        }

        if (rawActionId == EarthlyStar && (world.HasSelfStatus(BuffEarthlyDominance) || world.HasSelfStatus(BuffGiantDominance)))
            return StellarDetonation;

        if (rawActionId == NeutralSect && lv >= 100 && world.HasSelfStatus(BuffSunSignReady))
            return SunSign;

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
            Malefic => lv >= 1,
            Benefic => lv >= 2,
            Combust => lv >= 4,
            Lightspeed => lv >= 6,
            Helios or Esuna => lv >= 10,
            Ascend => lv >= 12,
            LucidDreaming => lv >= 14,
            EssentialDignity => lv >= 15,
            Swiftcast => lv >= 18,
            BeneficII => lv >= 26,
            AstralDraw or UmbralDraw or PlayI or PlayII or PlayIII or TheBalance or TheArrow or TheSpire or TheSpear or TheBole or TheEwer => lv >= 30,
            AspectedBenefic => lv >= 34,
            AspectedHelios => lv >= 40,
            Surecast => lv >= 44,
            Gravity => lv >= 45,
            CombustII => lv >= 46,
            Rescue => lv >= 48,
            Divination or Synastry => lv >= 50,
            MaleficII => lv >= 54,
            CollectiveUnconscious => lv >= 58,
            CelestialOpposition => lv >= 60,
            EarthlyStar or StellarDetonation => lv >= 62,
            MaleficIII => lv >= 64,
            MinorArcana or LordOfCrowns or LadyOfCrowns => lv >= 70,
            CombustIII or MaleficIV => lv >= 72,
            CelestialIntersection => lv >= 74,
            Horoscope => lv >= 76,
            NeutralSect => lv >= 80,
            FallMalefic or GravityII => lv >= 82,
            Exaltation => lv >= 86,
            Macrocosmos or Microcosmos => lv >= 90,
            Oracle => lv >= 92,
            HeliosConjunction => lv >= 96,
            SunSign => lv >= 100,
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

        var effectiveRecastMs = ResolveEffectiveRecastMs(world, actionId, rule);
        var maxChg = rule.ResolveMaxCharges(world.Stats.Level);

        if (rule.IsGcd)
        {
            if (world.GcdRemainMs > world.CooldownToleranceMs)
            {
                reason = $"GCD 冷却中 (剩余 {world.GcdRemainMs}ms)";
                return false;
            }

            // 独立冷却的 GCD 魔法（大宇宙 CdGrp=23, 180s）
            if (rule.CooldownGroup != SimWorld.GcdCooldownGroup)
            {
                var ownCd = world.GetCooldownGroup(rule.CooldownGroup, effectiveRecastMs, maxChg);
                if (ownCd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
                {
                    reason = $"{rule.Name} 冷却中 (剩余 {ownCd.GetCooldownRemainMs(world.NowMs)}ms)";
                    return false;
                }
            }
        }
        else
        {
            var cd = world.GetCooldownGroup(rule.CooldownGroup, effectiveRecastMs, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        var mpCost = GetBaseMpCost(actionId);
        if (mpCost > 0 && world.Mp < mpCost)
        {
            reason = $"MP 不足 {mpCost} (当前 {world.Mp})";
            return false;
        }

        switch (actionId)
        {
            case PlayI:
                reason = "当前手牌无出卡I (太阳神之衡/战争神之枪)";
                return false;

            case PlayII:
                reason = "当前手牌无出卡II";
                return false;

            case PlayIII:
                reason = "当前手牌无出卡III";
                return false;

            case MinorArcana:
                reason = "当前手牌无小奥秘卡";
                return false;

            case TheBalance:
                if (world.GetJobInt(KeyCard1) != 1)
                {
                    reason = "未持有太阳神之衡";
                    return false;
                }
                break;

            case TheSpear:
                if (world.GetJobInt(KeyCard1) != 2)
                {
                    reason = "未持有战争神之枪";
                    return false;
                }
                break;

            case TheArrow:
                if (world.GetJobInt(KeyCard2) != 1)
                {
                    reason = "未持有放浪神之箭";
                    return false;
                }
                break;

            case TheBole:
                if (world.GetJobInt(KeyCard2) != 2)
                {
                    reason = "未持有世界树之干";
                    return false;
                }
                break;

            case TheSpire:
                if (world.GetJobInt(KeyCard3) != 1)
                {
                    reason = "未持有建筑神之塔";
                    return false;
                }
                break;

            case TheEwer:
                if (world.GetJobInt(KeyCard3) != 2)
                {
                    reason = "未持有河流神之瓶";
                    return false;
                }
                break;

            case LordOfCrowns:
                if (world.GetJobInt(KeyMinor) != 1)
                {
                    reason = "未持有王冠之领主";
                    return false;
                }
                break;

            case LadyOfCrowns:
                if (world.GetJobInt(KeyMinor) != 2)
                {
                    reason = "未持有王冠之贵妇";
                    return false;
                }
                break;

            case Oracle:
                if (!world.HasSelfStatus(BuffDivining))
                {
                    reason = "缺少神谕预备状态 (3893)";
                    return false;
                }
                break;

            case StellarDetonation:
                if (!world.HasSelfStatus(BuffEarthlyDominance) && !world.HasSelfStatus(BuffGiantDominance))
                {
                    reason = "当前未设置地星";
                    return false;
                }
                break;

            case Microcosmos:
                if (!world.HasSelfStatus(BuffMacrocosmos))
                {
                    reason = "缺少大宇宙状态 (2718)";
                    return false;
                }
                break;

            case SunSign:
                if (!world.HasSelfStatus(BuffSunSignReady))
                {
                    reason = "缺少太阳星座预备状态 (3895)";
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
            ?? throw new InvalidOperationException($"未知占星术士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var rawPotency = rule.ResolvePotency(lv, comboMatched: false);
        List<DelayedStatusGrant>? delayedStatuses = null;
        List<DelayedPetHit>? petHits = null;

        var mpCost = GetBaseMpCost(actionId);
        if (mpCost > 0)
            world.AddMp(-mpCost);

        // 咏唱时间结算：光速先缩短 2.5s；若仍需读条则检查即刻咏唱
        var castMs = rule.CastMs;
        if (castMs > 0)
        {
            if (world.HasSelfStatus(BuffLightspeed))
                castMs = System.Math.Max(0, castMs - 2_500);

            if (castMs > 0)
            {
                if (world.HasSelfStatus(BuffSwiftcast))
                {
                    world.SelfStatuses.Remove(BuffSwiftcast);
                    castMs = 0;
                }
                else
                {
                    castMs = ComputeCastMs(world, castMs);
                }
            }
        }

        var effectiveRecastMs = ResolveEffectiveRecastMs(world, actionId, rule);
        var maxCharges = rule.ResolveMaxCharges(lv);

        // 独立冷却的 GCD 魔法需手动消耗自身冷却组（SimulationEngine 对 IsGcd 仅消耗 58 号 GCD 组）
        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var ownCd = world.GetCooldownGroup(rule.CooldownGroup, effectiveRecastMs, maxCharges);
            ownCd.ConsumeCharge(world.NowMs, effectiveRecastMs, maxCharges);
        }

        switch (actionId)
        {
            case Combust:
            {
                ClearCombustDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffCombust, "烧灼DoT", 30_000, tickPotency: 50, snapMods);
                break;
            }

            case CombustII:
            {
                ClearCombustDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffCombustII, "炽灼DoT", 30_000, tickPotency: 60, snapMods);
                break;
            }

            case CombustIII:
            {
                ClearCombustDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                var tickPotency = lv >= 94 ? 70.0 : 65.0;
                world.ApplyTargetDot(DebuffCombustIII, "焚灼DoT", 30_000, tickPotency, snapMods);
                break;
            }

            case Macrocosmos:
                world.ApplySelfStatus(BuffMacrocosmos, "大宇宙", 15_000, initialGraceMs: 300);
                break;

            case Microcosmos:
                world.SelfStatuses.Remove(BuffMacrocosmos);
                break;

            case Divination:
                world.ApplySelfStatus(BuffDivination, "占卜", 20_000, damageMultiplier: 1.06, isRaidBuff: true, initialGraceMs: 600);
                if (lv >= 92)
                    world.ApplySelfStatus(BuffDivining, "神谕预备", 30_000, initialGraceMs: 600);
                break;

            case Oracle:
                world.SelfStatuses.Remove(BuffDivining);
                break;

            case Lightspeed:
                world.ApplySelfStatus(BuffLightspeed, "光速", 15_000);
                break;

            case AstralDraw:
                world.AddMp(2_000); // 恢复最大魔力的 20%
                world.SetJobInt(KeyCard1, 1); // 太阳神之衡
                world.SetJobInt(KeyCard2, 1); // 放浪神之箭
                world.SetJobInt(KeyCard3, 1); // 建筑神之塔
                if (lv >= 70)
                    world.SetJobInt(KeyMinor, 1); // 王冠之领主
                world.PrimaryGauge = 1; // 切换为灵极抽卡
                break;

            case UmbralDraw:
                world.AddMp(2_000); // 恢复最大魔力的 20%
                world.SetJobInt(KeyCard1, 2); // 战争神之枪
                world.SetJobInt(KeyCard2, 2); // 世界树之干
                world.SetJobInt(KeyCard3, 2); // 河流神之瓶
                if (lv >= 70)
                    world.SetJobInt(KeyMinor, 2); // 王冠之贵妇
                world.PrimaryGauge = 0; // 切换为星极抽卡
                break;

            case TheBalance:
                world.SetJobInt(KeyCard1, 0);
                world.SelfStatuses.Remove(BuffTheSpear);
                world.ApplySelfStatus(BuffTheBalance, "太阳神之衡", 15_000, damageMultiplier: 1.06, initialGraceMs: 600);
                break;

            case TheSpear:
                world.SetJobInt(KeyCard1, 0);
                world.SelfStatuses.Remove(BuffTheBalance);
                world.ApplySelfStatus(BuffTheSpear, "战争神之枪", 15_000, damageMultiplier: 1.06, initialGraceMs: 600);
                break;

            case TheArrow:
            case TheBole:
                world.SetJobInt(KeyCard2, 0);
                break;

            case TheSpire:
            case TheEwer:
                world.SetJobInt(KeyCard3, 0);
                break;

            case LordOfCrowns:
            case LadyOfCrowns:
                world.SetJobInt(KeyMinor, 0);
                break;

            case EarthlyStar:
                world.ApplySelfStatus(BuffEarthlyDominance, "地星主宰", 10_000);
                delayedStatuses =
                [
                    new DelayedStatusGrant(BuffGiantDominance, "巨星主宰", 10_000, DelayMs: 10_000),
                ];
                // 地星 20s 成熟自然引爆（巨星主宰：310 威力 AOE）
                petHits =
                [
                    new DelayedPetHit(20_000, 310.0, IsAoe: true, AoeFalloff: 1.0, Name: "地星·星体爆炸"),
                ];
                break;

            case StellarDetonation:
                // 延迟爆炸已通过 DelayedPetHit 排入队列，手动引爆仅清理状态，避免双倍伤害结算。
                world.SelfStatuses.Remove(BuffEarthlyDominance);
                world.SelfStatuses.Remove(BuffGiantDominance);
                break;

            case NeutralSect:
                world.ApplySelfStatus(BuffNeutralSect, "中间学派", 20_000, initialGraceMs: 300);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffSunSignReady, "太阳星座预备", 30_000, initialGraceMs: 300);
                break;

            case SunSign:
                world.SelfStatuses.Remove(BuffSunSignReady);
                break;

            case LucidDreaming:
                world.ApplySelfStatus(BuffLucidDreaming, "醒梦", 21_000, initialGraceMs: 300);
                break;

            case Swiftcast:
                world.ApplySelfStatus(BuffSwiftcast, "即刻咏唱", 10_000, stacks: 1, initialGraceMs: 300);
                break;

            case Surecast:
                world.ApplySelfStatus(BuffSurecast, "沉稳咏唱", 6_000, initialGraceMs: 300);
                break;
        }

        var recastMs = rule.IsGcd ? world.BaseGcdMs : effectiveRecastMs;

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
            DelayedStatuses: delayedStatuses,
            DelayedPetHits: petHits);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // AST 状态、地星延迟爆炸与发牌均在 Snapshot 提交。
    }

    public void OnServerTick(SimWorld world)
    {
        if (world.HasSelfStatus(BuffLucidDreaming))
            world.AddMp(550);
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var targets = world.CurrentTargetCount;

        if (isGcdWindow)
        {
            if (GetActiveCombustRemainMs(world) <= 4_500 && CanExecute(world, Combust, out _))
                list.Add(ResolveAdjustedActionId(world, Combust));

            if (CanExecute(world, Macrocosmos, out _))
                list.Add(Macrocosmos);

            if (targets >= 2 && CanExecute(world, Gravity, out _))
                list.Add(ResolveAdjustedActionId(world, Gravity));
            else if (CanExecute(world, Malefic, out _))
                list.Add(ResolveAdjustedActionId(world, Malefic));
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, Divination, out _)) list.Add(Divination);
            if (CanExecute(world, Oracle, out _)) list.Add(Oracle);
            if (CanExecute(world, AstralDraw, out _)) list.Add(ResolveAdjustedActionId(world, AstralDraw));
            if (world.GetJobInt(KeyCard1) != 0 && CanExecute(world, PlayI, out _)) list.Add(ResolveAdjustedActionId(world, PlayI));
            if (world.GetJobInt(KeyMinor) == 1 && CanExecute(world, MinorArcana, out _)) list.Add(LordOfCrowns);
            if (!world.HasSelfStatus(BuffEarthlyDominance) && !world.HasSelfStatus(BuffGiantDominance) && CanExecute(world, EarthlyStar, out _))
                list.Add(EarthlyStar);
            if (!world.HasSelfStatus(BuffLightspeed) && CanExecute(world, Lightspeed, out _))
                list.Add(Lightspeed);
            if (world.Mp <= 7_500 && CanExecute(world, LucidDreaming, out _)) list.Add(LucidDreaming);
            if (CanExecute(world, Swiftcast, out _)) list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        var lv = world.Stats.Level;
        double val = 0.0;

        if (world.HasSelfStatus(BuffDivining))
            val += 860.0;

        if (world.GetJobInt(KeyMinor) == 1)
            val += 400.0;

        if (world.GetJobInt(KeyCard1) != 0)
            val += 120.0;

        var combustTick = lv >= 94 ? 70.0 : lv >= 72 ? 65.0 : lv >= 46 ? 60.0 : 50.0;
        val += (GetActiveCombustRemainMs(world) / 3_000.0) * combustTick;
        return val;
    }

    private static int ResolveEffectiveRecastMs(SimWorld world, uint actionId, JobActionRule rule)
    {
        if (actionId == Lightspeed && world.Stats.Level >= 68)
            return 60_000; // Trait 189: 光速效果提高

        return rule.BaseRecastMs;
    }

    private static int GetBaseMpCost(uint actionId) => actionId switch
    {
        Malefic or MaleficII or MaleficIII or MaleficIV or FallMalefic or Combust or CombustII or CombustIII or Gravity or GravityII or Benefic or AspectedBenefic or Esuna => 400,
        Macrocosmos => 600,
        BeneficII or Helios => 700,
        AspectedHelios or HeliosConjunction => 800,
        Ascend => 2_400,
        _ => 0,
    };

    private static int ComputeCastMs(SimWorld world, int baseCastMs)
    {
        if (baseCastMs <= 0)
            return 0;

        var lc = FfxivDamageMath.ResolveLevelConstants(world.Stats.Level, world.Snapshot);
        var speedScalar = 1000.0 - System.Math.Floor(130.0 * System.Math.Max(0, world.Stats.SkillSpeed - lc.Sub) / lc.Div);
        var cast1 = System.Math.Floor(speedScalar * baseCastMs / 1000.0);
        var cast2 = System.Math.Floor(cast1 * (100.0 - world.GetTotalHastePercent()) / 100.0);
        return System.Math.Max(0, (int)(System.Math.Floor(cast2 / 10.0) * 10.0));
    }

    private static void ClearCombustDots(SimWorld world)
    {
        world.TargetStatuses.Remove(DebuffCombust);
        world.TargetStatuses.Remove(DebuffCombustII);
        world.TargetStatuses.Remove(DebuffCombustIII);
    }

    private static long GetActiveCombustRemainMs(SimWorld world)
    {
        return System.Math.Max(
            world.GetTargetStatusRemainMs(DebuffCombustIII),
            System.Math.Max(
                world.GetTargetStatusRemainMs(DebuffCombustII),
                world.GetTargetStatusRemainMs(DebuffCombust)));
    }
}
