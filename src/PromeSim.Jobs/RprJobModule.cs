using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 钐镰客 (RPR, JobId=39) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/rpr.json, Build 2026.11.25.0000.0000)。
/// 注意：为与 PromeSim.HostShim/PromeBinaryAbiShims.cs 的 JobGaugeHelper.RPR 契约严格对齐，
/// JobInts["rpr_void"] 对应中文量谱「夜游魂」(附体 5 层，供虚无/交错/阴冷收割与团契消耗)，
/// JobInts["rpr_lemure"] 对应中文量谱「虚无魂」(收割获得，每 2 层供夜游魂切割/钐割消耗)。
/// </summary>
public sealed class RprJobModule : IJobModule
{
    public const uint Slice = 24373;
    public const uint WaxingSlice = 24374;
    public const uint InfernalSlice = 24375;
    public const uint SpinningScythe = 24376;
    public const uint NightmareScythe = 24377;
    public const uint ShadowOfDeath = 24378;
    public const uint WhorlOfDeath = 24379;
    public const uint SoulSlice = 24380;
    public const uint SoulScythe = 24381;

    public const uint Gibbet = 24382;
    public const uint Gallows = 24383;
    public const uint Guillotine = 24384;
    public const uint ExecutionersGibbet = 36970;
    public const uint ExecutionersGallows = 36971;
    public const uint ExecutionersGuillotine = 36972;

    public const uint PlentifulHarvest = 24385;
    public const uint Harpe = 24386;
    public const uint Soulsow = 24387;
    public const uint HarvestMoon = 24388;

    public const uint VoidReaping = 24395;
    public const uint CrossReaping = 24396;
    public const uint GrimReaping = 24397;
    public const uint Communio = 24398;
    public const uint Perfectio = 36973;

    public const uint BloodStalk = 24389;
    public const uint UnveiledGibbet = 24390;
    public const uint UnveiledGallows = 24391;
    public const uint GrimSwathe = 24392;
    public const uint Gluttony = 24393;
    public const uint Enshroud = 24394;
    public const uint LemuresSlice = 24399;
    public const uint LemuresScythe = 24400;
    public const uint Sacrificium = 36969;
    public const uint ArcaneCircle = 24405;
    public const uint HellsIngress = 24401;
    public const uint HellsEgress = 24402;
    public const uint Regress = 24403;
    public const uint ArcaneCrest = 24404;

    public const uint TrueNorth = 7546;
    public const uint Feint = 7549;
    public const uint SecondWind = 7541;
    public const uint Bloodbath = 7542;

    public const uint BuffTrueNorth = 1250;
    public const uint DebuffDeathsDesign = 2586;
    public const uint BuffSoulReaver = 2587;
    public const uint BuffEnhancedGibbet = 2588;
    public const uint BuffEnhancedGallows = 2589;
    public const uint BuffEnhancedVoidReaping = 2590;
    public const uint BuffEnhancedCrossReaping = 2591;
    public const uint BuffImmortalSacrifice = 2592;
    public const uint BuffEnshrouded = 2593;
    public const uint BuffSoulsow = 2594;
    public const uint BuffThreshold = 2595;
    public const uint BuffCrestOfTimeBorrowed = 2596;
    public const uint BuffArcaneCircle = 2599;
    public const uint BuffCircleOfSacrifice = 2600;
    public const uint BuffEnhancedHarpe = 2845;
    public const uint BuffBloodsownCircle = 2972;
    public const uint BuffOblatio = 3857;
    public const uint BuffExecutioner = 3858;
    public const uint BuffPerfectioOcculta = 3859;
    public const uint BuffPerfectioParata = 3860;
    public const uint BuffIdealHost = 3905;

    // 与 PromeBinaryAbiShims.JobGaugeHelper.RPR 严格一致的键名
    public const string NightSoulKey = "rpr_void";      // 夜游魂 (0-5, 附体后 5 层)
    public const string VoidOrbKey = "rpr_lemure";      // 虚无魂 (0-5, 收割后 +1, 夜游魂切割耗 2)
    public const string EnshroudTimerKey = "rpr_enshroud";

    public byte JobId => 39;
    public string JobAbbreviation => "RPR";

    private static bool IsEnshrouded(SimWorld world)
    {
        SyncEnshroud(world);
        return world.GetJobInt(NightSoulKey) > 0 && world.GetJobTimerRemainMs(EnshroudTimerKey) > 0;
    }

    private static void SyncEnshroud(SimWorld world)
    {
        if (world.GetJobInt(NightSoulKey) > 0 && world.GetJobTimerRemainMs(EnshroudTimerKey) <= 0)
            EndEnshroud(world);
    }

    private static void EndEnshroud(SimWorld world)
    {
        world.SetJobInt(NightSoulKey, 0);
        world.SetJobInt(VoidOrbKey, 0);
        world.SetJobTimerMs(EnshroudTimerKey, 0);
        world.SelfStatuses.Remove(BuffEnshrouded);
        world.SelfStatuses.Remove(BuffOblatio);
        world.SelfStatuses.Remove(BuffEnhancedVoidReaping);
        world.SelfStatuses.Remove(BuffEnhancedCrossReaping);
    }

    private static void AddShroud(SimWorld world, int delta)
    {
        if (delta == 0)
            return;
        if (delta > 0)
        {
            var next = world.SecondaryGauge + delta;
            if (next > 100)
            {
                world.GaugeOvercapTotal += next - 100;
                world.SecondaryGauge = 100;
            }
            else
            {
                world.SecondaryGauge = next;
            }
        }
        else
        {
            world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge + delta);
        }
    }

    private static void ApplyDeathsDesign(SimWorld world)
    {
        var curRemain = world.GetTargetStatusRemainMs(DebuffDeathsDesign);
        var nextRemain = System.Math.Min(60_000, curRemain + 30_000);
        world.TargetStatuses[DebuffDeathsDesign] = new ActiveStatus
        {
            StatusId = DebuffDeathsDesign,
            Name = "死亡烙印",
            AppliedAtMs = world.NowMs,
            ExpiresAtMs = world.NowMs + nextRemain,
            DamageMultiplier = 1.10,
            IsTargetDebuff = true,
            IsRaidBuff = false,
        };
    }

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
        world.PrimaryGauge = 0;      // 灵魂值 0-100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0;    // 魂衣值 0-100
        world.SetJobInt(NightSoulKey, 0);
        world.SetJobInt(VoidOrbKey, 0);
        world.SetJobTimerMs(EnshroudTimerKey, 0);
        world.GetCooldownGroup(9, 30_000, ResolveEffectiveMaxCharges(world, SoulSlice)); // 灵魂切割/钐割
        world.GetCooldownGroup(46, 45_000, 2); // 真北 2 层
        if (world.Stats.Level >= 82)
            world.ApplySelfStatus(BuffSoulsow, "播魂种", 3_600_000); // 开怪前已读条播魂种
    }

    public void OnServerTick(SimWorld world)
    {
        SyncEnshroud(world);
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var enshrouded = IsEnshrouded(world);
        var lv = world.Stats.Level;

        if (rawActionId == Gibbet)
        {
            if (enshrouded) return VoidReaping;
            if (lv >= 96 && world.HasSelfStatus(BuffExecutioner)) return ExecutionersGibbet;
            return Gibbet;
        }

        if (rawActionId == Gallows)
        {
            if (enshrouded) return CrossReaping;
            if (lv >= 96 && world.HasSelfStatus(BuffExecutioner)) return ExecutionersGallows;
            return Gallows;
        }

        if (rawActionId == Guillotine)
        {
            if (enshrouded) return GrimReaping;
            if (lv >= 96 && world.HasSelfStatus(BuffExecutioner)) return ExecutionersGuillotine;
            return Guillotine;
        }

        if (rawActionId == BloodStalk)
        {
            if (enshrouded && lv >= 86) return LemuresSlice;
            if (lv >= 70 && world.HasSelfStatus(BuffEnhancedGibbet)) return UnveiledGibbet;
            if (lv >= 70 && world.HasSelfStatus(BuffEnhancedGallows)) return UnveiledGallows;
            return BloodStalk;
        }

        if (rawActionId == GrimSwathe)
        {
            if (enshrouded && lv >= 86) return LemuresScythe;
            return GrimSwathe;
        }

        if (rawActionId == Gluttony)
        {
            if (enshrouded && lv >= 92 && world.HasSelfStatus(BuffOblatio))
                return Sacrificium;
            return Gluttony;
        }

        if (rawActionId == Communio)
        {
            if (lv >= 100 && world.HasSelfStatus(BuffPerfectioParata))
                return Perfectio;
            return Communio;
        }

        if (rawActionId == Soulsow && world.HasSelfStatus(BuffSoulsow))
            return HarvestMoon;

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
            Slice => lv >= 1,
            WaxingSlice => lv >= 5,
            SecondWind => lv >= 8,
            ShadowOfDeath => lv >= 10,
            Bloodbath => lv >= 12,
            Harpe => lv >= 15,
            HellsIngress or HellsEgress => lv >= 20,
            Feint => lv >= 22,
            SpinningScythe => lv >= 25,
            InfernalSlice => lv >= 30,
            WhorlOfDeath => lv >= 35,
            ArcaneCrest => lv >= 40,
            NightmareScythe => lv >= 45,
            BloodStalk or TrueNorth => lv >= 50,
            GrimSwathe => lv >= 55,
            SoulSlice => lv >= 60,
            SoulScythe => lv >= 65,
            Gibbet or Gallows or Guillotine or UnveiledGibbet or UnveiledGallows => lv >= 70,
            ArcaneCircle => lv >= 72,
            Regress => lv >= 74,
            Gluttony => lv >= 76,
            Enshroud or VoidReaping or CrossReaping or GrimReaping => lv >= 80,
            Soulsow or HarvestMoon => lv >= 82,
            LemuresSlice or LemuresScythe => lv >= 86,
            PlentifulHarvest => lv >= 88,
            Communio => lv >= 90,
            Sacrificium => lv >= 92,
            ExecutionersGibbet or ExecutionersGallows or ExecutionersGuillotine => lv >= 96,
            Perfectio => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecute(SimWorld world, uint rawActionId, out string reason)
    {
        var enshrouded = IsEnshrouded(world);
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
                // 灵魂切割/灵魂钐割：独立 30s 复唱，不受技速/加速影响
                var maxChg = rule.ResolveMaxCharges(lv);
                var cd = world.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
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

        switch (actionId)
        {
            case BloodStalk:
            case UnveiledGibbet:
            case UnveiledGallows:
            case GrimSwathe:
            case Gluttony:
                if (enshrouded)
                {
                    reason = "夜游魂衣附体状态中无法发动常规化身技能";
                    return false;
                }
                if (world.PrimaryGauge < 50)
                {
                    reason = $"灵魂不足 50 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case Gibbet:
            case Gallows:
            case Guillotine:
                if (!world.HasSelfStatus(BuffSoulReaver))
                {
                    reason = "缺少妖异之镰状态 (2587)";
                    return false;
                }
                break;

            case ExecutionersGibbet:
            case ExecutionersGallows:
            case ExecutionersGuillotine:
                if (!world.HasSelfStatus(BuffExecutioner))
                {
                    reason = "缺少处刑人状态 (3858)";
                    return false;
                }
                break;

            case Enshroud:
                if (enshrouded)
                {
                    reason = "已处于夜游魂衣附体状态";
                    return false;
                }
                if (!world.HasSelfStatus(BuffIdealHost) && world.SecondaryGauge < 50)
                {
                    reason = $"魂衣不足 50 且无夜游魂衣预备 (当前 {world.SecondaryGauge})";
                    return false;
                }
                break;

            case VoidReaping:
            case CrossReaping:
            case GrimReaping:
            case Communio:
                if (!enshrouded || world.GetJobInt(NightSoulKey) < 1)
                {
                    reason = "缺少夜游魂档数";
                    return false;
                }
                break;

            case LemuresSlice:
            case LemuresScythe:
                if (!enshrouded || world.GetJobInt(VoidOrbKey) < 2)
                {
                    reason = $"虚无魂不足 2 档 (当前 {world.GetJobInt(VoidOrbKey)})";
                    return false;
                }
                break;

            case Sacrificium:
                if (!enshrouded || !world.HasSelfStatus(BuffOblatio))
                {
                    reason = "缺少祭牲预备状态 (3857) 或未附体";
                    return false;
                }
                break;

            case PlentifulHarvest:
                if (world.HasSelfStatus(BuffBloodsownCircle) || world.GetSelfStatusStacks(BuffImmortalSacrifice) < 1)
                {
                    reason = "处于死亡祭祀中或缺少死亡祭品";
                    return false;
                }
                break;

            case Perfectio:
                if (!world.HasSelfStatus(BuffPerfectioParata))
                {
                    reason = "缺少完人预备状态 (3860)";
                    return false;
                }
                break;

            case HarvestMoon:
                if (!world.HasSelfStatus(BuffSoulsow))
                {
                    reason = "缺少播魂种状态 (2594)";
                    return false;
                }
                break;

            case Regress:
                if (!world.HasSelfStatus(BuffThreshold))
                {
                    reason = "缺少回退预备状态 (2595)";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        SyncEnshroud(world);
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知钐镰客技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        double rawPotency = rule.ResolvePotency(lv, comboMatched);
        List<DelayedStatusGrant>? delayedStatuses = null;
        int effectiveCastMs = rule.CastMs;

        // 发动非妖异/处刑类战技或魔法时，清除剩余妖异之镰 / 处刑人层数
        if (rule.IsGcd && actionId is not (Gibbet or Gallows or Guillotine or ExecutionersGibbet or ExecutionersGallows or ExecutionersGuillotine))
        {
            world.SelfStatuses.Remove(BuffSoulReaver);
            world.SelfStatuses.Remove(BuffExecutioner);
        }

        // 灵魂切割 / 灵魂钐割：独立 30s 冷却组（不受技速影响）
        if (rule.IsGcd && rule.CooldownGroup != SimWorld.GcdCooldownGroup)
        {
            var maxChg = rule.ResolveMaxCharges(lv);
            world.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg)
                .ConsumeCharge(world.NowMs, rule.BaseRecastMs, maxChg);
        }

        switch (actionId)
        {
            case Slice:
            case SpinningScythe:
                if (lv >= 50) world.AddPrimaryGauge(10);
                break;

            case WaxingSlice:
            case InfernalSlice:
            case NightmareScythe:
                if (comboMatched && lv >= 50) world.AddPrimaryGauge(10);
                break;

            case ShadowOfDeath:
            case WhorlOfDeath:
                ApplyDeathsDesign(world);
                break;

            case SoulSlice:
            case SoulScythe:
                world.AddPrimaryGauge(50);
                break;

            case Gibbet:
                if (world.SelfStatuses.Remove(BuffEnhancedGibbet))
                    rawPotency += 60;
                world.SelfStatuses.Remove(BuffEnhancedGibbet);
                world.ApplySelfStatus(BuffEnhancedGallows, "缢杀效果提高", 60_000, initialGraceMs: 600);
                world.ConsumeSelfStatusStack(BuffSoulReaver);
                if (lv >= 80) AddShroud(world, 10);
                break;

            case Gallows:
                if (world.SelfStatuses.Remove(BuffEnhancedGallows))
                    rawPotency += 60;
                world.SelfStatuses.Remove(BuffEnhancedGallows);
                world.ApplySelfStatus(BuffEnhancedGibbet, "绞决效果提高", 60_000, initialGraceMs: 600);
                world.ConsumeSelfStatusStack(BuffSoulReaver);
                if (lv >= 80) AddShroud(world, 10);
                break;

            case Guillotine:
                world.ConsumeSelfStatusStack(BuffSoulReaver);
                if (lv >= 80) AddShroud(world, 10);
                break;

            case ExecutionersGibbet:
                if (world.SelfStatuses.Remove(BuffEnhancedGibbet))
                    rawPotency += 60;
                world.SelfStatuses.Remove(BuffEnhancedGibbet);
                world.ApplySelfStatus(BuffEnhancedGallows, "缢杀效果提高", 60_000, initialGraceMs: 600);
                world.ConsumeSelfStatusStack(BuffExecutioner);
                if (lv >= 80) AddShroud(world, 10);
                break;

            case ExecutionersGallows:
                if (world.SelfStatuses.Remove(BuffEnhancedGallows))
                    rawPotency += 60;
                world.SelfStatuses.Remove(BuffEnhancedGallows);
                world.ApplySelfStatus(BuffEnhancedGibbet, "绞决效果提高", 60_000, initialGraceMs: 600);
                world.ConsumeSelfStatusStack(BuffExecutioner);
                if (lv >= 80) AddShroud(world, 10);
                break;

            case ExecutionersGuillotine:
                world.ConsumeSelfStatusStack(BuffExecutioner);
                if (lv >= 80) AddShroud(world, 10);
                break;

            case PlentifulHarvest:
            {
                var stacks = System.Math.Clamp(world.GetSelfStatusStacks(BuffImmortalSacrifice), 1, 8);
                rawPotency = 720 + (stacks - 1) * 40;
                world.SelfStatuses.Remove(BuffImmortalSacrifice);
                world.ApplySelfStatus(BuffIdealHost, "夜游魂衣预备", 30_000, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffPerfectioOcculta, "补完", 30_000, initialGraceMs: 600);
                break;
            }

            case Harpe:
                if (world.SelfStatuses.Remove(BuffEnhancedHarpe))
                {
                    effectiveCastMs = 0;
                    world.GetCooldownGroup(5, 20_000, 1).ReduceCooldown(world.NowMs, 5_000);
                }
                else
                {
                    effectiveCastMs = ComputeScaledCastMs(world, 1300);
                }
                if (lv >= 50) world.AddPrimaryGauge(10);
                break;

            case Soulsow:
                effectiveCastMs = world.InCombat ? ComputeScaledCastMs(world, 5000) : 0;
                world.ApplySelfStatus(BuffSoulsow, "播魂种", 3_600_000);
                break;

            case HarvestMoon:
                world.SelfStatuses.Remove(BuffSoulsow);
                if (lv >= 50) world.AddPrimaryGauge(10);
                break;

            case BloodStalk:
            case UnveiledGibbet:
            case UnveiledGallows:
            case GrimSwathe:
                world.AddPrimaryGauge(-50);
                if (lv >= 70)
                {
                    world.SelfStatuses.Remove(BuffExecutioner);
                    world.ApplySelfStatus(BuffSoulReaver, "妖异之镰", 30_000, stacks: 1, initialGraceMs: 600);
                }
                break;

            case Gluttony:
                world.AddPrimaryGauge(-50);
                if (lv >= 96)
                {
                    world.SelfStatuses.Remove(BuffSoulReaver);
                    world.ApplySelfStatus(BuffExecutioner, "处刑人", 30_000, stacks: 2, initialGraceMs: 600);
                }
                else
                {
                    world.ApplySelfStatus(BuffSoulReaver, "妖异之镰", 30_000, stacks: 2, initialGraceMs: 600);
                }
                break;

            case Enshroud:
                if (!world.SelfStatuses.Remove(BuffIdealHost))
                    AddShroud(world, -50);
                world.SelfStatuses.Remove(BuffPerfectioParata);
                world.ApplySelfStatus(BuffEnshrouded, "夜游魂", 30_000, initialGraceMs: 600);
                world.SetJobTimerMs(EnshroudTimerKey, 30_000);
                world.SetJobInt(NightSoulKey, 5);
                world.SetJobInt(VoidOrbKey, 0);
                if (lv >= 92)
                    world.ApplySelfStatus(BuffOblatio, "祭牲预备", 30_000, initialGraceMs: 600);
                break;

            case VoidReaping:
                if (world.SelfStatuses.Remove(BuffEnhancedVoidReaping))
                    rawPotency += 60;
                world.ApplySelfStatus(BuffEnhancedCrossReaping, "交错收割效果提高", 30_000, initialGraceMs: 600);
                ConsumeNightSoulAndGrantVoidOrb(world, lv);
                break;

            case CrossReaping:
                if (world.SelfStatuses.Remove(BuffEnhancedCrossReaping))
                    rawPotency += 60;
                world.ApplySelfStatus(BuffEnhancedVoidReaping, "虚无收割效果提高", 30_000, initialGraceMs: 600);
                ConsumeNightSoulAndGrantVoidOrb(world, lv);
                break;

            case GrimReaping:
                ConsumeNightSoulAndGrantVoidOrb(world, lv);
                break;

            case LemuresSlice:
            case LemuresScythe:
                world.SetJobInt(VoidOrbKey, System.Math.Max(0, world.GetJobInt(VoidOrbKey) - 2));
                break;

            case Sacrificium:
                world.SelfStatuses.Remove(BuffOblatio);
                break;

            case Communio:
                effectiveCastMs = ComputeScaledCastMs(world, 1300);
                EndEnshroud(world);
                if (lv >= 100 && world.SelfStatuses.Remove(BuffPerfectioOcculta))
                    world.ApplySelfStatus(BuffPerfectioParata, "完人预备", 30_000, initialGraceMs: 600);
                break;

            case Perfectio:
                world.SelfStatuses.Remove(BuffPerfectioParata);
                break;

            case ArcaneCircle:
                world.ApplySelfStatus(BuffArcaneCircle, "神秘环", 20_000, damageMultiplier: 1.03, isRaidBuff: true, initialGraceMs: 600);
                if (lv >= 88)
                {
                    world.ApplySelfStatus(BuffCircleOfSacrifice, "祭祀环", 5_000, initialGraceMs: 600);
                    world.ApplySelfStatus(BuffBloodsownCircle, "死亡祭祀", 6_000, initialGraceMs: 600);
                    // 8 人团本在祭祀环 5s 内稳定叠满 8 层死亡祭品，于死亡祭祀 6s 结束后可供大丰收消耗
                    delayedStatuses =
                    [
                        new DelayedStatusGrant(BuffImmortalSacrifice, "死亡祭品", 30_000, Stacks: 8, DelayMs: 1_500),
                    ];
                }
                break;

            case HellsIngress:
            case HellsEgress:
                world.ApplySelfStatus(BuffEnhancedHarpe, "勾刃效果提高", 10_000);
                if (lv >= 74)
                    world.ApplySelfStatus(BuffThreshold, "回退预备", 10_000);
                break;

            case Regress:
                world.SelfStatuses.Remove(BuffThreshold);
                break;

            case ArcaneCrest:
                world.ApplySelfStatus(BuffCrestOfTimeBorrowed, "守护纹", 5_000);
                break;

            case TrueNorth:
                world.ApplySelfStatus(BuffTrueNorth, "真北", 10_000);
                break;
        }

        world.UpdateComboState(rule, comboMatched);

        var recastMs = actionId switch
        {
            VoidReaping or CrossReaping or GrimReaping => 1500, // 附体收割固定 1.5s GCD
            _ => rule.IsGcd ? world.BaseGcdMs : rule.BaseRecastMs,
        };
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
            DelayedStatuses: delayedStatuses);
    }

    private static void ConsumeNightSoulAndGrantVoidOrb(SimWorld world, int lv)
    {
        var remain = System.Math.Max(0, world.GetJobInt(NightSoulKey) - 1);
        world.SetJobInt(NightSoulKey, remain);
        if (lv >= 86)
            world.SetJobInt(VoidOrbKey, System.Math.Min(5, world.GetJobInt(VoidOrbKey) + 1));
        if (remain <= 0)
            EndEnshroud(world);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        if (isGcdWindow)
        {
            if (world.GetTargetStatusRemainMs(DebuffDeathsDesign) < 5_000 && CanExecute(world, ShadowOfDeath, out _))
                list.Add(ShadowOfDeath);

            if (IsEnshrouded(world))
            {
                var nightSoul = world.GetJobInt(NightSoulKey);
                if (nightSoul == 1 && CanExecute(world, Communio, out _))
                {
                    list.Add(Communio);
                }
                else
                {
                    if (world.HasSelfStatus(BuffEnhancedCrossReaping) && CanExecute(world, Gallows, out _))
                        list.Add(Gallows);
                    else if (CanExecute(world, Gibbet, out _))
                        list.Add(Gibbet);
                    else if (CanExecute(world, Gallows, out _))
                        list.Add(Gallows);
                }
                return list;
            }

            if (CanExecute(world, Communio, out _)) list.Add(Communio); // -> Perfectio when ready
            if (CanExecute(world, PlentifulHarvest, out _)) list.Add(PlentifulHarvest);
            if (world.HasSelfStatus(BuffSoulReaver) || world.HasSelfStatus(BuffExecutioner))
            {
                if (world.HasSelfStatus(BuffEnhancedGallows) && CanExecute(world, Gallows, out _)) list.Add(Gallows);
                else if (CanExecute(world, Gibbet, out _)) list.Add(Gibbet);
                else if (CanExecute(world, Gallows, out _)) list.Add(Gallows);
            }
            if (CanExecute(world, SoulSlice, out _)) list.Add(SoulSlice);
            if (world.HasSelfStatus(BuffSoulsow) && CanExecute(world, Soulsow, out _)) list.Add(Soulsow);

            if (world.LastComboActionId == WaxingSlice && world.NowMs < world.ComboExpiresAtMs)
                list.Add(InfernalSlice);
            else if (world.LastComboActionId == Slice && world.NowMs < world.ComboExpiresAtMs)
                list.Add(WaxingSlice);
            else
                list.Add(Slice);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, ArcaneCircle, out _)) list.Add(ArcaneCircle);
            if (IsEnshrouded(world))
            {
                if (CanExecute(world, BloodStalk, out _)) list.Add(BloodStalk); // -> LemuresSlice
                if (CanExecute(world, Gluttony, out _)) list.Add(Gluttony);     // -> Sacrificium
            }
            else
            {
                if (CanExecute(world, Enshroud, out _)) list.Add(Enshroud);
                if (CanExecute(world, Gluttony, out _)) list.Add(Gluttony);
                if (CanExecute(world, BloodStalk, out _)) list.Add(BloodStalk);
            }
        }
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 10.5;
        val += world.SecondaryGauge * 32.0;
        val += world.GetJobInt(NightSoulKey) * 650.0;
        val += world.GetJobInt(VoidOrbKey) * 140.0;
        if (world.HasSelfStatus(BuffIdealHost)) val += 1600.0;
        if (world.HasSelfStatus(BuffPerfectioParata)) val += 1300.0;
        if (world.HasSelfStatus(BuffOblatio)) val += 700.0;
        val += world.GetSelfStatusStacks(BuffExecutioner) * 760.0;
        val += world.GetSelfStatusStacks(BuffSoulReaver) * 560.0;
        return val;
    }
}
