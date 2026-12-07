using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 白魔法师 (WHM, JobId=24) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/whm.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class WhmJobModule : IJobModule
{
    public const uint Stone = 119;
    public const uint StoneII = 127;
    public const uint StoneIII = 3568;
    public const uint StoneIV = 7431;
    public const uint Glare = 16533;
    public const uint GlareIII = 25859;
    public const uint Aero = 121;
    public const uint AeroII = 132;
    public const uint Dia = 16532;
    public const uint Holy = 139;
    public const uint HolyIII = 25860;
    public const uint AfflatusMisery = 16535;
    public const uint GlareIV = 37009;

    public const uint AfflatusSolace = 16531;
    public const uint AfflatusRapture = 16534;
    public const uint Cure = 120;
    public const uint CureII = 135;
    public const uint Regen = 137;
    public const uint Medica = 124;
    public const uint MedicaII = 133;
    public const uint MedicaIII = 37010;
    public const uint CureIII = 131;
    public const uint Raise = 125;

    public const uint PresenceOfMind = 136;
    public const uint Assize = 3571;
    public const uint ThinAir = 7430;
    public const uint Benediction = 140;
    public const uint Asylum = 3569;
    public const uint Tetragrammaton = 3570;
    public const uint DivineBenison = 7432;
    public const uint PlenaryIndulgence = 7433;
    public const uint Temperance = 16536;
    public const uint Aquaveil = 25861;
    public const uint LiturgyOfTheBell = 25862;
    public const uint LiturgyOfTheBellDetonate = 28509;
    public const uint AetherialShift = 37008;
    public const uint DivineCaress = 37011;

    public const uint LucidDreaming = 7562;
    public const uint Swiftcast = 7561;
    public const uint Surecast = 7559;
    public const uint Esuna = 7568;
    public const uint Rescue = 7571;

    public const uint DebuffAero = 143;
    public const uint DebuffAeroII = 144;
    public const uint DebuffDia = 1871;
    public const uint BuffPresenceOfMind = 157;
    public const uint BuffSacredSight = 3879;
    public const uint BuffThinAir = 1217;
    public const uint BuffConfession = 1219;
    public const uint BuffTemperance = 1872;
    public const uint BuffDivineCaressReady = 3881;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffSwiftcast = 167;
    public const uint BuffSurecast = 160;

    public const string KeyLilyTimerMs = "whm_lily_ms";

    public byte JobId => 24;
    public string JobAbbreviation => "WHM";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;    // 治疗百合 0..3
        world.PrimaryGaugeMax = 3;
        world.SecondaryGauge = 0;  // 血百合 0..3
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.SetJobInt(KeyLilyTimerMs, 0);

        world.GetCooldownGroup(19, 60_000, 2); // 无中生有 2 层
        world.GetCooldownGroup(10, 30_000, ResolveEffectiveMaxCharges(world, DivineBenison));
        world.GetCooldownGroup(20, 60_000, ResolveEffectiveMaxCharges(world, Tetragrammaton));
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is Stone or StoneII or StoneIII or StoneIV or Glare or GlareIII)
        {
            return lv switch
            {
                >= 82 => GlareIII,
                >= 72 => Glare,
                >= 64 => StoneIV,
                >= 54 => StoneIII,
                >= 18 => StoneII,
                _ => Stone,
            };
        }

        if (rawActionId is Aero or AeroII or Dia)
        {
            return lv switch
            {
                >= 72 => Dia,
                >= 46 => AeroII,
                _ => Aero,
            };
        }

        if (rawActionId is Holy or HolyIII)
            return lv >= 82 ? HolyIII : Holy;

        if (rawActionId is MedicaII or MedicaIII)
            return lv >= 96 ? MedicaIII : MedicaII;

        if (rawActionId == Temperance && lv >= 100 && world.HasSelfStatus(BuffDivineCaressReady))
            return DivineCaress;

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
            Stone => lv >= 1,
            Cure => lv >= 2,
            Aero => lv >= 4,
            Medica or Esuna => lv >= 10,
            Raise => lv >= 12,
            LucidDreaming => lv >= 14,
            StoneII or Swiftcast => lv >= 18,
            CureII or PresenceOfMind => lv >= 30,
            Regen => lv >= 35,
            CureIII or AetherialShift => lv >= 40,
            Surecast => lv >= 44,
            Holy => lv >= 45,
            AeroII => lv >= 46,
            Rescue => lv >= 48,
            MedicaII or Benediction => lv >= 50,
            Asylum or AfflatusSolace => lv >= 52,
            StoneIII => lv >= 54,
            Assize => lv >= 56,
            ThinAir => lv >= 58,
            Tetragrammaton => lv >= 60,
            StoneIV => lv >= 64,
            DivineBenison => lv >= 66,
            PlenaryIndulgence => lv >= 70,
            Dia or Glare => lv >= 72,
            AfflatusMisery => lv >= 74,
            AfflatusRapture => lv >= 76,
            Temperance => lv >= 80,
            GlareIII or HolyIII => lv >= 82,
            Aquaveil => lv >= 86,
            LiturgyOfTheBell => lv >= 90,
            GlareIV => lv >= 92,
            MedicaIII => lv >= 96,
            DivineCaress => lv >= 100,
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

        var mpCost = GetBaseMpCost(actionId);
        if (mpCost > 0 && !world.HasSelfStatus(BuffThinAir) && world.Mp < mpCost)
        {
            reason = $"MP 不足 {mpCost} (当前 {world.Mp})";
            return false;
        }

        switch (actionId)
        {
            case AfflatusSolace:
            case AfflatusRapture:
                if (world.PrimaryGauge < 1)
                {
                    reason = "治疗百合不足 1";
                    return false;
                }
                break;

            case AfflatusMisery:
                if (world.SecondaryGauge < 3)
                {
                    reason = $"血百合不足 3 (当前 {world.SecondaryGauge})";
                    return false;
                }
                break;

            case GlareIV:
                if (!world.HasSelfStatus(BuffSacredSight))
                {
                    reason = "缺少闪飒预备状态 (3879)";
                    return false;
                }
                break;

            case DivineCaress:
                if (!world.HasSelfStatus(BuffDivineCaressReady))
                {
                    reason = "缺少神爱抚预备状态 (3881)";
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
            ?? throw new InvalidOperationException($"未知白魔法师技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var rawPotency = rule.ResolvePotency(lv, comboMatched: false);

        // MP 结算（无中生有抵消下一次有魔耗魔法的 MP 消耗）
        var mpCost = GetBaseMpCost(actionId);
        if (mpCost > 0)
        {
            if (world.HasSelfStatus(BuffThinAir))
                world.SelfStatuses.Remove(BuffThinAir);
            else
                world.AddMp(-mpCost);
        }

        // 咏唱时间结算（即刻咏唱优先瞬发，否则吃咏速与神速咏唱 20% 加速）
        var castMs = rule.CastMs;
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

        switch (actionId)
        {
            case Aero:
            {
                ClearWindDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffAero, "疾风DoT", 30_000, tickPotency: 30, snapMods);
                break;
            }

            case AeroII:
            {
                ClearWindDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffAeroII, "烈风DoT", 30_000, tickPotency: 50, snapMods);
                break;
            }

            case Dia:
            {
                ClearWindDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                var tickPotency = lv >= 94 ? 85.0 : 65.0;
                world.ApplyTargetDot(DebuffDia, "天辉DoT", 30_000, tickPotency, snapMods);
                break;
            }

            case AfflatusSolace:
            case AfflatusRapture:
                world.AddPrimaryGauge(-1);
                if (lv >= 74)
                {
                    if (world.SecondaryGauge < 3)
                        world.SecondaryGauge++;
                    else
                        world.GaugeOvercapTotal++;
                }
                break;

            case AfflatusMisery:
                world.SecondaryGauge = 0;
                break;

            case GlareIV:
                world.ConsumeSelfStatusStack(BuffSacredSight);
                break;

            case PresenceOfMind:
                world.ApplySelfStatus(BuffPresenceOfMind, "神速咏唱", 15_000, initialGraceMs: 600);
                if (world.SelfStatuses.TryGetValue(BuffPresenceOfMind, out var pomStatus))
                    pomStatus.HastePercent = 20.0;
                if (lv >= 92)
                    world.ApplySelfStatus(BuffSacredSight, "闪飒预备", 30_000, stacks: 3, initialGraceMs: 600);
                break;

            case Assize:
                world.AddMp(500); // 恢复最大魔力的 5%
                break;

            case ThinAir:
                world.ApplySelfStatus(BuffThinAir, "无中生有", 12_000, stacks: 1, initialGraceMs: 300);
                break;

            case PlenaryIndulgence:
                world.ApplySelfStatus(BuffConfession, "告解", 10_000, initialGraceMs: 300);
                break;

            case Temperance:
                world.ApplySelfStatus(BuffTemperance, "节制", 20_000, initialGraceMs: 300);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffDivineCaressReady, "神爱抚预备", 30_000, initialGraceMs: 300);
                break;

            case DivineCaress:
                world.SelfStatuses.Remove(BuffDivineCaressReady);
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
            MaxCharges: maxCharges);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // WHM 全部状态、DoT 与资源结算已在 Snapshot 提交。
    }

    public void OnServerTick(SimWorld world)
    {
        if (world.HasSelfStatus(BuffLucidDreaming))
            world.AddMp(550);

        if (world.Stats.Level < 52)
            return;

        if (world.PrimaryGauge >= 3)
        {
            world.SetJobInt(KeyLilyTimerMs, 0);
            return;
        }

        var timer = world.GetJobInt(KeyLilyTimerMs) + 3_000;
        if (timer >= 20_000)
        {
            world.AddPrimaryGauge(1);
            timer = world.PrimaryGauge >= 3 ? 0 : timer - 20_000;
        }

        world.SetJobInt(KeyLilyTimerMs, timer);
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var lv = world.Stats.Level;
        var targets = world.CurrentTargetCount;

        if (isGcdWindow)
        {
            if (CanExecute(world, GlareIV, out _))
                list.Add(GlareIV);

            if (CanExecute(world, AfflatusMisery, out _))
                list.Add(AfflatusMisery);

            var dotRemainMs = GetActiveDotRemainMs(world);
            if (dotRemainMs <= 4_500 && CanExecute(world, Aero, out _))
                list.Add(ResolveAdjustedActionId(world, Aero));

            if (world.PrimaryGauge > 0 && world.SecondaryGauge < 3)
            {
                var lilySpender = lv >= 76 ? AfflatusRapture : AfflatusSolace;
                if (CanExecute(world, lilySpender, out _))
                    list.Add(lilySpender);
            }

            if (targets >= 3 && CanExecute(world, Holy, out _))
                list.Add(ResolveAdjustedActionId(world, Holy));
            else if (CanExecute(world, Stone, out _))
                list.Add(ResolveAdjustedActionId(world, Stone));
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, PresenceOfMind, out _)) list.Add(PresenceOfMind);
            if (CanExecute(world, Assize, out _)) list.Add(Assize);
            if (world.Mp <= 7_500 && CanExecute(world, LucidDreaming, out _)) list.Add(LucidDreaming);
            if (world.Mp <= 4_000 && CanExecute(world, ThinAir, out _)) list.Add(ThinAir);
            if (CanExecute(world, Swiftcast, out _)) list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        var lv = world.Stats.Level;
        var miseryPotency = lv >= 94 ? 1400.0 : 1240.0;
        var fillerPotency = lv >= 94 ? 350.0 : 310.0;

        // 3 朵治疗百合 -> 3 朵血百合 -> 1 苦难之心（4 GCD 换 1400p，均摊 350p/GCD，在团辅窗内更高）
        double val = world.SecondaryGauge * (miseryPotency / 3.0);
        val += world.PrimaryGauge * (miseryPotency / 4.0);
        val += world.GetSelfStatusStacks(BuffSacredSight) * System.Math.Max(0.0, 640.0 - fillerPotency);

        var dotTick = lv >= 94 ? 85.0 : lv >= 72 ? 65.0 : lv >= 46 ? 50.0 : 30.0;
        val += (GetActiveDotRemainMs(world) / 3_000.0) * dotTick;
        return val;
    }

    private static int GetBaseMpCost(uint actionId) => actionId switch
    {
        Stone or StoneII or Aero or AeroII => 200,
        StoneIII => 300,
        StoneIV or Glare or GlareIII or Dia or Holy or HolyIII or Cure or Regen or Esuna => 400,
        Medica => 900,
        CureII or MedicaII or MedicaIII => 1_000,
        CureIII => 1_500,
        Raise => 2_400,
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

    private static void ClearWindDots(SimWorld world)
    {
        world.TargetStatuses.Remove(DebuffAero);
        world.TargetStatuses.Remove(DebuffAeroII);
        world.TargetStatuses.Remove(DebuffDia);
    }

    private static long GetActiveDotRemainMs(SimWorld world)
    {
        return System.Math.Max(
            world.GetTargetStatusRemainMs(DebuffDia),
            System.Math.Max(
                world.GetTargetStatusRemainMs(DebuffAeroII),
                world.GetTargetStatusRemainMs(DebuffAero)));
    }
}
