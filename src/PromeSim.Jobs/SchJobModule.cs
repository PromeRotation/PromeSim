using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 学者 (SCH, JobId=28) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/sch.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class SchJobModule : IJobModule
{
    public const uint Ruin = 17869;
    public const uint Broil = 3584;
    public const uint BroilII = 7435;
    public const uint BroilIII = 16541;
    public const uint BroilIV = 25865;
    public const uint RuinII = 17870;
    public const uint Bio = 17864;
    public const uint BioII = 17865;
    public const uint Biolysis = 16540;
    public const uint ArtOfWar = 16539;
    public const uint ArtOfWarII = 25866;

    public const uint Physick = 190;
    public const uint SummonEos = 17215;
    public const uint Resurrection = 173;
    public const uint Adloquium = 185;
    public const uint Succor = 186;
    public const uint Concitation = 37013;
    public const uint Manifestation = 37015;
    public const uint Accession = 37016;

    public const uint Aetherflow = 166;
    public const uint EnergyDrain = 167;
    public const uint ChainStratagem = 7436;
    public const uint BanefulImpaction = 37012;
    public const uint Dissipation = 3587;
    public const uint Lustrate = 189;
    public const uint SacredSoil = 188;
    public const uint Indomitability = 3583;
    public const uint Excogitation = 7434;
    public const uint WhisperingDawn = 16537;
    public const uint FeyIllumination = 16538;
    public const uint DeploymentTactics = 3585;
    public const uint EmergencyTactics = 3586;
    public const uint Aetherpact = 7437;
    public const uint Recitation = 16542;
    public const uint FeyBlessing = 16543;
    public const uint SummonSeraph = 16545;
    public const uint Consolation = 16546;
    public const uint Protraction = 25867;
    public const uint Expedient = 25868;
    public const uint Seraphism = 37014;

    public const uint LucidDreaming = 7562;
    public const uint Swiftcast = 7561;
    public const uint Surecast = 7559;
    public const uint Esuna = 7568;
    public const uint Rescue = 7571;

    public const uint DebuffBio = 179;
    public const uint DebuffBioII = 189;
    public const uint DebuffBiolysis = 1895;
    public const uint DebuffChainStratagem = 1221;
    public const uint BuffImpactImminent = 3882;
    public const uint DebuffBanefulImpaction = 3883;
    public const uint BuffDissipation = 791;
    public const uint BuffEmergencyTactics = 792;
    public const uint BuffRecitation = 1896;
    public const uint BuffSeraphism = 3884;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffSwiftcast = 167;
    public const uint BuffSurecast = 160;

    public const string KeyDissipationTimer = "sch_dissipation";
    public const string KeySeraphTimer = "sch_seraph";

    public byte JobId => 28;
    public string JobAbbreviation => "SCH";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 3;    // 以太超流 0..3，开局满 3 豆
        world.PrimaryGaugeMax = 3;
        world.SecondaryGauge = 0;  // 异想以太 0..100
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.SetJobTimerMs(KeyDissipationTimer, 0);
        world.SetJobTimerMs(KeySeraphTimer, 0);

        world.GetCooldownGroup(11, 30_000, 2); // 慰藉 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is Ruin or Broil or BroilII or BroilIII or BroilIV)
        {
            return lv switch
            {
                >= 82 => BroilIV,
                >= 72 => BroilIII,
                >= 64 => BroilII,
                >= 54 => Broil,
                _ => Ruin,
            };
        }

        if (rawActionId is Bio or BioII or Biolysis)
        {
            return lv switch
            {
                >= 72 => Biolysis,
                >= 26 => BioII,
                _ => Bio,
            };
        }

        if (rawActionId is ArtOfWar or ArtOfWarII)
            return lv >= 82 ? ArtOfWarII : ArtOfWar;

        if (rawActionId == Adloquium && lv >= 100 && world.HasSelfStatus(BuffSeraphism))
            return Manifestation;

        if (rawActionId is Succor or Concitation)
        {
            if (lv >= 100 && world.HasSelfStatus(BuffSeraphism))
                return Accession;
            return lv >= 96 ? Concitation : Succor;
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
            Bio => lv >= 2,
            Physick or SummonEos => lv >= 4,
            Esuna => lv >= 10,
            Resurrection => lv >= 12,
            LucidDreaming => lv >= 14,
            Swiftcast => lv >= 18,
            WhisperingDawn => lv >= 20,
            BioII => lv >= 26,
            Adloquium => lv >= 30,
            Succor => lv >= 35,
            RuinII => lv >= 38,
            FeyIllumination => lv >= 40,
            Surecast => lv >= 44,
            Aetherflow or EnergyDrain or Lustrate => lv >= 45,
            ArtOfWar => lv >= 46,
            Rescue => lv >= 48,
            SacredSoil => lv >= 50,
            Indomitability => lv >= 52,
            Broil => lv >= 54,
            DeploymentTactics => lv >= 56,
            EmergencyTactics => lv >= 58,
            Dissipation => lv >= 60,
            Excogitation => lv >= 62,
            BroilII => lv >= 64,
            ChainStratagem => lv >= 66,
            Aetherpact => lv >= 70,
            Biolysis or BroilIII => lv >= 72,
            Recitation => lv >= 74,
            FeyBlessing => lv >= 76,
            SummonSeraph or Consolation => lv >= 80,
            BroilIV or ArtOfWarII => lv >= 82,
            Protraction => lv >= 86,
            Expedient => lv >= 90,
            BanefulImpaction => lv >= 92,
            Concitation => lv >= 96,
            Seraphism or Manifestation or Accession => lv >= 100,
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
            var cd = world.GetCooldownGroup(rule.CooldownGroup, effectiveRecastMs, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        var isRecitationFree = IsRecitationAffected(actionId) && world.HasSelfStatus(BuffRecitation);
        var mpCost = isRecitationFree ? 0 : GetBaseMpCost(actionId);
        if (mpCost > 0 && world.Mp < mpCost)
        {
            reason = $"MP 不足 {mpCost} (当前 {world.Mp})";
            return false;
        }

        switch (actionId)
        {
            case Aetherflow:
                if (!world.InCombat)
                {
                    reason = "以太超流仅限战斗中使用";
                    return false;
                }
                break;

            case Dissipation:
                if (!world.InCombat)
                {
                    reason = "转化仅限战斗中使用";
                    return false;
                }
                if (world.GetJobTimerRemainMs(KeyDissipationTimer) > 0 || world.HasSelfStatus(BuffSeraphism))
                {
                    reason = "小仙女当前不在场或处于炽天附体状态";
                    return false;
                }
                break;

            case EnergyDrain:
            case Lustrate:
            case SacredSoil:
                if (world.PrimaryGauge < 1)
                {
                    reason = "以太超流不足 1";
                    return false;
                }
                break;

            case Indomitability:
            case Excogitation:
                if (!isRecitationFree && world.PrimaryGauge < 1)
                {
                    reason = "以太超流不足 1 且无秘策";
                    return false;
                }
                break;

            case BanefulImpaction:
                if (!world.HasSelfStatus(BuffImpactImminent))
                {
                    reason = "缺少埋伏之毒预备状态 (3882)";
                    return false;
                }
                break;

            case Manifestation:
            case Accession:
                if (!world.HasSelfStatus(BuffSeraphism))
                {
                    reason = "缺少炽天附体状态 (3884)";
                    return false;
                }
                break;

            case Aetherpact:
                if (world.SecondaryGauge < 10 || world.GetJobTimerRemainMs(KeyDissipationTimer) > 0)
                {
                    reason = "异想以太不足 10 或小仙女未同行";
                    return false;
                }
                break;

            case Consolation:
                if (world.GetJobTimerRemainMs(KeySeraphTimer) <= 0)
                {
                    reason = "炽天使未同行";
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
            ?? throw new InvalidOperationException($"未知学者技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var rawPotency = rule.ResolvePotency(lv, comboMatched: false);

        var isRecitationFree = IsRecitationAffected(actionId) && world.HasSelfStatus(BuffRecitation);
        var mpCost = isRecitationFree ? 0 : GetBaseMpCost(actionId);
        if (mpCost > 0)
            world.AddMp(-mpCost);

        if (isRecitationFree)
            world.SelfStatuses.Remove(BuffRecitation);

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
            case Bio:
            {
                ClearBioDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffBio, "毒菌DoT", 30_000, tickPotency: 20, snapMods);
                break;
            }

            case BioII:
            {
                ClearBioDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffBioII, "猛毒菌DoT", 30_000, tickPotency: 40, snapMods);
                break;
            }

            case Biolysis:
            {
                ClearBioDots(world);
                var snapMods = world.CollectDamageModifiers(false, false);
                var tickPotency = lv >= 94 ? 85.0 : 70.0;
                world.ApplyTargetDot(DebuffBiolysis, "蛊毒法DoT", 30_000, tickPotency, snapMods);
                break;
            }

            case Aetherflow:
                world.AddPrimaryGauge(3);
                world.AddMp(2_000); // 恢复最大魔力的 20%
                break;

            case Dissipation:
                world.AddPrimaryGauge(3);
                world.ApplySelfStatus(BuffDissipation, "转化", 30_000, initialGraceMs: 300);
                world.SetJobTimerMs(KeyDissipationTimer, 30_000);
                break;

            case EnergyDrain:
            case Lustrate:
            case SacredSoil:
                world.AddPrimaryGauge(-1);
                if (lv >= 70 && world.GetJobTimerRemainMs(KeyDissipationTimer) <= 0)
                    world.SecondaryGauge = System.Math.Min(100, world.SecondaryGauge + 10);
                break;

            case Indomitability:
            case Excogitation:
                if (!isRecitationFree)
                {
                    world.AddPrimaryGauge(-1);
                    if (lv >= 70 && world.GetJobTimerRemainMs(KeyDissipationTimer) <= 0)
                        world.SecondaryGauge = System.Math.Min(100, world.SecondaryGauge + 10);
                }
                break;

            case ChainStratagem:
                world.TargetStatuses[DebuffChainStratagem] = new ActiveStatus
                {
                    StatusId = DebuffChainStratagem,
                    Name = "连环计",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 20_000,
                    DamageMultiplier = 1.0,
                    CritRateBonus = 0.10,
                    IsRaidBuff = true,
                    IsTargetDebuff = true,
                };
                if (lv >= 92)
                    world.ApplySelfStatus(BuffImpactImminent, "埋伏之毒预备", 30_000, initialGraceMs: 600);
                break;

            case BanefulImpaction:
            {
                world.SelfStatuses.Remove(BuffImpactImminent);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffBanefulImpaction, "埋伏之毒DoT", 15_000, tickPotency: 140, snapMods);
                break;
            }

            case EmergencyTactics:
                world.ApplySelfStatus(BuffEmergencyTactics, "应急战术", 15_000, stacks: 1, initialGraceMs: 300);
                break;

            case Recitation:
                world.ApplySelfStatus(BuffRecitation, "秘策", 15_000, stacks: 1, initialGraceMs: 300);
                break;

            case SummonSeraph:
                world.SetJobTimerMs(KeySeraphTimer, 22_000);
                break;

            case Seraphism:
                world.ApplySelfStatus(BuffSeraphism, "炽天附体", 20_000, initialGraceMs: 300);
                break;

            case Aetherpact:
                world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 10);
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

        var recastMs = rule.IsGcd ? world.BaseGcdMs : ResolveEffectiveRecastMs(world, actionId, rule);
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
        // SCH 状态、DoT 与资源结算均在 Snapshot 提交。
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
            if (GetActiveBioRemainMs(world) <= 4_500 && CanExecute(world, Bio, out _))
                list.Add(ResolveAdjustedActionId(world, Bio));

            if (targets >= 2 && CanExecute(world, ArtOfWar, out _))
            {
                list.Add(ResolveAdjustedActionId(world, ArtOfWar));
            }
            else
            {
                if (CanExecute(world, Ruin, out _))
                    list.Add(ResolveAdjustedActionId(world, Ruin));
                if (world.PrimaryGauge >= 2 && CanExecute(world, RuinII, out _))
                    list.Add(RuinII);
            }
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, ChainStratagem, out _)) list.Add(ChainStratagem);
            if (CanExecute(world, BanefulImpaction, out _)) list.Add(BanefulImpaction);
            if (world.PrimaryGauge == 0 && CanExecute(world, Aetherflow, out _)) list.Add(Aetherflow);
            if (world.PrimaryGauge == 0 && CanExecute(world, Dissipation, out _)) list.Add(Dissipation);
            if (world.PrimaryGauge > 0 && CanExecute(world, EnergyDrain, out _)) list.Add(EnergyDrain);
            if (world.Mp <= 7_500 && CanExecute(world, LucidDreaming, out _)) list.Add(LucidDreaming);
            if (CanExecute(world, Swiftcast, out _)) list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        var lv = world.Stats.Level;
        double val = world.PrimaryGauge * 100.0; // 每颗以太超流 = 100p 能量吸收

        if (world.HasSelfStatus(BuffImpactImminent))
            val += 700.0; // 埋伏之毒 15s = 5 ticks × 140p

        var bioTick = lv >= 94 ? 85.0 : lv >= 72 ? 70.0 : lv >= 26 ? 40.0 : 20.0;
        val += (GetActiveBioRemainMs(world) / 3_000.0) * bioTick;
        val += (world.GetTargetStatusRemainMs(DebuffBanefulImpaction) / 3_000.0) * 140.0;
        return val;
    }

    private static int ResolveEffectiveRecastMs(SimWorld world, uint actionId, JobActionRule rule)
    {
        var lv = world.Stats.Level;
        return actionId switch
        {
            DeploymentTactics => lv >= 88 ? 90_000 : rule.BaseRecastMs, // Trait 494
            Recitation => lv >= 98 ? 60_000 : rule.BaseRecastMs,        // Trait 629
            EmergencyTactics when world.HasSelfStatus(BuffSeraphism) => 1_000,
            _ => rule.BaseRecastMs,
        };
    }

    private static bool IsRecitationAffected(uint actionId)
        => actionId is Adloquium or Succor or Concitation or Indomitability or Excogitation;

    private static int GetBaseMpCost(uint actionId) => actionId switch
    {
        SummonEos => 200,
        Ruin or Bio or BioII => 300,
        Broil or BroilII or BroilIII or BroilIV or RuinII or Biolysis or ArtOfWar or ArtOfWarII or Physick or Esuna => 400,
        Adloquium or Succor or Concitation or Manifestation or Accession => 900,
        Resurrection => 2_400,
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

    private static void ClearBioDots(SimWorld world)
    {
        world.TargetStatuses.Remove(DebuffBio);
        world.TargetStatuses.Remove(DebuffBioII);
        world.TargetStatuses.Remove(DebuffBiolysis);
    }

    private static long GetActiveBioRemainMs(SimWorld world)
    {
        return System.Math.Max(
            world.GetTargetStatusRemainMs(DebuffBiolysis),
            System.Math.Max(
                world.GetTargetStatusRemainMs(DebuffBioII),
                world.GetTargetStatusRemainMs(DebuffBio)));
    }
}
