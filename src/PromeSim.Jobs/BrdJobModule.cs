using System.Numerics;
using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 吟游诗人 (BRD, JobId=23) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/brd.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class BrdJobModule : IJobModule
{
    public const uint HeavyShot = 97;
    public const uint StraightShot = 98;
    public const uint VenomousBite = 100;
    public const uint RagingStrikes = 101;
    public const uint QuickNock = 106;
    public const uint Barrage = 107;
    public const uint Bloodletter = 110;
    public const uint RepellingShot = 112;
    public const uint Windbite = 113;
    public const uint MagesBallad = 114;
    public const uint ArmysPaeon = 116;
    public const uint RainOfDeath = 117;
    public const uint BattleVoice = 118;
    public const uint EmpyrealArrow = 3558;
    public const uint WanderersMinuet = 3559;
    public const uint IronJaws = 3560;
    public const uint WardensPaean = 3561;
    public const uint Sidewinder = 3562;
    public const uint PitchPerfect = 7404;
    public const uint Troubadour = 7405;
    public const uint CausticBite = 7406;
    public const uint Stormbite = 7407;
    public const uint NaturesMinne = 7408;
    public const uint RefulgentArrow = 7409;
    public const uint Shadowbite = 16494;
    public const uint BurstShot = 16495;
    public const uint ApexArrow = 16496;
    public const uint Ladonsbite = 25783;
    public const uint BlastArrow = 25784;
    public const uint RadiantFinale = 25785;
    public const uint WideVolley = 36974;
    public const uint HeartbreakShot = 36975;
    public const uint ResonantArrow = 36976;
    public const uint RadiantEncore = 36977;

    public const uint SecondWind = 7541;
    public const uint ArmsLength = 7548;
    public const uint HeadGraze = 7551;
    public const uint Peloton = 7557;

    public const uint DebuffVenomousBite = 124;
    public const uint BuffRagingStrikes = 125;
    public const uint BuffBarrage = 128;
    public const uint DebuffWindbite = 129;
    public const uint BuffBattleVoice = 141;
    public const uint BuffWardensPaean = 866;
    public const uint DebuffCausticBite = 1200;
    public const uint DebuffStormbite = 1201;
    public const uint BuffNaturesMinne = 1202;
    public const uint BuffArmysMuse = 1932;
    public const uint BuffArmysEthos = 1933;
    public const uint BuffTroubadour = 1934;
    public const uint BuffWanderersMinuet = 2216;
    public const uint BuffMagesBallad = 2217;
    public const uint BuffArmysPaeon = 2218;
    public const uint BuffBlastArrowReady = 2692;
    public const uint BuffRadiantFinale = 2964;
    public const uint BuffHawksEye = 3861;
    public const uint BuffResonantArrowReady = 3862;
    public const uint BuffRadiantEncoreReady = 3863;

    private const int SongNone = 0;
    private const int SongWanderersMinuet = 1;
    private const int SongMagesBallad = 2;
    private const int SongArmysPaeon = 3;

    public byte JobId => 23;
    public string JobAbbreviation => "BRD";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;      // 灵魂之声 0..100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0;    // 诗心 0..3 (放浪神) / 0..4 (军神)
        world.SetJobInt("brd_song", SongNone);
        world.SetJobInt("brd_codas", 0);
        world.SetJobInt("brd_coda_mask", 0);
        world.SetJobInt("brd_last_radiant_codas", 0);
        world.SetJobInt("brd_ap_ethos_stacks", 0);
        world.SetJobInt("brd_rep_accum", 20); // 确定性 80% 诗心触发累加器（首次 3s Tick 即触发）
        world.SetJobInt("brd_he_accum", 0);   // 确定性 35%/20% 鹰眼触发累加器
        world.SetJobTimerMs("brd_song_timer", 0);
        world.GetCooldownGroup(10, 15_000, world.Stats.Level >= 84 ? 3 : 2); // 失血箭/碎心箭/死亡箭雨
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is HeavyShot or BurstShot)
            return lv >= 76 ? BurstShot : HeavyShot;

        if (rawActionId is StraightShot or RefulgentArrow)
            return lv >= 70 ? RefulgentArrow : StraightShot;

        if (rawActionId is VenomousBite or CausticBite)
            return lv >= 64 ? CausticBite : VenomousBite;

        if (rawActionId is Windbite or Stormbite)
            return lv >= 64 ? Stormbite : Windbite;

        if (rawActionId is QuickNock or Ladonsbite)
            return lv >= 82 ? Ladonsbite : QuickNock;

        if (rawActionId is WideVolley or Shadowbite)
            return lv >= 72 ? Shadowbite : WideVolley;

        if (rawActionId is Bloodletter or HeartbreakShot)
            return lv >= 92 ? HeartbreakShot : Bloodletter;

        if (rawActionId == ApexArrow && lv >= 86 && world.HasSelfStatus(BuffBlastArrowReady))
            return BlastArrow;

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
            HeavyShot => lv >= 1,
            StraightShot => lv >= 2,
            RagingStrikes => lv >= 4,
            VenomousBite => lv >= 6,
            SecondWind => lv >= 8,
            Bloodletter => lv >= 12,
            RepellingShot => lv >= 15,
            QuickNock => lv >= 18,
            Peloton => lv >= 20,
            HeadGraze => lv >= 24,
            WideVolley => lv >= 25,
            Windbite or MagesBallad => lv >= 30,
            ArmsLength => lv >= 32,
            WardensPaean => lv >= 35,
            Barrage => lv >= 38,
            ArmysPaeon => lv >= 40,
            RainOfDeath => lv >= 45,
            BattleVoice => lv >= 50,
            WanderersMinuet or PitchPerfect => lv >= 52,
            EmpyrealArrow => lv >= 54,
            IronJaws => lv >= 56,
            Sidewinder => lv >= 60,
            Troubadour => lv >= 62,
            CausticBite or Stormbite => lv >= 64,
            NaturesMinne => lv >= 66,
            RefulgentArrow => lv >= 70,
            Shadowbite => lv >= 72,
            BurstShot => lv >= 76,
            ApexArrow => lv >= 80,
            Ladonsbite => lv >= 82,
            BlastArrow => lv >= 86,
            RadiantFinale => lv >= 90,
            HeartbreakShot => lv >= 92,
            ResonantArrow => lv >= 96,
            RadiantEncore => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecute(SimWorld world, uint rawActionId, out string reason)
    {
        SyncSongExpiry(world);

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
            var recastMs = ResolveOgcdRecastMs(world, actionId, rule);
            var maxChg = rule.ResolveMaxCharges(world.Stats.Level);
            var cd = world.GetCooldownGroup(rule.CooldownGroup, recastMs, maxChg);
            if (cd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
            {
                reason = $"{rule.Name} 冷却中 (剩余 {cd.GetCooldownRemainMs(world.NowMs)}ms)";
                return false;
            }
        }

        switch (actionId)
        {
            case StraightShot:
            case RefulgentArrow:
            case WideVolley:
            case Shadowbite:
                if (!world.HasSelfStatus(BuffHawksEye) && !world.HasSelfStatus(BuffBarrage))
                {
                    reason = "缺少鹰眼或纷乱箭状态";
                    return false;
                }
                break;

            case ApexArrow:
                if (world.PrimaryGauge < 20)
                {
                    reason = $"灵魂之声不足 20 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case BlastArrow:
                if (!world.HasSelfStatus(BuffBlastArrowReady))
                {
                    reason = "缺少爆破箭预备状态";
                    return false;
                }
                break;

            case ResonantArrow:
                if (!world.HasSelfStatus(BuffResonantArrowReady))
                {
                    reason = "缺少共鸣箭预备状态";
                    return false;
                }
                break;

            case RadiantEncore:
                if (!world.HasSelfStatus(BuffRadiantEncoreReady))
                {
                    reason = "缺少光明神的返场余音预备状态";
                    return false;
                }
                break;

            case PitchPerfect:
                if (GetActiveSong(world) != SongWanderersMinuet || world.SecondaryGauge < 1)
                {
                    reason = "未处于放浪神的小步舞曲或诗心为 0";
                    return false;
                }
                break;

            case RadiantFinale:
                if (world.GetJobInt("brd_codas") < 1)
                {
                    reason = "缺少尾声标识";
                    return false;
                }
                break;

            case WanderersMinuet:
            case MagesBallad:
            case ArmysPaeon:
                if (!world.InCombat)
                {
                    reason = "战歌仅可在战斗中发动";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        SyncSongExpiry(world);

        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知吟游诗人技能 ID: {actionId}");

        var lv = world.Stats.Level;
        double rawPotency = rule.ResolvePotency(lv, comboMatched: false);

        switch (actionId)
        {
            case HeavyShot:
                if (lv >= 2)
                    AccumulateHawksEye(world, 20);
                break;

            case BurstShot:
                AccumulateHawksEye(world, 35);
                break;

            case QuickNock:
                if (lv >= 25)
                    AccumulateHawksEye(world, 20);
                break;

            case Ladonsbite:
                AccumulateHawksEye(world, 35);
                break;

            case StraightShot:
            case RefulgentArrow:
                if (world.HasSelfStatus(BuffBarrage))
                {
                    world.SelfStatuses.Remove(BuffBarrage);
                    rawPotency *= 3.0; // 纷乱箭：造成 3 次伤害
                }
                else
                {
                    world.SelfStatuses.Remove(BuffHawksEye);
                }
                break;

            case WideVolley:
                if (world.HasSelfStatus(BuffBarrage))
                {
                    world.SelfStatuses.Remove(BuffBarrage);
                    rawPotency = 220.0;
                }
                else
                {
                    world.SelfStatuses.Remove(BuffHawksEye);
                }
                break;

            case Shadowbite:
                if (world.HasSelfStatus(BuffBarrage))
                {
                    world.SelfStatuses.Remove(BuffBarrage);
                    rawPotency = 300.0;
                }
                else
                {
                    world.SelfStatuses.Remove(BuffHawksEye);
                }
                break;

            case VenomousBite:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffVenomousBite, "毒咬箭", 45_000, tickPotency: 15, snapMods);
                break;
            }

            case CausticBite:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.TargetStatuses.Remove(DebuffVenomousBite);
                world.ApplyTargetDot(DebuffCausticBite, "烈毒咬箭", 45_000, tickPotency: 20, snapMods);
                if (lv >= 76)
                    AccumulateHawksEye(world, 35);
                break;
            }

            case Windbite:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(DebuffWindbite, "风蚀箭", 45_000, tickPotency: 20, snapMods);
                break;
            }

            case Stormbite:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                world.TargetStatuses.Remove(DebuffWindbite);
                world.ApplyTargetDot(DebuffStormbite, "狂风蚀箭", 45_000, tickPotency: 25, snapMods);
                if (lv >= 76)
                    AccumulateHawksEye(world, 35);
                break;
            }

            case IronJaws:
            {
                var snapMods = world.CollectDamageModifiers(false, false);
                if (world.HasTargetStatus(DebuffCausticBite))
                    world.ApplyTargetDot(DebuffCausticBite, "烈毒咬箭", 45_000, tickPotency: 20, snapMods);
                else if (world.HasTargetStatus(DebuffVenomousBite))
                    world.ApplyTargetDot(DebuffVenomousBite, "毒咬箭", 45_000, tickPotency: 15, snapMods);

                if (world.HasTargetStatus(DebuffStormbite))
                    world.ApplyTargetDot(DebuffStormbite, "狂风蚀箭", 45_000, tickPotency: 25, snapMods);
                else if (world.HasTargetStatus(DebuffWindbite))
                    world.ApplyTargetDot(DebuffWindbite, "风蚀箭", 45_000, tickPotency: 20, snapMods);

                if (lv >= 76)
                    AccumulateHawksEye(world, 35);
                break;
            }

            case ApexArrow:
            {
                var spent = System.Math.Clamp(world.PrimaryGauge, 20, 100);
                world.PrimaryGauge = 0;
                rawPotency = (lv >= 94 ? 7.0 : 5.0) * spent; // Lv94+: 140..700, Lv80-93: 100..500
                if (spent >= 80 && lv >= 86)
                    world.ApplySelfStatus(BuffBlastArrowReady, "爆破箭预备", 10_000, initialGraceMs: 600);
                break;
            }

            case BlastArrow:
                world.SelfStatuses.Remove(BuffBlastArrowReady);
                break;

            case ResonantArrow:
                world.SelfStatuses.Remove(BuffResonantArrowReady);
                break;

            case RadiantEncore:
            {
                world.SelfStatuses.Remove(BuffRadiantEncoreReady);
                var codas = world.GetJobInt("brd_last_radiant_codas", 3);
                rawPotency = codas switch
                {
                    >= 3 => 1100.0,
                    2 => 800.0,
                    _ => 700.0,
                };
                break;
            }

            case PitchPerfect:
            {
                var stacks = world.SecondaryGauge;
                world.SecondaryGauge = 0;
                rawPotency = stacks switch
                {
                    >= 3 => 360.0,
                    2 => 220.0,
                    _ => 100.0,
                };
                break;
            }

            case EmpyrealArrow:
                if (lv >= 68 && GetActiveSong(world) != SongNone)
                    TriggerRepertoire(world);
                break;

            case RagingStrikes:
                world.ApplySelfStatus(BuffRagingStrikes, "猛者强击", 20_000, damageMultiplier: 1.15, initialGraceMs: 600);
                break;

            case Barrage:
                world.ApplySelfStatus(BuffBarrage, "纷乱箭", 10_000, initialGraceMs: 600);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffResonantArrowReady, "共鸣箭预备", 30_000, initialGraceMs: 600);
                break;

            case BattleVoice:
                world.ApplySelfStatus(BuffBattleVoice, "战斗之声", 20_000, directHitRateBonus: 0.20, isRaidBuff: true, initialGraceMs: 600);
                break;

            case RadiantFinale:
            {
                var codas = System.Math.Clamp(world.GetJobInt("brd_codas"), 1, 3);
                world.SetJobInt("brd_codas", 0);
                world.SetJobInt("brd_coda_mask", 0);
                world.SetJobInt("brd_last_radiant_codas", codas);
                var mult = 1.0 + codas * 0.02; // 1=2%, 2=4%, 3=6%
                world.ApplySelfStatus(BuffRadiantFinale, "光明神的最终乐章", 20_000, damageMultiplier: mult, isRaidBuff: true, initialGraceMs: 600);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffRadiantEncoreReady, "光明神的返场余音预备", 30_000, initialGraceMs: 600);
                break;
            }

            case WanderersMinuet:
                StartSong(world, SongWanderersMinuet);
                break;

            case MagesBallad:
                StartSong(world, SongMagesBallad);
                break;

            case ArmysPaeon:
                StartSong(world, SongArmysPaeon);
                break;

            case Troubadour:
                world.ApplySelfStatus(BuffTroubadour, "行吟", 15_000);
                break;

            case NaturesMinne:
                world.ApplySelfStatus(BuffNaturesMinne, "大地神的抒情恋歌", 15_000);
                break;

            case WardensPaean:
                world.ApplySelfStatus(BuffWardensPaean, "光阴神的礼赞凯歌", 30_000);
                break;
        }

        world.UpdateComboState(rule, comboMatched: false);

        var recastMs = rule.IsGcd ? world.BaseGcdMs : ResolveOgcdRecastMs(world, actionId, rule);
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

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // BRD 伤害、DoT、战歌与诗心均在 Snapshot / ServerTick 精确结算。
    }

    public void OnServerTick(SimWorld world)
    {
        SyncSongExpiry(world);
        if (GetActiveSong(world) == SongNone)
            return;

        // 确定性 80% 诗心触发（每 3s Server Tick 累加 80，满 100 触发一次诗心 +5 灵魂之声）
        var accum = world.GetJobInt("brd_rep_accum") + 80;
        if (accum >= 100)
        {
            world.SetJobInt("brd_rep_accum", accum - 100);
            TriggerRepertoire(world);
        }
        else
        {
            world.SetJobInt("brd_rep_accum", accum);
        }
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        SyncSongExpiry(world);
        var list = new List<uint>(10);
        var lv = world.Stats.Level;
        var aoe = world.CurrentTargetCount >= 3;

        if (isGcdWindow)
        {
            if (CanExecute(world, RadiantEncore, out _)) list.Add(RadiantEncore);
            if (CanExecute(world, ResonantArrow, out _)) list.Add(ResonantArrow);
            if (CanExecute(world, BlastArrow, out _)) list.Add(BlastArrow);

            var causticId = lv >= 64 ? DebuffCausticBite : DebuffVenomousBite;
            var stormId = lv >= 64 ? DebuffStormbite : DebuffWindbite;
            var causticRemain = world.GetTargetStatusRemainMs(causticId);
            var stormRemain = world.GetTargetStatusRemainMs(stormId);

            if (stormRemain <= 0 && CanExecute(world, Stormbite, out _))
                list.Add(Stormbite);
            if (causticRemain <= 0 && CanExecute(world, CausticBite, out _))
                list.Add(CausticBite);
            var rsRemain = world.GetSelfStatusRemainMs(BuffRagingStrikes);
            var wantBurstSnapshot = rsRemain > 0 && rsRemain <= 5_000 && (stormRemain <= 38_000 || causticRemain <= 38_000);
            if (stormRemain > 0 && causticRemain > 0
                && (stormRemain <= 9_000 || causticRemain <= 9_000 || wantBurstSnapshot)
                && CanExecute(world, IronJaws, out _))
            {
                list.Add(IronJaws);
            }

            if (world.PrimaryGauge >= 80 && CanExecute(world, ApexArrow, out _))
                list.Add(ApexArrow);

            var procSkill = aoe ? Shadowbite : RefulgentArrow;
            if (CanExecute(world, procSkill, out _))
                list.Add(procSkill);

            var fillerSkill = aoe ? Ladonsbite : BurstShot;
            if (CanExecute(world, fillerSkill, out _))
                list.Add(fillerSkill);
        }
        else if (canWeaveOffGcd)
        {
            var song = GetActiveSong(world);
            var songRemain = world.GetJobTimerRemainMs("brd_song_timer");

            // 战歌循环：无歌、剩余 <= 3.5s，或军神剩余 <= 12.5s 且放浪神就绪时提前切歌对齐 120s 团辅
            var needSong = song == SongNone
                || songRemain <= 3_500
                || (song == SongArmysPaeon && songRemain <= 12_500 && CanExecute(world, WanderersMinuet, out _));

            if (needSong)
            {
                if (CanExecute(world, WanderersMinuet, out _)) list.Add(WanderersMinuet);
                if (CanExecute(world, MagesBallad, out _)) list.Add(MagesBallad);
                if (CanExecute(world, ArmysPaeon, out _)) list.Add(ArmysPaeon);
            }

            if (CanExecute(world, BattleVoice, out _)) list.Add(BattleVoice);
            if (CanExecute(world, RadiantFinale, out _)) list.Add(RadiantFinale);
            if (CanExecute(world, RagingStrikes, out _)) list.Add(RagingStrikes);
            if (CanExecute(world, Barrage, out _)) list.Add(Barrage);

            if (song == SongWanderersMinuet && (world.SecondaryGauge >= 3 || (world.SecondaryGauge >= 1 && songRemain <= 3_500)))
            {
                if (CanExecute(world, PitchPerfect, out _)) list.Add(PitchPerfect);
            }

            if (CanExecute(world, EmpyrealArrow, out _)) list.Add(EmpyrealArrow);
            if (CanExecute(world, Sidewinder, out _)) list.Add(Sidewinder);

            var bloodSkill = world.CurrentTargetCount >= 2 ? RainOfDeath : HeartbreakShot;
            if (CanExecute(world, bloodSkill, out _)) list.Add(bloodSkill);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 12.0; // 100 灵魂之声 ≈ 绝峰 700 + 爆破 700
        if (GetActiveSong(world) == SongWanderersMinuet)
            val += world.SecondaryGauge * 120.0;
        if (world.HasSelfStatus(BuffBlastArrowReady)) val += 500.0;
        if (world.HasSelfStatus(BuffResonantArrowReady)) val += 440.0;
        if (world.HasSelfStatus(BuffRadiantEncoreReady)) val += 750.0;
        if (world.HasSelfStatus(BuffHawksEye)) val += 60.0;
        if (world.HasSelfStatus(BuffBarrage)) val += 620.0;
        val += world.GetJobInt("brd_codas") * 120.0;
        return val;
    }

    private static int ResolveOgcdRecastMs(SimWorld world, uint actionId, JobActionRule rule)
    {
        if (actionId == Troubadour)
            return world.Stats.Level >= 88 ? 90_000 : 120_000;
        return rule.BaseRecastMs;
    }

    private static int GetActiveSong(SimWorld world)
    {
        var song = world.GetJobInt("brd_song");
        if (song == SongNone || world.GetJobTimerRemainMs("brd_song_timer") <= 0)
            return SongNone;
        return song;
    }

    private static void SyncSongExpiry(SimWorld world)
    {
        var song = world.GetJobInt("brd_song");
        if (song != SongNone && world.GetJobTimerRemainMs("brd_song_timer") <= 0)
        {
            if (song == SongArmysPaeon && world.SecondaryGauge > 0 && world.Stats.Level >= 78)
            {
                world.SetJobInt("brd_ap_ethos_stacks", System.Math.Clamp(world.SecondaryGauge, 1, 4));
                world.ApplySelfStatus(BuffArmysEthos, "军神的契约", 30_000);
            }

            world.SetJobInt("brd_song", SongNone);
            world.SecondaryGauge = 0;
            world.SelfStatuses.Remove(BuffWanderersMinuet);
            world.SelfStatuses.Remove(BuffMagesBallad);
            world.SelfStatuses.Remove(BuffArmysPaeon);
        }
    }

    private static void StartSong(SimWorld world, int newSong)
    {
        var lv = world.Stats.Level;
        var prevSong = GetActiveSong(world);
        var prevStacks = world.SecondaryGauge;

        // 军神的加护 (Lv78+)：军神切歌或消费军神的契约时赋予 10s 加速 (1/2/4/12%)
        if (lv >= 78)
        {
            var museStacks = 0;
            if (prevSong == SongArmysPaeon && prevStacks > 0 && newSong is SongWanderersMinuet or SongMagesBallad)
            {
                museStacks = System.Math.Clamp(prevStacks, 1, 4);
            }
            else if (world.HasSelfStatus(BuffArmysEthos))
            {
                world.SelfStatuses.Remove(BuffArmysEthos);
                museStacks = System.Math.Clamp(world.GetJobInt("brd_ap_ethos_stacks", 4), 1, 4);
            }

            if (museStacks > 0)
            {
                var haste = museStacks switch
                {
                    1 => 1.0,
                    2 => 2.0,
                    3 => 4.0,
                    _ => 12.0,
                };
                world.ApplySelfStatus(BuffArmysMuse, "军神的加护", 10_000, stacks: museStacks);
                world.SelfStatuses[BuffArmysMuse].HastePercent = haste;
            }
        }

        world.SelfStatuses.Remove(BuffWanderersMinuet);
        world.SelfStatuses.Remove(BuffMagesBallad);
        world.SelfStatuses.Remove(BuffArmysPaeon);

        world.SetJobInt("brd_song", newSong);
        world.SecondaryGauge = 0;
        world.SetJobTimerMs("brd_song_timer", 45_000);

        switch (newSong)
        {
            case SongWanderersMinuet:
                world.ApplySelfStatus(BuffWanderersMinuet, "放浪神的小步舞曲", 45_000, critRateBonus: 0.02, isRaidBuff: false);
                break;

            case SongMagesBallad:
                world.ApplySelfStatus(BuffMagesBallad, "贤者的叙事谣", 45_000, damageMultiplier: 1.01, isRaidBuff: false);
                break;

            case SongArmysPaeon:
                world.ApplySelfStatus(BuffArmysPaeon, "军神的赞美歌", 45_000, directHitRateBonus: 0.03, isRaidBuff: false);
                break;
        }

        if (lv >= 90)
        {
            var mask = world.GetJobInt("brd_coda_mask") | (1 << (newSong - 1));
            world.SetJobInt("brd_coda_mask", mask);
            world.SetJobInt("brd_codas", BitOperations.PopCount((uint)mask));
        }
    }

    private static void TriggerRepertoire(SimWorld world)
    {
        var lv = world.Stats.Level;
        var song = GetActiveSong(world);
        if (song == SongNone)
            return;

        if (lv >= 80)
            world.AddPrimaryGauge(5);

        switch (song)
        {
            case SongWanderersMinuet:
                if (world.SecondaryGauge < 3)
                    world.SecondaryGauge++;
                break;

            case SongMagesBallad:
            {
                var maxChg = lv >= 84 ? 3 : 2;
                var cd = world.GetCooldownGroup(10, 15_000, maxChg);
                cd.ReduceCooldown(world.NowMs, 7_500);
                break;
            }

            case SongArmysPaeon:
                if (world.SecondaryGauge < 4)
                    world.SecondaryGauge++;
                if (world.SelfStatuses.TryGetValue(BuffArmysPaeon, out var apSt))
                {
                    apSt.Stacks = world.SecondaryGauge;
                    apSt.HastePercent = world.SecondaryGauge * 4.0;
                }
                break;
        }
    }

    private static void AccumulateHawksEye(SimWorld world, int procPercent)
    {
        var accum = world.GetJobInt("brd_he_accum") + procPercent;
        if (accum >= 100)
        {
            world.SetJobInt("brd_he_accum", accum - 100);
            world.ApplySelfStatus(BuffHawksEye, "鹰眼", 30_000, initialGraceMs: 600);
        }
        else
        {
            world.SetJobInt("brd_he_accum", accum);
        }
    }
}
