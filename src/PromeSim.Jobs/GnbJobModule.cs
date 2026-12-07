using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 绝枪战士 (GNB, JobId=37) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/gnb.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class GnbJobModule : IJobModule
{
    public const uint KeenEdge = 16137;
    public const uint BrutalShell = 16139;
    public const uint SolidBarrel = 16145;
    public const uint DemonSlice = 16141;
    public const uint DemonSlaughter = 16149;
    public const uint LightningShot = 16143;
    public const uint BurstStrike = 16162;
    public const uint FatedCircle = 16163;
    public const uint GnashingFang = 16146;
    public const uint SavageClaw = 16147;
    public const uint WickedTalon = 16150;
    public const uint SonicBreak = 16153;
    public const uint DoubleDown = 25760;
    public const uint ReignOfBeasts = 36937;
    public const uint NobleBlood = 36938;
    public const uint LionHeart = 36939;

    public const uint NoMercy = 16138;
    public const uint Bloodfest = 16164;
    public const uint DangerZone = 16144;
    public const uint BlastingZone = 16165;
    public const uint BowShock = 16159;
    public const uint Continuation = 16155;
    public const uint JugularRip = 16156;
    public const uint AbdomenTear = 16157;
    public const uint EyeGouge = 16158;
    public const uint Hypervelocity = 25759;
    public const uint FatedBrand = 36936;
    public const uint Trajectory = 36934;
    public const uint RoyalGuard = 16142;
    public const uint ReleaseRoyalGuard = 32068;
    public const uint Camouflage = 16140;
    public const uint Nebula = 16148;
    public const uint GreatNebula = 36935;
    public const uint Aurora = 16151;
    public const uint Superbolide = 16152;
    public const uint HeartOfLight = 16160;
    public const uint HeartOfStone = 16161;
    public const uint HeartOfCorundum = 25758;
    public const uint Provoke = 7533;
    public const uint Rampart = 7531;
    public const uint Reprisal = 7535;

    public const uint BuffNoMercy = 1831;
    public const uint BuffCamouflage = 1832;
    public const uint BuffRoyalGuard = 1833;
    public const uint BuffNebula = 1834;
    public const uint BuffAurora = 1835;
    public const uint BuffSuperbolide = 1836;
    public const uint DebuffSonicBreak = 1837;
    public const uint DebuffBowShock = 1838;
    public const uint BuffHeartOfLight = 1839;
    public const uint BuffHeartOfStone = 1840;
    public const uint BuffReadyToRip = 1842;
    public const uint BuffReadyToTear = 1843;
    public const uint BuffReadyToGouge = 1844;
    public const uint BuffBrutalShell = 1898;
    public const uint BuffHeartOfCorundum = 2683;
    public const uint BuffReadyToBlast = 3041;
    public const uint BuffGreatNebula = 3838;
    public const uint BuffReadyToRaze = 3839;
    public const uint BuffReadyToReign = 3840;
    public const uint BuffReadyToBreak = 3886;
    public const uint BuffBloodfest = 5051;

    private const string AmmoComboTimerKey = "gnb_ammo_combo";

    public byte JobId => 37;
    public string JobAbbreviation => "GNB";

    private static int GetBaseAmmoMax(int level) => level >= 88 ? 3 : 2;

    private static void SyncAmmoCap(SimWorld world)
    {
        var baseMax = GetBaseAmmoMax(world.Stats.Level);
        var cap = world.HasSelfStatus(BuffBloodfest) ? baseMax * 2 : baseMax;
        world.PrimaryGaugeMax = cap;
        if (world.PrimaryGauge > cap)
            world.PrimaryGauge = cap;
        if (world.JobComboStage != 0 && world.GetJobTimerRemainMs(AmmoComboTimerKey) <= 0)
            world.JobComboStage = 0;
    }

    private static int ResolveIndependentGcdRecastMs(SimWorld world, int baseRecastMs)
        => FfxivDamageMath.ComputeGcdMs(baseRecastMs, world.Stats.SkillSpeed, world.Stats.Level, world.GetTotalHastePercent(), world.Snapshot);

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;
        world.PrimaryGaugeMax = GetBaseAmmoMax(world.Stats.Level);
        world.JobComboStage = 0; // 0=无, 1=待猛兽爪, 2=待凶禽爪, 3=待支配之心, 4=待终结之心
        world.SetJobTimerMs(AmmoComboTimerKey, 0);
        world.GetCooldownGroup(8, ResolveIndependentGcdRecastMs(world, 30_000), 2); // 烈牙 2 层
        world.GetCooldownGroup(9, 30_000, 2); // 弹道 2 层
        world.GetCooldownGroup(20, 60_000, ResolveEffectiveMaxCharges(world, Aurora)); // 极光
    }

    public void OnServerTick(SimWorld world)
    {
        SyncAmmoCap(world);
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        SyncAmmoCap(world);
        var lv = world.Stats.Level;

        if (rawActionId is DangerZone or BlastingZone)
            return lv >= 80 ? BlastingZone : DangerZone;

        if (rawActionId is Nebula or GreatNebula)
            return lv >= 92 ? GreatNebula : Nebula;

        if (rawActionId is HeartOfStone or HeartOfCorundum)
            return lv >= 82 ? HeartOfCorundum : HeartOfStone;

        if (rawActionId == GnashingFang)
        {
            return world.JobComboStage switch
            {
                1 => SavageClaw,
                2 => WickedTalon,
                _ => GnashingFang,
            };
        }

        if (rawActionId == ReignOfBeasts && lv >= 100)
        {
            return world.JobComboStage switch
            {
                3 => NobleBlood,
                4 => LionHeart,
                _ => ReignOfBeasts,
            };
        }

        if (rawActionId == Continuation)
        {
            if (world.HasSelfStatus(BuffReadyToRip)) return JugularRip;
            if (world.HasSelfStatus(BuffReadyToTear)) return AbdomenTear;
            if (world.HasSelfStatus(BuffReadyToGouge)) return EyeGouge;
            if (lv >= 86 && world.HasSelfStatus(BuffReadyToBlast)) return Hypervelocity;
            if (lv >= 96 && world.HasSelfStatus(BuffReadyToRaze)) return FatedBrand;
            return Continuation;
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
            KeenEdge => lv >= 1,
            NoMercy => lv >= 2,
            BrutalShell => lv >= 4,
            Camouflage => lv >= 6,
            Rampart => lv >= 8,
            DemonSlice or RoyalGuard or ReleaseRoyalGuard => lv >= 10,
            LightningShot or Provoke => lv >= 15,
            DangerZone => lv >= 18,
            Reprisal => lv >= 22,
            SolidBarrel => lv >= 26,
            BurstStrike => lv >= 30,
            Nebula => lv >= 38,
            DemonSlaughter => lv >= 40,
            Aurora => lv >= 45,
            Superbolide => lv >= 50,
            SonicBreak => lv >= 54,
            Trajectory => lv >= 56,
            GnashingFang or SavageClaw or WickedTalon => lv >= 60,
            BowShock => lv >= 62,
            HeartOfLight => lv >= 64,
            HeartOfStone => lv >= 68,
            Continuation or JugularRip or AbdomenTear or EyeGouge => lv >= 70,
            FatedCircle => lv >= 72,
            Bloodfest => lv >= 76,
            BlastingZone => lv >= 80,
            HeartOfCorundum => lv >= 82,
            Hypervelocity => lv >= 86,
            DoubleDown => lv >= 90,
            GreatNebula => lv >= 92,
            FatedBrand => lv >= 96,
            ReignOfBeasts or NobleBlood or LionHeart => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecute(SimWorld world, uint rawActionId, out string reason)
    {
        SyncAmmoCap(world);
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

            if (rule.CooldownGroup != SimWorld.GcdCooldownGroup)
            {
                var maxChg = rule.ResolveMaxCharges(world.Stats.Level);
                var indepRecast = ResolveIndependentGcdRecastMs(world, rule.BaseRecastMs);
                var cd = world.GetCooldownGroup(rule.CooldownGroup, indepRecast, maxChg);
                if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
                {
                    reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                    return false;
                }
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
            case BurstStrike:
            case FatedCircle:
            case GnashingFang:
                if (world.PrimaryGauge < 1)
                {
                    reason = $"晶壤不足 1 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case DoubleDown:
                if (world.PrimaryGauge < 2)
                {
                    reason = $"晶壤不足 2 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case SavageClaw:
                if (world.JobComboStage != 1)
                {
                    reason = "未处于猛兽爪连击阶段";
                    return false;
                }
                break;

            case WickedTalon:
                if (world.JobComboStage != 2)
                {
                    reason = "未处于凶禽爪连击阶段";
                    return false;
                }
                break;

            case SonicBreak:
                if (!world.HasSelfStatus(BuffReadyToBreak))
                {
                    reason = "缺少音速破预备状态 (3886)";
                    return false;
                }
                break;

            case ReignOfBeasts:
                if (!world.HasSelfStatus(BuffReadyToReign))
                {
                    reason = "缺少心有灵狮状态 (3840)";
                    return false;
                }
                break;

            case NobleBlood:
                if (world.JobComboStage != 3)
                {
                    reason = "未处于支配之心连击阶段";
                    return false;
                }
                break;

            case LionHeart:
                if (world.JobComboStage != 4)
                {
                    reason = "未处于终结之心连击阶段";
                    return false;
                }
                break;

            case Continuation:
                reason = "当前无可触发的续剑派生";
                return false;

            case JugularRip:
                if (!world.HasSelfStatus(BuffReadyToRip))
                {
                    reason = "缺少撕喉预备 (1842)";
                    return false;
                }
                break;

            case AbdomenTear:
                if (!world.HasSelfStatus(BuffReadyToTear))
                {
                    reason = "缺少裂膛预备 (1843)";
                    return false;
                }
                break;

            case EyeGouge:
                if (!world.HasSelfStatus(BuffReadyToGouge))
                {
                    reason = "缺少穿目预备 (1844)";
                    return false;
                }
                break;

            case Hypervelocity:
                if (!world.HasSelfStatus(BuffReadyToBlast))
                {
                    reason = "缺少超高速预备 (3041)";
                    return false;
                }
                break;

            case FatedBrand:
                if (!world.HasSelfStatus(BuffReadyToRaze))
                {
                    reason = "缺少命运之印预备 (3839)";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    private static void ClearContinuationReadyStatuses(SimWorld world)
    {
        world.SelfStatuses.Remove(BuffReadyToRip);
        world.SelfStatuses.Remove(BuffReadyToTear);
        world.SelfStatuses.Remove(BuffReadyToGouge);
        world.SelfStatuses.Remove(BuffReadyToBlast);
        world.SelfStatuses.Remove(BuffReadyToRaze);
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        SyncAmmoCap(world);
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知绝枪战士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        var rawPotency = rule.ResolvePotency(lv, comboMatched);

        // FFXIV 规则：发动任意战技 (Weaponskill) 均会清除尚未打出的续剑预备状态
        if (rule.IsGcd)
            ClearContinuationReadyStatuses(world);

        // 独立冷却战技（烈牙 CdGrp=8、倍攻 CdGrp=13）在此消耗自身独立冷却组；GCD 冷却组由 SimulationEngine 统一提交
        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var maxChg = rule.ResolveMaxCharges(lv);
            var indepRecast = ResolveIndependentGcdRecastMs(world, rule.BaseRecastMs);
            world.GetCooldownGroup(rule.CooldownGroup, indepRecast, maxChg).ConsumeCharge(world.NowMs, indepRecast, maxChg);
        }

        switch (actionId)
        {
            case BrutalShell:
                if (comboMatched && lv >= 52)
                    world.ApplySelfStatus(BuffBrutalShell, "残暴弹", 30_000, initialGraceMs: 600);
                break;

            case SolidBarrel:
                if (comboMatched && lv >= 30)
                    world.AddPrimaryGauge(1);
                break;

            case DemonSlaughter:
                if (comboMatched && lv >= 40)
                    world.AddPrimaryGauge(1);
                break;

            case BurstStrike:
                world.AddPrimaryGauge(-1);
                if (lv >= 86)
                    world.ApplySelfStatus(BuffReadyToBlast, "超高速预备", 10_000, initialGraceMs: 600);
                break;

            case FatedCircle:
                world.AddPrimaryGauge(-1);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffReadyToRaze, "命运之印预备", 10_000, initialGraceMs: 600);
                break;

            case GnashingFang:
                world.AddPrimaryGauge(-1);
                world.JobComboStage = 1;
                world.SetJobTimerMs(AmmoComboTimerKey, 30_000);
                if (lv >= 70)
                    world.ApplySelfStatus(BuffReadyToRip, "撕喉预备", 10_000, initialGraceMs: 600);
                break;

            case SavageClaw:
                world.JobComboStage = 2;
                world.SetJobTimerMs(AmmoComboTimerKey, 30_000);
                if (lv >= 70)
                    world.ApplySelfStatus(BuffReadyToTear, "裂膛预备", 10_000, initialGraceMs: 600);
                break;

            case WickedTalon:
                world.JobComboStage = 0;
                world.SetJobTimerMs(AmmoComboTimerKey, 0);
                if (lv >= 70)
                    world.ApplySelfStatus(BuffReadyToGouge, "穿目预备", 10_000, initialGraceMs: 600);
                break;

            case DoubleDown:
                world.AddPrimaryGauge(-2);
                break;

            case SonicBreak:
            {
                world.SelfStatuses.Remove(BuffReadyToBreak);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffSonicBreak, "音速破DoT", 15_000, tickPotency: 120, snapMods);
                break;
            }

            case ReignOfBeasts:
                world.SelfStatuses.Remove(BuffReadyToReign);
                world.JobComboStage = 3;
                world.SetJobTimerMs(AmmoComboTimerKey, 30_000);
                break;

            case NobleBlood:
                world.JobComboStage = 4;
                world.SetJobTimerMs(AmmoComboTimerKey, 30_000);
                break;

            case LionHeart:
                world.JobComboStage = 0;
                world.SetJobTimerMs(AmmoComboTimerKey, 0);
                break;

            case NoMercy:
                world.ApplySelfStatus(BuffNoMercy, "无情", 20_000, damageMultiplier: 1.20, initialGraceMs: 600);
                if (lv >= 54)
                    world.ApplySelfStatus(BuffReadyToBreak, "音速破预备", 30_000, initialGraceMs: 600);
                break;

            case Bloodfest:
            {
                world.ApplySelfStatus(BuffBloodfest, "血壤", 30_000, initialGraceMs: 600);
                SyncAmmoCap(world);
                world.AddPrimaryGauge(lv >= 88 ? 3 : 2);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffReadyToReign, "心有灵狮", 30_000, initialGraceMs: 600);
                break;
            }

            case BowShock:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffBowShock, "弓形冲波DoT", 15_000, tickPotency: 60, snapMods);
                break;
            }

            case JugularRip:
                world.SelfStatuses.Remove(BuffReadyToRip);
                break;

            case AbdomenTear:
                world.SelfStatuses.Remove(BuffReadyToTear);
                break;

            case EyeGouge:
                world.SelfStatuses.Remove(BuffReadyToGouge);
                break;

            case Hypervelocity:
                world.SelfStatuses.Remove(BuffReadyToBlast);
                break;

            case FatedBrand:
                world.SelfStatuses.Remove(BuffReadyToRaze);
                break;

            case RoyalGuard:
                world.ApplySelfStatus(BuffRoyalGuard, "王室亲卫", 3_600_000);
                break;

            case ReleaseRoyalGuard:
                world.SelfStatuses.Remove(BuffRoyalGuard);
                break;

            case Camouflage:
                world.ApplySelfStatus(BuffCamouflage, "伪装", 20_000);
                break;

            case Nebula:
                world.ApplySelfStatus(BuffNebula, "星云", 15_000);
                break;

            case GreatNebula:
                world.ApplySelfStatus(BuffGreatNebula, "大星云", 15_000);
                break;

            case Aurora:
                world.ApplySelfStatus(BuffAurora, "极光", 18_000);
                break;

            case Superbolide:
                world.ApplySelfStatus(BuffSuperbolide, "超火流星", 10_000);
                break;

            case HeartOfLight:
                world.ApplySelfStatus(BuffHeartOfLight, "光之心", 15_000);
                break;

            case HeartOfStone:
                world.ApplySelfStatus(BuffHeartOfStone, "石之心", 7_000);
                break;

            case HeartOfCorundum:
                world.ApplySelfStatus(BuffHeartOfCorundum, "刚玉之心", 8_000);
                break;
        }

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
            CastMs: rule.CastMs,
            CooldownGroup: rule.CooldownGroup,
            RecastMs: recastMs,
            MaxCharges: maxCharges);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        if (isGcdWindow)
        {
            if (world.JobComboStage is 1 or 2 && CanExecute(world, GnashingFang, out _))
                list.Add(GnashingFang);
            if (world.JobComboStage is 3 or 4 && CanExecute(world, ReignOfBeasts, out _))
                list.Add(ReignOfBeasts);
            if (CanExecute(world, DoubleDown, out _)) list.Add(DoubleDown);
            if (CanExecute(world, SonicBreak, out _)) list.Add(SonicBreak);
            if (world.JobComboStage == 0 && CanExecute(world, GnashingFang, out _)) list.Add(GnashingFang);
            if (world.JobComboStage == 0 && CanExecute(world, ReignOfBeasts, out _)) list.Add(ReignOfBeasts);
            if (CanExecute(world, BurstStrike, out _)) list.Add(BurstStrike);

            if (world.LastComboActionId == BrutalShell && world.NowMs < world.ComboExpiresAtMs)
                list.Add(SolidBarrel);
            else if (world.LastComboActionId == KeenEdge && world.NowMs < world.ComboExpiresAtMs)
                list.Add(BrutalShell);
            else
                list.Add(KeenEdge);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, Continuation, out _)) list.Add(Continuation);
            if (CanExecute(world, NoMercy, out _)) list.Add(NoMercy);
            if (CanExecute(world, Bloodfest, out _)) list.Add(Bloodfest);
            if (CanExecute(world, DangerZone, out _)) list.Add(DangerZone);
            if (CanExecute(world, BowShock, out _)) list.Add(BowShock);
        }
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 320.0;
        if (world.HasSelfStatus(BuffReadyToBreak)) val += 500.0;
        if (world.HasSelfStatus(BuffReadyToReign)) val += 1400.0;
        if (world.JobComboStage == 1) val += 450.0;
        if (world.JobComboStage == 2) val += 300.0;
        if (world.JobComboStage == 3) val += 900.0;
        if (world.JobComboStage == 4) val += 500.0;
        if (world.HasSelfStatus(BuffReadyToRip)) val += 220.0;
        if (world.HasSelfStatus(BuffReadyToTear)) val += 260.0;
        if (world.HasSelfStatus(BuffReadyToGouge)) val += 300.0;
        if (world.HasSelfStatus(BuffReadyToBlast)) val += 180.0;
        return val;
    }
}
