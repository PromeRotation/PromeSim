using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 召唤师 (SMN, JobId=27) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/smn.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class SmnJobModule : IJobModule
{
    public const uint Ruin = 163;
    public const uint RuinII = 172;
    public const uint Resurrection = 173;
    public const uint Fester = 181;
    public const uint Painflare = 3578;
    public const uint RuinIII = 3579;
    public const uint DreadwyrmTrance = 3581;
    public const uint Deathflare = 3582;
    public const uint RuinIV = 7426;
    public const uint SummonBahamut = 7427;
    public const uint EnkindleBahamut = 7429;
    public const uint Physick = 16230;
    public const uint EnergyDrain = 16508;
    public const uint EnergySiphon = 16510;
    public const uint Outburst = 16511;
    public const uint FountainOfFire = 16514;
    public const uint BrandOfPurgatory = 16515;
    public const uint EnkindlePhoenix = 16516;
    public const uint SummonCarbuncle = 25798;
    public const uint RadiantAegis = 25799;
    public const uint Aethercharge = 25800;
    public const uint SearingLight = 25801;
    public const uint SummonRuby = 25802;
    public const uint SummonTopaz = 25803;
    public const uint SummonEmerald = 25804;
    public const uint SummonIfrit = 25805;
    public const uint SummonTitan = 25806;
    public const uint SummonGaruda = 25807;
    public const uint AstralImpulse = 25820;
    public const uint AstralFlare = 25821;
    public const uint AstralFlow = 25822;
    public const uint RubyRite = 25823;
    public const uint TopazRite = 25824;
    public const uint EmeraldRite = 25825;
    public const uint TriDisaster = 25826;
    public const uint Rekindle = 25830;
    public const uint SummonPhoenix = 25831;
    public const uint RubyCatastrophe = 25832;
    public const uint TopazCatastrophe = 25833;
    public const uint EmeraldCatastrophe = 25834;
    public const uint CrimsonCyclone = 25835;
    public const uint MountainBuster = 25836;
    public const uint Slipstream = 25837;
    public const uint SummonIfritII = 25838;
    public const uint SummonTitanII = 25839;
    public const uint SummonGarudaII = 25840;
    public const uint Gemshine = 25883;
    public const uint PreciousBrilliance = 25884;
    public const uint CrimsonStrike = 25885;
    public const uint Necrotize = 36990;
    public const uint SearingFlash = 36991;
    public const uint SummonSolarBahamut = 36992;
    public const uint UmbralImpulse = 36994;
    public const uint UmbralFlare = 36995;
    public const uint Sunflare = 36996;
    public const uint LuxSolaris = 36997;
    public const uint EnkindleSolarBahamut = 36998;

    public const uint Surecast = 7559;
    public const uint Addle = 7560;
    public const uint Swiftcast = 7561;
    public const uint LucidDreaming = 7562;

    public const uint BuffSwiftcast = 167;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffFurtherRuin = 2701;
    public const uint BuffRadiantAegis = 2702;
    public const uint BuffSearingLight = 2703;
    public const uint BuffRekindle = 2704;
    public const uint DebuffSlipstream = 2706;
    public const uint BuffIfritsFavor = 2724;
    public const uint BuffGarudasFavor = 2725;
    public const uint BuffTitansFavor = 2853;
    public const uint BuffRubysGlimmer = 3873;
    public const uint BuffLuxSolarisReady = 3874;
    public const uint BuffCrimsonStrikeReady = 4403;

    public byte JobId => 27;
    public string JobAbbreviation => "SMN";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0; // 以太超流 (0..2)
        world.PrimaryGaugeMax = 2;
        world.SecondaryGauge = 0; // 元素以太层数 AttunementCount (0..4)
        world.Mp = 10_000;
        world.MaxMp = 10_000;

        world.SetJobInt("smn_bahamut_ready", 1);
        world.SetJobInt("smn_phoenix_ready", 0);
        world.SetJobInt("smn_ifrit_ready", 0);
        world.SetJobInt("smn_titan_ready", 0);
        world.SetJobInt("smn_garuda_ready", 0);
        world.SetJobInt("smn_attune_elem", 0);   // 0=None, 1=Ifrit, 2=Titan, 3=Garuda
        world.SetJobInt("smn_active_demi", 0);   // 0=None, 1=Bahamut/DWT, 2=Phoenix, 3=SolarBahamut
        world.SetJobInt("smn_demi_phase", 0);    // Lv100: 0=Solar, 1=Bahamut, 2=Solar, 3=Phoenix
        world.SetJobTimerMs("smn_summon", 0);
        world.SetJobTimerMs("smn_attune", 0);

        world.GetCooldownGroup(21, 60_000, ResolveEffectiveMaxCharges(world, RadiantAegis));
    }

    private static int GetActiveDemi(SimWorld world)
        => world.GetJobTimerRemainMs("smn_summon") > 0 ? world.GetJobInt("smn_active_demi") : 0;

    private static int GetActiveAttuneElem(SimWorld world)
        => world.GetJobTimerRemainMs("smn_attune") > 0 && world.SecondaryGauge > 0
            ? world.GetJobInt("smn_attune_elem")
            : 0;

    private static int ComputeDemiCooldownMs(SimWorld world)
        => FfxivDamageMath.ComputeGcdMs(60_000, world.Stats.SkillSpeed, world.Stats.Level, world.GetTotalHastePercent(), world.Snapshot);

    private static int ScaleCastMs(int baseCastMs, SimWorld world)
    {
        if (baseCastMs <= 0)
            return 0;

        var lc = FfxivDamageMath.ResolveLevelConstants(world.Stats.Level, world.Snapshot);
        var speedScalar = 1000.0 - System.Math.Floor(130.0 * System.Math.Max(0, world.Stats.SkillSpeed - lc.Sub) / lc.Div);
        var c1 = System.Math.Floor(speedScalar * baseCastMs / 1000.0);
        var c2 = System.Math.Floor(c1 * (100.0 - world.GetTotalHastePercent()) / 100.0);
        return System.Math.Max(0, (int)(System.Math.Floor(c2 / 10.0) * 10.0));
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;
        var activeDemi = GetActiveDemi(world);
        var attuneElem = GetActiveAttuneElem(world);

        if (rawActionId is Aethercharge or DreadwyrmTrance or SummonBahamut or SummonPhoenix or SummonSolarBahamut)
        {
            if (lv >= 100)
            {
                return (world.GetJobInt("smn_demi_phase") % 4) switch
                {
                    0 or 2 => SummonSolarBahamut,
                    1 => SummonBahamut,
                    _ => SummonPhoenix,
                };
            }
            if (lv >= 80 && world.GetJobInt("smn_phoenix_ready") != 0)
                return SummonPhoenix;
            if (lv >= 70)
                return SummonBahamut;
            if (lv >= 58)
                return DreadwyrmTrance;
            return Aethercharge;
        }

        if (rawActionId is Ruin or RuinII or RuinIII)
        {
            return activeDemi switch
            {
                3 when lv >= 100 => UmbralImpulse,
                2 when lv >= 80 => FountainOfFire,
                1 when lv >= 58 => AstralImpulse,
                _ => lv >= 54 ? RuinIII : lv >= 30 ? RuinII : Ruin,
            };
        }

        if (rawActionId is Outburst or TriDisaster)
        {
            return activeDemi switch
            {
                3 when lv >= 100 => UmbralFlare,
                2 when lv >= 80 => BrandOfPurgatory,
                1 when lv >= 58 => AstralFlare,
                _ => lv >= 74 ? TriDisaster : Outburst,
            };
        }

        if (rawActionId is EnkindleBahamut or EnkindlePhoenix or EnkindleSolarBahamut)
        {
            return activeDemi switch
            {
                3 when lv >= 100 => EnkindleSolarBahamut,
                2 when lv >= 80 => EnkindlePhoenix,
                _ => EnkindleBahamut,
            };
        }

        if (rawActionId is Fester or Necrotize)
            return lv >= 92 ? Necrotize : Fester;

        if (rawActionId is SummonRuby or SummonIfrit or SummonIfritII)
            return lv >= 90 ? SummonIfritII : lv >= 30 ? SummonIfrit : SummonRuby;

        if (rawActionId is SummonTopaz or SummonTitan or SummonTitanII)
            return lv >= 90 ? SummonTitanII : lv >= 35 ? SummonTitan : SummonTopaz;

        if (rawActionId is SummonEmerald or SummonGaruda or SummonGarudaII)
            return lv >= 90 ? SummonGarudaII : lv >= 45 ? SummonGaruda : SummonEmerald;

        if (rawActionId == Gemshine)
        {
            return attuneElem switch
            {
                1 => RubyRite,
                2 => TopazRite,
                3 => EmeraldRite,
                _ => Gemshine,
            };
        }

        if (rawActionId == PreciousBrilliance)
        {
            return attuneElem switch
            {
                1 => RubyCatastrophe,
                2 => TopazCatastrophe,
                3 => EmeraldCatastrophe,
                _ => PreciousBrilliance,
            };
        }

        if (rawActionId == AstralFlow)
        {
            if (activeDemi == 3 && lv >= 100) return Sunflare;
            if (activeDemi == 2 && lv >= 80) return Rekindle;
            if (activeDemi == 1 && lv >= 60) return Deathflare;
            if (world.HasSelfStatus(BuffCrimsonStrikeReady)) return CrimsonStrike;
            if (world.HasSelfStatus(BuffIfritsFavor)) return CrimsonCyclone;
            if (world.HasSelfStatus(BuffTitansFavor)) return MountainBuster;
            if (world.HasSelfStatus(BuffGarudasFavor)) return Slipstream;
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
            Ruin => lv >= 1,
            SummonCarbuncle or RadiantAegis => lv >= 2,
            Physick => lv >= 4,
            Aethercharge or SummonRuby or Gemshine => lv >= 6,
            Addle => lv >= 8,
            Fester or EnergyDrain => lv >= 10,
            Resurrection => lv >= 12,
            LucidDreaming => lv >= 14,
            SummonTopaz => lv >= 15,
            Swiftcast => lv >= 18,
            SummonEmerald => lv >= 22,
            Outburst or PreciousBrilliance => lv >= 26,
            RuinII or SummonIfrit => lv >= 30,
            SummonTitan => lv >= 35,
            Painflare => lv >= 40,
            Surecast => lv >= 44,
            SummonGaruda => lv >= 45,
            EnergySiphon => lv >= 52,
            RuinIII => lv >= 54,
            DreadwyrmTrance or AstralImpulse or AstralFlare => lv >= 58,
            AstralFlow or Deathflare => lv >= 60,
            RuinIV => lv >= 62,
            SearingLight => lv >= 66,
            SummonBahamut or EnkindleBahamut => lv >= 70,
            RubyRite or TopazRite or EmeraldRite => lv >= 72,
            TriDisaster => lv >= 74,
            SummonPhoenix or FountainOfFire or BrandOfPurgatory or EnkindlePhoenix or Rekindle => lv >= 80,
            RubyCatastrophe or TopazCatastrophe or EmeraldCatastrophe => lv >= 82,
            CrimsonCyclone or CrimsonStrike or MountainBuster or Slipstream => lv >= 86,
            SummonIfritII or SummonTitanII or SummonGarudaII => lv >= 90,
            Necrotize => lv >= 92,
            SearingFlash => lv >= 96,
            SummonSolarBahamut or UmbralImpulse or UmbralFlare or Sunflare or LuxSolaris or EnkindleSolarBahamut => lv >= 100,
            _ => true,
        };
    }

    private static bool IsDemiSummon(uint actionId)
        => actionId is Aethercharge or DreadwyrmTrance or SummonBahamut or SummonPhoenix or SummonSolarBahamut;

    private static int GetEffectiveOffGcdRecastMs(JobActionRule rule, int lv)
    {
        if (rule.Id == Swiftcast && lv >= 94)
            return 40_000;
        return rule.BaseRecastMs;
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

            if (IsDemiSummon(actionId))
            {
                var demiRecast = ComputeDemiCooldownMs(world);
                var cd = world.GetCooldownGroup(10, demiRecast, 1);
                if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
                {
                    reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                    return false;
                }
            }
        }
        else
        {
            var maxChg = rule.ResolveMaxCharges(lv);
            var recast = GetEffectiveOffGcdRecastMs(rule, lv);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, recast, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        var activeDemi = GetActiveDemi(world);
        var attuneElem = GetActiveAttuneElem(world);

        switch (actionId)
        {
            case Gemshine:
            case PreciousBrilliance:
            case AstralFlow:
                reason = "当前无可用的变身技能";
                return false;

            case AstralImpulse:
            case AstralFlare:
            case Deathflare:
            case EnkindleBahamut:
                if (activeDemi != 1)
                {
                    reason = "未处于巴哈姆特/龙神附体阶段";
                    return false;
                }
                break;

            case FountainOfFire:
            case BrandOfPurgatory:
            case Rekindle:
            case EnkindlePhoenix:
                if (activeDemi != 2)
                {
                    reason = "未处于不死鸟显现阶段";
                    return false;
                }
                break;

            case UmbralImpulse:
            case UmbralFlare:
            case Sunflare:
            case EnkindleSolarBahamut:
                if (activeDemi != 3)
                {
                    reason = "未处于烈日巴哈姆特显现阶段";
                    return false;
                }
                break;

            case SummonRuby:
            case SummonIfrit:
            case SummonIfritII:
                if (activeDemi != 0 || world.GetJobInt("smn_ifrit_ready") == 0)
                {
                    reason = "缺少红宝石的奥秘或亚灵神显现中";
                    return false;
                }
                break;

            case SummonTopaz:
            case SummonTitan:
            case SummonTitanII:
                if (activeDemi != 0 || world.GetJobInt("smn_titan_ready") == 0)
                {
                    reason = "缺少黄宝石的奥秘或亚灵神显现中";
                    return false;
                }
                break;

            case SummonEmerald:
            case SummonGaruda:
            case SummonGarudaII:
                if (activeDemi != 0 || world.GetJobInt("smn_garuda_ready") == 0)
                {
                    reason = "缺少绿宝石的奥秘或亚灵神显现中";
                    return false;
                }
                break;

            case RubyRite:
            case RubyCatastrophe:
                if (attuneElem != 1)
                {
                    reason = "缺少火属性以太";
                    return false;
                }
                break;

            case TopazRite:
            case TopazCatastrophe:
                if (attuneElem != 2)
                {
                    reason = "缺少土属性以太";
                    return false;
                }
                break;

            case EmeraldRite:
            case EmeraldCatastrophe:
                if (attuneElem != 3)
                {
                    reason = "缺少风属性以太";
                    return false;
                }
                break;

            case CrimsonCyclone:
                if (!world.HasSelfStatus(BuffIfritsFavor))
                {
                    reason = "缺少深红旋风预备";
                    return false;
                }
                break;

            case CrimsonStrike:
                if (!world.HasSelfStatus(BuffCrimsonStrikeReady))
                {
                    reason = "缺少深红强袭预备";
                    return false;
                }
                break;

            case MountainBuster:
                if (!world.HasSelfStatus(BuffTitansFavor))
                {
                    reason = "缺少山崩预备";
                    return false;
                }
                break;

            case Slipstream:
                if (!world.HasSelfStatus(BuffGarudasFavor))
                {
                    reason = "缺少螺旋气流预备";
                    return false;
                }
                break;

            case RuinIV:
                if (!world.HasSelfStatus(BuffFurtherRuin))
                {
                    reason = "缺少毁绝预备";
                    return false;
                }
                break;

            case Fester:
            case Necrotize:
            case Painflare:
                if (world.PrimaryGauge < 1)
                {
                    reason = "以太超流不足";
                    return false;
                }
                break;

            case SearingFlash:
                if (!world.HasSelfStatus(BuffRubysGlimmer))
                {
                    reason = "缺少灼热之闪预备";
                    return false;
                }
                break;

            case LuxSolaris:
                if (!world.HasSelfStatus(BuffLuxSolarisReady))
                {
                    reason = "缺少日光普照预备";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    private static void ClearGemFavors(SimWorld world)
    {
        world.SelfStatuses.Remove(BuffIfritsFavor);
        world.SelfStatuses.Remove(BuffCrimsonStrikeReady);
        world.SelfStatuses.Remove(BuffTitansFavor);
        world.SelfStatuses.Remove(BuffGarudasFavor);
    }

    private static void GrantGemReadies(SimWorld world, int lv)
    {
        world.SetJobInt("smn_ifrit_ready", 1);
        world.SetJobInt("smn_titan_ready", lv >= 15 ? 1 : 0);
        world.SetJobInt("smn_garuda_ready", lv >= 22 ? 1 : 0);
    }

    private static List<DelayedPetHit> BuildDemiPetHits(double potency, string name) =>
    [
        new(1_500, potency, IsAoe: false, AoeFalloff: 1.0, Name: name),
        new(4_000, potency, IsAoe: false, AoeFalloff: 1.0, Name: name),
        new(6_500, potency, IsAoe: false, AoeFalloff: 1.0, Name: name),
        new(9_000, potency, IsAoe: false, AoeFalloff: 1.0, Name: name),
        new(11_500, potency, IsAoe: false, AoeFalloff: 1.0, Name: name),
        new(14_000, potency, IsAoe: false, AoeFalloff: 1.0, Name: name),
    ];

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知召唤师技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var rawPotency = (double)rule.ResolvePotency(lv, comboMatched: false);
        List<DelayedPetHit>? petHits = null;

        int effectiveCastMs = rule.CastMs;
        if (effectiveCastMs > 0 && world.ConsumeSelfStatusStack(BuffSwiftcast))
            effectiveCastMs = 0;
        else
            effectiveCastMs = ScaleCastMs(effectiveCastMs, world);

        switch (actionId)
        {
            case Aethercharge:
            case DreadwyrmTrance:
            case SummonBahamut:
            case SummonPhoenix:
            case SummonSolarBahamut:
            {
                var demiRecast = ComputeDemiCooldownMs(world);
                world.GetCooldownGroup(10, demiRecast, 1).ConsumeCharge(world.NowMs, demiRecast, 1);

                world.SecondaryGauge = 0;
                world.SetJobInt("smn_attune_elem", 0);
                world.SetJobTimerMs("smn_attune", 0);
                ClearGemFavors(world);
                GrantGemReadies(world, lv);
                world.SetJobTimerMs("smn_summon", 15_000);

                if (actionId == SummonSolarBahamut)
                {
                    world.SetJobInt("smn_active_demi", 3);
                    world.ApplySelfStatus(BuffLuxSolarisReady, "日光普照预备", 30_000, initialGraceMs: 600);
                    petHits = BuildDemiPetHits(160.0, "烈日巴哈姆特·光芒");
                }
                else if (actionId == SummonPhoenix)
                {
                    world.SetJobInt("smn_active_demi", 2);
                    petHits = BuildDemiPetHits(150.0, "不死鸟·赤焰");
                }
                else
                {
                    world.SetJobInt("smn_active_demi", 1);
                    if (actionId == SummonBahamut)
                        petHits = BuildDemiPetHits(150.0, "巴哈姆特·真龙波");
                }

                // 推进下一次亚灵神循环相位
                var nextPhase = (world.GetJobInt("smn_demi_phase") + 1) % 4;
                world.SetJobInt("smn_demi_phase", nextPhase);
                if (lv >= 100)
                {
                    world.SetJobInt("smn_phoenix_ready", nextPhase == 3 ? 1 : 0);
                    world.SetJobInt("smn_bahamut_ready", nextPhase != 3 ? 1 : 0);
                }
                else if (lv >= 80)
                {
                    var nextPhoenix = actionId != SummonPhoenix ? 1 : 0;
                    world.SetJobInt("smn_phoenix_ready", nextPhoenix);
                    world.SetJobInt("smn_bahamut_ready", nextPhoenix == 0 ? 1 : 0);
                }
                break;
            }

            case SummonRuby:
            case SummonIfrit:
            case SummonIfritII:
                ClearGemFavors(world);
                world.SetJobInt("smn_ifrit_ready", 0);
                world.SetJobInt("smn_attune_elem", 1);
                world.SecondaryGauge = 2;
                world.SetJobTimerMs("smn_attune", 30_000);
                if (lv >= 86)
                    world.ApplySelfStatus(BuffIfritsFavor, "深红旋风预备", 30_000, initialGraceMs: 600);
                break;

            case SummonTopaz:
            case SummonTitan:
            case SummonTitanII:
                ClearGemFavors(world);
                world.SetJobInt("smn_titan_ready", 0);
                world.SetJobInt("smn_attune_elem", 2);
                world.SecondaryGauge = 4;
                world.SetJobTimerMs("smn_attune", 30_000);
                break;

            case SummonEmerald:
            case SummonGaruda:
            case SummonGarudaII:
                ClearGemFavors(world);
                world.SetJobInt("smn_garuda_ready", 0);
                world.SetJobInt("smn_attune_elem", 3);
                world.SecondaryGauge = 4;
                world.SetJobTimerMs("smn_attune", 30_000);
                if (lv >= 86)
                    world.ApplySelfStatus(BuffGarudasFavor, "螺旋气流预备", 30_000, initialGraceMs: 600);
                break;

            case RubyRite:
            case RubyCatastrophe:
            case TopazRite:
            case TopazCatastrophe:
            case EmeraldRite:
            case EmeraldCatastrophe:
                world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 1);
                if (world.SecondaryGauge == 0)
                {
                    world.SetJobInt("smn_attune_elem", 0);
                    world.SetJobTimerMs("smn_attune", 0);
                }
                if (actionId is TopazRite or TopazCatastrophe && lv >= 86)
                    world.ApplySelfStatus(BuffTitansFavor, "山崩预备", 30_000, initialGraceMs: 600);
                break;

            case CrimsonCyclone:
                world.SelfStatuses.Remove(BuffIfritsFavor);
                world.ApplySelfStatus(BuffCrimsonStrikeReady, "深红强袭预备", 30_000, initialGraceMs: 600);
                break;

            case CrimsonStrike:
                world.SelfStatuses.Remove(BuffCrimsonStrikeReady);
                break;

            case MountainBuster:
                world.SelfStatuses.Remove(BuffTitansFavor);
                break;

            case Slipstream:
            {
                world.SelfStatuses.Remove(BuffGarudasFavor);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffSlipstream, "螺旋气流DoT", 15_000, tickPotency: 30.0, snapMods);
                break;
            }

            case RuinIV:
                world.SelfStatuses.Remove(BuffFurtherRuin);
                break;

            case EnergyDrain:
            case EnergySiphon:
                world.PrimaryGauge = world.PrimaryGaugeMax;
                if (lv >= 62)
                    world.ApplySelfStatus(BuffFurtherRuin, "毁绝预备", 60_000, initialGraceMs: 600);
                break;

            case Fester:
            case Necrotize:
            case Painflare:
                world.AddPrimaryGauge(-1);
                break;

            case SearingLight:
                world.ApplySelfStatus(BuffSearingLight, "灼热之光", 20_000, damageMultiplier: 1.05, isRaidBuff: true);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffRubysGlimmer, "灼热之闪预备", 30_000);
                break;

            case SearingFlash:
                world.SelfStatuses.Remove(BuffRubysGlimmer);
                break;

            case LuxSolaris:
                world.SelfStatuses.Remove(BuffLuxSolarisReady);
                break;

            case Rekindle:
                world.ApplySelfStatus(BuffRekindle, "苏生之炎", 30_000, initialGraceMs: 300);
                break;

            case RadiantAegis:
                world.ApplySelfStatus(BuffRadiantAegis, "守护之光", 30_000, initialGraceMs: 300);
                break;

            case Swiftcast:
                world.ApplySelfStatus(BuffSwiftcast, "即刻咏唱", 10_000, initialGraceMs: 300);
                break;

            case LucidDreaming:
                world.ApplySelfStatus(BuffLucidDreaming, "醒梦", 21_000, initialGraceMs: 300);
                break;
        }

        int recastMs;
        if (!rule.IsGcd)
        {
            recastMs = GetEffectiveOffGcdRecastMs(rule, lv);
        }
        else if (IsDemiSummon(actionId))
        {
            // 亚灵神召唤触发 2.5s GCD（60s 独立冷却已在上方写入 Group 10）
            recastMs = world.BaseGcdMs;
        }
        else if (actionId is EmeraldRite or EmeraldCatastrophe)
        {
            // 绿宝石之仪固定 1.50s 复唱
            recastMs = 1500;
        }
        else if (rule.BaseRecastMs != 2500)
        {
            recastMs = FfxivDamageMath.ComputeGcdMs(rule.BaseRecastMs, world.Stats.SkillSpeed, lv, world.GetTotalHastePercent(), world.Snapshot);
        }
        else
        {
            recastMs = world.BaseGcdMs;
        }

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
            CastMs: effectiveCastMs,
            CooldownGroup: rule.CooldownGroup,
            RecastMs: recastMs,
            MaxCharges: maxCharges,
            DelayedStatuses: null,
            DelayedPetHits: petHits);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
    }

    public void OnServerTick(SimWorld world)
    {
        if (world.HasSelfStatus(BuffLucidDreaming))
            world.AddMp(550);
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var activeDemi = GetActiveDemi(world);
        var attuneElem = GetActiveAttuneElem(world);

        if (isGcdWindow)
        {
            if (CanExecute(world, SummonBahamut, out _)) list.Add(SummonBahamut);

            if (activeDemi != 0)
            {
                if (CanExecute(world, RuinIII, out _)) list.Add(RuinIII);
            }
            else if (attuneElem != 0)
            {
                if (CanExecute(world, CrimsonStrike, out _)) list.Add(CrimsonStrike);
                if (CanExecute(world, CrimsonCyclone, out _)) list.Add(CrimsonCyclone);
                if (CanExecute(world, Slipstream, out _)) list.Add(Slipstream);
                if (CanExecute(world, Gemshine, out _)) list.Add(Gemshine);
            }
            else
            {
                if (CanExecute(world, CrimsonStrike, out _)) list.Add(CrimsonStrike);
                if (CanExecute(world, CrimsonCyclone, out _)) list.Add(CrimsonCyclone);
                if (CanExecute(world, Slipstream, out _)) list.Add(Slipstream);
                if (CanExecute(world, SummonTitanII, out _)) list.Add(SummonTitanII);
                if (CanExecute(world, SummonGarudaII, out _)) list.Add(SummonGarudaII);
                if (CanExecute(world, SummonIfritII, out _)) list.Add(SummonIfritII);
                if (CanExecute(world, RuinIV, out _)) list.Add(RuinIV);
                if (CanExecute(world, RuinIII, out _)) list.Add(RuinIII);
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, SearingLight, out _)) list.Add(SearingLight);
            if (CanExecute(world, EnkindleBahamut, out _)) list.Add(EnkindleBahamut);
            if (activeDemi != 0 && CanExecute(world, AstralFlow, out _)) list.Add(AstralFlow);
            if (CanExecute(world, SearingFlash, out _)) list.Add(SearingFlash);
            if (CanExecute(world, MountainBuster, out _)) list.Add(MountainBuster);
            if (CanExecute(world, EnergyDrain, out _) && world.PrimaryGauge == 0) list.Add(EnergyDrain);
            if (CanExecute(world, Necrotize, out _)) list.Add(Necrotize);
            if (CanExecute(world, Swiftcast, out _) && attuneElem == 3 && world.HasSelfStatus(BuffGarudasFavor))
                list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 500.0;
        val += world.SecondaryGauge * 300.0;
        if (world.GetJobInt("smn_ifrit_ready") != 0) val += 1000.0;
        if (world.GetJobInt("smn_titan_ready") != 0) val += 1000.0;
        if (world.GetJobInt("smn_garuda_ready") != 0) val += 1000.0;
        if (world.HasSelfStatus(BuffFurtherRuin)) val += 120.0;
        if (world.HasSelfStatus(BuffRubysGlimmer)) val += 700.0;
        if (world.HasSelfStatus(BuffTitansFavor)) val += 160.0;
        return val;
    }
}
