using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 赤魔法师 (RDM, JobId=35) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/rdm.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class RdmJobModule : IJobModule
{
    public const uint Jolt = 7503;
    public const uint Riposte = 7504;
    public const uint Verthunder = 7505;
    public const uint CorpsACorps = 7506;
    public const uint Veraero = 7507;
    public const uint Scatter = 7509;
    public const uint Verfire = 7510;
    public const uint Verstone = 7511;
    public const uint Zwerchhau = 7512;
    public const uint Moulinet = 7513;
    public const uint Vercure = 7514;
    public const uint Displacement = 7515;
    public const uint Redoublement = 7516;
    public const uint Fleche = 7517;
    public const uint Acceleration = 7518;
    public const uint ContreSixte = 7519;
    public const uint Embolden = 7520;
    public const uint Manafication = 7521;
    public const uint Verraise = 7523;
    public const uint JoltII = 7524;
    public const uint Verflare = 7525;
    public const uint Verholy = 7526;
    public const uint EnchantedRiposte = 7527;
    public const uint EnchantedZwerchhau = 7528;
    public const uint EnchantedRedoublement = 7529;
    public const uint EnchantedRiposteManafication = 45960;
    public const uint EnchantedZwerchhauManafication = 45961;
    public const uint EnchantedRedoublementManafication = 45962;
    public const uint EnchantedMoulinet = 7530;
    public const uint VerthunderII = 16524;
    public const uint VeraeroII = 16525;
    public const uint Impact = 16526;
    public const uint Engagement = 16527;
    public const uint EnchantedReprise = 16528;
    public const uint Reprise = 16529;
    public const uint Scorch = 16530;
    public const uint VerthunderIII = 25855;
    public const uint VeraeroIII = 25856;
    public const uint MagickBarrier = 25857;
    public const uint Resolution = 25858;
    public const uint EnchantedMoulinetDeux = 37002;
    public const uint EnchantedMoulinetTrois = 37003;
    public const uint JoltIII = 37004;
    public const uint ViceOfThorns = 37005;
    public const uint GrandImpact = 37006;
    public const uint Prefulgence = 37007;

    public const uint Surecast = 7559;
    public const uint Addle = 7560;
    public const uint Swiftcast = 7561;
    public const uint LucidDreaming = 7562;

    public const uint BuffSwiftcast = 167;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffVerfireReady = 1234;
    public const uint BuffVerstoneReady = 1235;
    public const uint BuffAcceleration = 1238;
    public const uint BuffEmboldenSelf = 1239;
    public const uint BuffDualcast = 1249;
    public const uint BuffManafication = 1971;
    public const uint BuffMagickBarrier = 2707;
    public const uint BuffMagickedSwordplay = 3875;
    public const uint BuffThornedFlourish = 3876;
    public const uint BuffGrandImpactReady = 3877;
    public const uint BuffPrefulgenceReady = 3878;

    public byte JobId => 35;
    public string JobAbbreviation => "RDM";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;   // 白魔元 WhiteMana (0..100)
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0; // 黑魔元 BlackMana (0..100)
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.JobComboStage = 0;  // 0=正常, 1=待焦热, 2=待决断
        world.SetJobInt("rdm_stacks", 0); // 魔元集 ManaStacks (0..3)
        world.SetJobInt("rdm_fire_toggle", 0);
        world.SetJobInt("rdm_stone_toggle", 0);

        world.GetCooldownGroup(11, 35_000, 2); // 短兵相接 2 层
        world.GetCooldownGroup(10, 35_000, 2); // 交剑/移转 2 层
        world.GetCooldownGroup(20, 55_000, ResolveEffectiveMaxCharges(world, Acceleration));
    }

    private static bool HasManaForEnchanted(SimWorld world, int cost)
        => world.HasSelfStatus(BuffMagickedSwordplay) || (world.PrimaryGauge >= cost && world.SecondaryGauge >= cost);

    private static int GetEffectiveOffGcdRecastMs(JobActionRule rule, int lv)
    {
        if (rule.Id == ContreSixte && lv >= 74)
            return 35_000;
        if (rule.Id == Swiftcast && lv >= 94)
            return 40_000;
        return rule.BaseRecastMs;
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

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;
        var stacks = world.GetJobInt("rdm_stacks");

        if (rawActionId is Manafication or Prefulgence)
            return lv >= 100 && world.HasSelfStatus(BuffPrefulgenceReady) ? Prefulgence : Manafication;

        if (rawActionId is Jolt or JoltII or JoltIII or Impact or Scatter or Scorch or Resolution or GrandImpact)
        {
            if (world.JobComboStage == 2 && lv >= 90)
                return Resolution;
            if (world.JobComboStage == 1 && lv >= 80)
                return Scorch;
            if (world.HasSelfStatus(BuffGrandImpactReady) && lv >= 96 && rawActionId is Jolt or JoltII or JoltIII or Impact or Scatter or GrandImpact)
                return GrandImpact;

            if (rawActionId is Scatter or Impact)
                return lv >= 66 ? Impact : Scatter;

            return lv >= 84 ? JoltIII : lv >= 62 ? JoltII : Jolt;
        }

        if (rawActionId is Verthunder or VerthunderIII or VerthunderII or Verflare)
        {
            if (stacks >= 3 && lv >= 68)
                return Verflare;
            if (rawActionId == VerthunderII)
                return VerthunderII;
            return lv >= 82 ? VerthunderIII : Verthunder;
        }

        if (rawActionId is Veraero or VeraeroIII or VeraeroII or Verholy)
        {
            if (stacks >= 3 && lv >= 70)
                return Verholy;
            if (rawActionId == VeraeroII)
                return VeraeroII;
            return lv >= 82 ? VeraeroIII : Veraero;
        }

        if (rawActionId is Riposte or EnchantedRiposte or EnchantedRiposteManafication)
            return HasManaForEnchanted(world, 20) ? EnchantedRiposte : Riposte;

        if (rawActionId is Zwerchhau or EnchantedZwerchhau or EnchantedZwerchhauManafication)
            return HasManaForEnchanted(world, 15) ? EnchantedZwerchhau : Zwerchhau;

        if (rawActionId is Redoublement or EnchantedRedoublement or EnchantedRedoublementManafication)
            return HasManaForEnchanted(world, 15) ? EnchantedRedoublement : Redoublement;

        if (rawActionId is Moulinet or EnchantedMoulinet or EnchantedMoulinetDeux or EnchantedMoulinetTrois)
        {
            var comboActive = world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;
            if (comboActive && world.LastComboActionId == EnchantedMoulinetDeux && HasManaForEnchanted(world, 15))
                return EnchantedMoulinetTrois;
            if (comboActive && world.LastComboActionId == EnchantedMoulinet && HasManaForEnchanted(world, 15))
                return EnchantedMoulinetDeux;
            return HasManaForEnchanted(world, 20) ? EnchantedMoulinet : Moulinet;
        }

        if (rawActionId is Reprise or EnchantedReprise)
            return world.PrimaryGauge >= 5 && world.SecondaryGauge >= 5 ? EnchantedReprise : Reprise;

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
            Riposte or EnchantedRiposte => lv >= 1,
            Jolt => lv >= 2,
            Verthunder => lv >= 4,
            CorpsACorps => lv >= 6,
            Addle => lv >= 8,
            Veraero => lv >= 10,
            LucidDreaming => lv >= 14,
            Scatter => lv >= 15,
            VerthunderII or Swiftcast => lv >= 18,
            VeraeroII => lv >= 22,
            Verfire => lv >= 26,
            Verstone => lv >= 30,
            Zwerchhau or EnchantedZwerchhau => lv >= 35,
            Displacement or Engagement => lv >= 40,
            Surecast => lv >= 44,
            Fleche => lv >= 45,
            Redoublement or EnchantedRedoublement or Acceleration => lv >= 50,
            Moulinet or EnchantedMoulinet or EnchantedMoulinetDeux or EnchantedMoulinetTrois => lv >= 52,
            Vercure => lv >= 54,
            ContreSixte => lv >= 56,
            Embolden => lv >= 58,
            Manafication => lv >= 60,
            JoltII => lv >= 62,
            Verraise => lv >= 64,
            Impact => lv >= 66,
            Verflare => lv >= 68,
            Verholy => lv >= 70,
            Reprise or EnchantedReprise => lv >= 76,
            Scorch => lv >= 80,
            VerthunderIII or VeraeroIII => lv >= 82,
            JoltIII => lv >= 84,
            MagickBarrier => lv >= 86,
            Resolution => lv >= 90,
            ViceOfThorns => lv >= 92,
            GrandImpact => lv >= 96,
            Prefulgence => lv >= 100,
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
            var recast = GetEffectiveOffGcdRecastMs(rule, lv);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, recast, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        switch (actionId)
        {
            case Verfire:
                if (!world.HasSelfStatus(BuffVerfireReady))
                {
                    reason = "缺少赤火炎预备";
                    return false;
                }
                break;

            case Verstone:
                if (!world.HasSelfStatus(BuffVerstoneReady))
                {
                    reason = "缺少赤飞石预备";
                    return false;
                }
                break;

            case Verflare:
            case Verholy:
                if (world.GetJobInt("rdm_stacks") < 3)
                {
                    reason = "魔元集不足 3 档";
                    return false;
                }
                break;

            case Scorch:
                if (world.JobComboStage != 1)
                {
                    reason = "未处于焦热连击阶段";
                    return false;
                }
                break;

            case Resolution:
                if (world.JobComboStage != 2)
                {
                    reason = "未处于决断连击阶段";
                    return false;
                }
                break;

            case GrandImpact:
                if (!world.HasSelfStatus(BuffGrandImpactReady))
                {
                    reason = "缺少显贵冲击预备";
                    return false;
                }
                break;

            case ViceOfThorns:
                if (!world.HasSelfStatus(BuffThornedFlourish))
                {
                    reason = "缺少荆棘环绕预备";
                    return false;
                }
                break;

            case Prefulgence:
                if (!world.HasSelfStatus(BuffPrefulgenceReady))
                {
                    reason = "缺少光芒四射预备";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    private static void AddMana(SimWorld world, int addWhite, int addBlack)
    {
        var w = world.PrimaryGauge;
        var b = world.SecondaryGauge;

        // 魔元失衡规则：黑白差 >= 30 时，较低一方的魔元获取量减半
        if (addWhite > 0 && b - w >= 30)
            addWhite = System.Math.Max(1, addWhite / 2);
        if (addBlack > 0 && w - b >= 30)
            addBlack = System.Math.Max(1, addBlack / 2);

        if (addWhite != 0)
            world.AddPrimaryGauge(addWhite);

        if (addBlack > 0)
        {
            var nextB = world.SecondaryGauge + addBlack;
            if (nextB > 100)
            {
                world.GaugeOvercapTotal += nextB - 100;
                world.SecondaryGauge = 100;
            }
            else
            {
                world.SecondaryGauge = nextB;
            }
        }
        else if (addBlack < 0)
        {
            world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge + addBlack);
        }
    }

    private static void SpendEnchantedMana(SimWorld world, int cost)
    {
        if (world.ConsumeSelfStatusStack(BuffMagickedSwordplay))
            return;

        world.AddPrimaryGauge(-cost);
        world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - cost);
    }

    private static bool IsSpellAction(uint id) => id is
        Jolt or JoltII or JoltIII or Verthunder or VerthunderIII or Veraero or VeraeroIII or
        Verfire or Verstone or Scatter or Impact or VerthunderII or VeraeroII or
        Verflare or Verholy or Scorch or Resolution or GrandImpact or Vercure or Verraise;

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知赤魔法师技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        // 交击斩/魔交击斩兼容回刺或魔回刺连击
        if (!comboMatched && actionId is Zwerchhau or EnchantedZwerchhau)
        {
            comboMatched = world.LastComboActionId is Riposte or EnchantedRiposte
                && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;
        }
        else if (!comboMatched && actionId == Redoublement)
        {
            comboMatched = world.LastComboActionId is Zwerchhau or EnchantedZwerchhau
                && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;
        }

        var rawPotency = (double)rule.ResolvePotency(lv, comboMatched);

        // 咏唱与连续咏唱 / 促进 / 即刻结算
        var baseCastMs = rule.CastMs;
        var usedAcceleration = false;
        var effectiveCastMs = 0;

        if (rule.IsGcd)
        {
            if (baseCastMs > 0)
            {
                if (world.ConsumeSelfStatusStack(BuffDualcast))
                {
                    effectiveCastMs = 0;
                }
                else if (actionId is Verthunder or VerthunderIII or Veraero or VeraeroIII or Scatter or Impact
                    && world.ConsumeSelfStatusStack(BuffAcceleration))
                {
                    effectiveCastMs = 0;
                    usedAcceleration = true;
                }
                else if (world.ConsumeSelfStatusStack(BuffSwiftcast))
                {
                    effectiveCastMs = 0;
                }
                else
                {
                    effectiveCastMs = ScaleCastMs(baseCastMs, world);
                }

                // 促进对冲击/散碎附加 +50 威力
                if (usedAcceleration && actionId is Scatter or Impact)
                    rawPotency += 50.0;

                // 读条魔法完成附加连续咏唱 (Trait 216)
                if (effectiveCastMs > 0 && IsSpellAction(actionId))
                    world.ApplySelfStatus(BuffDualcast, "连续咏唱", 15_000, initialGraceMs: 600);
            }
            else
            {
                // 发动非能力技的瞬发技能会解除连续咏唱
                world.SelfStatuses.Remove(BuffDualcast);
            }
        }

        var whiteBefore = world.PrimaryGauge;
        var blackBefore = world.SecondaryGauge;

        switch (actionId)
        {
            case Jolt:
            case JoltII:
            case JoltIII:
                AddMana(world, 2, 2);
                world.JobComboStage = 0;
                break;

            case Scatter:
            case Impact:
                AddMana(world, 3, 3);
                world.JobComboStage = 0;
                break;

            case GrandImpact:
                world.SelfStatuses.Remove(BuffGrandImpactReady);
                AddMana(world, 3, 3);
                world.JobComboStage = 0;
                break;

            case Verthunder:
            case VerthunderIII:
                AddMana(world, 0, 6);
                if (lv >= 26)
                {
                    var toggle = world.GetJobInt("rdm_fire_toggle");
                    if (usedAcceleration || toggle == 0)
                        world.ApplySelfStatus(BuffVerfireReady, "赤火炎预备", 30_000, initialGraceMs: 600);
                    if (!usedAcceleration)
                        world.SetJobInt("rdm_fire_toggle", 1 - toggle);
                }
                world.JobComboStage = 0;
                break;

            case Veraero:
            case VeraeroIII:
                AddMana(world, 6, 0);
                if (lv >= 30)
                {
                    var toggle = world.GetJobInt("rdm_stone_toggle");
                    if (usedAcceleration || toggle == 0)
                        world.ApplySelfStatus(BuffVerstoneReady, "赤飞石预备", 30_000, initialGraceMs: 600);
                    if (!usedAcceleration)
                        world.SetJobInt("rdm_stone_toggle", 1 - toggle);
                }
                world.JobComboStage = 0;
                break;

            case VerthunderII:
                AddMana(world, 0, 7);
                world.JobComboStage = 0;
                break;

            case VeraeroII:
                AddMana(world, 7, 0);
                world.JobComboStage = 0;
                break;

            case Verfire:
                world.SelfStatuses.Remove(BuffVerfireReady);
                AddMana(world, 0, 5);
                world.JobComboStage = 0;
                break;

            case Verstone:
                world.SelfStatuses.Remove(BuffVerstoneReady);
                AddMana(world, 5, 0);
                world.JobComboStage = 0;
                break;

            case EnchantedRiposte:
                SpendEnchantedMana(world, 20);
                if (lv >= 68)
                    world.AddJobInt("rdm_stacks", 1, 0, 3);
                world.JobComboStage = 0;
                break;

            case EnchantedZwerchhau:
                SpendEnchantedMana(world, 15);
                if (lv >= 68)
                    world.AddJobInt("rdm_stacks", 1, 0, 3);
                break;

            case EnchantedRedoublement:
                SpendEnchantedMana(world, 15);
                if (lv >= 68)
                    world.AddJobInt("rdm_stacks", 1, 0, 3);
                break;

            case EnchantedMoulinet:
                SpendEnchantedMana(world, 20);
                if (lv >= 68)
                    world.AddJobInt("rdm_stacks", 1, 0, 3);
                world.JobComboStage = 0;
                break;

            case EnchantedMoulinetDeux:
            case EnchantedMoulinetTrois:
                SpendEnchantedMana(world, 15);
                if (lv >= 68)
                    world.AddJobInt("rdm_stacks", 1, 0, 3);
                break;

            case EnchantedReprise:
                world.AddPrimaryGauge(-5);
                world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 5);
                break;

            case Verflare:
                world.SetJobInt("rdm_stacks", 0);
                AddMana(world, 0, 11);
                if (whiteBefore > blackBefore)
                    world.ApplySelfStatus(BuffVerfireReady, "赤火炎预备", 30_000, initialGraceMs: 600);
                world.JobComboStage = lv >= 80 ? 1 : 0;
                break;

            case Verholy:
                world.SetJobInt("rdm_stacks", 0);
                AddMana(world, 11, 0);
                if (blackBefore > whiteBefore)
                    world.ApplySelfStatus(BuffVerstoneReady, "赤飞石预备", 30_000, initialGraceMs: 600);
                world.JobComboStage = lv >= 80 ? 1 : 0;
                break;

            case Scorch:
                AddMana(world, 4, 4);
                world.JobComboStage = lv >= 90 ? 2 : 0;
                break;

            case Resolution:
                AddMana(world, 4, 4);
                world.JobComboStage = 0;
                break;

            case Acceleration:
                world.ApplySelfStatus(BuffAcceleration, "促进", 20_000, initialGraceMs: 600);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffGrandImpactReady, "显贵冲击预备", 30_000, initialGraceMs: 600);
                break;

            case Embolden:
                world.ApplySelfStatus(BuffEmboldenSelf, "鼓励", 20_000, damageMultiplier: 1.05, isRaidBuff: true, initialGraceMs: 600);
                if (lv >= 92)
                    world.ApplySelfStatus(BuffThornedFlourish, "荆棘环绕预备", 30_000, initialGraceMs: 600);
                break;

            case ViceOfThorns:
                world.SelfStatuses.Remove(BuffThornedFlourish);
                break;

            case Manafication:
                world.LastComboActionId = 0;
                world.JobComboStage = 0;
                world.ApplySelfStatus(BuffManafication, "魔元化", 30_000, initialGraceMs: 600);
                world.ApplySelfStatus(BuffMagickedSwordplay, "魔法剑术", 30_000, stacks: 3, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffPrefulgenceReady, "光芒四射预备", 30_000, initialGraceMs: 600);
                break;

            case Prefulgence:
                world.SelfStatuses.Remove(BuffPrefulgenceReady);
                break;

            case MagickBarrier:
                world.ApplySelfStatus(BuffMagickBarrier, "抗死", 10_000, initialGraceMs: 300);
                break;

            case Swiftcast:
                world.ApplySelfStatus(BuffSwiftcast, "即刻咏唱", 10_000, initialGraceMs: 300);
                break;

            case LucidDreaming:
                world.ApplySelfStatus(BuffLucidDreaming, "醒梦", 21_000, initialGraceMs: 300);
                break;
        }

        if (rule.IsGcd)
        {
            world.UpdateComboState(rule, comboMatched);
            // FFXIV 实机连击 ID 对齐：魔回刺写入基础回刺 (7504)、魔交击斩写入基础交击斩 (7512)、赤核爆/赤神圣/焦热保留连击 ID 供后续终结技判定
            if (actionId == EnchantedRiposte)
            {
                world.LastComboActionId = Riposte;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
            }
            else if (actionId == EnchantedZwerchhau)
            {
                world.LastComboActionId = Zwerchhau;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
            }
            else if (actionId == EnchantedRedoublement)
            {
                world.LastComboActionId = 0;
                world.ComboExpiresAtMs = long.MinValue / 4;
            }
            else if (actionId is Verflare or Verholy or Scorch)
            {
                world.LastComboActionId = actionId;
                world.ComboExpiresAtMs = world.NowMs + 30_000;
            }
            else if (actionId == Resolution)
            {
                world.LastComboActionId = 0;
                world.ComboExpiresAtMs = long.MinValue / 4;
            }
        }

        // 魔剑连击 1.5s / 2.2s 为固定复唱，不受咏速影响
        int recastMs;
        if (!rule.IsGcd)
        {
            recastMs = GetEffectiveOffGcdRecastMs(rule, lv);
        }
        else if (actionId is EnchantedRiposte or EnchantedZwerchhau or EnchantedRedoublement
            or EnchantedMoulinet or EnchantedMoulinetDeux or EnchantedMoulinetTrois)
        {
            recastMs = rule.BaseRecastMs;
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
            MaxCharges: maxCharges);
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
        var stacks = world.GetJobInt("rdm_stacks");

        if (isGcdWindow)
        {
            if (world.JobComboStage == 2 && CanExecute(world, Resolution, out _)) { list.Add(Resolution); return list; }
            if (world.JobComboStage == 1 && CanExecute(world, Scorch, out _)) { list.Add(Scorch); return list; }

            if (stacks >= 3)
            {
                if (world.PrimaryGauge > world.SecondaryGauge && CanExecute(world, Verflare, out _)) list.Add(Verflare);
                else if (CanExecute(world, Verholy, out _)) list.Add(Verholy);
                else if (CanExecute(world, Verflare, out _)) list.Add(Verflare);
                return list;
            }

            if (world.LastComboActionId == EnchantedZwerchhau && world.NowMs < world.ComboExpiresAtMs && HasManaForEnchanted(world, 15))
            {
                list.Add(EnchantedRedoublement);
                return list;
            }
            if (world.LastComboActionId == EnchantedRiposte && world.NowMs < world.ComboExpiresAtMs && HasManaForEnchanted(world, 15))
            {
                list.Add(EnchantedZwerchhau);
                return list;
            }

            if (world.HasSelfStatus(BuffDualcast) || world.HasSelfStatus(BuffAcceleration) || world.HasSelfStatus(BuffSwiftcast))
            {
                if (world.SecondaryGauge <= world.PrimaryGauge && CanExecute(world, VerthunderIII, out _))
                    list.Add(VerthunderIII);
                else if (CanExecute(world, VeraeroIII, out _))
                    list.Add(VeraeroIII);
                return list;
            }

            if ((world.HasSelfStatus(BuffMagickedSwordplay) || (world.PrimaryGauge >= 50 && world.SecondaryGauge >= 50))
                && CanExecute(world, EnchantedRiposte, out _))
                list.Add(EnchantedRiposte);

            if (CanExecute(world, GrandImpact, out _)) list.Add(GrandImpact);
            if (CanExecute(world, Verfire, out _)) list.Add(Verfire);
            if (CanExecute(world, Verstone, out _)) list.Add(Verstone);
            if (CanExecute(world, JoltIII, out _)) list.Add(JoltIII);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, Embolden, out _)) list.Add(Embolden);
            if (CanExecute(world, Manafication, out _)) list.Add(Manafication);
            if (CanExecute(world, ViceOfThorns, out _)) list.Add(ViceOfThorns);
            if (CanExecute(world, Prefulgence, out _)) list.Add(Prefulgence);
            if (CanExecute(world, Fleche, out _)) list.Add(Fleche);
            if (CanExecute(world, ContreSixte, out _)) list.Add(ContreSixte);
            if (CanExecute(world, Acceleration, out _) && !world.HasSelfStatus(BuffAcceleration) && !world.HasSelfStatus(BuffDualcast))
                list.Add(Acceleration);
            if (CanExecute(world, Engagement, out _)) list.Add(Engagement);
            if (CanExecute(world, CorpsACorps, out _)) list.Add(CorpsACorps);
            if (CanExecute(world, Swiftcast, out _) && !world.HasSelfStatus(BuffDualcast) && !world.HasSelfStatus(BuffAcceleration))
                list.Add(Swiftcast);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = System.Math.Min(world.PrimaryGauge, world.SecondaryGauge) * 18.0;
        val += world.GetJobInt("rdm_stacks") * 350.0;
        if (world.JobComboStage == 1) val += 1200.0;
        if (world.JobComboStage == 2) val += 850.0;
        if (world.HasSelfStatus(BuffThornedFlourish)) val += 950.0;
        if (world.HasSelfStatus(BuffPrefulgenceReady)) val += 1200.0;
        if (world.HasSelfStatus(BuffGrandImpactReady)) val += 240.0;
        val += world.GetSelfStatusStacks(BuffMagickedSwordplay) * 300.0;
        return val;
    }
}
