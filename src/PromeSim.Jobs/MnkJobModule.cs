using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 武僧 (MNK, JobId=20) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/mnk.json)，支持疾风迅雷被动加速、三身形与功力循环、震脚脉轮与太阴/太阳斗气必杀技、斗气及红莲/金兰/疾风极意。
/// </summary>
public sealed class MnkJobModule : IJobModule
{
    public const uint Bootshine = 53;
    public const uint TrueStrike = 54;
    public const uint SnapPunch = 56;
    public const uint TwinSnakes = 61;
    public const uint ArmOfTheDestroyer = 62;
    public const uint Mantra = 65;
    public const uint Demolish = 66;
    public const uint PerfectBalance = 69;
    public const uint Rockbreaker = 70;
    public const uint DragonKick = 74;
    public const uint TornadoKick = 3543;
    public const uint ElixirField = 3545;
    public const uint TheForbiddenChakra = 3547;
    public const uint FormShift = 4262;
    public const uint RiddleOfEarth = 7394;
    public const uint RiddleOfFire = 7395;
    public const uint Brotherhood = 7396;
    public const uint FourPointFury = 16473;
    public const uint Enlightenment = 16474;
    public const uint SixSidedStar = 16476;
    public const uint SteelPeak = 25761;
    public const uint Thunderclap = 25762;
    public const uint HowlingFist = 25763;
    public const uint MasterfulBlitz = 25764;
    public const uint CelestialRevolution = 25765;
    public const uint RiddleOfWind = 25766;
    public const uint ShadowOfTheDestroyer = 25767;
    public const uint RisingPhoenix = 25768;
    public const uint PhantomRush = 25769;
    public const uint FlintStrike = 25882;
    public const uint SteeledMeditation = 36940;
    public const uint InspiritedMeditation = 36941;
    public const uint ForbiddenMeditation = 36942;
    public const uint EnlightenedMeditation = 36943;
    public const uint EarthsReply = 36944;
    public const uint LeapingOpo = 36945;
    public const uint RisingRaptor = 36946;
    public const uint PouncingCoeurl = 36947;
    public const uint ElixirBurst = 36948;
    public const uint WindsReply = 36949;
    public const uint FiresReply = 36950;

    public const uint SecondWind = 7541;
    public const uint Bloodbath = 7542;
    public const uint TrueNorth = 7546;
    public const uint ArmsLength = 7548;
    public const uint Feint = 7549;
    public const uint LegSweep = 7863;

    public const uint BuffMantra = 102;
    public const uint BuffOpoOpoForm = 107;
    public const uint BuffRaptorForm = 108;
    public const uint BuffCoeurlForm = 109;
    public const uint BuffPerfectBalance = 110;
    public const uint BuffRiddleOfEarth = 1179;
    public const uint BuffRiddleOfFire = 1181;
    public const uint BuffBrotherhoodMeditative = 1182;
    public const uint BuffBrotherhood = 1185;
    public const uint BuffFormlessFist = 2513;
    public const uint BuffRiddleOfWind = 2687;
    public const uint BuffEarthsRumination = 3841;
    public const uint BuffWindsRumination = 3842;
    public const uint BuffFiresRumination = 3843;
    public const uint BuffTrueNorth = 1250;
    public const uint BuffBloodbath = 84;
    public const uint BuffArmsLength = 1209;
    public const uint DebuffFeint = 1195;

    private const uint IntrinsicGreasedLightning = 990020;

    private const int BeastNone = 0;
    private const int BeastOpoOpo = 1;
    private const int BeastRaptor = 2;
    private const int BeastCoeurl = 3;

    private const int NadiLunar = 1;
    private const int NadiSolar = 2;

    public byte JobId => 20;
    public string JobAbbreviation => "MNK";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 5; // 开局满 5 档斗气（战前冥想）
        world.PrimaryGaugeMax = 5;
        world.SetJobInt("mnk_opo", 0);
        world.SetJobInt("mnk_raptor", 0);
        world.SetJobInt("mnk_coeurl", 0);
        world.SetJobInt("mnk_bc0", BeastNone);
        world.SetJobInt("mnk_bc1", BeastNone);
        world.SetJobInt("mnk_bc2", BeastNone);
        world.SetJobInt("mnk_nadi", 0);
        world.SetJobInt("mnk_chakra_frac", 0);
        world.SetJobTimerMs("mnk_blitz", 0);

        var lv = world.Stats.Level;
        var glHaste = lv >= 76 ? 20.0 : lv >= 40 ? 15.0 : lv >= 20 ? 10.0 : 5.0;
        world.SelfStatuses[IntrinsicGreasedLightning] = new ActiveStatus
        {
            StatusId = IntrinsicGreasedLightning,
            Name = "疾风迅雷",
            AppliedAtMs = long.MinValue / 4,
            ExpiresAtMs = long.MaxValue / 4,
            HastePercent = glHaste,
        };

        world.GetCooldownGroup(14, 40_000, 2); // 震脚 2 层
        world.GetCooldownGroup(15, 30_000, ResolveEffectiveMaxCharges(world, Thunderclap)); // 轻身步法 2/3 层
        world.GetCooldownGroup(46, 45_000, 2); // 真北 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;
        PruneExpiredBlitz(world);

        if (rawActionId is Bootshine or LeapingOpo)
            return lv >= 92 ? LeapingOpo : Bootshine;

        if (rawActionId is TrueStrike or RisingRaptor)
            return lv >= 92 ? RisingRaptor : TrueStrike;

        if (rawActionId is SnapPunch or PouncingCoeurl)
            return lv >= 92 ? PouncingCoeurl : SnapPunch;

        if (rawActionId is ArmOfTheDestroyer or ShadowOfTheDestroyer)
            return lv >= 82 ? ShadowOfTheDestroyer : ArmOfTheDestroyer;

        if (rawActionId is SteelPeak or TheForbiddenChakra)
            return lv >= 54 ? TheForbiddenChakra : SteelPeak;

        if (rawActionId is HowlingFist or Enlightenment)
            return lv >= 74 ? Enlightenment : HowlingFist;

        if (rawActionId is SteeledMeditation or ForbiddenMeditation)
        {
            if (world.InCombat && world.PrimaryGauge >= 5)
                return lv >= 54 ? TheForbiddenChakra : SteelPeak;
            return lv >= 54 ? ForbiddenMeditation : SteeledMeditation;
        }

        if (rawActionId is InspiritedMeditation or EnlightenedMeditation)
        {
            if (world.InCombat && world.PrimaryGauge >= 5)
                return lv >= 74 ? Enlightenment : HowlingFist;
            return lv >= 74 ? EnlightenedMeditation : InspiritedMeditation;
        }

        if (rawActionId == RiddleOfFire && lv >= 100 && world.HasSelfStatus(BuffFiresRumination))
            return FiresReply;

        if (rawActionId == RiddleOfWind && lv >= 96 && world.HasSelfStatus(BuffWindsRumination))
            return WindsReply;

        if (rawActionId == RiddleOfEarth && world.HasSelfStatus(BuffEarthsRumination))
            return EarthsReply;

        if (rawActionId == MasterfulBlitz)
            return ResolveBlitzActionId(world, lv);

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
            Bootshine => lv >= 1,
            TrueStrike => lv >= 4,
            SnapPunch => lv >= 6,
            SecondWind => lv >= 8,
            LegSweep => lv >= 10,
            Bloodbath => lv >= 12,
            SteelPeak or SteeledMeditation => lv >= 15,
            TwinSnakes => lv >= 18,
            Feint => lv >= 22,
            ArmOfTheDestroyer => lv >= 26,
            Demolish or Rockbreaker => lv >= 30,
            ArmsLength => lv >= 32,
            Thunderclap => lv >= 35,
            HowlingFist or InspiritedMeditation => lv >= 40,
            Mantra => lv >= 42,
            FourPointFury => lv >= 45,
            DragonKick or PerfectBalance or TrueNorth => lv >= 50,
            FormShift => lv >= 52,
            TheForbiddenChakra or ForbiddenMeditation => lv >= 54,
            MasterfulBlitz or ElixirField or CelestialRevolution or FlintStrike or TornadoKick => lv >= 60,
            RiddleOfEarth or EarthsReply => lv >= 64,
            RiddleOfFire => lv >= 68,
            Brotherhood => lv >= 70,
            RiddleOfWind => lv >= 72,
            Enlightenment or EnlightenedMeditation => lv >= 74,
            SixSidedStar => lv >= 80,
            ShadowOfTheDestroyer => lv >= 82,
            RisingPhoenix => lv >= 86,
            PhantomRush => lv >= 90,
            LeapingOpo or RisingRaptor or PouncingCoeurl or ElixirBurst => lv >= 92,
            WindsReply => lv >= 96,
            FiresReply => lv >= 100,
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

        var hasPb = world.HasSelfStatus(BuffPerfectBalance);
        var hasFormless = world.HasSelfStatus(BuffFormlessFist);

        switch (actionId)
        {
            case TrueStrike:
            case RisingRaptor:
            case TwinSnakes:
            case FourPointFury:
                if (!hasPb && !hasFormless && !world.HasSelfStatus(BuffRaptorForm))
                {
                    reason = "缺少盗龙身形状态";
                    return false;
                }
                break;

            case SnapPunch:
            case PouncingCoeurl:
            case Demolish:
            case Rockbreaker:
                if (!hasPb && !hasFormless && !world.HasSelfStatus(BuffCoeurlForm))
                {
                    reason = "缺少猛豹身形状态";
                    return false;
                }
                break;

            case PerfectBalance:
                if (!world.InCombat)
                {
                    reason = "震脚仅限战斗中发动";
                    return false;
                }
                if (world.Stats.Level >= 60 && GetBeastChakraCount(world) > 0)
                {
                    reason = "已持有脉轮时无法再次发动震脚";
                    return false;
                }
                break;

            case MasterfulBlitz:
                reason = "未集齐 3 档脉轮";
                return false;

            case ElixirField:
            case ElixirBurst:
            case CelestialRevolution:
            case FlintStrike:
            case RisingPhoenix:
            case TornadoKick:
            case PhantomRush:
                if (ResolveBlitzActionId(world, world.Stats.Level) != actionId)
                {
                    reason = $"当前脉轮/阴阳斗气不满足 {rule.Name} 发动条件";
                    return false;
                }
                break;

            case SteelPeak:
            case TheForbiddenChakra:
            case HowlingFist:
            case Enlightenment:
                if (!world.InCombat || world.PrimaryGauge < 5)
                {
                    reason = $"斗气不足 5 档或未进战 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case SteeledMeditation:
            case InspiritedMeditation:
            case ForbiddenMeditation:
            case EnlightenedMeditation:
                if (world.PrimaryGauge >= 5)
                {
                    reason = "斗气已满 5 档";
                    return false;
                }
                break;

            case WindsReply:
                if (!world.HasSelfStatus(BuffWindsRumination))
                {
                    reason = "缺少绝空拳预备状态";
                    return false;
                }
                break;

            case FiresReply:
                if (!world.HasSelfStatus(BuffFiresRumination))
                {
                    reason = "缺少乾坤斗气弹预备状态";
                    return false;
                }
                break;

            case EarthsReply:
                if (!world.HasSelfStatus(BuffEarthsRumination))
                {
                    reason = "缺少金刚周天预备状态";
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
            ?? throw new InvalidOperationException($"未知武僧技能 ID: {actionId}");

        var lv = world.Stats.Level;
        SyncChakraCap(world);

        double rawPotency = rule.ResolvePotency(lv, comboMatched: false);
        var guaranteedCrit = false;
        var hasPb = world.HasSelfStatus(BuffPerfectBalance);
        var hasFormless = world.HasSelfStatus(BuffFormlessFist);
        var inOpoContext = hasPb || hasFormless || world.HasSelfStatus(BuffOpoOpoForm);
        var grantsChakraFromWs = false;

        switch (actionId)
        {
            case Bootshine:
            case LeapingOpo:
                if (world.GetJobInt("mnk_opo") > 0)
                {
                    world.AddJobInt("mnk_opo", -1, min: 0, max: 1);
                    rawPotency += 200;
                }
                if (inOpoContext)
                    guaranteedCrit = true;
                ApplyFormWeaponskill(world, lv, BeastOpoOpo, nextFormStatusId: BuffRaptorForm, nextFormName: "盗龙身形");
                grantsChakraFromWs = true;
                break;

            case DragonKick:
                if (inOpoContext)
                    world.SetJobInt("mnk_opo", 1);
                ApplyFormWeaponskill(world, lv, BeastOpoOpo, nextFormStatusId: BuffRaptorForm, nextFormName: "盗龙身形");
                grantsChakraFromWs = true;
                break;

            case ArmOfTheDestroyer:
                if (inOpoContext)
                    rawPotency = 120;
                ApplyFormWeaponskill(world, lv, BeastOpoOpo, nextFormStatusId: BuffRaptorForm, nextFormName: "盗龙身形");
                grantsChakraFromWs = true;
                break;

            case ShadowOfTheDestroyer:
                if (inOpoContext)
                    guaranteedCrit = true;
                ApplyFormWeaponskill(world, lv, BeastOpoOpo, nextFormStatusId: BuffRaptorForm, nextFormName: "盗龙身形");
                grantsChakraFromWs = true;
                break;

            case TrueStrike:
            case RisingRaptor:
                if (world.GetJobInt("mnk_raptor") > 0)
                {
                    world.AddJobInt("mnk_raptor", -1, min: 0, max: 1);
                    rawPotency += 200;
                }
                ApplyFormWeaponskill(world, lv, BeastRaptor, nextFormStatusId: BuffCoeurlForm, nextFormName: "猛豹身形");
                grantsChakraFromWs = true;
                break;

            case TwinSnakes:
                world.SetJobInt("mnk_raptor", 1);
                ApplyFormWeaponskill(world, lv, BeastRaptor, nextFormStatusId: BuffCoeurlForm, nextFormName: "猛豹身形");
                grantsChakraFromWs = true;
                break;

            case FourPointFury:
                ApplyFormWeaponskill(world, lv, BeastRaptor, nextFormStatusId: BuffCoeurlForm, nextFormName: "猛豹身形");
                grantsChakraFromWs = true;
                break;

            case SnapPunch:
            case PouncingCoeurl:
                if (world.GetJobInt("mnk_coeurl") > 0)
                {
                    world.AddJobInt("mnk_coeurl", -1, min: 0, max: 2);
                    rawPotency += 150;
                }
                ApplyFormWeaponskill(world, lv, BeastCoeurl, nextFormStatusId: BuffOpoOpoForm, nextFormName: "魔猿身形");
                grantsChakraFromWs = true;
                break;

            case Demolish:
                world.SetJobInt("mnk_coeurl", 2);
                ApplyFormWeaponskill(world, lv, BeastCoeurl, nextFormStatusId: BuffOpoOpoForm, nextFormName: "魔猿身形");
                grantsChakraFromWs = true;
                break;

            case Rockbreaker:
                ApplyFormWeaponskill(world, lv, BeastCoeurl, nextFormStatusId: BuffOpoOpoForm, nextFormName: "魔猿身形");
                grantsChakraFromWs = true;
                break;

            case FormShift:
                ClearForms(world);
                world.ApplySelfStatus(BuffFormlessFist, "无相身形", 30_000, initialGraceMs: 600);
                break;

            case SixSidedStar:
                rawPotency += world.PrimaryGauge * 80;
                world.PrimaryGauge = 0;
                break;

            case ElixirField:
            case ElixirBurst:
                ClearBeastChakras(world);
                world.SetJobInt("mnk_nadi", world.GetJobInt("mnk_nadi") | NadiLunar);
                ClearForms(world);
                world.ApplySelfStatus(BuffFormlessFist, "无相身形", 30_000, initialGraceMs: 600);
                grantsChakraFromWs = true;
                break;

            case FlintStrike:
            case RisingPhoenix:
                ClearBeastChakras(world);
                world.SetJobInt("mnk_nadi", world.GetJobInt("mnk_nadi") | NadiSolar);
                ClearForms(world);
                world.ApplySelfStatus(BuffFormlessFist, "无相身形", 30_000, initialGraceMs: 600);
                grantsChakraFromWs = true;
                break;

            case CelestialRevolution:
            {
                ClearBeastChakras(world);
                var nadi = world.GetJobInt("mnk_nadi");
                nadi |= (nadi & NadiLunar) == 0 ? NadiLunar : NadiSolar;
                world.SetJobInt("mnk_nadi", nadi);
                ClearForms(world);
                world.ApplySelfStatus(BuffFormlessFist, "无相身形", 30_000, initialGraceMs: 600);
                grantsChakraFromWs = true;
                break;
            }

            case TornadoKick:
            case PhantomRush:
                ClearBeastChakras(world);
                world.SetJobInt("mnk_nadi", 0);
                ClearForms(world);
                world.ApplySelfStatus(BuffFormlessFist, "无相身形", 30_000, initialGraceMs: 600);
                grantsChakraFromWs = true;
                break;

            case WindsReply:
                world.SelfStatuses.Remove(BuffWindsRumination);
                grantsChakraFromWs = true;
                break;

            case FiresReply:
                world.SelfStatuses.Remove(BuffFiresRumination);
                ClearForms(world);
                world.ApplySelfStatus(BuffFormlessFist, "无相身形", 30_000, initialGraceMs: 600);
                grantsChakraFromWs = true;
                break;

            case SteeledMeditation:
            case InspiritedMeditation:
            case ForbiddenMeditation:
            case EnlightenedMeditation:
                if (!world.InCombat)
                    world.PrimaryGauge = 5;
                else
                    AddChakra(world, 1);
                break;

            case SteelPeak:
            case TheForbiddenChakra:
            case HowlingFist:
            case Enlightenment:
                world.PrimaryGauge = System.Math.Max(0, world.PrimaryGauge - 5);
                break;

            case PerfectBalance:
                world.ApplySelfStatus(BuffPerfectBalance, "震脚", 20_000, stacks: 3, initialGraceMs: 600);
                break;

            case RiddleOfFire:
                world.ApplySelfStatus(BuffRiddleOfFire, "红莲极意", 20_000, damageMultiplier: 1.15, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffFiresRumination, "乾坤斗气弹预备", 20_000, initialGraceMs: 600);
                break;

            case Brotherhood:
                world.ApplySelfStatus(BuffBrotherhood, "义结金兰：攻击", 20_000, damageMultiplier: 1.05, isRaidBuff: true, initialGraceMs: 600);
                world.ApplySelfStatus(BuffBrotherhoodMeditative, "义结金兰：斗气", 20_000, initialGraceMs: 600);
                world.PrimaryGaugeMax = 10;
                break;

            case RiddleOfWind:
                world.ApplySelfStatus(BuffRiddleOfWind, "疾风极意", 15_000, initialGraceMs: 600);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffWindsRumination, "绝空拳预备", 15_000, initialGraceMs: 600);
                break;

            case Mantra:
                world.ApplySelfStatus(BuffMantra, "真言", 15_000, initialGraceMs: 600);
                break;

            case RiddleOfEarth:
                world.ApplySelfStatus(BuffRiddleOfEarth, "金刚极意", 10_000, initialGraceMs: 600);
                world.ApplySelfStatus(BuffEarthsRumination, "金刚周天预备", 30_000, initialGraceMs: 600);
                break;

            case EarthsReply:
                world.SelfStatuses.Remove(BuffEarthsRumination);
                break;

            case TrueNorth:
                world.ApplySelfStatus(BuffTrueNorth, "真北", 10_000, initialGraceMs: 300);
                break;

            case Bloodbath:
                world.ApplySelfStatus(BuffBloodbath, "浴血", 20_000, initialGraceMs: 300);
                break;

            case ArmsLength:
                world.ApplySelfStatus(BuffArmsLength, "亲疏自行", 6_000, initialGraceMs: 300);
                break;

            case Feint:
                world.TargetStatuses[DebuffFeint] = new ActiveStatus
                {
                    StatusId = DebuffFeint,
                    Name = "牵制",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + (lv >= 98 ? 15_000 : 10_000),
                    IsTargetDebuff = true,
                };
                break;
        }

        if (grantsChakraFromWs)
        {
            AccumulateWeaponskillChakra(world, lv, guaranteedCrit);
        }

        int recastMs;
        if (!rule.IsGcd)
        {
            recastMs = rule.BaseRecastMs;
        }
        else if (actionId is SteeledMeditation or InspiritedMeditation or ForbiddenMeditation or EnlightenedMeditation)
        {
            recastMs = 1000;
        }
        else if (actionId == SixSidedStar)
        {
            recastMs = FfxivDamageMath.ComputeGcdMs(5000, world.Stats.SkillSpeed, lv, world.GetTotalHastePercent(), world.Snapshot);
        }
        else
        {
            recastMs = world.BaseGcdMs;
        }

        return new ActionResolution(
            EffectiveActionId: actionId,
            Name: rule.Name,
            IsGcd: rule.IsGcd,
            IsAoe: rule.IsAoe,
            AoeFalloff: rule.AoeFalloffMultiplier,
            RawPotency: rawPotency,
            GuaranteedCrit: guaranteedCrit,
            GuaranteedDirectHit: false,
            AnimationLockMs: rule.AnimationLockMs > 0 ? rule.AnimationLockMs : world.Rules.DefaultAnimationLockMs,
            ApplicationDelayMs: rule.ApplicationDelayMs,
            CastMs: rule.CastMs,
            CooldownGroup: rule.CooldownGroup,
            RecastMs: recastMs,
            MaxCharges: rule.ResolveMaxCharges(lv));
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // 武僧身形、功力、脉轮、斗气均在 Snapshot 阶段提交。
    }

    public void OnServerTick(SimWorld world)
    {
        SyncChakraCap(world);
        PruneExpiredBlitz(world);

        // 义结金兰：斗气（8人副本中有团辅队友时，按 7 名队友 20% 概率确定性折算期望斗气）
        if (world.HasSelfStatus(BuffBrotherhoodMeditative) && world.Encounter.PartyBuffs.Count > 0)
        {
            AddFractionalChakra(world, 1680);
        }

        // 疾风极意：自动攻击间隔缩短 50%（等价于每 3s Tick 额外产生 3000 / WeaponDelayMs 次平 A）
        if (world.HasSelfStatus(BuffRiddleOfWind) && world.Stats.IncludeAutoAttacks && world.IsBossTargetable && world.Stats.WeaponDelayMs > 0)
        {
            var extraRaw = world.Stats.AutoAttackPotency * (3000.0 / world.Stats.WeaponDelayMs);
            var mods = world.CollectDamageModifiers(false, false);
            var extraEp = FfxivDamageMath.ComputeEffectivePotency(extraRaw, world.Stats, mods, targetCount: 1, isAoe: false, snapshot: world.Snapshot);
            world.AutoAttackEffectivePotency += extraEp;
            world.TotalEffectivePotency += extraEp;
            world.TotalRawPotency += extraRaw;
            if (world.IsInRaidBuffWindow())
                world.RaidBuffEffectivePotency += extraEp;
        }
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var lv = world.Stats.Level;
        var targets = world.CurrentTargetCount;
        PruneExpiredBlitz(world);

        if (isGcdWindow)
        {
            if (CanExecute(world, MasterfulBlitz, out _))
                list.Add(MasterfulBlitz);
            if (CanExecute(world, FiresReply, out _))
                list.Add(FiresReply);
            if (CanExecute(world, WindsReply, out _))
                list.Add(WindsReply);

            var hasPb = world.HasSelfStatus(BuffPerfectBalance);
            var hasFormless = world.HasSelfStatus(BuffFormlessFist);

            if (targets >= 3)
            {
                if (hasPb || hasFormless || world.HasSelfStatus(BuffOpoOpoForm))
                    TryAdd(world, list, lv >= 82 ? ShadowOfTheDestroyer : ArmOfTheDestroyer);
                if (hasPb || hasFormless || world.HasSelfStatus(BuffRaptorForm))
                    TryAdd(world, list, FourPointFury);
                if (hasPb || hasFormless || world.HasSelfStatus(BuffCoeurlForm))
                    TryAdd(world, list, Rockbreaker);
                if (list.Count == 0)
                    TryAdd(world, list, lv >= 82 ? ShadowOfTheDestroyer : ArmOfTheDestroyer);
                return list;
            }

            if (hasPb)
            {
                TryAdd(world, list, world.GetJobInt("mnk_opo") > 0 ? Bootshine : DragonKick);
                TryAdd(world, list, world.GetJobInt("mnk_raptor") > 0 ? TrueStrike : TwinSnakes);
                TryAdd(world, list, world.GetJobInt("mnk_coeurl") > 0 ? SnapPunch : Demolish);
                return list;
            }

            if (hasFormless || world.HasSelfStatus(BuffOpoOpoForm))
            {
                TryAdd(world, list, world.GetJobInt("mnk_opo") > 0 ? Bootshine : DragonKick);
            }
            else if (world.HasSelfStatus(BuffRaptorForm))
            {
                TryAdd(world, list, world.GetJobInt("mnk_raptor") > 0 ? TrueStrike : TwinSnakes);
            }
            else if (world.HasSelfStatus(BuffCoeurlForm))
            {
                TryAdd(world, list, world.GetJobInt("mnk_coeurl") > 0 ? SnapPunch : Demolish);
            }
            else
            {
                TryAdd(world, list, world.GetJobInt("mnk_opo") > 0 ? Bootshine : DragonKick);
            }

            return list;
        }

        if (canWeaveOffGcd)
        {
            TryAdd(world, list, Brotherhood);
            if (!world.HasSelfStatus(BuffFiresRumination))
                TryAdd(world, list, RiddleOfFire);
            if (!world.HasSelfStatus(BuffWindsRumination))
                TryAdd(world, list, RiddleOfWind);
            TryAdd(world, list, PerfectBalance);
            TryAdd(world, list, targets >= 3 && lv >= 40 ? HowlingFist : SteelPeak);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 80.0;
        val += world.GetJobInt("mnk_opo") * 200.0;
        val += world.GetJobInt("mnk_raptor") * 200.0;
        val += world.GetJobInt("mnk_coeurl") * 150.0;

        var nadi = world.GetJobInt("mnk_nadi");
        if ((nadi & NadiLunar) != 0) val += 300.0;
        if ((nadi & NadiSolar) != 0) val += 300.0;

        val += GetBeastChakraCount(world) * 280.0;
        val += world.GetSelfStatusStacks(BuffPerfectBalance) * 250.0;
        if (world.HasSelfStatus(BuffFiresRumination)) val += 1000.0;
        if (world.HasSelfStatus(BuffWindsRumination)) val += 650.0;
        return val;
    }

    private void ApplyFormWeaponskill(SimWorld world, int lv, int beastType, uint nextFormStatusId, string nextFormName)
    {
        if (world.ConsumeSelfStatusStack(BuffPerfectBalance))
        {
            if (lv >= 60)
                PushBeastChakra(world, beastType);
            return;
        }

        ClearForms(world);
        world.SelfStatuses.Remove(BuffFormlessFist);
        world.ApplySelfStatus(nextFormStatusId, nextFormName, 30_000, initialGraceMs: 600);
    }

    private static void ClearForms(SimWorld world)
    {
        world.SelfStatuses.Remove(BuffOpoOpoForm);
        world.SelfStatuses.Remove(BuffRaptorForm);
        world.SelfStatuses.Remove(BuffCoeurlForm);
    }

    private static void PushBeastChakra(SimWorld world, int beastType)
    {
        if (world.GetJobInt("mnk_bc0") == BeastNone)
            world.SetJobInt("mnk_bc0", beastType);
        else if (world.GetJobInt("mnk_bc1") == BeastNone)
            world.SetJobInt("mnk_bc1", beastType);
        else if (world.GetJobInt("mnk_bc2") == BeastNone)
        {
            world.SetJobInt("mnk_bc2", beastType);
            world.SetJobTimerMs("mnk_blitz", 20_000);
        }
    }

    private static void ClearBeastChakras(SimWorld world)
    {
        world.SetJobInt("mnk_bc0", BeastNone);
        world.SetJobInt("mnk_bc1", BeastNone);
        world.SetJobInt("mnk_bc2", BeastNone);
        world.SetJobTimerMs("mnk_blitz", 0);
    }

    private static int GetBeastChakraCount(SimWorld world)
    {
        var c = 0;
        if (world.GetJobInt("mnk_bc0") != BeastNone) c++;
        if (world.GetJobInt("mnk_bc1") != BeastNone) c++;
        if (world.GetJobInt("mnk_bc2") != BeastNone) c++;
        return c;
    }

    private static void PruneExpiredBlitz(SimWorld world)
    {
        if (GetBeastChakraCount(world) == 3 && world.GetJobTimerRemainMs("mnk_blitz") <= 0)
            ClearBeastChakras(world);
    }

    private static uint ResolveBlitzActionId(SimWorld world, int lv)
    {
        if (lv < 60 || GetBeastChakraCount(world) < 3 || world.GetJobTimerRemainMs("mnk_blitz") <= 0)
            return MasterfulBlitz;

        var nadi = world.GetJobInt("mnk_nadi");
        if ((nadi & (NadiLunar | NadiSolar)) == (NadiLunar | NadiSolar))
            return lv >= 90 ? PhantomRush : TornadoKick;

        var bc0 = world.GetJobInt("mnk_bc0");
        var bc1 = world.GetJobInt("mnk_bc1");
        var bc2 = world.GetJobInt("mnk_bc2");

        int distinct;
        if (bc0 == bc1 && bc1 == bc2)
            distinct = 1;
        else if (bc0 != bc1 && bc1 != bc2 && bc0 != bc2)
            distinct = 3;
        else
            distinct = 2;

        return distinct switch
        {
            1 => lv >= 92 ? ElixirBurst : ElixirField,
            3 => lv >= 86 ? RisingPhoenix : FlintStrike,
            _ => CelestialRevolution,
        };
    }

    private static void SyncChakraCap(SimWorld world)
    {
        world.PrimaryGaugeMax = world.HasSelfStatus(BuffBrotherhoodMeditative) ? 10 : 5;
    }

    private static void AddChakra(SimWorld world, int delta)
    {
        SyncChakraCap(world);
        if (delta <= 0)
            return;

        if (world.PrimaryGauge >= world.PrimaryGaugeMax)
        {
            world.GaugeOvercapTotal += delta;
            return;
        }

        world.AddPrimaryGauge(delta);
    }

    private static void AddFractionalChakra(SimWorld world, int milliChakra)
    {
        if (milliChakra <= 0)
            return;
        var next = world.GetJobInt("mnk_chakra_frac") + milliChakra;
        var whole = next / 1000;
        world.SetJobInt("mnk_chakra_frac", next % 1000);
        if (whole > 0)
            AddChakra(world, whole);
    }

    private static void AccumulateWeaponskillChakra(SimWorld world, int lv, bool guaranteedCrit)
    {
        if (lv >= 38)
        {
            var procChance = lv >= 74 ? 1.0 : 0.8;
            if (guaranteedCrit)
            {
                AddFractionalChakra(world, (int)System.Math.Round(1000.0 * procChance));
            }
            else
            {
                var mods = world.CollectDamageModifiers(false, false);
                var critChance = System.Math.Clamp(
                    FfxivDamageMath.ComputeCritChance(world.Stats.CriticalHit, lv, world.Snapshot) + mods.CritRateBonus,
                    0.0,
                    1.0);
                AddFractionalChakra(world, (int)System.Math.Round(1000.0 * critChance * procChance));
            }
        }

        if (world.HasSelfStatus(BuffBrotherhoodMeditative))
        {
            if (lv >= 88)
                AddChakra(world, 1);
            else
                AddFractionalChakra(world, 200);
        }
    }

    private void TryAdd(SimWorld world, List<uint> list, uint actionId)
    {
        if (CanExecute(world, actionId, out _))
            list.Add(actionId);
    }
}
