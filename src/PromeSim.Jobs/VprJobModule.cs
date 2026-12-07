using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 蝰蛇剑士 (VPR, JobId=41) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/vpr.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class VprJobModule : IJobModule
{
    public const uint SteelFangs = 34606;
    public const uint ReavingFangs = 34607;
    public const uint HuntersSting = 34608;
    public const uint SwiftskinsSting = 34609;
    public const uint FlankstingStrike = 34610;
    public const uint FlanksbaneFang = 34611;
    public const uint HindstingStrike = 34612;
    public const uint HindsbaneFang = 34613;

    public const uint SteelMaw = 34614;
    public const uint ReavingMaw = 34615;
    public const uint HuntersBite = 34616;
    public const uint SwiftskinsBite = 34617;
    public const uint JaggedMaw = 34618;
    public const uint BloodiedMaw = 34619;

    public const uint Vicewinder = 34620;
    public const uint HuntersCoil = 34621;
    public const uint SwiftskinsCoil = 34622;
    public const uint Vicepit = 34623;
    public const uint HuntersDen = 34624;
    public const uint SwiftskinsDen = 34625;

    public const uint Reawaken = 34626;
    public const uint FirstGeneration = 34627;
    public const uint SecondGeneration = 34628;
    public const uint ThirdGeneration = 34629;
    public const uint FourthGeneration = 34630;
    public const uint Ouroboros = 34631;

    public const uint WrithingSnap = 34632;
    public const uint UncoiledFury = 34633;

    public const uint SerpentsTail = 35920;
    public const uint Twinfang = 35921;
    public const uint Twinblood = 35922;
    public const uint DeathRattle = 34634;
    public const uint LastLash = 34635;
    public const uint TwinfangBite = 34636;
    public const uint TwinbloodBite = 34637;
    public const uint TwinfangThresh = 34638;
    public const uint TwinbloodThresh = 34639;
    public const uint FirstLegacy = 34640;
    public const uint SecondLegacy = 34641;
    public const uint ThirdLegacy = 34642;
    public const uint FourthLegacy = 34643;
    public const uint UncoiledTwinfang = 34644;
    public const uint UncoiledTwinblood = 34645;

    public const uint Slither = 34646;
    public const uint SerpentsIre = 34647;
    public const uint TrueNorth = 7546;
    public const uint Feint = 7549;
    public const uint SecondWind = 7541;
    public const uint Bloodbath = 7542;

    public const uint BuffTrueNorth = 1250;
    public const uint BuffFlankstungVenom = 3645;
    public const uint BuffFlanksbaneVenom = 3646;
    public const uint BuffHindstungVenom = 3647;
    public const uint BuffHindsbaneVenom = 3648;
    public const uint BuffGrimhuntersVenom = 3649;
    public const uint BuffGrimskinsVenom = 3650;
    public const uint BuffHuntersVenom = 3657;
    public const uint BuffSwiftskinsVenom = 3658;
    public const uint BuffFellhuntersVenom = 3659;
    public const uint BuffFellskinsVenom = 3660;
    public const uint BuffPoisedForTwinfang = 3665;
    public const uint BuffPoisedForTwinblood = 3666;
    public const uint BuffHuntersInstinct = 3668;
    public const uint BuffSwiftscaled = 3669;
    public const uint BuffReawakened = 3670;
    public const uint BuffReadyToReawaken = 3671;
    public const uint BuffHonedSteel = 3672;
    public const uint BuffHonedReavers = 3772;

    public const string AnguineKey = "vpr_anguine";
    public const string DreadKey = "vpr_dread";
    public const string SerpentKey = "vpr_serpent";
    private const string TwinModeKey = "vpr_twin_mode";
    private const string TwinMaskKey = "vpr_twin_mask";
    private const string TwinOriginKey = "vpr_twin_origin";
    private const string ReawakenStepKey = "vpr_reawaken_step";

    private const int DreadNone = 0;
    private const int DreadVicewinder = 1;
    private const int DreadHuntersCoil = 2;
    private const int DreadSwiftskinsCoil = 3;
    private const int DreadVicepit = 4;
    private const int DreadHuntersDen = 5;
    private const int DreadSwiftskinsDen = 6;

    private const int SerpentNone = 0;
    private const int SerpentDeathRattle = 1;
    private const int SerpentLastLash = 2;
    private const int SerpentFirstLegacy = 3;
    private const int SerpentSecondLegacy = 4;
    private const int SerpentThirdLegacy = 5;
    private const int SerpentFourthLegacy = 6;

    public byte JobId => 41;
    public string JobAbbreviation => "VPR";

    private static int GetMaxRattlingCoils(int lv) => lv >= 88 ? 3 : 2;

    private static int ComputeScaledGcdMs(SimWorld world, int baseMs)
        => FfxivDamageMath.ComputeGcdMs(baseMs, world.Stats.SkillSpeed, world.Stats.Level, world.GetTotalHastePercent(), world.Snapshot);

    private static void SyncReawakenState(SimWorld world)
    {
        if (world.GetJobInt(AnguineKey) > 0 && !world.HasSelfStatus(BuffReawakened))
        {
            world.SetJobInt(AnguineKey, 0);
            world.SetJobInt(ReawakenStepKey, 0);
        }
    }

    private static void ApplyHuntersInstinct(SimWorld world)
    {
        world.ApplySelfStatus(BuffHuntersInstinct, "猛袭", 40_000, damageMultiplier: 1.10, initialGraceMs: 600);
    }

    private static void ApplySwiftscaled(SimWorld world)
    {
        world.ApplySelfStatus(BuffSwiftscaled, "疾速", 40_000, initialGraceMs: 600);
        world.SelfStatuses[BuffSwiftscaled].HastePercent = 15.0;
    }

    private static void ClearFinisherVenoms(SimWorld world)
    {
        world.SelfStatuses.Remove(BuffFlankstungVenom);
        world.SelfStatuses.Remove(BuffFlanksbaneVenom);
        world.SelfStatuses.Remove(BuffHindstungVenom);
        world.SelfStatuses.Remove(BuffHindsbaneVenom);
        world.SelfStatuses.Remove(BuffGrimhuntersVenom);
        world.SelfStatuses.Remove(BuffGrimskinsVenom);
    }

    private static void ClearTwinVenoms(SimWorld world)
    {
        world.SelfStatuses.Remove(BuffHuntersVenom);
        world.SelfStatuses.Remove(BuffSwiftskinsVenom);
        world.SelfStatuses.Remove(BuffFellhuntersVenom);
        world.SelfStatuses.Remove(BuffFellskinsVenom);
        world.SelfStatuses.Remove(BuffPoisedForTwinfang);
        world.SelfStatuses.Remove(BuffPoisedForTwinblood);
    }

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;      // 灵力值 0-100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0;    // 飞蛇之魂 0-3
        world.SetJobInt(AnguineKey, 0);
        world.SetJobInt(DreadKey, DreadNone);
        world.SetJobInt(SerpentKey, SerpentNone);
        world.SetJobInt(TwinModeKey, 0);
        world.SetJobInt(TwinMaskKey, 0);
        world.SetJobInt(TwinOriginKey, 0);
        world.SetJobInt(ReawakenStepKey, 0);
        world.GetCooldownGroup(15, ComputeScaledGcdMs(world, 40_000), 2); // 强碎灵蛇/灵蝰 2 层
        world.GetCooldownGroup(14, 30_000, ResolveEffectiveMaxCharges(world, Slither));
        world.GetCooldownGroup(46, 45_000, 2); // 真北 2 层
    }

    public void OnServerTick(SimWorld world)
    {
        SyncReawakenState(world);
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        SyncReawakenState(world);
        var lv = world.Stats.Level;
        var anguine = world.GetJobInt(AnguineKey);
        var comboValid = world.LastComboActionId != 0 && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        if (rawActionId == SteelFangs)
        {
            if (anguine > 0) return FirstGeneration;
            if (comboValid)
            {
                if (world.LastComboActionId is SteelFangs or ReavingFangs) return HuntersSting;
                if (world.LastComboActionId == HuntersSting) return FlankstingStrike;
                if (world.LastComboActionId == SwiftskinsSting) return HindstingStrike;
            }
            return SteelFangs;
        }

        if (rawActionId == ReavingFangs)
        {
            if (anguine > 0) return SecondGeneration;
            if (comboValid)
            {
                if (world.LastComboActionId is SteelFangs or ReavingFangs) return SwiftskinsSting;
                if (world.LastComboActionId == HuntersSting) return FlanksbaneFang;
                if (world.LastComboActionId == SwiftskinsSting) return HindsbaneFang;
            }
            return ReavingFangs;
        }

        if (rawActionId == SteelMaw)
        {
            if (anguine > 0) return FirstGeneration;
            if (comboValid)
            {
                if (world.LastComboActionId is SteelMaw or ReavingMaw) return HuntersBite;
                if (world.LastComboActionId is HuntersBite or SwiftskinsBite) return JaggedMaw;
            }
            return SteelMaw;
        }

        if (rawActionId == ReavingMaw)
        {
            if (anguine > 0) return SecondGeneration;
            if (comboValid)
            {
                if (world.LastComboActionId is SteelMaw or ReavingMaw) return SwiftskinsBite;
                if (world.LastComboActionId is HuntersBite or SwiftskinsBite) return BloodiedMaw;
            }
            return ReavingMaw;
        }

        if (rawActionId is HuntersCoil or HuntersDen && anguine > 0)
            return ThirdGeneration;

        if (rawActionId is SwiftskinsCoil or SwiftskinsDen && anguine > 0)
            return FourthGeneration;

        if (rawActionId == Reawaken && lv >= 96 && anguine > 0)
            return Ouroboros;

        if (rawActionId == SerpentsTail)
        {
            return world.GetJobInt(SerpentKey) switch
            {
                SerpentDeathRattle => DeathRattle,
                SerpentLastLash => LastLash,
                SerpentFirstLegacy => FirstLegacy,
                SerpentSecondLegacy => SecondLegacy,
                SerpentThirdLegacy => ThirdLegacy,
                SerpentFourthLegacy => FourthLegacy,
                _ => SerpentsTail,
            };
        }

        if (rawActionId == Twinfang)
        {
            return world.GetJobInt(TwinModeKey) switch
            {
                1 => TwinfangBite,
                2 => TwinfangThresh,
                3 => UncoiledTwinfang,
                _ => Twinfang,
            };
        }

        if (rawActionId == Twinblood)
        {
            return world.GetJobInt(TwinModeKey) switch
            {
                1 => TwinbloodBite,
                2 => TwinbloodThresh,
                3 => UncoiledTwinblood,
                _ => Twinblood,
            };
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
            SteelFangs => lv >= 1,
            HuntersSting => lv >= 5,
            SecondWind => lv >= 8,
            ReavingFangs => lv >= 10,
            Bloodbath => lv >= 12,
            WrithingSnap => lv >= 15,
            SwiftskinsSting => lv >= 20,
            Feint => lv >= 22,
            SteelMaw => lv >= 25,
            FlankstingStrike or FlanksbaneFang or HindstingStrike or HindsbaneFang => lv >= 30,
            ReavingMaw => lv >= 35,
            HuntersBite or Slither => lv >= 40,
            SwiftskinsBite => lv >= 45,
            JaggedMaw or BloodiedMaw or TrueNorth => lv >= 50,
            SerpentsTail or DeathRattle => lv >= 55,
            LastLash => lv >= 60,
            Vicewinder or HuntersCoil or SwiftskinsCoil => lv >= 65,
            Vicepit or HuntersDen or SwiftskinsDen => lv >= 70,
            Twinfang or Twinblood or TwinfangBite or TwinbloodBite => lv >= 75,
            TwinfangThresh or TwinbloodThresh => lv >= 80,
            UncoiledFury => lv >= 82,
            SerpentsIre => lv >= 86,
            Reawaken or FirstGeneration or SecondGeneration or ThirdGeneration or FourthGeneration => lv >= 90,
            UncoiledTwinfang or UncoiledTwinblood => lv >= 92,
            Ouroboros => lv >= 96,
            FirstLegacy or SecondLegacy or ThirdLegacy or FourthLegacy => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecute(SimWorld world, uint rawActionId, out string reason)
    {
        SyncReawakenState(world);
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

            if (rule.CooldownGroup != SimWorld.GcdCooldownGroup)
            {
                var maxChg = rule.ResolveMaxCharges(lv);
                var indepRecast = ComputeScaledGcdMs(world, rule.BaseRecastMs);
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
            var maxChg = rule.ResolveMaxCharges(lv);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        var dread = world.GetJobInt(DreadKey);
        var anguine = world.GetJobInt(AnguineKey);
        var serpent = world.GetJobInt(SerpentKey);
        var twinMode = world.GetJobInt(TwinModeKey);
        var twinMask = world.GetJobInt(TwinMaskKey);

        switch (actionId)
        {
            case HuntersSting:
            case SwiftskinsSting:
                if (world.LastComboActionId is not (SteelFangs or ReavingFangs) || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
                {
                    reason = "未满足二段尖齿连击条件";
                    return false;
                }
                break;

            case FlankstingStrike:
            case FlanksbaneFang:
                if (world.LastComboActionId != HuntersSting || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
                {
                    reason = "未处于猛袭利齿连击后";
                    return false;
                }
                break;

            case HindstingStrike:
            case HindsbaneFang:
                if (world.LastComboActionId != SwiftskinsSting || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
                {
                    reason = "未处于疾速利齿连击后";
                    return false;
                }
                break;

            case HuntersBite:
            case SwiftskinsBite:
                if (world.LastComboActionId is not (SteelMaw or ReavingMaw) || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
                {
                    reason = "未满足二段尖牙连击条件";
                    return false;
                }
                break;

            case JaggedMaw:
            case BloodiedMaw:
                if (world.LastComboActionId is not (HuntersBite or SwiftskinsBite) || world.NowMs >= world.ComboExpiresAtMs + world.CooldownToleranceMs)
                {
                    reason = "未满足三段獠牙连击条件";
                    return false;
                }
                break;

            case HuntersCoil:
                if (dread is not (DreadVicewinder or DreadSwiftskinsCoil))
                {
                    reason = "未处于猛袭盘蛇可发动阶段";
                    return false;
                }
                break;

            case SwiftskinsCoil:
                if (dread is not (DreadVicewinder or DreadHuntersCoil))
                {
                    reason = "未处于疾速盘蛇可发动阶段";
                    return false;
                }
                break;

            case HuntersDen:
                if (dread is not (DreadVicepit or DreadSwiftskinsDen))
                {
                    reason = "未处于猛袭盘蝰可发动阶段";
                    return false;
                }
                break;

            case SwiftskinsDen:
                if (dread is not (DreadVicepit or DreadHuntersDen))
                {
                    reason = "未处于疾速盘蝰可发动阶段";
                    return false;
                }
                break;

            case Reawaken:
                if (anguine > 0)
                {
                    reason = "已处于祖灵降临状态";
                    return false;
                }
                if (world.PrimaryGauge < 50 && !world.HasSelfStatus(BuffReadyToReawaken))
                {
                    reason = $"灵力值不足 50 且无祖灵降临预备 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case FirstGeneration:
            case SecondGeneration:
            case ThirdGeneration:
            case FourthGeneration:
            case Ouroboros:
                if (anguine <= 0)
                {
                    reason = "缺少祖灵力档数";
                    return false;
                }
                break;

            case UncoiledFury:
                if (world.SecondaryGauge < 1)
                {
                    reason = "缺少飞蛇之魂层数";
                    return false;
                }
                break;

            case SerpentsTail:
                reason = "当前无可触发的蛇尾术派生";
                return false;

            case DeathRattle:
                if (serpent != SerpentDeathRattle) { reason = "未处于蛇尾击窗口"; return false; }
                break;
            case LastLash:
                if (serpent != SerpentLastLash) { reason = "未处于蛇尾闪窗口"; return false; }
                break;
            case FirstLegacy:
                if (serpent != SerpentFirstLegacy) { reason = "未处于祖灵之蛇一式窗口"; return false; }
                break;
            case SecondLegacy:
                if (serpent != SerpentSecondLegacy) { reason = "未处于祖灵之蛇二式窗口"; return false; }
                break;
            case ThirdLegacy:
                if (serpent != SerpentThirdLegacy) { reason = "未处于祖灵之蛇三式窗口"; return false; }
                break;
            case FourthLegacy:
                if (serpent != SerpentFourthLegacy) { reason = "未处于祖灵之蛇四式窗口"; return false; }
                break;

            case Twinfang:
            case Twinblood:
                reason = "当前无可触发的双牙派生";
                return false;

            case TwinfangBite:
                if (twinMode != 1 || (twinMask & 1) == 0) { reason = "未处于双牙连击窗口"; return false; }
                break;
            case TwinbloodBite:
                if (twinMode != 1 || (twinMask & 2) == 0) { reason = "未处于双牙乱击窗口"; return false; }
                break;
            case TwinfangThresh:
                if (twinMode != 2 || (twinMask & 1) == 0) { reason = "未处于双牙连闪窗口"; return false; }
                break;
            case TwinbloodThresh:
                if (twinMode != 2 || (twinMask & 2) == 0) { reason = "未处于双牙乱闪窗口"; return false; }
                break;
            case UncoiledTwinfang:
                if (twinMode != 3 || (twinMask & 1) == 0) { reason = "未处于飞蛇连尾击窗口"; return false; }
                break;
            case UncoiledTwinblood:
                if (twinMode != 3 || (twinMask & 2) == 0) { reason = "未处于飞蛇乱尾击窗口"; return false; }
                break;

            case SerpentsIre:
                if (!world.InCombat)
                {
                    reason = "蛇灵气仅限战斗中使用";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        SyncReawakenState(world);
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知蝰蛇剑士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        double rawPotency = rule.ResolvePotency(lv, comboMatched: false);

        // 发动任何战技前清除旧的蛇尾/双牙派生窗口
        if (rule.IsGcd)
        {
            world.SetJobInt(SerpentKey, SerpentNone);
            world.SetJobInt(TwinModeKey, 0);
            world.SetJobInt(TwinMaskKey, 0);
            world.SetJobInt(TwinOriginKey, 0);
        }

        // 独立冷却战技 (强碎灵蛇 / 强碎灵蝰, CdGrp=15, 40s 随技速/疾速缩放)
        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var maxChg = rule.ResolveMaxCharges(lv);
            var indepRecast = ComputeScaledGcdMs(world, rule.BaseRecastMs);
            world.GetCooldownGroup(rule.CooldownGroup, indepRecast, maxChg).ConsumeCharge(world.NowMs, indepRecast, maxChg);
        }

        switch (actionId)
        {
            case SteelFangs:
                if (world.SelfStatuses.Remove(BuffHonedSteel))
                    rawPotency += 100;
                world.SelfStatuses.Remove(BuffHonedSteel);
                world.ApplySelfStatus(BuffHonedReavers, "穿裂锐牙", 60_000, initialGraceMs: 600);
                world.LastComboActionId = SteelFangs;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                world.SetJobInt(DreadKey, DreadNone);
                break;

            case ReavingFangs:
                if (world.SelfStatuses.Remove(BuffHonedReavers))
                    rawPotency += 100;
                world.SelfStatuses.Remove(BuffHonedReavers);
                world.ApplySelfStatus(BuffHonedSteel, "咬噬锐牙", 60_000, initialGraceMs: 600);
                world.LastComboActionId = ReavingFangs;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                world.SetJobInt(DreadKey, DreadNone);
                break;

            case HuntersSting:
                ApplyHuntersInstinct(world);
                world.LastComboActionId = HuntersSting;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                break;

            case SwiftskinsSting:
                ApplySwiftscaled(world);
                world.LastComboActionId = SwiftskinsSting;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                break;

            case FlankstingStrike:
                if (world.HasSelfStatus(BuffFlankstungVenom)) rawPotency += 100;
                ClearFinisherVenoms(world);
                world.ApplySelfStatus(BuffHindstungVenom, "背击锐牙", 60_000, initialGraceMs: 600);
                if (lv >= 90) world.AddPrimaryGauge(10);
                if (lv >= 55) world.SetJobInt(SerpentKey, SerpentDeathRattle);
                world.LastComboActionId = 0;
                break;

            case FlanksbaneFang:
                if (world.HasSelfStatus(BuffFlanksbaneVenom)) rawPotency += 100;
                ClearFinisherVenoms(world);
                world.ApplySelfStatus(BuffHindsbaneVenom, "背裂锐牙", 60_000, initialGraceMs: 600);
                if (lv >= 90) world.AddPrimaryGauge(10);
                if (lv >= 55) world.SetJobInt(SerpentKey, SerpentDeathRattle);
                world.LastComboActionId = 0;
                break;

            case HindstingStrike:
                if (world.HasSelfStatus(BuffHindstungVenom)) rawPotency += 100;
                ClearFinisherVenoms(world);
                world.ApplySelfStatus(BuffFlanksbaneVenom, "侧裂锐牙", 60_000, initialGraceMs: 600);
                if (lv >= 90) world.AddPrimaryGauge(10);
                if (lv >= 55) world.SetJobInt(SerpentKey, SerpentDeathRattle);
                world.LastComboActionId = 0;
                break;

            case HindsbaneFang:
                if (world.HasSelfStatus(BuffHindsbaneVenom)) rawPotency += 100;
                ClearFinisherVenoms(world);
                world.ApplySelfStatus(BuffFlankstungVenom, "侧击锐牙", 60_000, initialGraceMs: 600);
                if (lv >= 90) world.AddPrimaryGauge(10);
                if (lv >= 55) world.SetJobInt(SerpentKey, SerpentDeathRattle);
                world.LastComboActionId = 0;
                break;

            case SteelMaw:
                if (world.SelfStatuses.Remove(BuffHonedSteel))
                    rawPotency += 20;
                world.ApplySelfStatus(BuffHonedReavers, "穿裂锐牙", 60_000, initialGraceMs: 600);
                world.LastComboActionId = SteelMaw;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                world.SetJobInt(DreadKey, DreadNone);
                break;

            case ReavingMaw:
                if (world.SelfStatuses.Remove(BuffHonedReavers))
                    rawPotency += 20;
                world.ApplySelfStatus(BuffHonedSteel, "咬噬锐牙", 60_000, initialGraceMs: 600);
                world.LastComboActionId = ReavingMaw;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                world.SetJobInt(DreadKey, DreadNone);
                break;

            case HuntersBite:
                ApplyHuntersInstinct(world);
                world.LastComboActionId = HuntersBite;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                break;

            case SwiftskinsBite:
                ApplySwiftscaled(world);
                world.LastComboActionId = SwiftskinsBite;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
                break;

            case JaggedMaw:
                if (world.HasSelfStatus(BuffGrimhuntersVenom)) rawPotency += 40;
                ClearFinisherVenoms(world);
                world.ApplySelfStatus(BuffGrimskinsVenom, "乱裂锐牙", 60_000, initialGraceMs: 600);
                if (lv >= 90) world.AddPrimaryGauge(10);
                if (lv >= 60) world.SetJobInt(SerpentKey, SerpentLastLash);
                world.LastComboActionId = 0;
                break;

            case BloodiedMaw:
                if (world.HasSelfStatus(BuffGrimskinsVenom)) rawPotency += 40;
                ClearFinisherVenoms(world);
                world.ApplySelfStatus(BuffGrimhuntersVenom, "乱击锐牙", 60_000, initialGraceMs: 600);
                if (lv >= 90) world.AddPrimaryGauge(10);
                if (lv >= 60) world.SetJobInt(SerpentKey, SerpentLastLash);
                world.LastComboActionId = 0;
                break;

            case Vicewinder:
                world.SetJobInt(DreadKey, DreadVicewinder);
                if (lv >= 82)
                    world.SecondaryGauge = System.Math.Min(GetMaxRattlingCoils(lv), world.SecondaryGauge + 1);
                break;

            case HuntersCoil:
            {
                ApplyHuntersInstinct(world);
                if (lv >= 90) world.AddPrimaryGauge(5);
                var prev = world.GetJobInt(DreadKey);
                world.SetJobInt(DreadKey, prev == DreadVicewinder ? DreadHuntersCoil : DreadNone);
                if (lv >= 75)
                {
                    ClearTwinVenoms(world);
                    world.ApplySelfStatus(BuffHuntersVenom, "连击双锐牙", 30_000, initialGraceMs: 600);
                    world.SetJobInt(TwinModeKey, 1);
                    world.SetJobInt(TwinMaskKey, 3);
                    world.SetJobInt(TwinOriginKey, 1);
                }
                break;
            }

            case SwiftskinsCoil:
            {
                ApplySwiftscaled(world);
                if (lv >= 90) world.AddPrimaryGauge(5);
                var prev = world.GetJobInt(DreadKey);
                world.SetJobInt(DreadKey, prev == DreadVicewinder ? DreadSwiftskinsCoil : DreadNone);
                if (lv >= 75)
                {
                    ClearTwinVenoms(world);
                    world.ApplySelfStatus(BuffSwiftskinsVenom, "乱击双锐牙", 30_000, initialGraceMs: 600);
                    world.SetJobInt(TwinModeKey, 1);
                    world.SetJobInt(TwinMaskKey, 3);
                    world.SetJobInt(TwinOriginKey, 2);
                }
                break;
            }

            case Vicepit:
                world.SetJobInt(DreadKey, DreadVicepit);
                if (lv >= 82)
                    world.SecondaryGauge = System.Math.Min(GetMaxRattlingCoils(lv), world.SecondaryGauge + 1);
                break;

            case HuntersDen:
            {
                ApplyHuntersInstinct(world);
                if (lv >= 90) world.AddPrimaryGauge(5);
                var prev = world.GetJobInt(DreadKey);
                world.SetJobInt(DreadKey, prev == DreadVicepit ? DreadHuntersDen : DreadNone);
                if (lv >= 80)
                {
                    ClearTwinVenoms(world);
                    world.ApplySelfStatus(BuffFellhuntersVenom, "连闪双锐牙", 30_000, initialGraceMs: 600);
                    world.SetJobInt(TwinModeKey, 2);
                    world.SetJobInt(TwinMaskKey, 3);
                    world.SetJobInt(TwinOriginKey, 1);
                }
                break;
            }

            case SwiftskinsDen:
            {
                ApplySwiftscaled(world);
                if (lv >= 90) world.AddPrimaryGauge(5);
                var prev = world.GetJobInt(DreadKey);
                world.SetJobInt(DreadKey, prev == DreadVicepit ? DreadSwiftskinsDen : DreadNone);
                if (lv >= 80)
                {
                    ClearTwinVenoms(world);
                    world.ApplySelfStatus(BuffFellskinsVenom, "乱闪双锐牙", 30_000, initialGraceMs: 600);
                    world.SetJobInt(TwinModeKey, 2);
                    world.SetJobInt(TwinMaskKey, 3);
                    world.SetJobInt(TwinOriginKey, 2);
                }
                break;
            }

            case Reawaken:
                if (!world.SelfStatuses.Remove(BuffReadyToReawaken))
                    world.AddPrimaryGauge(-50);
                world.ApplySelfStatus(BuffReawakened, "祖灵降临", 30_000, initialGraceMs: 600);
                world.SetJobInt(AnguineKey, lv >= 96 ? 5 : 4);
                world.SetJobInt(ReawakenStepKey, 1);
                break;

            case FirstGeneration:
                if (world.GetJobInt(ReawakenStepKey) == 1) rawPotency = 680;
                world.SetJobInt(ReawakenStepKey, 2);
                ConsumeAnguineAndMaybeFinish(world, 1, lv >= 100 ? SerpentFirstLegacy : SerpentNone);
                break;

            case SecondGeneration:
                if (world.GetJobInt(ReawakenStepKey) == 2) rawPotency = 680;
                world.SetJobInt(ReawakenStepKey, 3);
                ConsumeAnguineAndMaybeFinish(world, 1, lv >= 100 ? SerpentSecondLegacy : SerpentNone);
                break;

            case ThirdGeneration:
                if (world.GetJobInt(ReawakenStepKey) == 3) rawPotency = 680;
                world.SetJobInt(ReawakenStepKey, 4);
                ConsumeAnguineAndMaybeFinish(world, 1, lv >= 100 ? SerpentThirdLegacy : SerpentNone);
                break;

            case FourthGeneration:
                if (world.GetJobInt(ReawakenStepKey) == 4) rawPotency = 680;
                world.SetJobInt(ReawakenStepKey, 5);
                ConsumeAnguineAndMaybeFinish(world, 1, lv >= 100 ? SerpentFourthLegacy : SerpentNone);
                break;

            case Ouroboros:
                world.SetJobInt(AnguineKey, 0);
                world.SetJobInt(ReawakenStepKey, 0);
                world.SelfStatuses.Remove(BuffReawakened);
                break;

            case UncoiledFury:
                world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 1);
                if (lv >= 92)
                {
                    ClearTwinVenoms(world);
                    world.ApplySelfStatus(BuffPoisedForTwinfang, "连尾锐尾", 60_000, initialGraceMs: 600);
                    world.SetJobInt(TwinModeKey, 3);
                    world.SetJobInt(TwinMaskKey, 3);
                    world.SetJobInt(TwinOriginKey, 3);
                }
                break;

            case DeathRattle:
            case LastLash:
            case FirstLegacy:
            case SecondLegacy:
            case ThirdLegacy:
            case FourthLegacy:
                world.SetJobInt(SerpentKey, SerpentNone);
                break;

            case TwinfangBite:
                if (world.SelfStatuses.Remove(BuffHuntersVenom)) rawPotency = 170;
                if (world.GetJobInt(TwinOriginKey) == 1)
                    world.ApplySelfStatus(BuffSwiftskinsVenom, "乱击双锐牙", 30_000, initialGraceMs: 600);
                ConsumeTwinMask(world, 1);
                break;

            case TwinbloodBite:
                if (world.SelfStatuses.Remove(BuffSwiftskinsVenom)) rawPotency = 170;
                if (world.GetJobInt(TwinOriginKey) == 2)
                    world.ApplySelfStatus(BuffHuntersVenom, "连击双锐牙", 30_000, initialGraceMs: 600);
                ConsumeTwinMask(world, 2);
                break;

            case TwinfangThresh:
                if (world.SelfStatuses.Remove(BuffFellhuntersVenom)) rawPotency = 80;
                if (world.GetJobInt(TwinOriginKey) == 1)
                    world.ApplySelfStatus(BuffFellskinsVenom, "乱闪双锐牙", 30_000, initialGraceMs: 600);
                ConsumeTwinMask(world, 1);
                break;

            case TwinbloodThresh:
                if (world.SelfStatuses.Remove(BuffFellskinsVenom)) rawPotency = 80;
                if (world.GetJobInt(TwinOriginKey) == 2)
                    world.ApplySelfStatus(BuffFellhuntersVenom, "连闪双锐牙", 30_000, initialGraceMs: 600);
                ConsumeTwinMask(world, 2);
                break;

            case UncoiledTwinfang:
                if (world.SelfStatuses.Remove(BuffPoisedForTwinfang)) rawPotency = 170;
                world.ApplySelfStatus(BuffPoisedForTwinblood, "乱尾锐尾", 60_000, initialGraceMs: 600);
                ConsumeTwinMask(world, 1);
                break;

            case UncoiledTwinblood:
                if (world.SelfStatuses.Remove(BuffPoisedForTwinblood)) rawPotency = 170;
                ConsumeTwinMask(world, 2);
                break;

            case SerpentsIre:
                world.SecondaryGauge = System.Math.Min(GetMaxRattlingCoils(lv), world.SecondaryGauge + 1);
                if (lv >= 90)
                    world.ApplySelfStatus(BuffReadyToReawaken, "祖灵降临预备", 30_000, initialGraceMs: 600);
                break;

            case TrueNorth:
                world.ApplySelfStatus(BuffTrueNorth, "真北", 10_000);
                break;
        }

        var gcdBaseMs = actionId switch
        {
            Vicewinder or Vicepit or HuntersCoil or SwiftskinsCoil or HuntersDen or SwiftskinsDen or Ouroboros => 3000,
            UncoiledFury => 3500,
            Reawaken => 2200,
            FirstGeneration or SecondGeneration or ThirdGeneration or FourthGeneration => 2000,
            _ => 2500,
        };

        var recastMs = rule.IsGcd
            ? ComputeScaledGcdMs(world, gcdBaseMs)
            : rule.BaseRecastMs;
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

    private static void ConsumeAnguineAndMaybeFinish(SimWorld world, int amount, int legacySerpent)
    {
        var remain = System.Math.Max(0, world.GetJobInt(AnguineKey) - amount);
        world.SetJobInt(AnguineKey, remain);
        if (legacySerpent != SerpentNone)
            world.SetJobInt(SerpentKey, legacySerpent);
        if (remain <= 0)
        {
            world.SelfStatuses.Remove(BuffReawakened);
            world.SetJobInt(ReawakenStepKey, 0);
        }
    }

    private static void ConsumeTwinMask(SimWorld world, int bit)
    {
        var next = world.GetJobInt(TwinMaskKey) & ~bit;
        world.SetJobInt(TwinMaskKey, next);
        if (next == 0)
        {
            world.SetJobInt(TwinModeKey, 0);
            world.SetJobInt(TwinOriginKey, 0);
        }
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
    }

    public bool IsActionHighlighted(SimWorld world, uint rawActionId)
    {
        SyncReawakenState(world);
        var resolved = ResolveAdjustedActionId(world, rawActionId);
        var anguine = world.GetJobInt(AnguineKey);
        var step = world.GetJobInt(ReawakenStepKey);

        if (resolved == FirstGeneration) return anguine > 0 && step == 1;
        if (resolved == SecondGeneration) return anguine > 0 && step == 2;
        if (resolved == ThirdGeneration) return anguine > 0 && step == 3;
        if (resolved == FourthGeneration) return anguine > 0 && step == 4;
        if (resolved == Ouroboros) return anguine == 1 && world.Stats.Level >= 96;

        if (resolved == SteelFangs) return world.HasSelfStatus(BuffHonedSteel);
        if (resolved == ReavingFangs) return world.HasSelfStatus(BuffHonedReavers);
        if (resolved == FlankstingStrike) return world.HasSelfStatus(BuffFlankstungVenom);
        if (resolved == FlanksbaneFang) return world.HasSelfStatus(BuffFlanksbaneVenom);
        if (resolved == HindstingStrike) return world.HasSelfStatus(BuffHindstungVenom);
        if (resolved == HindsbaneFang) return world.HasSelfStatus(BuffHindsbaneVenom);
        if (resolved == JaggedMaw) return world.HasSelfStatus(BuffGrimhuntersVenom);
        if (resolved == BloodiedMaw) return world.HasSelfStatus(BuffGrimskinsVenom);

        var rule = world.Rules.GetAction(resolved);
        if (rule == null) return false;
        if (rule.ComboFromId != 0)
            return world.LastComboActionId == rule.ComboFromId && world.NowMs < world.ComboExpiresAtMs;
        return CanExecute(world, rawActionId, out _);
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        if (isGcdWindow)
        {
            var anguine = world.GetJobInt(AnguineKey);
            if (anguine > 0)
            {
                var step = world.GetJobInt(ReawakenStepKey);
                if (step == 1 && CanExecute(world, SteelFangs, out _)) list.Add(SteelFangs);
                else if (step == 2 && CanExecute(world, ReavingFangs, out _)) list.Add(ReavingFangs);
                else if (step == 3 && CanExecute(world, HuntersCoil, out _)) list.Add(HuntersCoil);
                else if (step == 4 && CanExecute(world, SwiftskinsCoil, out _)) list.Add(SwiftskinsCoil);
                else if (CanExecute(world, Reawaken, out _)) list.Add(Reawaken);
                return list;
            }

            if (CanExecute(world, HuntersCoil, out _)) list.Add(HuntersCoil);
            if (CanExecute(world, SwiftskinsCoil, out _)) list.Add(SwiftskinsCoil);
            if (CanExecute(world, Reawaken, out _)) list.Add(Reawaken);
            if (CanExecute(world, Vicewinder, out _)) list.Add(Vicewinder);
            if (CanExecute(world, UncoiledFury, out _)) list.Add(UncoiledFury);

            if (world.LastComboActionId is SteelFangs or ReavingFangs && world.NowMs < world.ComboExpiresAtMs)
            {
                list.Add(SteelFangs);   // -> HuntersSting
                list.Add(ReavingFangs); // -> SwiftskinsSting
            }
            else if (world.LastComboActionId is HuntersSting or SwiftskinsSting && world.NowMs < world.ComboExpiresAtMs)
            {
                list.Add(SteelFangs);
                list.Add(ReavingFangs);
            }
            else
            {
                if (world.HasSelfStatus(BuffHonedReavers)) list.Add(ReavingFangs);
                else list.Add(SteelFangs);
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, SerpentsTail, out _)) list.Add(SerpentsTail);
            if (world.HasSelfStatus(BuffSwiftskinsVenom) || world.HasSelfStatus(BuffPoisedForTwinblood))
            {
                if (CanExecute(world, Twinblood, out _)) list.Add(Twinblood);
                if (CanExecute(world, Twinfang, out _)) list.Add(Twinfang);
            }
            else
            {
                if (CanExecute(world, Twinfang, out _)) list.Add(Twinfang);
                if (CanExecute(world, Twinblood, out _)) list.Add(Twinblood);
            }
            if (CanExecute(world, SerpentsIre, out _)) list.Add(SerpentsIre);
        }
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 30.0;
        val += world.SecondaryGauge * 700.0;
        val += world.GetJobInt(AnguineKey) * 650.0;
        if (world.HasSelfStatus(BuffReadyToReawaken)) val += 1500.0;
        if (world.GetJobInt(SerpentKey) != SerpentNone) val += 300.0;
        if (world.GetJobInt(TwinMaskKey) != 0) val += 170.0;
        return val;
    }
}
