using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 暗黑骑士 (DRK, JobId=32) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/drk.json)，经 Lv100 FFLogs 实战日志回放校准。
/// </summary>
public sealed class DrkJobModule : IJobModule
{
    public const uint HardSlash = 3617;
    public const uint SyphonStrike = 3623;
    public const uint Souleater = 3632;
    public const uint Unleash = 3621;
    public const uint StalwartSoul = 16468;
    public const uint Unmend = 3624;
    public const uint Bloodspiller = 7392;
    public const uint Quietus = 7391;
    public const uint ScarletDelirium = 36928;
    public const uint Comeuppance = 36929;
    public const uint Torcleaver = 36930;
    public const uint Impalement = 36931;
    public const uint Disesteem = 36932;

    public const uint EdgeOfDarkness = 16467;
    public const uint EdgeOfShadow = 16470;
    public const uint FloodOfDarkness = 16466;
    public const uint FloodOfShadow = 16469;
    public const uint BloodWeapon = 3625;
    public const uint Delirium = 7390;
    public const uint CarveAndSpit = 3643;
    public const uint AbyssalDrain = 3641;
    public const uint SaltedEarth = 3639;
    public const uint SaltAndDarkness = 25755;
    public const uint Shadowbringer = 25757;
    public const uint LivingShadow = 16472;
    public const uint TheBlackestNight = 7393;
    public const uint Shadowstride = 36926;
    public const uint Grit = 3629;
    public const uint ReleaseGrit = 32067;
    public const uint Provoke = 7533;
    public const uint Rampart = 7531;

    public const uint BuffBloodWeapon = 742;
    public const uint BuffGrit = 743;
    public const uint BuffSaltedEarth = 749;
    public const uint BuffBlackestNight = 1178;
    public const uint BuffDeliriumLegacy = 1972;
    public const uint BuffScarletDelirium = 3836;
    public const uint BuffScorn = 3837;

    public byte JobId => 32;
    public string JobAbbreviation => "DRK";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0; // 暗血 0-100
        world.PrimaryGaugeMax = 100;
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.JobComboStage = 0; // 0=待血红乱, 1=待报应, 2=待戮山
        world.DarksideExpiresAtMs = long.MinValue / 4;
        world.ShadowExpiresAtMs = long.MinValue / 4;
        world.HasDarkArts = false;
        world.GetCooldownGroup(23, 60_000, 2); // 暗影使者 2 层
        world.GetCooldownGroup(8, 30_000, 2);  // 暗影步 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is BloodWeapon or Delirium)
            return lv >= 68 ? Delirium : BloodWeapon;

        if (rawActionId is EdgeOfDarkness or EdgeOfShadow)
            return lv >= 74 ? EdgeOfShadow : EdgeOfDarkness;

        if (rawActionId is FloodOfDarkness or FloodOfShadow)
            return lv >= 74 ? FloodOfShadow : FloodOfDarkness;

        if (rawActionId == Bloodspiller && lv >= 96 && world.HasSelfStatus(BuffScarletDelirium))
        {
            return world.JobComboStage switch
            {
                1 => Comeuppance,
                2 => Torcleaver,
                _ => ScarletDelirium,
            };
        }

        if (rawActionId == Quietus && lv >= 96 && world.HasSelfStatus(BuffScarletDelirium))
            return Impalement;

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
            HardSlash => lv >= 1,
            SyphonStrike => lv >= 2,
            Unleash => lv >= 6,
            Grit or ReleaseGrit => lv >= 10,
            Unmend or Provoke => lv >= 15,
            Souleater => lv >= 26,
            FloodOfDarkness => lv >= 30,
            BloodWeapon => lv >= 35,
            EdgeOfDarkness or StalwartSoul => lv >= 40,
            SaltedEarth => lv >= 52,
            Shadowstride => lv >= 54,
            AbyssalDrain => lv >= 56,
            CarveAndSpit => lv >= 60,
            Bloodspiller => lv >= 62,
            Quietus => lv >= 64,
            Delirium => lv >= 68,
            TheBlackestNight => lv >= 70,
            EdgeOfShadow or FloodOfShadow => lv >= 74,
            LivingShadow => lv >= 80,
            SaltAndDarkness => lv >= 86,
            Shadowbringer => lv >= 90,
            ScarletDelirium or Comeuppance or Torcleaver or Impalement => lv >= 96,
            Disesteem => lv >= 100,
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
            case Bloodspiller:
            case Quietus:
                if (world.PrimaryGauge < 50 && !world.HasSelfStatus(BuffDeliriumLegacy))
                {
                    reason = $"暗血不足 50 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case ScarletDelirium:
                if (!world.HasSelfStatus(BuffScarletDelirium))
                {
                    reason = "缺少血乱状态 (3836)";
                    return false;
                }
                break;

            case Comeuppance:
                if (!world.HasSelfStatus(BuffScarletDelirium) || world.JobComboStage != 1)
                {
                    reason = "未处于报应连击阶段";
                    return false;
                }
                break;

            case Torcleaver:
                if (!world.HasSelfStatus(BuffScarletDelirium) || world.JobComboStage != 2)
                {
                    reason = "未处于戮山连击阶段";
                    return false;
                }
                break;

            case Impalement:
                if (!world.HasSelfStatus(BuffScarletDelirium))
                {
                    reason = "缺少血乱状态 (3836)";
                    return false;
                }
                break;

            case Disesteem:
                if (!world.HasSelfStatus(BuffScorn))
                {
                    reason = "缺少掠影的蔑视预备";
                    return false;
                }
                break;

            case EdgeOfDarkness:
            case EdgeOfShadow:
            case FloodOfDarkness:
            case FloodOfShadow:
                if (!world.HasDarkArts && world.Mp < 3000)
                {
                    reason = $"MP 不足 3000 且无暗技 (当前 MP {world.Mp})";
                    return false;
                }
                break;

            case TheBlackestNight:
                if (world.Mp < 3000)
                {
                    reason = $"MP 不足 3000 (当前 {world.Mp})";
                    return false;
                }
                break;

            case SaltAndDarkness:
                if (!world.HasSelfStatus(BuffSaltedEarth))
                {
                    reason = "缺少腐秽大地状态";
                    return false;
                }
                break;

            case Shadowbringer:
                if (!world.IsDarksideActive)
                {
                    reason = "缺少暗黑状态";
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
            ?? throw new InvalidOperationException($"未知暗黑骑士技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        var rawPotency = rule.ResolvePotency(lv, comboMatched);
        List<DelayedPetHit>? petHits = null;

        // 嗜血 (742)：所有战技/魔法 GCD 命中消耗 1 层，回 600 MP + 10 暗血 (Lv66+)
        if (rule.IsGcd && world.ConsumeSelfStatusStack(BuffBloodWeapon))
        {
            world.AddMp(600);
            if (lv >= 66)
                world.AddPrimaryGauge(10);
        }

        switch (actionId)
        {
            case SyphonStrike:
                if (comboMatched)
                    world.AddMp(600);
                break;

            case Souleater:
                if (comboMatched && lv >= 62)
                    world.AddPrimaryGauge(20);
                break;

            case StalwartSoul:
                if (comboMatched)
                {
                    world.AddMp(600);
                    if (lv >= 62)
                        world.AddPrimaryGauge(20);
                }
                break;

            case Unmend:
                if (lv >= 84)
                {
                    var strideCd = world.GetCooldownGroup(8, 30_000, 2);
                    strideCd.ReduceCooldown(world.NowMs, 5_000);
                }
                break;

            case Bloodspiller:
                if (world.ConsumeSelfStatusStack(BuffDeliriumLegacy))
                    world.AddMp(200);
                else
                    world.AddPrimaryGauge(-50);
                break;

            case Quietus:
                if (world.ConsumeSelfStatusStack(BuffDeliriumLegacy))
                    world.AddMp(500);
                else
                    world.AddPrimaryGauge(-50);
                break;

            case ScarletDelirium:
                world.ConsumeSelfStatusStack(BuffScarletDelirium);
                world.AddMp(200);
                world.JobComboStage = 1;
                break;

            case Comeuppance:
                world.ConsumeSelfStatusStack(BuffScarletDelirium);
                world.AddMp(200);
                world.JobComboStage = 2;
                break;

            case Torcleaver:
                world.ConsumeSelfStatusStack(BuffScarletDelirium);
                world.AddMp(200);
                world.JobComboStage = 0;
                break;

            case Impalement:
                world.ConsumeSelfStatusStack(BuffScarletDelirium);
                world.AddMp(500);
                if (!world.HasSelfStatus(BuffScarletDelirium))
                    world.JobComboStage = 0;
                break;

            case Disesteem:
                world.SelfStatuses.Remove(BuffScorn);
                break;

            case EdgeOfDarkness:
            case EdgeOfShadow:
            case FloodOfDarkness:
            case FloodOfShadow:
                if (world.HasDarkArts)
                    world.HasDarkArts = false;
                else
                    world.AddMp(-3000);
                world.ExtendDarkside(30_000, 60_000);
                break;

            case BloodWeapon:
                world.ApplySelfStatus(BuffBloodWeapon, "嗜血", 15_000, stacks: 3, initialGraceMs: 600);
                break;

            case Delirium:
                world.JobComboStage = 0;
                world.ApplySelfStatus(BuffBloodWeapon, "嗜血", 15_000, stacks: 3, initialGraceMs: 600);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffScarletDelirium, "血乱", 15_000, stacks: 3, initialGraceMs: 600);
                else
                    world.ApplySelfStatus(BuffDeliriumLegacy, "血乱", 15_000, stacks: 3, initialGraceMs: 600);
                break;

            case CarveAndSpit:
            case AbyssalDrain:
                world.AddMp(600);
                break;

            case SaltedEarth:
            {
                world.ApplySelfStatus(BuffSaltedEarth, "腐秽大地", 15_000, initialGraceMs: 600);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(BuffSaltedEarth, "腐秽大地DoT", 15_000, tickPotency: 50, snapMods);
                break;
            }

            case LivingShadow:
            {
                world.ShadowExpiresAtMs = world.NowMs + 22_000;
                if (lv >= 100)
                    world.ApplySelfStatus(BuffScorn, "掠影的蔑视预备", 30_000, initialGraceMs: 600);

                // sqpack 7.x 英雄的掠影：登场动画 ~6s 后依次施放 5 段攻击（Lv100: 420x3 + 570 + 620 = 2450 威）
                var basePet = lv >= 88 ? 420.0 : 340.0;
                var sbPet = lv >= 90 ? 570.0 : basePet;
                var disesteemPet = lv >= 100 ? 620.0 : basePet;
                petHits =
                [
                    new DelayedPetHit(6_000, basePet, IsAoe: true, AoeFalloff: 0.75, Name: "掠影·吸血深渊"),
                    new DelayedPetHit(8_500, basePet, IsAoe: true, AoeFalloff: 0.75, Name: "掠影·暗影波动"),
                    new DelayedPetHit(11_000, sbPet, IsAoe: true, AoeFalloff: 0.75, Name: "掠影·暗影使者"),
                    new DelayedPetHit(13_500, basePet, IsAoe: false, AoeFalloff: 1.0, Name: "掠影·暗影锋"),
                    new DelayedPetHit(16_000, disesteemPet, IsAoe: true, AoeFalloff: 0.75, Name: "掠影·掠影的蔑视"),
                ];
                break;
            }

            case TheBlackestNight:
                world.AddMp(-3000);
                world.ApplySelfStatus(BuffBlackestNight, "至黑之夜", 7_000, initialGraceMs: 300);
                break;
        }

        // 若红血乱已耗尽或过期，确保连击阶段归零
        if (!world.HasSelfStatus(BuffScarletDelirium))
            world.JobComboStage = 0;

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
            MaxCharges: maxCharges,
            DelayedStatuses: null,
            DelayedPetHits: petHits);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // DRK 状态与分身打击已在 Snapshot 入队。
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        if (isGcdWindow)
        {
            if (CanExecute(world, Disesteem, out _)) list.Add(Disesteem);
            if (CanExecute(world, Bloodspiller, out _)) list.Add(Bloodspiller);

            if (world.LastComboActionId == SyphonStrike && world.NowMs < world.ComboExpiresAtMs)
                list.Add(Souleater);
            else if (world.LastComboActionId == HardSlash && world.NowMs < world.ComboExpiresAtMs)
                list.Add(SyphonStrike);
            else
                list.Add(HardSlash);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, LivingShadow, out _)) list.Add(LivingShadow);
            if (CanExecute(world, BloodWeapon, out _)) list.Add(BloodWeapon);
            if (CanExecute(world, EdgeOfDarkness, out _)) list.Add(EdgeOfDarkness);
            if (CanExecute(world, Shadowbringer, out _)) list.Add(Shadowbringer);
            if (CanExecute(world, CarveAndSpit, out _)) list.Add(CarveAndSpit);
            if (CanExecute(world, SaltedEarth, out _)) list.Add(SaltedEarth);
            if (CanExecute(world, SaltAndDarkness, out _)) list.Add(SaltAndDarkness);
        }
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 12.0; // 50 暗血 ≈ 600 威
        val += (world.Mp / 3000.0) * 460.0;     // 3000 MP ≈ 460 威
        if (world.HasDarkArts) val += 460.0;
        if (world.HasSelfStatus(BuffScorn)) val += 600.0;
        val += world.GetSelfStatusStacks(BuffScarletDelirium) * 350.0;
        return val;
    }
}
