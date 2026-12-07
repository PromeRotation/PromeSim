using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 武士 (SAM, JobId=34) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/sam.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class SamJobModule : IJobModule
{
    public const uint Hakaze = 7477;
    public const uint Gyofu = 36963;
    public const uint Jinpu = 7478;
    public const uint Shifu = 7479;
    public const uint Yukikaze = 7480;
    public const uint Gekko = 7481;
    public const uint Kasha = 7482;
    public const uint Fuga = 7483;
    public const uint Fuko = 25780;
    public const uint Mangetsu = 7484;
    public const uint Oka = 7485;
    public const uint Enpi = 7486;

    public const uint Iaijutsu = 7867;
    public const uint Higanbana = 7489;
    public const uint TenkaGoken = 7488;
    public const uint MidareSetsugekka = 7487;
    public const uint TendoGoken = 36965;
    public const uint TendoSetsugekka = 36966;

    public const uint TsubameGaeshi = 16483;
    public const uint KaeshiGoken = 16485;
    public const uint KaeshiSetsugekka = 16486;
    public const uint TendoKaeshiGoken = 36967;
    public const uint TendoKaeshiSetsugekka = 36968;

    public const uint OgiNamikiri = 25781;
    public const uint KaeshiNamikiri = 25782;

    public const uint HissatsuShinten = 7490;
    public const uint HissatsuKyuten = 7491;
    public const uint HissatsuGyoten = 7492;
    public const uint HissatsuYaten = 7493;
    public const uint HissatsuGuren = 7496;
    public const uint HissatsuSenei = 16481;
    public const uint Ikishoten = 16482;
    public const uint Shoha = 16487;
    public const uint Zanshin = 36964;
    public const uint MeikyoShisui = 7499;
    public const uint Hagakure = 7495;
    public const uint Meditate = 7497;
    public const uint ThirdEye = 7498;
    public const uint Tengentsu = 36962;
    public const uint TrueNorth = 7546;
    public const uint Feint = 7549;
    public const uint SecondWind = 7541;
    public const uint Bloodbath = 7542;

    public const uint DebuffHiganbana = 1228;
    public const uint BuffMeditate = 1231;
    public const uint BuffThirdEye = 1232;
    public const uint BuffMeikyoShisui = 1233;
    public const uint BuffEnhancedEnpi = 1236;
    public const uint BuffTrueNorth = 1250;
    public const uint BuffFugetsu = 1298;
    public const uint BuffFuka = 1299;
    public const uint BuffOgiNamikiriReady = 2959;
    public const uint BuffTsubameGaeshiReady = 3852;
    public const uint BuffTengentsu = 3853;
    public const uint BuffZanshinReady = 3855;
    public const uint BuffTendo = 3856;

    public const string SenKey = "sam_sen";
    private const string LastIaijutsuKey = "sam_last_iaijutsu";
    private const string KaeshiNamikiriTimerKey = "sam_kaeshi_namikiri";

    public const int SenYuki = 1;
    public const int SenMoon = 2;
    public const int SenHana = 4;

    public byte JobId => 34;
    public string JobAbbreviation => "SAM";

    private static int GetSenCount(SimWorld world)
    {
        var mask = world.GetJobInt(SenKey);
        return ((mask & SenYuki) != 0 ? 1 : 0)
             + ((mask & SenMoon) != 0 ? 1 : 0)
             + ((mask & SenHana) != 0 ? 1 : 0);
    }

    private static void AddSen(SimWorld world, int senBit)
    {
        world.SetJobInt(SenKey, world.GetJobInt(SenKey) | senBit);
    }

    private static void ApplyFugetsu(SimWorld world, int lv)
    {
        var mult = lv >= 78 ? 1.13 : 1.10;
        world.ApplySelfStatus(BuffFugetsu, "风月", 40_000, damageMultiplier: mult, initialGraceMs: 600);
    }

    private static void ApplyFuka(SimWorld world, int lv)
    {
        world.ApplySelfStatus(BuffFuka, "风花", 40_000, initialGraceMs: 600);
        world.SelfStatuses[BuffFuka].HastePercent = lv >= 78 ? 13.0 : 10.0;
    }

    private static int ResolveSeneiGurenRecastMs(int lv) => lv >= 94 ? 60_000 : 120_000;

    private static int ComputeScaledCastMs(SimWorld world, int baseCastMs)
    {
        if (baseCastMs <= 0)
            return 0;
        var lc = FfxivDamageMath.ResolveLevelConstants(world.Stats.Level, world.Snapshot);
        var speedScalar = 1000.0 - System.Math.Floor(130.0 * System.Math.Max(0, world.Stats.SkillSpeed - lc.Sub) / lc.Div);
        var c1 = System.Math.Floor(speedScalar * baseCastMs / 1000.0);
        var c2 = System.Math.Floor(c1 * (100.0 - world.GetTotalHastePercent()) / 100.0);
        return System.Math.Max(100, (int)(System.Math.Floor(c2 / 10.0) * 10.0));
    }

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;      // 剑气 0-100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0;    // 剑压 0-3
        world.SetJobInt(SenKey, 0);
        world.SetJobInt(LastIaijutsuKey, 0);
        world.SetJobTimerMs(KaeshiNamikiriTimerKey, 0);
        world.GetCooldownGroup(19, 55_000, ResolveEffectiveMaxCharges(world, MeikyoShisui));
        world.GetCooldownGroup(46, 45_000, 2); // 真北 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is Hakaze or Gyofu)
            return lv >= 92 ? Gyofu : Hakaze;

        if (rawActionId is Fuga or Fuko)
            return lv >= 86 ? Fuko : Fuga;

        if (rawActionId is ThirdEye or Tengentsu)
            return lv >= 82 ? Tengentsu : ThirdEye;

        if (rawActionId == Iaijutsu)
        {
            var senCount = GetSenCount(world);
            if (senCount == 1)
                return Higanbana;
            if (senCount == 2)
                return lv >= 100 && world.HasSelfStatus(BuffTendo) ? TendoGoken : TenkaGoken;
            if (senCount >= 3)
                return lv >= 100 && world.HasSelfStatus(BuffTendo) ? TendoSetsugekka : MidareSetsugekka;
            return Iaijutsu;
        }

        if (rawActionId == TsubameGaeshi)
        {
            if (world.HasSelfStatus(BuffTsubameGaeshiReady))
            {
                return world.GetJobInt(LastIaijutsuKey) switch
                {
                    1 => KaeshiGoken,
                    2 => KaeshiSetsugekka,
                    3 => TendoKaeshiGoken,
                    4 => TendoKaeshiSetsugekka,
                    _ => TsubameGaeshi,
                };
            }
            return TsubameGaeshi;
        }

        if (rawActionId == OgiNamikiri && world.GetJobTimerRemainMs(KaeshiNamikiriTimerKey) > 0)
            return KaeshiNamikiri;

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
            Hakaze => lv >= 1,
            Jinpu => lv >= 4,
            ThirdEye => lv >= 6,
            SecondWind => lv >= 8,
            Bloodbath => lv >= 12,
            Enpi => lv >= 15,
            Shifu => lv >= 18,
            Feint => lv >= 22,
            Fuga => lv >= 26,
            Gekko or Iaijutsu or Higanbana => lv >= 30,
            Mangetsu => lv >= 35,
            Kasha or TenkaGoken => lv >= 40,
            Oka => lv >= 45,
            Yukikaze or MidareSetsugekka or MeikyoShisui or TrueNorth => lv >= 50,
            HissatsuShinten => lv >= 52,
            HissatsuGyoten => lv >= 54,
            HissatsuYaten => lv >= 56,
            Meditate => lv >= 60,
            HissatsuKyuten => lv >= 62,
            Hagakure or Ikishoten => lv >= 68,
            HissatsuGuren => lv >= 70,
            HissatsuSenei => lv >= 72,
            TsubameGaeshi or KaeshiGoken or KaeshiSetsugekka => lv >= 74,
            Shoha => lv >= 80,
            Tengentsu => lv >= 82,
            Fuko => lv >= 86,
            OgiNamikiri or KaeshiNamikiri => lv >= 90,
            Gyofu => lv >= 92,
            Zanshin => lv >= 96,
            TendoGoken or TendoSetsugekka or TendoKaeshiGoken or TendoKaeshiSetsugekka => lv >= 100,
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
        }
        else
        {
            var maxChg = rule.ResolveMaxCharges(lv);
            var effRecast = actionId is HissatsuSenei or HissatsuGuren
                ? ResolveSeneiGurenRecastMs(lv)
                : rule.BaseRecastMs;
            var cd = world.GetCooldownGroup(rule.CooldownGroup, effRecast, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        switch (actionId)
        {
            case Iaijutsu:
                reason = "当前无闪，无法发动居合术";
                return false;

            case Higanbana:
                if (GetSenCount(world) != 1)
                {
                    reason = "彼岸花需要 1 闪";
                    return false;
                }
                break;

            case TenkaGoken:
                if (GetSenCount(world) != 2)
                {
                    reason = "天下五剑需要 2 闪";
                    return false;
                }
                break;

            case TendoGoken:
                if (GetSenCount(world) != 2 || !world.HasSelfStatus(BuffTendo))
                {
                    reason = "天道五剑需要 2 闪与天道状态";
                    return false;
                }
                break;

            case MidareSetsugekka:
                if (GetSenCount(world) < 3)
                {
                    reason = "纷乱雪月花需要 3 闪";
                    return false;
                }
                break;

            case TendoSetsugekka:
                if (GetSenCount(world) < 3 || !world.HasSelfStatus(BuffTendo))
                {
                    reason = "天道雪月花需要 3 闪与天道状态";
                    return false;
                }
                break;

            case TsubameGaeshi:
                reason = "缺少燕回返预备状态 (3852)";
                return false;

            case KaeshiGoken:
            case KaeshiSetsugekka:
            case TendoKaeshiGoken:
            case TendoKaeshiSetsugekka:
                if (!world.HasSelfStatus(BuffTsubameGaeshiReady))
                {
                    reason = "缺少燕回返预备状态 (3852)";
                    return false;
                }
                break;

            case OgiNamikiri:
                if (!world.HasSelfStatus(BuffOgiNamikiriReady))
                {
                    reason = "缺少奥义斩浪预备状态 (2959)";
                    return false;
                }
                break;

            case KaeshiNamikiri:
                if (world.GetJobTimerRemainMs(KaeshiNamikiriTimerKey) <= 0)
                {
                    reason = "未处于回返斩浪窗口";
                    return false;
                }
                break;

            case HissatsuShinten:
            case HissatsuKyuten:
            case HissatsuSenei:
            case HissatsuGuren:
                if (world.PrimaryGauge < 25)
                {
                    reason = $"剑气不足 25 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case HissatsuGyoten:
            case HissatsuYaten:
                if (world.PrimaryGauge < 10)
                {
                    reason = $"剑气不足 10 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case Zanshin:
                if (!world.HasSelfStatus(BuffZanshinReady) || world.PrimaryGauge < 50)
                {
                    reason = $"缺少残心预备或剑气不足 50 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case Shoha:
                if (world.SecondaryGauge < 3)
                {
                    reason = $"剑压不足 3 档 (当前 {world.SecondaryGauge})";
                    return false;
                }
                break;

            case Ikishoten:
                if (!world.InCombat)
                {
                    reason = "意气冲天仅限战斗中使用";
                    return false;
                }
                break;

            case Hagakure:
                if (GetSenCount(world) <= 0)
                {
                    reason = "当前无闪，无法叶隐";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    private static bool IsComboMatched(SimWorld world, uint actionId, JobActionRule rule, bool hasMeikyo)
    {
        if (hasMeikyo && actionId is Jinpu or Shifu or Yukikaze or Gekko or Kasha or Mangetsu or Oka)
            return true;

        if (rule.ComboFromId == 0 || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
            return false;

        if (actionId is Jinpu or Shifu or Yukikaze)
            return world.LastComboActionId is Hakaze or Gyofu;

        if (actionId is Mangetsu or Oka)
            return world.LastComboActionId is Fuga or Fuko;

        return world.LastComboActionId == rule.ComboFromId;
    }

    private static bool ConsumesMeikyo(uint actionId) => actionId is
        Hakaze or Gyofu or Jinpu or Shifu or Yukikaze or Gekko or Kasha or Fuga or Fuko or Mangetsu or Oka;

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知武士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var hasMeikyo = world.HasSelfStatus(BuffMeikyoShisui);
        var comboMatched = IsComboMatched(world, actionId, rule, hasMeikyo);
        double rawPotency = rule.ResolvePotency(lv, comboMatched);

        // 默想状态下发动任何技能立即解除默想
        if (actionId != Meditate)
            world.SelfStatuses.Remove(BuffMeditate);

        if (ConsumesMeikyo(actionId) && hasMeikyo)
            world.ConsumeSelfStatusStack(BuffMeikyoShisui);

        switch (actionId)
        {
            case Hakaze:
            case Gyofu:
                if (lv >= 62)
                    world.AddPrimaryGauge(5);
                break;

            case Fuga:
                if (lv >= 62)
                    world.AddPrimaryGauge(5);
                break;

            case Fuko:
                world.AddPrimaryGauge(10);
                break;

            case Jinpu:
                if (comboMatched)
                {
                    ApplyFugetsu(world, lv);
                    if (lv >= 62)
                        world.AddPrimaryGauge(5);
                }
                break;

            case Shifu:
                if (comboMatched)
                {
                    ApplyFuka(world, lv);
                    if (lv >= 62)
                        world.AddPrimaryGauge(5);
                }
                break;

            case Yukikaze:
                if (comboMatched)
                {
                    AddSen(world, SenYuki);
                    if (lv >= 62) world.AddPrimaryGauge(15);
                    else if (lv >= 52) world.AddPrimaryGauge(10);
                }
                break;

            case Gekko:
                if (comboMatched)
                {
                    AddSen(world, SenMoon);
                    if (hasMeikyo)
                        ApplyFugetsu(world, lv);
                    if (lv >= 62) world.AddPrimaryGauge(10);
                    else if (lv >= 52) world.AddPrimaryGauge(5);
                }
                break;

            case Kasha:
                if (comboMatched)
                {
                    AddSen(world, SenHana);
                    if (hasMeikyo)
                        ApplyFuka(world, lv);
                    if (lv >= 62) world.AddPrimaryGauge(10);
                    else if (lv >= 52) world.AddPrimaryGauge(5);
                }
                break;

            case Mangetsu:
                if (comboMatched)
                {
                    ApplyFugetsu(world, lv);
                    AddSen(world, SenMoon);
                    if (lv >= 62) world.AddPrimaryGauge(10);
                    else if (lv >= 52) world.AddPrimaryGauge(5);
                }
                break;

            case Oka:
                if (comboMatched)
                {
                    ApplyFuka(world, lv);
                    AddSen(world, SenHana);
                    if (lv >= 62) world.AddPrimaryGauge(10);
                    else if (lv >= 52) world.AddPrimaryGauge(5);
                }
                break;

            case Enpi:
                if (world.SelfStatuses.Remove(BuffEnhancedEnpi))
                    rawPotency = lv >= 94 ? 270 : 260;
                if (lv >= 62) world.AddPrimaryGauge(10);
                else if (lv >= 52) world.AddPrimaryGauge(5);
                break;

            case Higanbana:
            {
                world.SetJobInt(SenKey, 0);
                if (lv >= 80 && world.InCombat)
                    world.SecondaryGauge = System.Math.Min(3, world.SecondaryGauge + 1);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffHiganbana, "彼岸花DoT", 60_000, tickPotency: lv >= 94 ? 50 : 45, snapMods);
                break;
            }

            case TenkaGoken:
                world.SetJobInt(SenKey, 0);
                world.SetJobInt(LastIaijutsuKey, 1);
                if (lv >= 74)
                    world.ApplySelfStatus(BuffTsubameGaeshiReady, "燕回返预备", 30_000, initialGraceMs: 600);
                if (lv >= 80 && world.InCombat)
                    world.SecondaryGauge = System.Math.Min(3, world.SecondaryGauge + 1);
                break;

            case MidareSetsugekka:
                world.SetJobInt(SenKey, 0);
                world.SetJobInt(LastIaijutsuKey, 2);
                if (lv >= 74)
                    world.ApplySelfStatus(BuffTsubameGaeshiReady, "燕回返预备", 30_000, initialGraceMs: 600);
                if (lv >= 80 && world.InCombat)
                    world.SecondaryGauge = System.Math.Min(3, world.SecondaryGauge + 1);
                break;

            case TendoGoken:
                world.SetJobInt(SenKey, 0);
                world.SelfStatuses.Remove(BuffTendo);
                world.SetJobInt(LastIaijutsuKey, 3);
                world.ApplySelfStatus(BuffTsubameGaeshiReady, "燕回返预备", 30_000, initialGraceMs: 600);
                if (world.InCombat)
                    world.SecondaryGauge = System.Math.Min(3, world.SecondaryGauge + 1);
                break;

            case TendoSetsugekka:
                world.SetJobInt(SenKey, 0);
                world.SelfStatuses.Remove(BuffTendo);
                world.SetJobInt(LastIaijutsuKey, 4);
                world.ApplySelfStatus(BuffTsubameGaeshiReady, "燕回返预备", 30_000, initialGraceMs: 600);
                if (world.InCombat)
                    world.SecondaryGauge = System.Math.Min(3, world.SecondaryGauge + 1);
                break;

            case KaeshiGoken:
            case KaeshiSetsugekka:
            case TendoKaeshiGoken:
            case TendoKaeshiSetsugekka:
                world.SelfStatuses.Remove(BuffTsubameGaeshiReady);
                world.SetJobInt(LastIaijutsuKey, 0);
                break;

            case OgiNamikiri:
                world.SelfStatuses.Remove(BuffOgiNamikiriReady);
                world.SetJobTimerMs(KaeshiNamikiriTimerKey, 30_000);
                if (world.InCombat)
                    world.SecondaryGauge = System.Math.Min(3, world.SecondaryGauge + 1);
                break;

            case KaeshiNamikiri:
                world.SetJobTimerMs(KaeshiNamikiriTimerKey, 0);
                break;

            case HissatsuShinten:
            case HissatsuKyuten:
            case HissatsuSenei:
            case HissatsuGuren:
                world.AddPrimaryGauge(-25);
                break;

            case HissatsuGyoten:
                world.AddPrimaryGauge(-10);
                break;

            case HissatsuYaten:
                world.AddPrimaryGauge(-10);
                world.ApplySelfStatus(BuffEnhancedEnpi, "燕飞效果提高", 15_000, initialGraceMs: 600);
                break;

            case Ikishoten:
                world.AddPrimaryGauge(50);
                if (lv >= 90)
                    world.ApplySelfStatus(BuffOgiNamikiriReady, "奥义斩浪预备", 30_000, initialGraceMs: 600);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffZanshinReady, "残心预备", 30_000, initialGraceMs: 600);
                break;

            case Shoha:
                world.SecondaryGauge = 0;
                break;

            case Zanshin:
                world.AddPrimaryGauge(-50);
                world.SelfStatuses.Remove(BuffZanshinReady);
                break;

            case MeikyoShisui:
                world.ApplySelfStatus(BuffMeikyoShisui, "明镜止水", 20_000, stacks: 3, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffTendo, "天道", 30_000, initialGraceMs: 600);
                break;

            case Hagakure:
            {
                var senCount = GetSenCount(world);
                world.SetJobInt(SenKey, 0);
                world.AddPrimaryGauge(senCount * 10);
                break;
            }

            case Meditate:
                world.ApplySelfStatus(BuffMeditate, "默想", 15_000);
                break;

            case ThirdEye:
                world.ApplySelfStatus(BuffThirdEye, "心眼", 4_000);
                break;

            case Tengentsu:
                world.ApplySelfStatus(BuffTengentsu, "天眼通", 4_000);
                break;

            case TrueNorth:
                world.ApplySelfStatus(BuffTrueNorth, "真北", 10_000);
                break;
        }

        world.UpdateComboState(rule, comboMatched);

        var baseCastMs = actionId is Higanbana or TenkaGoken or MidareSetsugekka or TendoGoken or TendoSetsugekka or OgiNamikiri
            ? (lv >= 74 ? 1300 : 1800)
            : rule.CastMs;
        var scaledCastMs = ComputeScaledCastMs(world, baseCastMs);

        var recastMs = rule.IsGcd
            ? world.BaseGcdMs
            : (actionId is HissatsuSenei or HissatsuGuren ? ResolveSeneiGurenRecastMs(lv) : rule.BaseRecastMs);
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
            CastMs: scaledCastMs,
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
            if (CanExecute(world, TsubameGaeshi, out _)) list.Add(TsubameGaeshi);
            if (CanExecute(world, OgiNamikiri, out _)) list.Add(OgiNamikiri);

            var senCount = GetSenCount(world);
            if (senCount == 3 && CanExecute(world, Iaijutsu, out _))
                list.Add(Iaijutsu);
            else if (senCount == 1 && world.GetTargetStatusRemainMs(DebuffHiganbana) < 8_000 && CanExecute(world, Iaijutsu, out _))
                list.Add(Iaijutsu);

            if (world.HasSelfStatus(BuffMeikyoShisui))
            {
                var sen = world.GetJobInt(SenKey);
                if ((sen & SenMoon) == 0 && CanExecute(world, Gekko, out _)) list.Add(Gekko);
                if ((sen & SenHana) == 0 && CanExecute(world, Kasha, out _)) list.Add(Kasha);
                if ((sen & SenYuki) == 0 && CanExecute(world, Yukikaze, out _)) list.Add(Yukikaze);
            }
            else if (world.LastComboActionId == Jinpu && world.NowMs < world.ComboExpiresAtMs)
            {
                list.Add(Gekko);
            }
            else if (world.LastComboActionId == Shifu && world.NowMs < world.ComboExpiresAtMs)
            {
                list.Add(Kasha);
            }
            else if (world.LastComboActionId is Hakaze or Gyofu && world.NowMs < world.ComboExpiresAtMs)
            {
                var sen = world.GetJobInt(SenKey);
                if ((sen & SenMoon) == 0) list.Add(Jinpu);
                if ((sen & SenHana) == 0) list.Add(Shifu);
                if ((sen & SenYuki) == 0) list.Add(Yukikaze);
                if (list.Count == 0) list.Add(Jinpu);
            }
            else
            {
                list.Add(Hakaze);
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, Ikishoten, out _)) list.Add(Ikishoten);
            if (CanExecute(world, Zanshin, out _)) list.Add(Zanshin);
            if (CanExecute(world, HissatsuSenei, out _)) list.Add(HissatsuSenei);
            if (CanExecute(world, Shoha, out _)) list.Add(Shoha);
            if (CanExecute(world, MeikyoShisui, out _)) list.Add(MeikyoShisui);
            if (CanExecute(world, HissatsuShinten, out _)) list.Add(HissatsuShinten);
        }
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 10.0; // 25 剑气 = 250 威
        val += world.SecondaryGauge * 213.0;    // 3 剑压 = 640 威
        val += GetSenCount(world) * 260.0;
        if (world.HasSelfStatus(BuffTsubameGaeshiReady)) val += 800.0;
        if (world.HasSelfStatus(BuffOgiNamikiriReady)) val += 1400.0;
        if (world.GetJobTimerRemainMs(KaeshiNamikiriTimerKey) > 0) val += 1000.0;
        if (world.HasSelfStatus(BuffZanshinReady)) val += 440.0;
        if (world.HasSelfStatus(BuffTendo)) val += 420.0;
        return val;
    }
}
