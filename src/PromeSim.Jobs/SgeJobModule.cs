using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 贤者 (SGE, JobId=40) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/sge.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class SgeJobModule : IJobModule
{
    public const uint Dosis = 24283;
    public const uint DosisII = 24306;
    public const uint DosisIII = 24312;
    public const uint Eukrasia = 24290;
    public const uint EukrasianDosis = 24293;
    public const uint EukrasianDosisII = 24308;
    public const uint EukrasianDosisIII = 24314;
    public const uint Dyskrasia = 24297;
    public const uint DyskrasiaII = 24315;
    public const uint EukrasianDyskrasia = 37032;
    public const uint Phlegma = 24289;
    public const uint PhlegmaII = 24307;
    public const uint PhlegmaIII = 24313;
    public const uint Toxikon = 24304;
    public const uint ToxikonII = 24316;
    public const uint Pneuma = 24318;

    public const uint Diagnosis = 24284;
    public const uint EukrasianDiagnosis = 24291;
    public const uint Prognosis = 24286;
    public const uint EukrasianPrognosis = 24292;
    public const uint EukrasianPrognosisII = 37034;
    public const uint Egeiro = 24287;

    public const uint Psyche = 37033;
    public const uint Rhizomata = 24309;
    public const uint Druochole = 24296;
    public const uint Kerachole = 24298;
    public const uint Ixochole = 24299;
    public const uint Taurochole = 24303;
    public const uint Kardia = 24285;
    public const uint Physis = 24288;
    public const uint PhysisII = 24302;
    public const uint Soteria = 24294;
    public const uint Icarus = 24295;
    public const uint Zoe = 24300;
    public const uint Pepsis = 24301;
    public const uint Haima = 24305;
    public const uint Holos = 24310;
    public const uint Panhaima = 24311;
    public const uint Krasis = 24317;
    public const uint Philosophia = 37035;

    public const uint LucidDreaming = 7562;
    public const uint Swiftcast = 7561;
    public const uint Surecast = 7559;
    public const uint Esuna = 7568;
    public const uint Rescue = 7571;

    public const uint BuffKardia = 2604;
    public const uint BuffEukrasia = 2606;
    public const uint BuffSoteria = 2610;
    public const uint BuffZoe = 2611;
    public const uint DebuffEukrasianDosis = 2614;
    public const uint DebuffEukrasianDosisII = 2615;
    public const uint DebuffEukrasianDosisIII = 2616;
    public const uint DebuffEukrasianDyskrasia = 3897;
    public const uint BuffPhilosophia = 3898;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffSwiftcast = 167;
    public const uint BuffSurecast = 160;

    public const string KeyAddersgallTimerMs = "sge_addersgall_ms";

    public byte JobId => 40;
    public string JobAbbreviation => "SGE";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 3;    // 蛇胆 0..3，开局满 3 豆
        world.PrimaryGaugeMax = 3;
        world.SecondaryGauge = 3;  // 蛇刺 0..3，开局满 3 层
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.SetJobInt(KeyAddersgallTimerMs, 0);

        world.GetCooldownGroup(14, 40_000, 2);  // 发炎 2 层，40s 充能
        world.GetCooldownGroup(23, 120_000, 1); // 魂灵风息 120s
        if (world.Stats.Level >= 4)
            world.ApplySelfStatus(BuffKardia, "心关", 3_600_000); // 开怪前已挂心关
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;
        var hasEukrasia = world.HasSelfStatus(BuffEukrasia);

        if (rawActionId is Dosis or DosisII or DosisIII)
        {
            if (hasEukrasia && lv >= 30)
            {
                return lv switch
                {
                    >= 82 => EukrasianDosisIII,
                    >= 72 => EukrasianDosisII,
                    _ => EukrasianDosis,
                };
            }

            return lv switch
            {
                >= 82 => DosisIII,
                >= 72 => DosisII,
                _ => Dosis,
            };
        }

        if (rawActionId is Dyskrasia or DyskrasiaII)
        {
            if (hasEukrasia && lv >= 82)
                return EukrasianDyskrasia;
            return lv >= 82 ? DyskrasiaII : Dyskrasia;
        }

        if (rawActionId is Phlegma or PhlegmaII or PhlegmaIII)
        {
            return lv switch
            {
                >= 82 => PhlegmaIII,
                >= 72 => PhlegmaII,
                _ => Phlegma,
            };
        }

        if (rawActionId is Toxikon or ToxikonII)
            return lv >= 82 ? ToxikonII : Toxikon;

        if (rawActionId == Diagnosis && hasEukrasia && lv >= 30)
            return EukrasianDiagnosis;

        if (rawActionId == Prognosis && hasEukrasia && lv >= 30)
            return lv >= 96 ? EukrasianPrognosisII : EukrasianPrognosis;

        if (rawActionId is Physis or PhysisII)
            return lv >= 60 ? PhysisII : Physis;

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
            Dosis => lv >= 1,
            Diagnosis => lv >= 2,
            Kardia => lv >= 4,
            Prognosis or Esuna => lv >= 10,
            Egeiro => lv >= 12,
            LucidDreaming => lv >= 14,
            Swiftcast => lv >= 18,
            Physis => lv >= 20,
            Phlegma => lv >= 26,
            Eukrasia or EukrasianDosis or EukrasianDiagnosis or EukrasianPrognosis => lv >= 30,
            Soteria => lv >= 35,
            Icarus => lv >= 40,
            Surecast => lv >= 44,
            Druochole => lv >= 45,
            Dyskrasia => lv >= 46,
            Rescue => lv >= 48,
            Kerachole => lv >= 50,
            Ixochole => lv >= 52,
            Zoe => lv >= 56,
            Pepsis => lv >= 58,
            PhysisII => lv >= 60,
            Taurochole => lv >= 62,
            Toxikon => lv >= 66,
            Haima => lv >= 70,
            DosisII or PhlegmaII or EukrasianDosisII => lv >= 72,
            Rhizomata => lv >= 74,
            Holos => lv >= 76,
            Panhaima => lv >= 80,
            DosisIII or PhlegmaIII or EukrasianDosisIII or DyskrasiaII or EukrasianDyskrasia or ToxikonII => lv >= 82,
            Krasis => lv >= 86,
            Pneuma => lv >= 90,
            Psyche => lv >= 92,
            EukrasianPrognosisII => lv >= 96,
            Philosophia => lv >= 100,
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

            // 独立冷却的 GCD 魔法（发炎 CdGrp=14 40s×2层、魂灵风息 CdGrp=23 120s）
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
            case Eukrasia:
                if (world.HasSelfStatus(BuffEukrasia))
                {
                    reason = "已处于均衡状态 (2606)";
                    return false;
                }
                break;

            case EukrasianDosis:
            case EukrasianDosisII:
            case EukrasianDosisIII:
            case EukrasianDyskrasia:
            case EukrasianDiagnosis:
            case EukrasianPrognosis:
            case EukrasianPrognosisII:
                if (!world.HasSelfStatus(BuffEukrasia))
                {
                    reason = "缺少均衡状态 (2606)";
                    return false;
                }
                break;

            case Toxikon:
            case ToxikonII:
                if (world.SecondaryGauge < 1)
                {
                    reason = "蛇刺不足 1";
                    return false;
                }
                break;

            case Druochole:
            case Kerachole:
            case Ixochole:
            case Taurochole:
                if (world.PrimaryGauge < 1)
                {
                    reason = "蛇胆不足 1";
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
            ?? throw new InvalidOperationException($"未知贤者技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var rawPotency = rule.ResolvePotency(lv, comboMatched: false);

        var mpCost = GetBaseMpCost(actionId);
        if (mpCost > 0)
            world.AddMp(-mpCost);

        // 拯救 (2610, 4 层) 在每次发动攻击魔法触发心关治疗时消耗 1 层
        if (actionId is Dosis or DosisII or DosisIII
            or EukrasianDosis or EukrasianDosisII or EukrasianDosisIII
            or Dyskrasia or DyskrasiaII or EukrasianDyskrasia
            or Phlegma or PhlegmaII or PhlegmaIII
            or Toxikon or ToxikonII or Pneuma)
        {
            world.ConsumeSelfStatusStack(BuffSoteria);
        }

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

        var effectiveRecastMs = ResolveEffectiveRecastMs(world, actionId, rule);
        var maxCharges = rule.ResolveMaxCharges(lv);

        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var ownCd = world.GetCooldownGroup(rule.CooldownGroup, effectiveRecastMs, maxCharges);
            ownCd.ConsumeCharge(world.NowMs, effectiveRecastMs, maxCharges);
        }

        switch (actionId)
        {
            case Eukrasia:
                world.ApplySelfStatus(BuffEukrasia, "均衡", 600_000);
                break;

            case EukrasianDosis:
            {
                world.SelfStatuses.Remove(BuffEukrasia);
                ClearEukrasianDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                var tickPotency = lv >= 64 ? 40.0 : lv >= 54 ? 35.0 : 30.0;
                world.ApplyTargetDot(DebuffEukrasianDosis, "均衡注药DoT", 30_000, tickPotency, snapMods);
                break;
            }

            case EukrasianDosisII:
            {
                world.SelfStatuses.Remove(BuffEukrasia);
                ClearEukrasianDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffEukrasianDosisII, "均衡注药IIDoT", 30_000, tickPotency: 60, snapMods);
                break;
            }

            case EukrasianDosisIII:
            {
                world.SelfStatuses.Remove(BuffEukrasia);
                ClearEukrasianDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                var tickPotency = lv >= 94 ? 90.0 : 80.0;
                world.ApplyTargetDot(DebuffEukrasianDosisIII, "均衡注药IIIDoT", 30_000, tickPotency, snapMods);
                break;
            }

            case EukrasianDyskrasia:
            {
                world.SelfStatuses.Remove(BuffEukrasia);
                ClearEukrasianDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffEukrasianDyskrasia, "均衡失衡DoT", 30_000, tickPotency: 40, snapMods);
                break;
            }

            case EukrasianDiagnosis:
            case EukrasianPrognosis:
            case EukrasianPrognosisII:
                world.SelfStatuses.Remove(BuffEukrasia);
                break;

            case Toxikon:
            case ToxikonII:
                world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 1);
                break;

            case Druochole:
            case Kerachole:
            case Ixochole:
            case Taurochole:
                world.AddPrimaryGauge(-1);
                world.AddMp(700); // 恢复最大魔力的 7%
                break;

            case Rhizomata:
                world.AddPrimaryGauge(1);
                break;

            case Kardia:
                world.ApplySelfStatus(BuffKardia, "心关", 600_000);
                break;

            case Soteria:
                world.ApplySelfStatus(BuffSoteria, "拯救", 15_000, stacks: 4, initialGraceMs: 300);
                break;

            case Zoe:
                world.ApplySelfStatus(BuffZoe, "活化", 30_000, stacks: 1, initialGraceMs: 300);
                break;

            case Philosophia:
                world.ApplySelfStatus(BuffPhilosophia, "智慧之爱", 20_000, initialGraceMs: 300);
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

        // 均衡 (1.0s) + 均衡系变化魔法 (1.5s) 合计严格 2.5s 固定复唱，不受咏速影响；其余 GCD 吃 BaseGcdMs
        int recastMs;
        if (actionId == Eukrasia)
            recastMs = 1_000;
        else if (IsEukrasianSpell(actionId))
            recastMs = 1_500;
        else if (rule.IsGcd)
            recastMs = world.BaseGcdMs;
        else
            recastMs = effectiveRecastMs;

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
        // SGE 状态、DoT 与资源结算均在 Snapshot 提交。
    }

    public void OnServerTick(SimWorld world)
    {
        if (world.HasSelfStatus(BuffLucidDreaming))
            world.AddMp(550);

        if (world.Stats.Level < 45)
            return;

        if (world.PrimaryGauge >= 3)
        {
            world.SetJobInt(KeyAddersgallTimerMs, 0);
            return;
        }

        var timer = world.GetJobInt(KeyAddersgallTimerMs) + 3_000;
        if (timer >= 20_000)
        {
            world.AddPrimaryGauge(1);
            timer = world.PrimaryGauge >= 3 ? 0 : timer - 20_000;
        }

        world.SetJobInt(KeyAddersgallTimerMs, timer);
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var lv = world.Stats.Level;
        var targets = world.CurrentTargetCount;

        if (isGcdWindow)
        {
            if (world.HasSelfStatus(BuffEukrasia))
            {
                if (targets >= 3 && lv >= 82 && CanExecute(world, EukrasianDyskrasia, out _))
                    list.Add(EukrasianDyskrasia);
                else if (CanExecute(world, Dosis, out _))
                    list.Add(ResolveAdjustedActionId(world, Dosis));
                return list;
            }

            if (lv >= 30 && GetActiveEukrasianDotRemainMs(world) <= 4_500 && CanExecute(world, Eukrasia, out _))
                list.Add(Eukrasia);

            if (CanExecute(world, Phlegma, out _))
                list.Add(ResolveAdjustedActionId(world, Phlegma));

            if (targets >= 2)
            {
                if (CanExecute(world, Pneuma, out _)) list.Add(Pneuma);
                if (CanExecute(world, Toxikon, out _)) list.Add(ResolveAdjustedActionId(world, Toxikon));
                if (targets >= 3 && CanExecute(world, Dyskrasia, out _))
                    list.Add(ResolveAdjustedActionId(world, Dyskrasia));
                else if (CanExecute(world, Dosis, out _))
                    list.Add(ResolveAdjustedActionId(world, Dosis));
            }
            else
            {
                if (CanExecute(world, Dosis, out _))
                    list.Add(ResolveAdjustedActionId(world, Dosis));
                if (world.SecondaryGauge > 0 && CanExecute(world, Toxikon, out _))
                    list.Add(ResolveAdjustedActionId(world, Toxikon));
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, Psyche, out _)) list.Add(Psyche);
            if (world.PrimaryGauge >= 2 && world.Mp <= 8_000 && CanExecute(world, Druochole, out _))
                list.Add(Druochole);
            if (world.PrimaryGauge < 3 && world.Mp <= 8_000 && CanExecute(world, Rhizomata, out _))
                list.Add(Rhizomata);
            if (world.Mp <= 7_500 && CanExecute(world, LucidDreaming, out _))
                list.Add(LucidDreaming);
            if (CanExecute(world, Swiftcast, out _))
                list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        var lv = world.Stats.Level;
        var phlegmaPotency = lv >= 82 ? 690.0 : lv >= 72 ? 490.0 : lv >= 64 ? 400.0 : 330.0;
        var dosisPotency = lv >= 94 ? 380.0 : lv >= 82 ? 330.0 : lv >= 72 ? 320.0 : 300.0;

        var phlegmaCharges = world.GetCooldownGroup(14, 40_000, 2).GetCurrentCharges(world.NowMs);
        double val = phlegmaCharges * System.Math.Max(0.0, phlegmaPotency - dosisPotency);
        val += world.SecondaryGauge * 30.0;
        val += world.PrimaryGauge * 25.0;

        var dotTick = lv >= 94 ? 90.0 : lv >= 82 ? 80.0 : lv >= 72 ? 60.0 : 40.0;
        val += (GetActiveEukrasianDotRemainMs(world) / 3_000.0) * dotTick;
        return val;
    }

    private static bool IsEukrasianSpell(uint actionId)
        => actionId is EukrasianDosis or EukrasianDosisII or EukrasianDosisIII or EukrasianDyskrasia or EukrasianDiagnosis or EukrasianPrognosis or EukrasianPrognosisII;

    private static int ResolveEffectiveRecastMs(SimWorld world, uint actionId, JobActionRule rule)
    {
        var lv = world.Stats.Level;
        return actionId switch
        {
            Zoe => lv >= 88 ? 90_000 : rule.BaseRecastMs,     // Trait 378
            Soteria => lv >= 94 ? 60_000 : rule.BaseRecastMs, // Trait 636
            _ => rule.BaseRecastMs,
        };
    }

    private static int GetBaseMpCost(uint actionId) => actionId switch
    {
        Dosis => 300,
        DosisII or DosisIII or EukrasianDosis or EukrasianDosisII or EukrasianDosisIII or Dyskrasia or DyskrasiaII or EukrasianDyskrasia or Phlegma or PhlegmaII or PhlegmaIII or Diagnosis or Esuna => 400,
        Prognosis or Pneuma => 700,
        EukrasianDiagnosis or EukrasianPrognosis or EukrasianPrognosisII => 800,
        Egeiro => 2_400,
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

    private static void ClearEukrasianDots(SimWorld world)
    {
        world.TargetStatuses.Remove(DebuffEukrasianDosis);
        world.TargetStatuses.Remove(DebuffEukrasianDosisII);
        world.TargetStatuses.Remove(DebuffEukrasianDosisIII);
        world.TargetStatuses.Remove(DebuffEukrasianDyskrasia);
    }

    private static long GetActiveEukrasianDotRemainMs(SimWorld world)
    {
        return System.Math.Max(
            System.Math.Max(
                world.GetTargetStatusRemainMs(DebuffEukrasianDosisIII),
                world.GetTargetStatusRemainMs(DebuffEukrasianDosisII)),
            System.Math.Max(
                world.GetTargetStatusRemainMs(DebuffEukrasianDosis),
                world.GetTargetStatusRemainMs(DebuffEukrasianDyskrasia)));
    }
}
