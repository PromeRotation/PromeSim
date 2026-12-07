using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 忍者 (NIN, JobId=30) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/nin.json)，支持风遁被动加速、风缠与忍气、天地人结印与忍术状态机、生杀予夺、月影雷兽、介毒/百雷铳、分身之术与天理人道。
/// </summary>
public sealed class NinJobModule : IJobModule
{
    public const uint SpinningEdge = 2240;
    public const uint ShadeShift = 2241;
    public const uint GustSlash = 2242;
    public const uint Hide = 2245;
    public const uint Assassinate = 2246;
    public const uint ThrowingDagger = 2247;
    public const uint Mug = 2248;
    public const uint DeathBlossom = 2254;
    public const uint AeolianEdge = 2255;
    public const uint TrickAttack = 2258;
    public const uint Ten = 2259;
    public const uint Ninjutsu = 2260;
    public const uint Chi = 2261;
    public const uint Shukuchi = 2262;
    public const uint Jin = 2263;
    public const uint Kassatsu = 2264;
    public const uint FumaShuriken = 2265;
    public const uint Katon = 2266;
    public const uint Raiton = 2267;
    public const uint Hyoton = 2268;
    public const uint Huton = 2269;
    public const uint Doton = 2270;
    public const uint Suiton = 2271;
    public const uint RabbitMedium = 2272;
    public const uint ArmorCrush = 3563;
    public const uint DreamWithinADream = 3566;
    public const uint HellfrogMedium = 7401;
    public const uint Bhavacakra = 7402;
    public const uint TenChiJin = 7403;
    public const uint HakkeMujinsatsu = 16488;
    public const uint Meisui = 16489;
    public const uint GokaMekkyaku = 16491;
    public const uint HyoshoRanryu = 16492;
    public const uint Bunshin = 16493;
    public const uint TenCast = 18805;
    public const uint ChiCast = 18806;
    public const uint JinCast = 18807;
    public const uint TcjFumaTen = 18873;
    public const uint TcjFumaChi = 18874;
    public const uint TcjFumaJin = 18875;
    public const uint TcjKaton = 18876;
    public const uint TcjRaiton = 18877;
    public const uint TcjHyoton = 18878;
    public const uint TcjHuton = 18879;
    public const uint TcjDoton = 18880;
    public const uint TcjSuiton = 18881;
    public const uint PhantomKamaitachi = 25774;
    public const uint ForkedRaiju = 25777;
    public const uint FleetingRaiju = 25778;
    public const uint Dokumori = 36957;
    public const uint KunaisBane = 36958;
    public const uint DeathfrogMedium = 36959;
    public const uint ZeshoMeppo = 36960;
    public const uint TenriJindo = 36961;

    public const uint SecondWind = 7541;
    public const uint Bloodbath = 7542;
    public const uint TrueNorth = 7546;
    public const uint ArmsLength = 7548;
    public const uint Feint = 7549;
    public const uint LegSweep = 7863;

    public const uint BuffShadeShift = 488;
    public const uint BuffMudra = 496;
    public const uint BuffKassatsu = 497;
    public const uint BuffDoton = 501;
    public const uint BuffHidden = 614;
    public const uint DebuffMug = 638;
    public const uint BuffTenChiJin = 1186;
    public const uint BuffBunshin = 1954;
    public const uint BuffMeisui = 2689;
    public const uint BuffRaijuReady = 2690;
    public const uint BuffPhantomKamaitachiReady = 2723;
    public const uint DebuffTrickAttack = 3254;
    public const uint BuffShadowWalker = 3848;
    public const uint DebuffDokumori = 3849;
    public const uint BuffHigi = 3850;
    public const uint BuffTenriJindoReady = 3851;
    public const uint DebuffKunaisBane = 3906;
    public const uint BuffTrueNorth = 1250;
    public const uint BuffBloodbath = 84;
    public const uint BuffArmsLength = 1209;
    public const uint DebuffFeint = 1195;

    private const uint IntrinsicHutonHaste = 990030;
    private const byte MudraCooldownGroup = 4;

    private const int MudraTen = 1;
    private const int MudraChi = 2;
    private const int MudraJin = 3;

    public byte JobId => 30;
    public string JobAbbreviation => "NIN";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0; // 忍气 0-100
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0; // 风缠 0-5
        ResetMudraState(world);
        world.SetJobInt("nin_tcj_mask", 0);

        if (world.Stats.Level >= 45)
        {
            world.SelfStatuses[IntrinsicHutonHaste] = new ActiveStatus
            {
                StatusId = IntrinsicHutonHaste,
                Name = "攻击速度提高",
                AppliedAtMs = long.MinValue / 4,
                ExpiresAtMs = long.MaxValue / 4,
                HastePercent = 15.0,
            };
        }

        world.GetCooldownGroup(MudraCooldownGroup, 20_000, 2); // 结印 2 层
        world.GetCooldownGroup(16, 60_000, ResolveEffectiveMaxCharges(world, Shukuchi)); // 缩地 1/2 层
        world.GetCooldownGroup(46, 45_000, 2); // 真北 2 层
    }

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;

        if (rawActionId is Mug or Dokumori)
            return lv >= 66 ? Dokumori : Mug;

        if (rawActionId is TrickAttack or KunaisBane)
            return lv >= 92 ? KunaisBane : TrickAttack;

        if (rawActionId is Assassinate or DreamWithinADream)
            return lv >= 56 ? DreamWithinADream : Assassinate;

        if (rawActionId is Bhavacakra or ZeshoMeppo)
            return lv >= 96 && world.HasSelfStatus(BuffHigi) ? ZeshoMeppo : Bhavacakra;

        if (rawActionId is HellfrogMedium or DeathfrogMedium)
            return lv >= 96 && world.HasSelfStatus(BuffHigi) ? DeathfrogMedium : HellfrogMedium;

        if (rawActionId == TenChiJin && lv >= 100 && !world.HasSelfStatus(BuffTenChiJin) && world.HasSelfStatus(BuffTenriJindoReady))
            return TenriJindo;

        if (rawActionId is Ten or TenCast or Chi or ChiCast or Jin or JinCast)
        {
            var mudraId = rawActionId switch
            {
                Ten or TenCast => MudraTen,
                Chi or ChiCast => MudraChi,
                _ => MudraJin,
            };

            if (world.HasSelfStatus(BuffTenChiJin))
                return ResolveTcjActionId(world, mudraId);

            if (world.HasSelfStatus(BuffMudra))
            {
                return mudraId switch
                {
                    MudraTen => TenCast,
                    MudraChi => ChiCast,
                    _ => JinCast,
                };
            }

            return mudraId switch
            {
                MudraTen => Ten,
                MudraChi => Chi,
                _ => Jin,
            };
        }

        if (rawActionId == Ninjutsu)
            return ResolveNinjutsuActionId(world, lv);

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
            SpinningEdge => lv >= 1,
            ShadeShift => lv >= 2,
            GustSlash => lv >= 4,
            SecondWind => lv >= 8,
            Hide or LegSweep => lv >= 10,
            Bloodbath => lv >= 12,
            ThrowingDagger or Mug => lv >= 15,
            TrickAttack => lv >= 18,
            Feint => lv >= 22,
            AeolianEdge => lv >= 26,
            Ten or TenCast or Ninjutsu or FumaShuriken or RabbitMedium or TcjFumaTen or TcjFumaChi or TcjFumaJin => lv >= 30,
            ArmsLength => lv >= 32,
            Chi or ChiCast or Katon or Raiton or TcjKaton or TcjRaiton => lv >= 35,
            DeathBlossom => lv >= 38,
            Assassinate or Shukuchi => lv >= 40,
            Jin or JinCast or Hyoton or Huton or Doton or Suiton or TcjHyoton or TcjHuton or TcjDoton or TcjSuiton => lv >= 45,
            Kassatsu or TrueNorth => lv >= 50,
            HakkeMujinsatsu => lv >= 52,
            ArmorCrush => lv >= 54,
            DreamWithinADream => lv >= 56,
            HellfrogMedium => lv >= 62,
            Dokumori => lv >= 66,
            Bhavacakra => lv >= 68,
            TenChiJin => lv >= 70,
            Meisui => lv >= 72,
            GokaMekkyaku or HyoshoRanryu => lv >= 76,
            Bunshin => lv >= 80,
            PhantomKamaitachi => lv >= 82,
            ForkedRaiju or FleetingRaiju => lv >= 90,
            KunaisBane => lv >= 92,
            DeathfrogMedium or ZeshoMeppo => lv >= 96,
            TenriJindo => lv >= 100,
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

        // 天地人状态中仅允许施放天地人变体忍术
        if (world.HasSelfStatus(BuffTenChiJin))
        {
            if (!IsTcjNinjutsu(actionId))
            {
                reason = "天地人状态中无法发动忍术之外的技能";
                return false;
            }

            if (world.GcdRemainMs > world.CooldownToleranceMs)
            {
                reason = $"天地人忍术冷却中 (剩余 {world.GcdRemainMs}ms)";
                return false;
            }

            var bit = GetTcjMudraBit(actionId);
            if ((world.GetJobInt("nin_tcj_mask") & bit) != 0)
            {
                reason = "天地人中已使用过该印";
                return false;
            }

            reason = "OK";
            return true;
        }
        else if (IsTcjNinjutsu(actionId))
        {
            reason = "未处于天地人状态";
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
            case Ten:
            case Chi:
            case Jin:
            {
                if (!world.HasSelfStatus(BuffKassatsu))
                {
                    var mudraCd = world.GetCooldownGroup(MudraCooldownGroup, 20_000, 2);
                    if (mudraCd.GetAvailableWholeCharges(world.NowMs, world.CooldownToleranceMs) < 1)
                    {
                        reason = $"结印充能冷却中 (剩余 {mudraCd.GetCooldownRemainMs(world.NowMs)}ms)";
                        return false;
                    }
                }
                break;
            }

            case TenCast:
            case ChiCast:
            case JinCast:
                if (!world.HasSelfStatus(BuffMudra))
                {
                    reason = "未处于结印状态";
                    return false;
                }
                break;

            case Ninjutsu:
                reason = "未结成任何手印";
                return false;

            case FumaShuriken:
            case Katon:
            case Raiton:
            case Hyoton:
            case Huton:
            case Doton:
            case Suiton:
            case RabbitMedium:
            case GokaMekkyaku:
            case HyoshoRanryu:
                if (!world.HasSelfStatus(BuffMudra) || ResolveNinjutsuActionId(world, world.Stats.Level) != actionId)
                {
                    reason = $"当前手印序列不匹配 {rule.Name}";
                    return false;
                }
                break;

            case TrickAttack:
            case KunaisBane:
                if (!world.HasSelfStatus(BuffShadowWalker) && !world.HasSelfStatus(BuffHidden))
                {
                    reason = "缺少隐遁或忍隐状态";
                    return false;
                }
                break;

            case TenChiJin:
                if (world.HasSelfStatus(BuffKassatsu))
                {
                    reason = "生杀予夺状态中无法发动天地人";
                    return false;
                }
                break;

            case TenriJindo:
                if (!world.HasSelfStatus(BuffTenriJindoReady))
                {
                    reason = "缺少天理人道预备状态";
                    return false;
                }
                break;

            case Meisui:
                if (!world.InCombat || !world.HasSelfStatus(BuffShadowWalker))
                {
                    reason = "缺少忍隐状态或未处于战斗中";
                    return false;
                }
                break;

            case Bunshin:
            case Bhavacakra:
            case HellfrogMedium:
                if (world.PrimaryGauge < 50)
                {
                    reason = $"忍气不足 50 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case ZeshoMeppo:
            case DeathfrogMedium:
                if (world.PrimaryGauge < 50 || !world.HasSelfStatus(BuffHigi))
                {
                    reason = $"忍气不足 50 或缺少秘技预备 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case PhantomKamaitachi:
                if (!world.HasSelfStatus(BuffPhantomKamaitachiReady))
                {
                    reason = "缺少残影镰鼬预备状态";
                    return false;
                }
                break;

            case ForkedRaiju:
            case FleetingRaiju:
                if (!world.HasSelfStatus(BuffRaijuReady))
                {
                    reason = "缺少月影雷兽预备状态";
                    return false;
                }
                break;

            case Hide:
                if (world.InCombat)
                {
                    reason = "隐遁仅限非战斗状态发动";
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
            ?? throw new InvalidOperationException($"未知忍者技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var comboMatched = rule.ComboFromId != 0
            && world.LastComboActionId == rule.ComboFromId
            && world.NowMs < world.ComboExpiresAtMs + world.CooldownToleranceMs;

        double rawPotency = rule.ResolvePotency(lv, comboMatched);
        List<DelayedPetHit>? petHits = null;

        // 隐遁状态在发动任何攻击/能力时自动解除（除隐遁本身外）
        if (actionId != Hide && actionId is not (TrickAttack or KunaisBane))
        {
            world.SelfStatuses.Remove(BuffHidden);
        }

        // 结印状态下发动非印/非忍术技能会打断结印
        if (world.HasSelfStatus(BuffMudra) && !IsMudraOrNinjutsu(actionId))
        {
            ResetMudraState(world);
        }

        // 近身攻击战技会清除月影雷兽预备（雷兽自身、飞刀、残影镰鼬、忍术除外）
        if (IsMeleeWeaponskillBreakingRaiju(actionId))
        {
            world.SelfStatuses.Remove(BuffRaijuReady);
        }

        // 分身之术 (1954)：使用战技（除残影镰鼬外）触发分身追击并回复 5 点忍气
        if (IsWeaponskillTriggeringBunshin(actionId) && world.ConsumeSelfStatusStack(BuffBunshin))
        {
            var bunshinPotency = rule.IsAoe ? 80.0 : 160.0;
            petHits = [new DelayedPetHit(400, bunshinPotency, IsAoe: rule.IsAoe, AoeFalloff: 1.0, Name: "分身追击")];
            if (lv >= 62)
                world.AddPrimaryGauge(5);
        }

        switch (actionId)
        {
            case SpinningEdge:
            case DeathBlossom:
            case ThrowingDagger:
                if (lv >= 62)
                    world.AddPrimaryGauge(5);
                break;

            case GustSlash:
                if (comboMatched && lv >= 62)
                    world.AddPrimaryGauge(5);
                break;

            case AeolianEdge:
                if (lv >= 54 && world.SecondaryGauge > 0)
                {
                    world.SecondaryGauge = System.Math.Max(0, world.SecondaryGauge - 1);
                    rawPotency += 100;
                }
                if (comboMatched && lv >= 62)
                    world.AddPrimaryGauge(lv >= 84 ? 15 : lv >= 78 ? 10 : 5);
                break;

            case ArmorCrush:
                if (comboMatched)
                {
                    world.SecondaryGauge = System.Math.Min(5, world.SecondaryGauge + 2);
                    if (lv >= 62)
                        world.AddPrimaryGauge(lv >= 84 ? 15 : lv >= 78 ? 10 : 5);
                }
                break;

            case HakkeMujinsatsu:
                if (comboMatched)
                {
                    if (lv >= 62)
                        world.AddPrimaryGauge(5);
                    if (lv >= 86 && world.HasSelfStatus(BuffDoton))
                        rawPotency += 70; // 幻影野槌 (25776)
                }
                break;

            case PhantomKamaitachi:
                world.SelfStatuses.Remove(BuffPhantomKamaitachiReady);
                if (lv >= 62)
                    world.AddPrimaryGauge(10);
                if (lv >= 86 && world.HasSelfStatus(BuffDoton))
                    rawPotency += 70; // 幻影野槌 (25776)
                break;

            case ForkedRaiju:
            case FleetingRaiju:
                world.ConsumeSelfStatusStack(BuffRaijuReady);
                if (lv >= 62)
                    world.AddPrimaryGauge(5);
                break;

            case Ten:
            case Chi:
            case Jin:
            {
                if (!world.HasSelfStatus(BuffKassatsu))
                    world.GetCooldownGroup(MudraCooldownGroup, 20_000, 2).ConsumeCharge(world.NowMs, 20_000, 2);

                var m = actionId == Ten ? MudraTen : actionId == Chi ? MudraChi : MudraJin;
                world.SetJobInt("nin_mudra_len", 1);
                world.SetJobInt("nin_mudra_0", m);
                world.SetJobInt("nin_mudra_1", 0);
                world.SetJobInt("nin_mudra_2", 0);
                world.SetJobInt("nin_mudra_fail", 0);
                world.ApplySelfStatus(BuffMudra, "结印", 6_000);
                break;
            }

            case TenCast:
            case ChiCast:
            case JinCast:
            {
                var m = actionId == TenCast ? MudraTen : actionId == ChiCast ? MudraChi : MudraJin;
                AppendMudra(world, m);
                world.ApplySelfStatus(BuffMudra, "结印", 6_000);
                break;
            }

            case FumaShuriken:
            case Hyoton:
            case RabbitMedium:
                if (ConsumeKassatsu(world))
                    rawPotency *= 1.30;
                if (actionId == Hyoton && lv >= 64)
                    ResetShukuchi(world, lv);
                ResetMudraState(world);
                break;

            case Katon:
            case GokaMekkyaku:
                if (ConsumeKassatsu(world))
                    rawPotency *= 1.30;
                if (lv >= 86 && world.HasSelfStatus(BuffDoton))
                    rawPotency += 70; // 幻影野槌 (25776)
                if (actionId == Katon && lv >= 64)
                    ResetShukuchi(world, lv);
                ResetMudraState(world);
                break;

            case Raiton:
                if (ConsumeKassatsu(world))
                    rawPotency *= 1.30;
                if (lv >= 90)
                    GrantRaijuStack(world);
                if (lv >= 64)
                    ResetShukuchi(world, lv);
                ResetMudraState(world);
                break;

            case HyoshoRanryu:
                if (ConsumeKassatsu(world))
                    rawPotency *= 1.30;
                ResetMudraState(world);
                break;

            case Huton:
            case Suiton:
                if (ConsumeKassatsu(world))
                    rawPotency *= 1.30;
                world.ApplySelfStatus(BuffShadowWalker, "忍隐", 20_000, initialGraceMs: 600);
                ResetMudraState(world);
                break;

            case Doton:
            {
                var kassatsuMult = ConsumeKassatsu(world) ? 1.30 : 1.0;
                world.ApplySelfStatus(BuffDoton, "土遁之术", 18_000, initialGraceMs: 600);
                var snapMods = world.CollectDamageModifiers(false, false);
                world.ApplyTargetDot(BuffDoton, "土遁之术DoT", 18_000, tickPotency: 80.0 * kassatsuMult, snapMods);
                ResetMudraState(world);
                break;
            }

            case TcjFumaTen:
            case TcjFumaChi:
            case TcjFumaJin:
            case TcjKaton:
            case TcjRaiton:
            case TcjHyoton:
            case TcjHuton:
            case TcjDoton:
            case TcjSuiton:
            {
                var bit = GetTcjMudraBit(actionId);
                var mask = world.GetJobInt("nin_tcj_mask") | bit;
                world.SetJobInt("nin_tcj_mask", mask);

                if (actionId == TcjKaton)
                {
                    if (lv >= 86 && world.HasSelfStatus(BuffDoton))
                        rawPotency += 70;
                    if (lv >= 64)
                        ResetShukuchi(world, lv);
                }
                else if (actionId == TcjRaiton)
                {
                    if (lv >= 90)
                        GrantRaijuStack(world);
                    if (lv >= 64)
                        ResetShukuchi(world, lv);
                }
                else if (actionId == TcjHyoton && lv >= 64)
                {
                    ResetShukuchi(world, lv);
                }
                else if (actionId is TcjHuton or TcjSuiton)
                {
                    world.ApplySelfStatus(BuffShadowWalker, "忍隐", 20_000, initialGraceMs: 600);
                }
                else if (actionId == TcjDoton)
                {
                    world.ApplySelfStatus(BuffDoton, "土遁之术", 18_000, initialGraceMs: 600);
                    var snapMods = world.CollectDamageModifiers(false, false);
                    world.ApplyTargetDot(BuffDoton, "土遁之术DoT", 18_000, tickPotency: 80.0, snapMods);
                }

                if (CountBits(mask) >= 3)
                {
                    world.SelfStatuses.Remove(BuffTenChiJin);
                    world.SetJobInt("nin_tcj_mask", 0);
                }
                else
                {
                    world.ConsumeSelfStatusStack(BuffTenChiJin);
                }
                break;
            }

            case Mug:
                world.TargetStatuses.Remove(DebuffDokumori);
                world.TargetStatuses[DebuffMug] = new ActiveStatus
                {
                    StatusId = DebuffMug,
                    Name = "受伤加重(夺取)",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 20_000,
                    DamageMultiplier = 1.05,
                    IsRaidBuff = true,
                    IsTargetDebuff = true,
                };
                break;

            case Dokumori:
                world.TargetStatuses.Remove(DebuffMug);
                world.TargetStatuses[DebuffDokumori] = new ActiveStatus
                {
                    StatusId = DebuffDokumori,
                    Name = "介毒之术",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 20_000,
                    DamageMultiplier = 1.05,
                    IsRaidBuff = true,
                    IsTargetDebuff = true,
                };
                if (lv >= 62)
                    world.AddPrimaryGauge(40);
                if (lv >= 96)
                    world.ApplySelfStatus(BuffHigi, "秘技预备", 30_000, initialGraceMs: 600);
                break;

            case TrickAttack:
                world.SelfStatuses.Remove(BuffShadowWalker);
                world.SelfStatuses.Remove(BuffHidden);
                world.TargetStatuses.Remove(DebuffKunaisBane);
                world.TargetStatuses[DebuffTrickAttack] = new ActiveStatus
                {
                    StatusId = DebuffTrickAttack,
                    Name = "攻其不备",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 15_000,
                    DamageMultiplier = 1.10,
                    IsRaidBuff = false,
                    IsTargetDebuff = true,
                };
                break;

            case KunaisBane:
                world.SelfStatuses.Remove(BuffShadowWalker);
                world.SelfStatuses.Remove(BuffHidden);
                world.TargetStatuses.Remove(DebuffTrickAttack);
                world.TargetStatuses[DebuffKunaisBane] = new ActiveStatus
                {
                    StatusId = DebuffKunaisBane,
                    Name = "百雷铳",
                    AppliedAtMs = world.NowMs,
                    ExpiresAtMs = world.NowMs + 15_000,
                    DamageMultiplier = 1.10,
                    IsRaidBuff = false,
                    IsTargetDebuff = true,
                };
                break;

            case Kassatsu:
                world.ApplySelfStatus(BuffKassatsu, "生杀予夺", 15_000, initialGraceMs: 300);
                break;

            case TenChiJin:
                world.SetJobInt("nin_tcj_mask", 0);
                world.ApplySelfStatus(BuffTenChiJin, "天地人", 6_000, stacks: 3, initialGraceMs: 300);
                if (lv >= 100)
                    world.ApplySelfStatus(BuffTenriJindoReady, "天理人道预备", 30_000, initialGraceMs: 600);
                break;

            case TenriJindo:
                world.SelfStatuses.Remove(BuffTenriJindoReady);
                break;

            case Meisui:
                world.SelfStatuses.Remove(BuffShadowWalker);
                world.AddPrimaryGauge(50);
                if (lv >= 88)
                    world.ApplySelfStatus(BuffMeisui, "命水", 30_000, initialGraceMs: 600);
                break;

            case Bunshin:
                world.AddPrimaryGauge(-50);
                world.ApplySelfStatus(BuffBunshin, "分身之术", 30_000, stacks: 5, initialGraceMs: 600);
                if (lv >= 82)
                    world.ApplySelfStatus(BuffPhantomKamaitachiReady, "残影镰鼬预备", 45_000, initialGraceMs: 600);
                break;

            case Bhavacakra:
                world.AddPrimaryGauge(-50);
                if (world.SelfStatuses.Remove(BuffMeisui))
                    rawPotency = lv >= 94 ? 550 : 500;
                break;

            case ZeshoMeppo:
                world.AddPrimaryGauge(-50);
                world.SelfStatuses.Remove(BuffHigi);
                if (world.SelfStatuses.Remove(BuffMeisui))
                    rawPotency = 850;
                break;

            case HellfrogMedium:
                world.AddPrimaryGauge(-50);
                break;

            case DeathfrogMedium:
                world.AddPrimaryGauge(-50);
                world.SelfStatuses.Remove(BuffHigi);
                break;

            case Hide:
                world.ApplySelfStatus(BuffHidden, "隐遁", 600_000);
                world.SelfStatuses.Remove(BuffDoton);
                world.TargetStatuses.Remove(BuffDoton);
                if (!world.InCombat && lv >= 30)
                {
                    var mudraCd = world.GetCooldownGroup(MudraCooldownGroup, 20_000, 2);
                    mudraCd.FullRechargeAtMs = long.MinValue / 4;
                }
                break;

            case ShadeShift:
                world.ApplySelfStatus(BuffShadeShift, "残影", 20_000, initialGraceMs: 300);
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

        // 仅真实战技触发/推进连击（结印、忍术、飞刀、雷兽、镰鼬均不破坏 1-2-3 连击）
        if (!IsMudraOrNinjutsu(actionId) && !IsTcjNinjutsu(actionId))
        {
            world.UpdateComboState(rule, comboMatched);
        }

        int recastMs;
        if (!rule.IsGcd)
        {
            recastMs = rule.BaseRecastMs;
        }
        else if (actionId is Ten or Chi or Jin or TenCast or ChiCast or JinCast)
        {
            recastMs = 500;
        }
        else if (IsTcjNinjutsu(actionId))
        {
            recastMs = rule.BaseRecastMs; // 1000ms (第1/2步) 或 1500ms (第3步)
        }
        else if (IsNinjutsuAction(actionId))
        {
            recastMs = 1500; // 忍术固定 1.5s 复唱，不受技速/加速影响
        }
        else
        {
            recastMs = world.BaseGcdMs;
        }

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
            MaxCharges: rule.ResolveMaxCharges(lv),
            DelayedStatuses: null,
            DelayedPetHits: petHits);
    }

    public void OnActionApplied(SimWorld world, ActionResolution resolved)
    {
        // 忍者状态、忍气、风缠与分身追击均在 Snapshot 阶段提交。
    }

    public IReadOnlyList<uint> GetCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        var list = new List<uint>(8);
        var lv = world.Stats.Level;
        var targets = world.CurrentTargetCount;

        if (isGcdWindow)
        {
            if (world.HasSelfStatus(BuffTenChiJin))
            {
                var mask = world.GetJobInt("nin_tcj_mask");
                if ((mask & 1) == 0) TryAdd(world, list, Ten);
                if ((mask & 2) == 0) TryAdd(world, list, Chi);
                if ((mask & 4) == 0) TryAdd(world, list, Jin);
                return list;
            }

            if (world.HasSelfStatus(BuffMudra))
            {
                var len = world.GetJobInt("nin_mudra_len");
                if (len < 3 && world.GetJobInt("nin_mudra_fail") == 0)
                {
                    TryAdd(world, list, Ten);
                    TryAdd(world, list, Chi);
                    TryAdd(world, list, Jin);
                }
                TryAdd(world, list, Ninjutsu);
                return list;
            }

            if (CanExecute(world, Ten, out _))
                list.Add(Ten);
            if (CanExecute(world, Chi, out _))
                list.Add(Chi);
            if (CanExecute(world, FleetingRaiju, out _))
                list.Add(FleetingRaiju);
            if (CanExecute(world, PhantomKamaitachi, out _))
                list.Add(PhantomKamaitachi);

            if (targets >= 3 && lv >= 38)
            {
                if (world.LastComboActionId == DeathBlossom && world.NowMs < world.ComboExpiresAtMs && lv >= 52)
                    TryAdd(world, list, HakkeMujinsatsu);
                else
                    TryAdd(world, list, DeathBlossom);
                return list;
            }

            if (world.LastComboActionId == GustSlash && world.NowMs < world.ComboExpiresAtMs)
            {
                TryAdd(world, list, AeolianEdge);
                if (lv >= 54)
                    TryAdd(world, list, ArmorCrush);
            }
            else if (world.LastComboActionId == SpinningEdge && world.NowMs < world.ComboExpiresAtMs)
            {
                TryAdd(world, list, GustSlash);
            }
            else
            {
                TryAdd(world, list, SpinningEdge);
            }

            return list;
        }

        if (canWeaveOffGcd && !world.HasSelfStatus(BuffTenChiJin) && !world.HasSelfStatus(BuffMudra))
        {
            TryAdd(world, list, Mug);
            TryAdd(world, list, TrickAttack);
            TryAdd(world, list, Kassatsu);
            TryAdd(world, list, TenChiJin);
            if (world.HasSelfStatus(BuffTenriJindoReady))
                TryAdd(world, list, TenriJindo);
            TryAdd(world, list, Assassinate);
            TryAdd(world, list, Bunshin);
            TryAdd(world, list, Meisui);
            TryAdd(world, list, targets >= 3 && lv >= 62 ? HellfrogMedium : Bhavacakra);
        }

        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 8.0; // 50 忍气 ≈ 400 威
        val += world.SecondaryGauge * 100.0;   // 每层风缠 +100 威
        if (world.HasSelfStatus(BuffKassatsu)) val += 850.0;
        if (world.HasSelfStatus(BuffShadowWalker)) val += 300.0;
        if (world.HasSelfStatus(BuffMeisui)) val += 150.0;
        if (world.HasSelfStatus(BuffHigi)) val += 300.0;
        if (world.HasSelfStatus(BuffTenriJindoReady)) val += 1100.0;
        if (world.HasSelfStatus(BuffPhantomKamaitachiReady)) val += 400.0;
        val += world.GetSelfStatusStacks(BuffRaijuReady) * 350.0;
        val += world.GetSelfStatusStacks(BuffBunshin) * 160.0;
        return val;
    }

    private static void ResetMudraState(SimWorld world)
    {
        world.SelfStatuses.Remove(BuffMudra);
        world.SetJobInt("nin_mudra_len", 0);
        world.SetJobInt("nin_mudra_0", 0);
        world.SetJobInt("nin_mudra_1", 0);
        world.SetJobInt("nin_mudra_2", 0);
        world.SetJobInt("nin_mudra_fail", 0);
    }

    private static void AppendMudra(SimWorld world, int mudraId)
    {
        var len = world.GetJobInt("nin_mudra_len");
        var m0 = world.GetJobInt("nin_mudra_0");
        var m1 = world.GetJobInt("nin_mudra_1");

        if (len >= 3 || (len >= 1 && m0 == mudraId) || (len >= 2 && m1 == mudraId))
        {
            world.SetJobInt("nin_mudra_fail", 1);
            return;
        }

        if (len == 0)
            world.SetJobInt("nin_mudra_0", mudraId);
        else if (len == 1)
            world.SetJobInt("nin_mudra_1", mudraId);
        else
            world.SetJobInt("nin_mudra_2", mudraId);

        world.SetJobInt("nin_mudra_len", len + 1);
    }

    private static uint ResolveNinjutsuActionId(SimWorld world, int lv)
    {
        if (!world.HasSelfStatus(BuffMudra))
            return Ninjutsu;

        if (world.GetJobInt("nin_mudra_fail") != 0)
            return RabbitMedium;

        var len = world.GetJobInt("nin_mudra_len");
        if (len <= 0)
            return Ninjutsu;

        var last = len switch
        {
            1 => world.GetJobInt("nin_mudra_0"),
            2 => world.GetJobInt("nin_mudra_1"),
            _ => world.GetJobInt("nin_mudra_2"),
        };

        var hasKassatsu = world.HasSelfStatus(BuffKassatsu);

        if (len == 1)
            return FumaShuriken;

        if (len == 2)
        {
            return last switch
            {
                MudraTen => hasKassatsu && lv >= 76 ? GokaMekkyaku : Katon,
                MudraChi => Raiton,
                _ => hasKassatsu && lv >= 76 ? HyoshoRanryu : Hyoton,
            };
        }

        return last switch
        {
            MudraTen => Huton,
            MudraChi => Doton,
            _ => Suiton,
        };
    }

    private static uint ResolveTcjActionId(SimWorld world, int mudraId)
    {
        var count = CountBits(world.GetJobInt("nin_tcj_mask"));
        return count switch
        {
            0 => mudraId switch
            {
                MudraTen => TcjFumaTen,
                MudraChi => TcjFumaChi,
                _ => TcjFumaJin,
            },
            1 => mudraId switch
            {
                MudraTen => TcjKaton,
                MudraChi => TcjRaiton,
                _ => TcjHyoton,
            },
            _ => mudraId switch
            {
                MudraTen => TcjHuton,
                MudraChi => TcjDoton,
                _ => TcjSuiton,
            },
        };
    }

    private static int GetTcjMudraBit(uint actionId) => actionId switch
    {
        TcjFumaTen or TcjKaton or TcjHuton => 1,
        TcjFumaChi or TcjRaiton or TcjDoton => 2,
        TcjFumaJin or TcjHyoton or TcjSuiton => 4,
        _ => 0,
    };

    private static int CountBits(int mask)
    {
        var c = 0;
        if ((mask & 1) != 0) c++;
        if ((mask & 2) != 0) c++;
        if ((mask & 4) != 0) c++;
        return c;
    }

    private static bool ConsumeKassatsu(SimWorld world) => world.SelfStatuses.Remove(BuffKassatsu);

    private static void GrantRaijuStack(SimWorld world)
    {
        var next = System.Math.Min(3, world.GetSelfStatusStacks(BuffRaijuReady) + 1);
        world.ApplySelfStatus(BuffRaijuReady, "月影雷兽预备", 30_000, stacks: next, initialGraceMs: 600);
    }

    private static void ResetShukuchi(SimWorld world, int lv)
    {
        var maxChg = lv >= 74 ? 2 : 1;
        world.GetCooldownGroup(16, 60_000, maxChg).ReduceCooldown(world.NowMs, 60_000);
    }

    private static bool IsNinjutsuAction(uint actionId) => actionId is
        FumaShuriken or Katon or Raiton or Hyoton or Huton or Doton or Suiton or RabbitMedium or GokaMekkyaku or HyoshoRanryu;

    private static bool IsTcjNinjutsu(uint actionId) => actionId is
        TcjFumaTen or TcjFumaChi or TcjFumaJin or TcjKaton or TcjRaiton or TcjHyoton or TcjHuton or TcjDoton or TcjSuiton;

    private static bool IsMudraOrNinjutsu(uint actionId) =>
        actionId is Ten or Chi or Jin or TenCast or ChiCast or JinCast or Ninjutsu || IsNinjutsuAction(actionId);

    private static bool IsMeleeWeaponskillBreakingRaiju(uint actionId) => actionId is
        SpinningEdge or GustSlash or AeolianEdge or ArmorCrush or DeathBlossom or HakkeMujinsatsu;

    private static bool IsWeaponskillTriggeringBunshin(uint actionId) => actionId is
        SpinningEdge or GustSlash or AeolianEdge or ArmorCrush or DeathBlossom or HakkeMujinsatsu or ThrowingDagger or ForkedRaiju or FleetingRaiju;

    private void TryAdd(SimWorld world, List<uint> list, uint actionId)
    {
        if (CanExecute(world, actionId, out _))
            list.Add(actionId);
    }
}
