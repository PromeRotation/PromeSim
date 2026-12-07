using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 黑魔法师 (BLM, JobId=25) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/blm.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class BlmJobModule : IJobModule
{
    public const uint Fire = 141;
    public const uint Blizzard = 142;
    public const uint Thunder = 144;
    public const uint FireII = 147;
    public const uint Transpose = 149;
    public const uint FireIII = 152;
    public const uint ThunderIII = 153;
    public const uint BlizzardIII = 154;
    public const uint AetherialManipulation = 155;
    public const uint Scathe = 156;
    public const uint Manaward = 157;
    public const uint Manafont = 158;
    public const uint Freeze = 159;
    public const uint Flare = 162;
    public const uint LeyLines = 3573;
    public const uint BlizzardIV = 3576;
    public const uint FireIV = 3577;
    public const uint BetweenTheLines = 7419;
    public const uint ThunderIV = 7420;
    public const uint Triplecast = 7421;
    public const uint Foul = 7422;
    public const uint ThunderII = 7447;
    public const uint Despair = 16505;
    public const uint UmbralSoul = 16506;
    public const uint Xenoglossy = 16507;
    public const uint BlizzardII = 25793;
    public const uint HighFireII = 25794;
    public const uint HighBlizzardII = 25795;
    public const uint Amplifier = 25796;
    public const uint Paradox = 25797;
    public const uint HighThunder = 36986;
    public const uint HighThunderII = 36987;
    public const uint Retrace = 36988;
    public const uint FlareStar = 36989;

    public const uint Surecast = 7559;
    public const uint Addle = 7560;
    public const uint Swiftcast = 7561;
    public const uint LucidDreaming = 7562;

    public const uint DebuffThunder = 161;
    public const uint DebuffThunderII = 162;
    public const uint DebuffThunderIII = 163;
    public const uint BuffFirestarter = 165;
    public const uint BuffSwiftcast = 167;
    public const uint BuffManaward = 168;
    public const uint BuffLeyLines = 737;
    public const uint BuffCircleOfPower = 738;
    public const uint DebuffAddle = 1203;
    public const uint BuffLucidDreaming = 1204;
    public const uint DebuffThunderIV = 1210;
    public const uint BuffTriplecast = 1211;
    public const uint BuffThunderhead = 3870;
    public const uint DebuffHighThunder = 3871;
    public const uint DebuffHighThunderII = 3872;

    public byte JobId => 25;
    public string JobAbbreviation => "BLM";

    public void Initialize(SimWorld world)
    {
        var lv = world.Stats.Level;
        world.PrimaryGauge = 0; // 通晓 Polyglot (0..3)
        world.PrimaryGaugeMax = lv >= 98 ? 3 : lv >= 80 ? 2 : 1;
        world.SecondaryGauge = 0; // 星极魂 Astral Soul (0..6)
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.SetJobInt("blm_element", 0); // -3..+3 (UI3..AF3)
        world.SetJobInt("blm_hearts", 0);  // 灵极心 (0..3)
        world.SetJobInt("blm_paradox", 0); // 悖论水晶 (0/1)
        world.SetJobInt("blm_poly_ms", 0); // 通晓计时 (0..30000)

        world.GetCooldownGroup(20, 120_000, 2); // 黑魔纹 2 层
        world.GetCooldownGroup(19, 60_000, 2);  // 三连咏唱 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;
        var hasParadox = world.GetJobInt("blm_paradox") != 0;

        if (rawActionId is Fire or Blizzard && lv >= 90 && hasParadox)
            return Paradox;

        if (rawActionId is Thunder or ThunderIII or HighThunder)
            return lv >= 92 ? HighThunder : lv >= 45 ? ThunderIII : Thunder;

        if (rawActionId is ThunderII or ThunderIV or HighThunderII)
            return lv >= 92 ? HighThunderII : lv >= 64 ? ThunderIV : ThunderII;

        if (rawActionId is FireII or HighFireII)
            return lv >= 82 ? HighFireII : FireII;

        if (rawActionId is BlizzardII or HighBlizzardII)
            return lv >= 82 ? HighBlizzardII : BlizzardII;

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
            Blizzard => lv >= 1,
            Fire => lv >= 2,
            Transpose => lv >= 4,
            Thunder => lv >= 6,
            Addle => lv >= 8,
            BlizzardII => lv >= 12,
            LucidDreaming => lv >= 14,
            Scathe => lv >= 15,
            FireII or Swiftcast => lv >= 18,
            ThunderII => lv >= 26,
            Manaward or Manafont => lv >= 30,
            FireIII or BlizzardIII or UmbralSoul => lv >= 35,
            Freeze => lv >= 40,
            Surecast => lv >= 44,
            ThunderIII => lv >= 45,
            AetherialManipulation or Flare => lv >= 50,
            LeyLines => lv >= 52,
            BlizzardIV => lv >= 58,
            FireIV => lv >= 60,
            BetweenTheLines => lv >= 62,
            ThunderIV => lv >= 64,
            Triplecast => lv >= 66,
            Foul => lv >= 70,
            Despair => lv >= 72,
            Xenoglossy => lv >= 80,
            HighFireII or HighBlizzardII => lv >= 82,
            Amplifier => lv >= 86,
            Paradox => lv >= 90,
            HighThunder or HighThunderII => lv >= 92,
            Retrace => lv >= 96,
            FlareStar => lv >= 100,
            _ => true,
        };
    }

    private static int GetEffectiveOffGcdRecastMs(JobActionRule rule, int lv)
    {
        if (rule.Id == Manafont && lv >= 84)
            return 100_000;
        if (rule.Id == Swiftcast && lv >= 94)
            return 40_000;
        return rule.BaseRecastMs;
    }

    private static int ComputeMpCost(SimWorld world, uint actionId)
    {
        var elem = world.GetJobInt("blm_element");
        var hearts = world.GetJobInt("blm_hearts");

        return actionId switch
        {
            Fire => elem < 0 ? 0 : elem > 0 ? (hearts > 0 ? 800 : 1600) : 800,
            FireII or HighFireII => elem < 0 ? 0 : elem > 0 ? (hearts > 0 ? 1500 : 3000) : 1500,
            FireIII => world.HasSelfStatus(BuffFirestarter) ? 0
                : elem < 0 ? 0 : elem > 0 ? (hearts > 0 ? 2000 : 4000) : 2000,
            FireIV => hearts > 0 ? 800 : 1600,
            Despair or Flare => 800, // 最低 800 MP，消耗全部（或 2/3）剩余魔力
            Paradox => elem < 0 ? 0 : 1600,
            Blizzard => elem != 0 ? 0 : 400,
            BlizzardII or HighBlizzardII or BlizzardIII or BlizzardIV => elem != 0 ? 0 : 800,
            Freeze => elem != 0 ? 0 : 1000,
            Scathe => 800,
            _ => 0,
        };
    }

    private static double GetEnochianMultiplier(int lv, int elem)
    {
        if (elem == 0)
            return 1.0;

        // 核验自 sqpack Trait 460/174/322/509/659 (Build 2026.11.25.0000.0000)
        return lv switch
        {
            >= 96 => 1.27,
            >= 86 => 1.22,
            >= 78 => 1.15,
            >= 70 => 1.10,
            >= 56 => 1.05,
            _ => 1.0,
        };
    }

    private static bool IsFireSpell(uint id)
        => id is Fire or FireII or HighFireII or FireIII or FireIV or Flare or Despair or FlareStar;

    private static bool IsIceSpell(uint id)
        => id is Blizzard or BlizzardII or HighBlizzardII or BlizzardIII or BlizzardIV or Freeze;

    private static double GetElementalMultiplier(uint actionId, int elem)
    {
        if (IsFireSpell(actionId))
        {
            return elem switch
            {
                3 => 1.8,
                2 => 1.6,
                1 => 1.4,
                -1 => 0.9,
                -2 => 0.8,
                -3 => 0.7,
                _ => 1.0,
            };
        }

        if (IsIceSpell(actionId))
        {
            return elem switch
            {
                1 => 0.9,
                2 => 0.8,
                3 => 0.7,
                _ => 1.0,
            };
        }

        return 1.0;
    }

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
            var recast = GetEffectiveOffGcdRecastMs(rule, lv);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, recast, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        var elem = world.GetJobInt("blm_element");
        var mpCost = ComputeMpCost(world, actionId);
        if (mpCost > 0 && world.Mp < mpCost)
        {
            reason = $"MP 不足 {mpCost} (当前 {world.Mp})";
            return false;
        }

        switch (actionId)
        {
            case FireIV:
            case Despair:
            case Flare:
            case Manafont:
                if (elem <= 0)
                {
                    reason = "需要处于星极火状态";
                    return false;
                }
                break;

            case FlareStar:
                if (elem <= 0 || world.SecondaryGauge < 6)
                {
                    reason = $"需要星极火且星极魂满 6 档 (当前 {world.SecondaryGauge})";
                    return false;
                }
                break;

            case BlizzardIV:
            case Freeze:
            case UmbralSoul:
                if (elem >= 0)
                {
                    reason = "需要处于灵极冰状态";
                    return false;
                }
                break;

            case Paradox:
                if (world.GetJobInt("blm_paradox") == 0)
                {
                    reason = "缺少悖论水晶";
                    return false;
                }
                break;

            case Thunder:
            case ThunderII:
            case ThunderIII:
            case ThunderIV:
            case HighThunder:
            case HighThunderII:
                if (!world.HasSelfStatus(BuffThunderhead))
                {
                    reason = "缺少云砧状态 (3870)";
                    return false;
                }
                break;

            case Xenoglossy:
            case Foul:
                if (world.PrimaryGauge < 1)
                {
                    reason = "通晓不足";
                    return false;
                }
                break;

            case Transpose:
            case Amplifier:
                if (elem == 0)
                {
                    reason = "需要处于星极火或灵极冰状态";
                    return false;
                }
                break;

            case LeyLines:
                if (world.HasSelfStatus(BuffLeyLines))
                {
                    reason = "已处于黑魔纹状态中";
                    return false;
                }
                break;

            case Retrace:
                if (!world.HasSelfStatus(BuffLeyLines))
                {
                    reason = "缺少黑魔纹状态";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    private static void TransitionElement(SimWorld world, int lv, int targetElem)
    {
        var prev = world.GetJobInt("blm_element");
        var hearts = world.GetJobInt("blm_hearts");

        // 7.x 云砧触发：无状态进入火/冰，或火冰互切时获得云砧
        if ((prev == 0 && targetElem != 0) || (prev > 0 && targetElem < 0) || (prev < 0 && targetElem > 0))
            world.ApplySelfStatus(BuffThunderhead, "云砧", 30_000, initialGraceMs: 600);

        // 7.x 悖论水晶：AF3 切冰，或 UI3+3灵极心 切火时点亮
        if (lv >= 90)
        {
            if ((prev == 3 && targetElem < 0) || (prev == -3 && hearts >= 3 && targetElem > 0))
                world.SetJobInt("blm_paradox", 1);
        }

        // 离开星极火时清空星极魂
        if (targetElem <= 0)
            world.SecondaryGauge = 0;

        // 回到无属性时清空悖论与通晓计时
        if (targetElem == 0)
        {
            world.SetJobInt("blm_paradox", 0);
            world.SetJobInt("blm_poly_ms", 0);
        }

        world.SetJobInt("blm_element", System.Math.Clamp(targetElem, -3, 3));
    }

    private static void RestoreUmbralIceMp(SimWorld world, int uiStacks)
    {
        var restore = uiStacks switch
        {
            1 => 2500,
            2 => 5000,
            >= 3 => 10_000,
            _ => 0,
        };
        if (restore > 0)
            world.AddMp(restore);
    }

    private static void ClearThunderDots(SimWorld world)
    {
        world.TargetStatuses.Remove(DebuffThunder);
        world.TargetStatuses.Remove(DebuffThunderII);
        world.TargetStatuses.Remove(DebuffThunderIII);
        world.TargetStatuses.Remove(DebuffThunderIV);
        world.TargetStatuses.Remove(DebuffHighThunder);
        world.TargetStatuses.Remove(DebuffHighThunderII);
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知黑魔法师技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var elemBefore = world.GetJobInt("blm_element");
        var heartsBefore = world.GetJobInt("blm_hearts");

        var basePotency = (double)rule.ResolvePotency(lv, comboMatched: false);
        var enochianMult = GetEnochianMultiplier(lv, elemBefore);
        var elemMult = GetElementalMultiplier(actionId, elemBefore);
        var rawPotency = basePotency * enochianMult * elemMult;

        // 计算有效咏唱时间（极性半咏唱 / 火苗 / 特性瞬发 / 三连 / 即刻）
        var baseCastMs = rule.CastMs;
        if (actionId == Foul && lv >= 80)
            baseCastMs = 0;
        else if (actionId == Despair && lv >= 100)
            baseCastMs = 0;
        else if (actionId == FireIII && world.HasSelfStatus(BuffFirestarter))
            baseCastMs = 0;
        else if (baseCastMs > 0)
        {
            if ((IsFireSpell(actionId) && elemBefore == -3) || (IsIceSpell(actionId) && elemBefore == 3))
                baseCastMs /= 2;
        }

        int effectiveCastMs;
        if (baseCastMs > 0 && world.ConsumeSelfStatusStack(BuffTriplecast))
            effectiveCastMs = 0;
        else if (baseCastMs > 0 && world.ConsumeSelfStatusStack(BuffSwiftcast))
            effectiveCastMs = 0;
        else
            effectiveCastMs = ScaleCastMs(baseCastMs, world);

        // 扣除 MP 与灵极心
        var mpCost = ComputeMpCost(world, actionId);
        var usedFirestarter = actionId == FireIII && world.HasSelfStatus(BuffFirestarter);
        if (usedFirestarter)
            world.SelfStatuses.Remove(BuffFirestarter);

        if (actionId == Despair)
        {
            world.Mp = 0;
        }
        else if (actionId == Flare)
        {
            if (heartsBefore > 0)
            {
                world.SetJobInt("blm_hearts", 0);
                world.Mp = System.Math.Max(0, world.Mp - (int)System.Math.Ceiling(world.Mp * (2.0 / 3.0)));
            }
            else
            {
                world.Mp = 0;
            }
        }
        else if (mpCost > 0)
        {
            world.AddMp(-mpCost);
            if (elemBefore > 0 && IsFireSpell(actionId) && heartsBefore > 0 && !usedFirestarter && actionId != FlareStar)
                world.SetJobInt("blm_hearts", heartsBefore - 1);
        }

        switch (actionId)
        {
            case Fire:
                TransitionElement(world, lv, elemBefore < 0 ? 0 : System.Math.Min(3, elemBefore + 1));
                break;

            case FireIII:
            case FireII:
            case HighFireII:
                TransitionElement(world, lv, 3);
                break;

            case FireIV:
                if (lv >= 100)
                    world.SecondaryGauge = System.Math.Min(6, world.SecondaryGauge + 1);
                break;

            case Despair:
                TransitionElement(world, lv, 3);
                break;

            case Flare:
                TransitionElement(world, lv, 3);
                if (lv >= 100)
                    world.SecondaryGauge = System.Math.Min(6, world.SecondaryGauge + 3);
                break;

            case FlareStar:
                world.SecondaryGauge = 0;
                break;

            case Blizzard:
                if (elemBefore < 0)
                    RestoreUmbralIceMp(world, -elemBefore);
                TransitionElement(world, lv, elemBefore > 0 ? 0 : System.Math.Max(-3, elemBefore - 1));
                break;

            case BlizzardIII:
            case BlizzardII:
            case HighBlizzardII:
                if (elemBefore < 0)
                    RestoreUmbralIceMp(world, -elemBefore);
                TransitionElement(world, lv, -3);
                break;

            case BlizzardIV:
            case Freeze:
                RestoreUmbralIceMp(world, -elemBefore);
                if (lv >= 58)
                    world.SetJobInt("blm_hearts", 3);
                break;

            case UmbralSoul:
            {
                var nextUi = System.Math.Max(-3, elemBefore - 1);
                world.SetJobInt("blm_element", nextUi);
                if (lv >= 58)
                    world.SetJobInt("blm_hearts", System.Math.Min(3, heartsBefore + 1));
                RestoreUmbralIceMp(world, -nextUi);
                break;
            }

            case Paradox:
                world.SetJobInt("blm_paradox", 0);
                if (elemBefore > 0)
                    world.ApplySelfStatus(BuffFirestarter, "火苗", 300_000, initialGraceMs: 600);
                break;

            case HighThunder:
            case ThunderIII:
            case Thunder:
            case HighThunderII:
            case ThunderIV:
            case ThunderII:
            {
                world.SelfStatuses.Remove(BuffThunderhead);
                ClearThunderDots(world);
                var baseMods = world.CollectDamageModifiers(false, false);
                var dotMods = new DamageModifiers(
                    baseMods.DamageMultiplier * enochianMult,
                    baseMods.CritRateBonus,
                    baseMods.DirectHitRateBonus,
                    false,
                    false);
                var (dotId, dotName, dotDurMs, dotTick) = actionId switch
                {
                    HighThunder => (DebuffHighThunder, "高闪雷DoT", 30_000L, 60.0),
                    ThunderIII => (DebuffThunderIII, "暴雷DoT", 27_000L, 50.0),
                    Thunder => (DebuffThunder, "闪雷DoT", 24_000L, 45.0),
                    HighThunderII => (DebuffHighThunderII, "高震雷DoT", 24_000L, 40.0),
                    ThunderIV => (DebuffThunderIV, "霹雷DoT", 21_000L, 35.0),
                    _ => (DebuffThunderII, "震雷DoT", 18_000L, 30.0),
                };
                world.ApplyTargetDot(dotId, dotName, dotDurMs, dotTick, dotMods);
                break;
            }

            case Xenoglossy:
            case Foul:
                world.AddPrimaryGauge(-1);
                break;

            case Transpose:
                TransitionElement(world, lv, elemBefore > 0 ? -1 : 1);
                break;

            case Manafont:
                world.Mp = world.MaxMp;
                world.SetJobInt("blm_element", 3);
                if (lv >= 58)
                    world.SetJobInt("blm_hearts", 3);
                if (lv >= 90)
                    world.SetJobInt("blm_paradox", 1);
                world.ApplySelfStatus(BuffThunderhead, "云砧", 30_000, initialGraceMs: 600);
                break;

            case LeyLines:
                world.ApplySelfStatus(BuffLeyLines, "黑魔纹", 20_000, initialGraceMs: 600);
                world.ApplySelfStatus(BuffCircleOfPower, "魔纹环", 20_000, initialGraceMs: 600);
                world.SelfStatuses[BuffCircleOfPower].HastePercent = 15.0;
                break;

            case Triplecast:
                world.ApplySelfStatus(BuffTriplecast, "三连咏唱", 15_000, stacks: 3, initialGraceMs: 600);
                break;

            case Amplifier:
                world.AddPrimaryGauge(1);
                break;

            case Manaward:
                world.ApplySelfStatus(BuffManaward, "魔罩", 20_000, initialGraceMs: 300);
                break;

            case Swiftcast:
                world.ApplySelfStatus(BuffSwiftcast, "即刻咏唱", 10_000, initialGraceMs: 300);
                break;

            case LucidDreaming:
                world.ApplySelfStatus(BuffLucidDreaming, "醒梦", 21_000, initialGraceMs: 300);
                break;
        }

        var recastMs = rule.IsGcd ? world.BaseGcdMs : GetEffectiveOffGcdRecastMs(rule, lv);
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
            MaxCharges: maxCharges);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
    }

    public void OnServerTick(SimWorld world)
    {
        var elem = world.GetJobInt("blm_element");

        // 星极火状态中不自然回复魔力（抵消引擎通用 +200 MP/tick）
        if (elem > 0)
        {
            world.AddMp(-200);
        }
        else if (world.HasSelfStatus(BuffLucidDreaming))
        {
            world.AddMp(550);
        }

        // 天语通晓计时：处于火/冰状态时每 30s 获得 1 档通晓
        if (elem != 0 && world.Stats.Level >= 70)
        {
            var ms = world.GetJobInt("blm_poly_ms") + 3000;
            if (ms >= 30_000)
            {
                ms -= 30_000;
                world.AddPrimaryGauge(1);
            }
            world.SetJobInt("blm_poly_ms", ms);
        }
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var elem = world.GetJobInt("blm_element");

        if (isGcdWindow)
        {
            if (CanExecute(world, FlareStar, out _)) list.Add(FlareStar);
            if (CanExecute(world, HighThunder, out _) && world.GetTargetStatusRemainMs(DebuffHighThunder) <= 3_000)
                list.Add(HighThunder);
            if (CanExecute(world, Xenoglossy, out _) && (world.PrimaryGauge >= world.PrimaryGaugeMax || world.IsInRaidBuffWindow()))
                list.Add(Xenoglossy);
            if (CanExecute(world, Paradox, out _)) list.Add(Paradox);

            if (elem == 0)
            {
                if (CanExecute(world, FireIII, out _)) list.Add(FireIII);
                if (CanExecute(world, BlizzardIII, out _)) list.Add(BlizzardIII);
            }
            else if (elem > 0)
            {
                if (CanExecute(world, FireIV, out _)) list.Add(FireIV);
                if (CanExecute(world, Despair, out _)) list.Add(Despair);
                if (CanExecute(world, BlizzardIII, out _)) list.Add(BlizzardIII);
            }
            else
            {
                if (world.GetJobInt("blm_hearts") < 3 && CanExecute(world, BlizzardIV, out _))
                    list.Add(BlizzardIV);
                if (CanExecute(world, FireIII, out _)) list.Add(FireIII);
            }

            if (list.Count == 0 && CanExecute(world, Xenoglossy, out _))
                list.Add(Xenoglossy);
            if (list.Count == 0 && CanExecute(world, BlizzardIII, out _))
                list.Add(BlizzardIII);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, LeyLines, out _)) list.Add(LeyLines);
            if (CanExecute(world, Amplifier, out _) && world.PrimaryGauge < world.PrimaryGaugeMax) list.Add(Amplifier);
            if (CanExecute(world, Manafont, out _) && world.Mp < 1600 && world.SecondaryGauge < 6) list.Add(Manafont);
            if (CanExecute(world, Triplecast, out _) && !world.HasSelfStatus(BuffTriplecast)) list.Add(Triplecast);
            if (CanExecute(world, Swiftcast, out _) && !world.HasSelfStatus(BuffTriplecast) && !world.HasSelfStatus(BuffSwiftcast))
                list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 890.0;
        val += world.SecondaryGauge * 150.0;
        if (world.GetJobInt("blm_paradox") != 0) val += 540.0;
        if (world.HasSelfStatus(BuffFirestarter)) val += 250.0;
        if (world.HasSelfStatus(BuffThunderhead)) val += 300.0;
        return val;
    }
}
