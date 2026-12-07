using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 龙骑士 (DRG, JobId=22) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/drg.json)，支持五连战技、龙枪增伤、樱花缭乱 DoT、龙眼与天龙眼、红莲龙血及坠星/渡星/龙炎升联动。
/// </summary>
public sealed class DrgJobModule : IJobModule
{
    public const uint TrueThrust = 75;
    public const uint VorpalThrust = 78;
    public const uint LifeSurge = 83;
    public const uint FullThrust = 84;
    public const uint LanceCharge = 85;
    public const uint DoomSpike = 86;
    public const uint Disembowel = 87;
    public const uint ChaosThrust = 88;
    public const uint PiercingTalon = 90;
    public const uint Jump = 92;
    public const uint ElusiveJump = 94;
    public const uint DragonfireDive = 96;
    public const uint FangAndClaw = 3554;
    public const uint Geirskogul = 3555;
    public const uint WheelingThrust = 3556;
    public const uint BattleLitany = 3557;
    public const uint SonicThrust = 7397;
    public const uint MirageDive = 7399;
    public const uint Nastrond = 7400;
    public const uint CoerthanTorment = 16477;
    public const uint HighJump = 16478;
    public const uint RaidenThrust = 16479;
    public const uint Stardiver = 16480;
    public const uint DraconianFury = 25770;
    public const uint HeavensThrust = 25771;
    public const uint ChaoticSpring = 25772;
    public const uint WyrmwindThrust = 25773;
    public const uint WingedGlide = 36951;
    public const uint Drakesbane = 36952;
    public const uint RiseOfTheDragon = 36953;
    public const uint LanceBarrage = 36954;
    public const uint SpiralBlow = 36955;
    public const uint Starcross = 36956;

    public const uint SecondWind = 7541;
    public const uint Bloodbath = 7542;
    public const uint TrueNorth = 7546;
    public const uint ArmsLength = 7548;
    public const uint Feint = 7549;
    public const uint LegSweep = 7863;

    public const uint BuffLifeSurge = 116;
    public const uint DebuffChaosThrust = 118;
    public const uint BuffBattleLitany = 786;
    public const uint BuffDiveReady = 1243;
    public const uint BuffDraconianFire = 1863;
    public const uint BuffLanceCharge = 1864;
    public const uint BuffEnhancedPiercingTalon = 1870;
    public const uint DebuffChaoticSpring = 2719;
    public const uint BuffPowerSurge = 2720;
    public const uint BuffNastrondReady = 3844;
    public const uint BuffDragonsFlight = 3845;
    public const uint BuffStarcrossReady = 3846;
    public const uint BuffTrueNorth = 1250;
    public const uint BuffBloodbath = 84;
    public const uint BuffArmsLength = 1209;
    public const uint DebuffFeint = 1195;

    private const uint IntrinsicLifeOfTheDragon = 990022;

    public byte JobId => 22;
    public string JobAbbreviation => "DRG";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0; // 天龙眼 0-2
        world.PrimaryGaugeMax = 2;
        world.SecondaryGauge = 0; // 龙眼计数 0-2
        world.SetJobTimerMs("drg_lotd", 0);

        world.GetCooldownGroup(15, 40_000, ResolveEffectiveMaxCharges(world, LifeSurge)); // 龙剑 1/2 层
        world.GetCooldownGroup(20, 60_000, ResolveEffectiveMaxCharges(world, WingedGlide)); // 龙翼滑翔 1/2 层
        world.GetCooldownGroup(46, 45_000, 2); // 真北 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is TrueThrust or RaidenThrust)
            return lv >= 76 && world.HasSelfStatus(BuffDraconianFire) ? RaidenThrust : TrueThrust;

        if (rawActionId is DoomSpike or DraconianFury)
            return lv >= 82 && world.HasSelfStatus(BuffDraconianFire) ? DraconianFury : DoomSpike;

        if (rawActionId is VorpalThrust or LanceBarrage)
            return lv >= 96 ? LanceBarrage : VorpalThrust;

        if (rawActionId is Disembowel or SpiralBlow)
            return lv >= 96 ? SpiralBlow : Disembowel;

        if (rawActionId is FullThrust or HeavensThrust)
            return lv >= 86 ? HeavensThrust : FullThrust;

        if (rawActionId is ChaosThrust or ChaoticSpring)
            return lv >= 86 ? ChaoticSpring : ChaosThrust;

        if (rawActionId is FangAndClaw or WheelingThrust)
        {
            if (lv >= 64
                && world.LastComboActionId is FangAndClaw or WheelingThrust
                && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs)
            {
                return Drakesbane;
            }
            return rawActionId;
        }

        if (rawActionId is Jump or HighJump)
            return lv >= 74 ? HighJump : Jump;

        if (rawActionId == Geirskogul && lv >= 70 && world.HasSelfStatus(BuffNastrondReady))
            return Nastrond;

        if (rawActionId == DragonfireDive && lv >= 92 && world.HasSelfStatus(BuffDragonsFlight))
            return RiseOfTheDragon;

        if (rawActionId == Stardiver && lv >= 100 && world.HasSelfStatus(BuffStarcrossReady) && world.GetJobTimerRemainMs("drg_lotd") > 0)
            return Starcross;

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
            TrueThrust => lv >= 1,
            VorpalThrust => lv >= 4,
            LifeSurge => lv >= 6,
            SecondWind => lv >= 8,
            LegSweep => lv >= 10,
            Bloodbath => lv >= 12,
            PiercingTalon => lv >= 15,
            Disembowel => lv >= 18,
            Feint => lv >= 22,
            FullThrust => lv >= 26,
            LanceCharge or Jump => lv >= 30,
            ArmsLength => lv >= 32,
            ElusiveJump => lv >= 35,
            DoomSpike => lv >= 40,
            WingedGlide => lv >= 45,
            ChaosThrust or DragonfireDive or TrueNorth => lv >= 50,
            BattleLitany => lv >= 52,
            FangAndClaw => lv >= 56,
            WheelingThrust => lv >= 58,
            Geirskogul => lv >= 60,
            SonicThrust => lv >= 62,
            Drakesbane => lv >= 64,
            MirageDive => lv >= 68,
            Nastrond => lv >= 70,
            CoerthanTorment => lv >= 72,
            HighJump => lv >= 74,
            RaidenThrust => lv >= 76,
            Stardiver => lv >= 80,
            DraconianFury => lv >= 82,
            HeavensThrust or ChaoticSpring => lv >= 86,
            WyrmwindThrust => lv >= 90,
            RiseOfTheDragon => lv >= 92,
            LanceBarrage or SpiralBlow => lv >= 96,
            Starcross => lv >= 100,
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
            case RaidenThrust:
            case DraconianFury:
                if (!world.HasSelfStatus(BuffDraconianFire))
                {
                    reason = "缺少龙眼状态";
                    return false;
                }
                break;

            case Drakesbane:
                if (!IsComboMatched(world, Drakesbane))
                {
                    reason = "未处于龙牙龙爪或龙尾大回旋连击后置阶段";
                    return false;
                }
                break;

            case MirageDive:
                if (!world.HasSelfStatus(BuffDiveReady))
                {
                    reason = "缺少幻象冲预备状态";
                    return false;
                }
                break;

            case Nastrond:
                if (!world.HasSelfStatus(BuffNastrondReady))
                {
                    reason = "缺少死者之岸预备状态";
                    return false;
                }
                break;

            case Stardiver:
                if (world.GetJobTimerRemainMs("drg_lotd") <= 0)
                {
                    reason = "未处于红莲龙血状态";
                    return false;
                }
                break;

            case Starcross:
                if (!world.HasSelfStatus(BuffStarcrossReady) || world.GetJobTimerRemainMs("drg_lotd") <= 0)
                {
                    reason = "缺少渡星冲预备或红莲龙血已结束";
                    return false;
                }
                break;

            case RiseOfTheDragon:
                if (!world.HasSelfStatus(BuffDragonsFlight))
                {
                    reason = "缺少龙炎升预备状态";
                    return false;
                }
                break;

            case WyrmwindThrust:
                if (world.PrimaryGauge < 2)
                {
                    reason = $"天龙眼不足 2 档 (当前 {world.PrimaryGauge})";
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
            ?? throw new InvalidOperationException($"未知龙骑士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = IsComboMatched(world, actionId);
        double rawPotency = rule.ResolvePotency(lv, comboMatched);
        var guaranteedCrit = false;

        // 龙剑 (116)：下一次战技必定暴击
        if (rule.IsGcd && world.ConsumeSelfStatusStack(BuffLifeSurge))
        {
            guaranteedCrit = true;
        }

        // 近身战技清除未消耗的龙眼状态（龙眼雷电/龙眼苍穹本身也会消耗之，云蒸龙变/山境酷刑随后重挂）
        if (rule.IsGcd && actionId != PiercingTalon)
        {
            world.SelfStatuses.Remove(BuffDraconianFire);
        }

        switch (actionId)
        {
            case RaidenThrust:
            case DraconianFury:
                if (lv >= 90)
                    world.AddPrimaryGauge(1);
                break;

            case Disembowel:
            case SpiralBlow:
            case SonicThrust:
                if (comboMatched)
                    world.ApplySelfStatus(BuffPowerSurge, "龙枪", 30_000, damageMultiplier: 1.10, initialGraceMs: 600);
                break;

            case ChaosThrust:
                if (comboMatched)
                {
                    world.TargetStatuses.Remove(DebuffChaoticSpring);
                    var snapMods = world.CollectDamageModifiers(false, false);
                    world.ApplyTargetDot(DebuffChaosThrust, "樱花怒放DoT", 24_000, tickPotency: 40, snapMods);
                }
                break;

            case ChaoticSpring:
                if (comboMatched)
                {
                    world.TargetStatuses.Remove(DebuffChaosThrust);
                    var snapMods = world.CollectDamageModifiers(false, false);
                    world.ApplyTargetDot(DebuffChaoticSpring, "樱花缭乱DoT", 24_000, tickPotency: 45, snapMods);
                }
                break;

            case Drakesbane:
                if (comboMatched && lv >= 76)
                    world.ApplySelfStatus(BuffDraconianFire, "龙眼", 30_000, initialGraceMs: 600);
                break;

            case CoerthanTorment:
                if (comboMatched && lv >= 82)
                    world.ApplySelfStatus(BuffDraconianFire, "龙眼", 30_000, initialGraceMs: 600);
                break;

            case PiercingTalon:
                if (world.SelfStatuses.Remove(BuffEnhancedPiercingTalon))
                    rawPotency = lv >= 76 ? 350 : 250;
                break;

            case LifeSurge:
                world.ApplySelfStatus(BuffLifeSurge, "龙剑", 5_000, stacks: 1, initialGraceMs: 300);
                break;

            case LanceCharge:
                world.ApplySelfStatus(BuffLanceCharge, "猛枪", 20_000, damageMultiplier: 1.10, initialGraceMs: 600);
                break;

            case BattleLitany:
                world.ApplySelfStatus(BuffBattleLitany, "战斗连祷", 20_000, critRateBonus: 0.10, isRaidBuff: true, initialGraceMs: 600);
                break;

            case Jump:
            case HighJump:
                if (lv >= 68)
                    world.ApplySelfStatus(BuffDiveReady, "幻象冲预备", 15_000, initialGraceMs: 600);
                break;

            case MirageDive:
                world.SelfStatuses.Remove(BuffDiveReady);
                break;

            case DragonfireDive:
                if (lv >= 92)
                    world.ApplySelfStatus(BuffDragonsFlight, "龙炎升预备", 30_000, initialGraceMs: 600);
                break;

            case RiseOfTheDragon:
                world.SelfStatuses.Remove(BuffDragonsFlight);
                break;

            case Geirskogul:
                if (lv >= 70)
                {
                    world.SetJobTimerMs("drg_lotd", 20_000);
                    world.ApplySelfStatus(IntrinsicLifeOfTheDragon, "红莲龙血", 20_000, damageMultiplier: 1.15, initialGraceMs: 600);
                    world.ApplySelfStatus(BuffNastrondReady, "死者之岸预备", 20_000, initialGraceMs: 600);
                }
                else
                {
                    world.ApplySelfStatus(IntrinsicLifeOfTheDragon, "苍天龙血", 20_000, damageMultiplier: 1.10, initialGraceMs: 600);
                }
                break;

            case Nastrond:
                world.SelfStatuses.Remove(BuffNastrondReady);
                break;

            case Stardiver:
                if (lv >= 100)
                {
                    var lotdRemain = world.GetJobTimerRemainMs("drg_lotd");
                    if (lotdRemain > 0)
                        world.ApplySelfStatus(BuffStarcrossReady, "渡星冲预备", System.Math.Min(20_000, lotdRemain));
                }
                break;

            case Starcross:
                world.SelfStatuses.Remove(BuffStarcrossReady);
                break;

            case WyrmwindThrust:
                world.AddPrimaryGauge(-2);
                break;

            case ElusiveJump:
                world.ApplySelfStatus(BuffEnhancedPiercingTalon, "贯穿尖效果提高", 15_000, initialGraceMs: 300);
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

        world.UpdateComboState(rule, comboMatched);

        var recastMs = rule.IsGcd ? world.BaseGcdMs : rule.BaseRecastMs;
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
        // 龙骑士全部状态、DoT 与天龙眼均在 Snapshot 阶段提交。
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var lv = world.Stats.Level;
        var targets = world.CurrentTargetCount;
        var comboActive = world.NowMs < world.ComboExpiresAtMs;
        var last = comboActive ? world.LastComboActionId : 0u;

        if (isGcdWindow)
        {
            if (targets >= 3 && lv >= 40)
            {
                if (last == SonicThrust && lv >= 72)
                    TryAdd(world, list, CoerthanTorment);
                else if (last is DoomSpike or DraconianFury && lv >= 62)
                    TryAdd(world, list, SonicThrust);
                else
                    TryAdd(world, list, DoomSpike);
                return list;
            }

            if (last is FangAndClaw or WheelingThrust && lv >= 64)
            {
                TryAdd(world, list, Drakesbane);
            }
            else if (last is FullThrust or HeavensThrust && lv >= 56)
            {
                TryAdd(world, list, FangAndClaw);
            }
            else if (last is ChaosThrust or ChaoticSpring && lv >= 58)
            {
                TryAdd(world, list, WheelingThrust);
            }
            else if (last is VorpalThrust or LanceBarrage)
            {
                TryAdd(world, list, FullThrust);
            }
            else if (last is Disembowel or SpiralBlow && lv >= 50)
            {
                TryAdd(world, list, ChaosThrust);
            }
            else if (last is TrueThrust or RaidenThrust)
            {
                TryAdd(world, list, VorpalThrust);
                TryAdd(world, list, Disembowel);
            }
            else
            {
                TryAdd(world, list, TrueThrust);
            }

            return list;
        }

        if (canWeaveOffGcd)
        {
            TryAdd(world, list, BattleLitany);
            TryAdd(world, list, LanceCharge);
            TryAdd(world, list, Geirskogul);
            if (world.HasSelfStatus(BuffNastrondReady))
                TryAdd(world, list, Nastrond);
            TryAdd(world, list, Jump);
            if (world.HasSelfStatus(BuffDiveReady))
                TryAdd(world, list, MirageDive);
            TryAdd(world, list, DragonfireDive);
            if (world.HasSelfStatus(BuffDragonsFlight))
                TryAdd(world, list, RiseOfTheDragon);
            TryAdd(world, list, Stardiver);
            if (world.HasSelfStatus(BuffStarcrossReady))
                TryAdd(world, list, Starcross);
            TryAdd(world, list, WyrmwindThrust);
            if (!world.HasSelfStatus(BuffLifeSurge))
                TryAdd(world, list, LifeSurge);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 220.0;
        if (world.HasSelfStatus(BuffPowerSurge))
            val += System.Math.Min(30_000, world.GetSelfStatusRemainMs(BuffPowerSurge)) * 0.012;
        if (world.HasSelfStatus(BuffDraconianFire)) val += 220.0;
        if (world.HasSelfStatus(BuffDiveReady)) val += 380.0;
        if (world.HasSelfStatus(BuffNastrondReady)) val += 720.0;
        if (world.HasSelfStatus(BuffDragonsFlight)) val += 550.0;
        if (world.HasSelfStatus(BuffStarcrossReady)) val += 1000.0;
        if (world.HasSelfStatus(BuffLifeSurge)) val += 280.0;
        val += world.GetJobTimerRemainMs("drg_lotd") * 0.04;
        return val;
    }

    private static bool IsComboMatched(SimWorld world, uint actionId)
    {
        if (world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
            return false;

        var last = world.LastComboActionId;
        return actionId switch
        {
            VorpalThrust or LanceBarrage or Disembowel or SpiralBlow => last is TrueThrust or RaidenThrust,
            FullThrust or HeavensThrust => last is VorpalThrust or LanceBarrage,
            ChaosThrust or ChaoticSpring => last is Disembowel or SpiralBlow,
            FangAndClaw => last is FullThrust or HeavensThrust,
            WheelingThrust => last is ChaosThrust or ChaoticSpring,
            Drakesbane => last is FangAndClaw or WheelingThrust,
            SonicThrust => last is DoomSpike or DraconianFury,
            CoerthanTorment => last == SonicThrust,
            _ => false,
        };
    }

    private void TryAdd(SimWorld world, List<uint> list, uint actionId)
    {
        if (CanExecute(world, actionId, out _))
            list.Add(actionId);
    }
}
