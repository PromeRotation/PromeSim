using PromeSim.Core.Data;
using PromeSim.Core.Engine;
using PromeSim.Core.Math;

namespace PromeSim.Jobs;

/// <summary>
/// 绘灵法师 (PCT, JobId=42) 战斗规则插件。
/// 数值核验自本地客户端 sqpack (data/jobs/pct.json, Build 2026.11.25.0000.0000)。
/// </summary>
public sealed class PctJobModule : IJobModule
{
    public const uint FireInRed = 34650;
    public const uint AeroInGreen = 34651;
    public const uint WaterInBlue = 34652;
    public const uint BlizzardInCyan = 34653;
    public const uint StoneInYellow = 34654;
    public const uint ThunderInMagenta = 34655;
    public const uint FireIIInRed = 34656;
    public const uint AeroIIInGreen = 34657;
    public const uint WaterIIInBlue = 34658;
    public const uint BlizzardIIInCyan = 34659;
    public const uint StoneIIInYellow = 34660;
    public const uint ThunderIIInMagenta = 34661;
    public const uint HolyInWhite = 34662;
    public const uint CometInBlack = 34663;

    public const uint PomMotif = 34664;
    public const uint WingMotif = 34665;
    public const uint ClawMotif = 34666;
    public const uint MawMotif = 34667;
    public const uint HammerMotif = 34668;
    public const uint StarrySkyMotif = 34669;

    public const uint PomMuse = 34670;
    public const uint WingedMuse = 34671;
    public const uint ClawedMuse = 34672;
    public const uint FangedMuse = 34673;
    public const uint StrikingMuse = 34674;
    public const uint StarryMuse = 34675;

    public const uint MogOfTheAges = 34676;
    public const uint RetributionOfTheMadeen = 34677;
    public const uint HammerStamp = 34678;
    public const uint HammerBrush = 34679;
    public const uint PolishingHammer = 34680;
    public const uint StarPrism = 34681;
    public const uint SubtractivePalette = 34683;
    public const uint Smudge = 34684;
    public const uint TemperaCoat = 34685;
    public const uint TemperaGrassa = 34686;
    public const uint RainbowDrip = 34688;

    public const uint CreatureMotif = 34689;
    public const uint WeaponMotif = 34690;
    public const uint LandscapeMotif = 34691;
    public const uint LivingMuse = 35347;
    public const uint SteelMuse = 35348;
    public const uint ScenicMuse = 35349;

    public const uint Surecast = 7559;
    public const uint Addle = 7560;
    public const uint Swiftcast = 7561;
    public const uint LucidDreaming = 7562;

    public const uint BuffSwiftcast = 167;
    public const uint BuffLucidDreaming = 1204;
    public const uint BuffSubtractivePalette = 3674;
    public const uint BuffAetherhues = 3675;
    public const uint BuffAetherhuesII = 3676;
    public const uint BuffRainbowBright = 3679;
    public const uint BuffHammerTime = 3680;
    public const uint BuffStarstruck = 3681;
    public const uint BuffStarryMuse = 3685;
    public const uint BuffTemperaCoat = 3686;
    public const uint BuffTemperaGrassa = 3687;
    public const uint BuffHyperphantasia = 3688;
    public const uint BuffInspiration = 3689;
    public const uint BuffSubtractiveSpectrum = 3690;
    public const uint BuffMonochromeTones = 3691;

    private const int CanvasPom = 1;
    private const int CanvasWing = 2;
    private const int CanvasClaw = 4;
    private const int CanvasMaw = 8;
    private const int CanvasWeapon = 16;
    private const int CanvasLandscape = 32;
    private const int CanvasCreatureMask = CanvasPom | CanvasWing | CanvasClaw | CanvasMaw;

    private const int CreaturePom = 1;
    private const int CreatureWings = 2;
    private const int CreatureClaw = 4;
    private const int CreatureMooglePortrait = 16;
    private const int CreatureMadeenPortrait = 32;

    public byte JobId => 42;
    public string JobAbbreviation => "PCT";

    public void Initialize(SimWorld world)
    {
        world.PrimaryGauge = 0;   // 调色板 PalleteGauge (0..100)
        world.PrimaryGaugeMax = 100;
        world.SecondaryGauge = 0; // 颜料 Paint (0..5)
        world.Mp = 10_000;
        world.MaxMp = 10_000;
        world.JobComboStage = 0;  // 重锤连击阶段 0=敲章, 1=掠刷, 2=抛光

        // 约定开局三画布预画完毕：绒球 + 武器 + 风景
        world.SetJobInt("pct_canvas", CanvasPom | CanvasWeapon | CanvasLandscape);
        world.SetJobInt("pct_creature", 0);
        world.SetJobInt("pct_next_creature", 0); // 0=Pom, 1=Wing, 2=Claw, 3=Maw

        world.GetCooldownGroup(19, 40_000, ResolveEffectiveMaxCharges(world, LivingMuse));
        world.GetCooldownGroup(20, 60_000, ResolveEffectiveMaxCharges(world, SteelMuse));
    }

    private static int GetEffectiveOffGcdRecastMs(JobActionRule rule, int lv)
    {
        if (rule.Id == Swiftcast && lv >= 94)
            return 40_000;
        return rule.BaseRecastMs;
    }

    private static int ScaleCastMs(int baseCastMs, SimWorld world, double extraHaste = 0.0)
    {
        if (baseCastMs <= 0)
            return 0;

        var lc = FfxivDamageMath.ResolveLevelConstants(world.Stats.Level, world.Snapshot);
        var speedScalar = 1000.0 - System.Math.Floor(130.0 * System.Math.Max(0, world.Stats.SkillSpeed - lc.Sub) / lc.Div);
        var c1 = System.Math.Floor(speedScalar * baseCastMs / 1000.0);
        var haste = System.Math.Clamp(world.GetTotalHastePercent() + extraHaste, 0.0, 50.0);
        var c2 = System.Math.Floor(c1 * (100.0 - haste) / 100.0);
        return System.Math.Max(0, (int)(System.Math.Floor(c2 / 10.0) * 10.0));
    }

    private static bool IsPaletteOrPrismSpell(uint id) => id is
        FireInRed or AeroInGreen or WaterInBlue or
        BlizzardInCyan or StoneInYellow or ThunderInMagenta or
        FireIIInRed or AeroIIInGreen or WaterIIInBlue or
        BlizzardIIInCyan or StoneIIInYellow or ThunderIIInMagenta or
        HolyInWhite or CometInBlack or StarPrism;

    private static bool IsMotifSpell(uint id) => id is
        PomMotif or WingMotif or ClawMotif or MawMotif or HammerMotif or StarrySkyMotif;

    public uint ResolveAdjustedActionId(SimWorld world, uint rawActionId)
    {
        var lv = world.Stats.Level;
        var hasSub = world.HasSelfStatus(BuffSubtractivePalette);
        var hasHue2 = world.HasSelfStatus(BuffAetherhuesII);
        var hasHue1 = world.HasSelfStatus(BuffAetherhues);
        var canvas = world.GetJobInt("pct_canvas");
        var creature = world.GetJobInt("pct_creature");

        if (rawActionId is FireInRed or AeroInGreen or WaterInBlue)
        {
            if (hasSub && lv >= 60)
                return hasHue2 ? ThunderInMagenta : hasHue1 ? StoneInYellow : BlizzardInCyan;
            return hasHue2 && lv >= 15 ? WaterInBlue : hasHue1 && lv >= 5 ? AeroInGreen : FireInRed;
        }

        if (rawActionId is BlizzardInCyan or StoneInYellow or ThunderInMagenta)
            return hasHue2 ? ThunderInMagenta : hasHue1 ? StoneInYellow : BlizzardInCyan;

        if (rawActionId is FireIIInRed or AeroIIInGreen or WaterIIInBlue)
        {
            if (hasSub && lv >= 60)
                return hasHue2 ? ThunderIIInMagenta : hasHue1 ? StoneIIInYellow : BlizzardIIInCyan;
            return hasHue2 && lv >= 45 ? WaterIIInBlue : hasHue1 && lv >= 35 ? AeroIIInGreen : FireIIInRed;
        }

        if (rawActionId is BlizzardIIInCyan or StoneIIInYellow or ThunderIIInMagenta)
            return hasHue2 ? ThunderIIInMagenta : hasHue1 ? StoneIIInYellow : BlizzardIIInCyan;

        if (rawActionId is HolyInWhite or CometInBlack)
            return lv >= 90 && world.HasSelfStatus(BuffMonochromeTones) ? CometInBlack : HolyInWhite;

        if (rawActionId is HammerStamp or HammerBrush or PolishingHammer)
        {
            if (lv >= 86)
            {
                return world.JobComboStage switch
                {
                    1 => HammerBrush,
                    2 => PolishingHammer,
                    _ => HammerStamp,
                };
            }
            return HammerStamp;
        }

        if (rawActionId == CreatureMotif)
        {
            var next = world.GetJobInt("pct_next_creature");
            return next switch
            {
                1 => WingMotif,
                2 when lv >= 96 => ClawMotif,
                3 when lv >= 96 => MawMotif,
                _ => PomMotif,
            };
        }

        if (rawActionId == WeaponMotif)
            return HammerMotif;

        if (rawActionId == LandscapeMotif)
            return StarrySkyMotif;

        if (rawActionId == LivingMuse)
        {
            if ((canvas & CanvasPom) != 0) return PomMuse;
            if ((canvas & CanvasWing) != 0) return WingedMuse;
            if ((canvas & CanvasClaw) != 0) return ClawedMuse;
            if ((canvas & CanvasMaw) != 0) return FangedMuse;
        }

        if (rawActionId == SteelMuse)
            return StrikingMuse;

        if (rawActionId == ScenicMuse)
            return StarryMuse;

        if (rawActionId is MogOfTheAges or RetributionOfTheMadeen)
            return lv >= 96 && (creature & CreatureMadeenPortrait) != 0 ? RetributionOfTheMadeen : MogOfTheAges;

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
            FireInRed => lv >= 1,
            AeroInGreen => lv >= 5,
            Addle => lv >= 8,
            TemperaCoat => lv >= 10,
            LucidDreaming => lv >= 14,
            WaterInBlue => lv >= 15,
            Swiftcast => lv >= 18,
            Smudge => lv >= 20,
            FireIIInRed => lv >= 25,
            CreatureMotif or PomMotif or WingMotif or LivingMuse or PomMuse or WingedMuse or MogOfTheAges => lv >= 30,
            AeroIIInGreen => lv >= 35,
            Surecast => lv >= 44,
            WaterIIInBlue => lv >= 45,
            WeaponMotif or HammerMotif or SteelMuse or StrikingMuse or HammerStamp => lv >= 50,
            BlizzardInCyan or StoneInYellow or ThunderInMagenta or BlizzardIIInCyan or StoneIIInYellow or ThunderIIInMagenta or SubtractivePalette => lv >= 60,
            LandscapeMotif or StarrySkyMotif or ScenicMuse or StarryMuse => lv >= 70,
            HolyInWhite => lv >= 80,
            HammerBrush or PolishingHammer => lv >= 86,
            TemperaGrassa => lv >= 88,
            CometInBlack => lv >= 90,
            RainbowDrip => lv >= 92,
            ClawMotif or MawMotif or ClawedMuse or FangedMuse or RetributionOfTheMadeen => lv >= 96,
            StarPrism => lv >= 100,
            _ => true,
        };
    }

    public bool CanExecuteDuringDowntime(SimWorld world, uint rawActionId)
    {
        var resolved = ResolveAdjustedActionId(world, rawActionId);
        if (IsMotifSpell(resolved) || resolved is Swiftcast or LucidDreaming or TemperaCoat or TemperaGrassa or Smudge)
            return true;
        var rule = world.Rules.GetAction(resolved);
        return rule is { CanUseWithoutTarget: true };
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

        var canvas = world.GetJobInt("pct_canvas");
        var creature = world.GetJobInt("pct_creature");

        switch (actionId)
        {
            case LivingMuse:
                reason = "动物画布上没有彩绘";
                return false;

            case FireInRed:
            case AeroInGreen:
            case WaterInBlue:
            case FireIIInRed:
            case AeroIIInGreen:
            case WaterIIInBlue:
                if (world.HasSelfStatus(BuffSubtractivePalette))
                {
                    reason = "减色混合状态中无法发动 RGB 魔法";
                    return false;
                }
                break;

            case BlizzardInCyan:
            case StoneInYellow:
            case ThunderInMagenta:
            case BlizzardIIInCyan:
            case StoneIIInYellow:
            case ThunderIIInMagenta:
                if (!world.HasSelfStatus(BuffSubtractivePalette))
                {
                    reason = "缺少减色混合状态";
                    return false;
                }
                break;

            case SubtractivePalette:
                if (world.HasSelfStatus(BuffSubtractivePalette))
                {
                    reason = "已处于减色混合状态中";
                    return false;
                }
                if (!world.HasSelfStatus(BuffSubtractiveSpectrum) && world.PrimaryGauge < 50)
                {
                    reason = $"调色值不足 50 (当前 {world.PrimaryGauge})";
                    return false;
                }
                break;

            case HolyInWhite:
                if (world.SecondaryGauge < 1 || world.HasSelfStatus(BuffMonochromeTones))
                {
                    reason = "缺少白色颜料或处于色调反转状态";
                    return false;
                }
                break;

            case CometInBlack:
                if (world.SecondaryGauge < 1 || !world.HasSelfStatus(BuffMonochromeTones))
                {
                    reason = "缺少黑色颜料或色调反转状态";
                    return false;
                }
                break;

            case PomMotif:
            case WingMotif:
            case ClawMotif:
            case MawMotif:
                if ((canvas & CanvasCreatureMask) != 0)
                {
                    reason = "动物画布上已有彩绘";
                    return false;
                }
                break;

            case HammerMotif:
                if ((canvas & CanvasWeapon) != 0 || world.HasSelfStatus(BuffHammerTime))
                {
                    reason = "武器画布已有彩绘或正处于重锤连击中";
                    return false;
                }
                break;

            case StarrySkyMotif:
                if ((canvas & CanvasLandscape) != 0 || world.HasSelfStatus(BuffStarryMuse))
                {
                    reason = "风景画布已有彩绘或正处于星空构想中";
                    return false;
                }
                break;

            case PomMuse:
                if ((canvas & CanvasPom) == 0) { reason = "缺少绒球彩绘"; return false; }
                break;
            case WingedMuse:
                if ((canvas & CanvasWing) == 0) { reason = "缺少翅膀彩绘"; return false; }
                break;
            case ClawedMuse:
                if ((canvas & CanvasClaw) == 0) { reason = "缺少兽爪彩绘"; return false; }
                break;
            case FangedMuse:
                if ((canvas & CanvasMaw) == 0) { reason = "缺少尖牙彩绘"; return false; }
                break;

            case StrikingMuse:
                if ((canvas & CanvasWeapon) == 0) { reason = "缺少重锤彩绘"; return false; }
                break;

            case StarryMuse:
                if ((canvas & CanvasLandscape) == 0) { reason = "缺少星空彩绘"; return false; }
                break;

            case MogOfTheAges:
                if ((creature & CreatureMooglePortrait) == 0) { reason = "缺少莫古力标识"; return false; }
                break;

            case RetributionOfTheMadeen:
                if ((creature & CreatureMadeenPortrait) == 0) { reason = "缺少马蒂恩标识"; return false; }
                break;

            case HammerStamp:
            case HammerBrush:
            case PolishingHammer:
                if (!world.HasSelfStatus(BuffHammerTime))
                {
                    reason = "缺少重锤连击状态";
                    return false;
                }
                break;

            case StarPrism:
                if (!world.HasSelfStatus(BuffStarstruck))
                {
                    reason = "缺少天星棱光预备";
                    return false;
                }
                break;

            case TemperaGrassa:
                if (!world.HasSelfStatus(BuffTemperaCoat))
                {
                    reason = "缺少坦培拉涂层状态";
                    return false;
                }
                break;
        }

        reason = "OK";
        return true;
    }

    private static void AddPaint(SimWorld world, int delta)
    {
        var next = world.SecondaryGauge + delta;
        if (next > 5)
        {
            world.GaugeOvercapTotal += next - 5;
            world.SecondaryGauge = 5;
        }
        else
        {
            world.SecondaryGauge = System.Math.Max(0, next);
        }
    }

    public ActionResolution ResolveAndCommitSnapshot(SimWorld world, uint rawActionId)
    {
        var actionId = ResolveAdjustedActionId(world, rawActionId);
        var rule = world.Rules.GetAction(actionId)
            ?? throw new InvalidOperationException($"未知绘灵法师技能 ID: {actionId}");

        var lv = world.Stats.Level;
        var rawPotency = (double)rule.ResolvePotency(lv, comboMatched: false);

        var hasHyperHaste = IsPaletteOrPrismSpell(actionId)
            && world.HasSelfStatus(BuffHyperphantasia)
            && world.HasSelfStatus(BuffInspiration);
        var extraHaste = hasHyperHaste ? 25.0 : 0.0;

        var usedRainbowBright = actionId == RainbowDrip && world.HasSelfStatus(BuffRainbowBright);

        // 咏唱时间结算（彩绘非战斗瞬发且固定 3s/4s，不受加速与即刻影响）
        int effectiveCastMs;
        if (IsMotifSpell(actionId))
        {
            effectiveCastMs = world.InCombat ? rule.CastMs : 0;
        }
        else if (usedRainbowBright)
        {
            effectiveCastMs = 0;
        }
        else if (rule.CastMs > 0 && world.ConsumeSelfStatusStack(BuffSwiftcast))
        {
            effectiveCastMs = 0;
        }
        else
        {
            effectiveCastMs = ScaleCastMs(rule.CastMs, world, extraHaste);
        }

        // 消耗绘灵幻景（最后一层触发彩虹点滴效果提高）
        if (hasHyperHaste)
        {
            world.ConsumeSelfStatusStack(BuffHyperphantasia);
            if (!world.HasSelfStatus(BuffHyperphantasia))
            {
                world.SelfStatuses.Remove(BuffInspiration);
                if (lv >= 92)
                    world.ApplySelfStatus(BuffRainbowBright, "彩虹点滴效果提高", 30_000, initialGraceMs: 600);
            }
        }

        var canvas = world.GetJobInt("pct_canvas");
        var creature = world.GetJobInt("pct_creature");

        switch (actionId)
        {
            case FireInRed:
            case FireIIInRed:
                world.SelfStatuses.Remove(BuffAetherhuesII);
                world.ApplySelfStatus(BuffAetherhues, "以太色调", 30_000, initialGraceMs: 600);
                break;

            case AeroInGreen:
            case AeroIIInGreen:
                world.SelfStatuses.Remove(BuffAetherhues);
                world.ApplySelfStatus(BuffAetherhuesII, "以太色调II", 30_000, initialGraceMs: 600);
                break;

            case WaterInBlue:
            case WaterIIInBlue:
                world.SelfStatuses.Remove(BuffAetherhues);
                world.SelfStatuses.Remove(BuffAetherhuesII);
                if (lv >= 60)
                    world.AddPrimaryGauge(25);
                if (lv >= 80)
                    AddPaint(world, 1);
                break;

            case BlizzardInCyan:
            case BlizzardIIInCyan:
                world.ConsumeSelfStatusStack(BuffSubtractivePalette);
                world.SelfStatuses.Remove(BuffAetherhuesII);
                world.ApplySelfStatus(BuffAetherhues, "以太色调", 30_000, initialGraceMs: 600);
                break;

            case StoneInYellow:
            case StoneIIInYellow:
                world.ConsumeSelfStatusStack(BuffSubtractivePalette);
                world.SelfStatuses.Remove(BuffAetherhues);
                world.ApplySelfStatus(BuffAetherhuesII, "以太色调II", 30_000, initialGraceMs: 600);
                break;

            case ThunderInMagenta:
            case ThunderIIInMagenta:
                world.ConsumeSelfStatusStack(BuffSubtractivePalette);
                world.SelfStatuses.Remove(BuffAetherhues);
                world.SelfStatuses.Remove(BuffAetherhuesII);
                if (lv >= 80)
                    AddPaint(world, 1);
                break;

            case SubtractivePalette:
                if (!world.ConsumeSelfStatusStack(BuffSubtractiveSpectrum))
                    world.AddPrimaryGauge(-50);
                world.ApplySelfStatus(BuffSubtractivePalette, "减色混合", 300_000, stacks: 3, initialGraceMs: 600);
                if (lv >= 90)
                    world.ApplySelfStatus(BuffMonochromeTones, "色调反转", 300_000, initialGraceMs: 600);
                break;

            case HolyInWhite:
                AddPaint(world, -1);
                break;

            case CometInBlack:
                AddPaint(world, -1);
                world.SelfStatuses.Remove(BuffMonochromeTones);
                break;

            case PomMotif:
                world.SetJobInt("pct_canvas", (canvas & ~CanvasCreatureMask) | CanvasPom);
                break;
            case WingMotif:
                world.SetJobInt("pct_canvas", (canvas & ~CanvasCreatureMask) | CanvasWing);
                break;
            case ClawMotif:
                world.SetJobInt("pct_canvas", (canvas & ~CanvasCreatureMask) | CanvasClaw);
                break;
            case MawMotif:
                world.SetJobInt("pct_canvas", (canvas & ~CanvasCreatureMask) | CanvasMaw);
                break;
            case HammerMotif:
                world.SetJobInt("pct_canvas", canvas | CanvasWeapon);
                break;
            case StarrySkyMotif:
                world.SetJobInt("pct_canvas", canvas | CanvasLandscape);
                break;

            case PomMuse:
                world.SetJobInt("pct_canvas", canvas & ~CanvasCreatureMask);
                world.SetJobInt("pct_creature", creature | CreaturePom);
                world.SetJobInt("pct_next_creature", 1);
                break;

            case WingedMuse:
                world.SetJobInt("pct_canvas", canvas & ~CanvasCreatureMask);
                world.SetJobInt("pct_creature", creature | CreatureWings | CreatureMooglePortrait);
                world.SetJobInt("pct_next_creature", lv >= 96 ? 2 : 0);
                break;

            case ClawedMuse:
                world.SetJobInt("pct_canvas", canvas & ~CanvasCreatureMask);
                world.SetJobInt("pct_creature", creature | CreatureClaw);
                world.SetJobInt("pct_next_creature", 3);
                break;

            case FangedMuse:
                world.SetJobInt("pct_canvas", canvas & ~CanvasCreatureMask);
                world.SetJobInt("pct_creature", (creature & ~(CreaturePom | CreatureWings | CreatureClaw)) | CreatureMadeenPortrait);
                world.SetJobInt("pct_next_creature", 0);
                break;

            case MogOfTheAges:
                world.SetJobInt("pct_creature", lv >= 96
                    ? (creature & ~CreatureMooglePortrait)
                    : (creature & ~(CreaturePom | CreatureWings | CreatureMooglePortrait)));
                break;

            case RetributionOfTheMadeen:
                world.SetJobInt("pct_creature", creature & ~CreatureMadeenPortrait);
                break;

            case StrikingMuse:
                world.SetJobInt("pct_canvas", canvas & ~CanvasWeapon);
                world.JobComboStage = 0;
                world.ApplySelfStatus(BuffHammerTime, "重锤连击", 30_000, stacks: 3, initialGraceMs: 600);
                break;

            case HammerStamp:
                world.ConsumeSelfStatusStack(BuffHammerTime);
                world.JobComboStage = world.HasSelfStatus(BuffHammerTime) && lv >= 86 ? 1 : 0;
                break;

            case HammerBrush:
                world.ConsumeSelfStatusStack(BuffHammerTime);
                world.JobComboStage = world.HasSelfStatus(BuffHammerTime) ? 2 : 0;
                break;

            case PolishingHammer:
                world.ConsumeSelfStatusStack(BuffHammerTime);
                world.JobComboStage = 0;
                break;

            case StarryMuse:
                world.SetJobInt("pct_canvas", canvas & ~CanvasLandscape);
                world.ApplySelfStatus(BuffStarryMuse, "星空构想", 20_000, damageMultiplier: 1.05, isRaidBuff: true, initialGraceMs: 600);
                world.ApplySelfStatus(BuffSubtractiveSpectrum, "减色混合预备", 30_000, initialGraceMs: 600);
                if (lv >= 82)
                {
                    world.ApplySelfStatus(BuffHyperphantasia, "绘灵幻景", 30_000, stacks: 5, initialGraceMs: 600);
                    world.ApplySelfStatus(BuffInspiration, "绘画装置", 20_000, initialGraceMs: 600);
                }
                if (lv >= 100)
                    world.ApplySelfStatus(BuffStarstruck, "天星棱光预备", 20_000, initialGraceMs: 600);
                break;

            case StarPrism:
                world.SelfStatuses.Remove(BuffStarstruck);
                break;

            case RainbowDrip:
                if (usedRainbowBright)
                    world.SelfStatuses.Remove(BuffRainbowBright);
                if (lv >= 80)
                    AddPaint(world, 1);
                break;

            case TemperaCoat:
                world.ApplySelfStatus(BuffTemperaCoat, "坦培拉涂层", 10_000, initialGraceMs: 300);
                break;

            case TemperaGrassa:
                world.SelfStatuses.Remove(BuffTemperaCoat);
                world.ApplySelfStatus(BuffTemperaGrassa, "油性坦培拉涂层", 10_000, initialGraceMs: 300);
                break;

            case Swiftcast:
                world.ApplySelfStatus(BuffSwiftcast, "即刻咏唱", 10_000, initialGraceMs: 300);
                break;

            case LucidDreaming:
                world.ApplySelfStatus(BuffLucidDreaming, "醒梦", 21_000, initialGraceMs: 300);
                break;
        }

        if (!world.HasSelfStatus(BuffHammerTime))
            world.JobComboStage = 0;

        int recastMs;
        if (!rule.IsGcd)
        {
            recastMs = GetEffectiveOffGcdRecastMs(rule, lv);
        }
        else if (IsMotifSpell(actionId))
        {
            // 彩绘固定 4.0s 复唱，不受装备与状态影响
            recastMs = 4000;
        }
        else if (usedRainbowBright)
        {
            recastMs = world.BaseGcdMs;
        }
        else
        {
            var totalHaste = System.Math.Clamp(world.GetTotalHastePercent() + extraHaste, 0.0, 50.0);
            recastMs = FfxivDamageMath.ComputeGcdMs(rule.BaseRecastMs, world.Stats.SkillSpeed, lv, totalHaste, world.Snapshot);
        }

        var maxCharges = rule.ResolveMaxCharges(lv);

        return new ActionResolution(
            EffectiveActionId: actionId,
            Name: rule.Name,
            IsGcd: rule.IsGcd,
            IsAoe: rule.IsAoe,
            AoeFalloff: rule.AoeFalloffMultiplier,
            RawPotency: rawPotency,
            GuaranteedCrit: rule.GuaranteedCrit,
            GuaranteedDirectHit: rule.GuaranteedDirectHit,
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
        var inBurst = world.HasSelfStatus(BuffStarryMuse) || world.IsInRaidBuffWindow();

        if (isGcdWindow)
        {
            if (CanExecute(world, StarPrism, out _)) list.Add(StarPrism);
            if (world.HasSelfStatus(BuffRainbowBright) && CanExecute(world, RainbowDrip, out _))
                list.Add(RainbowDrip);
            if (CanExecute(world, CometInBlack, out _)) list.Add(CometInBlack);
            if (CanExecute(world, HammerStamp, out _)) list.Add(HammerStamp);

            if (!inBurst && !world.HasSelfStatus(BuffSubtractivePalette))
            {
                if (CanExecute(world, LandscapeMotif, out _)) list.Add(LandscapeMotif);
                if (CanExecute(world, CreatureMotif, out _)) list.Add(CreatureMotif);
                if (CanExecute(world, WeaponMotif, out _)) list.Add(WeaponMotif);
            }

            if (CanExecute(world, FireInRed, out _)) list.Add(FireInRed);

            if (CanExecute(world, HolyInWhite, out _) && world.SecondaryGauge >= 5)
                list.Add(HolyInWhite);
        }
        else if (canWeaveOffGcd)
        {
            if (CanExecute(world, StarryMuse, out _)) list.Add(StarryMuse);
            if (CanExecute(world, MogOfTheAges, out _)) list.Add(MogOfTheAges);
            if (CanExecute(world, LivingMuse, out _)) list.Add(LivingMuse);
            if (CanExecute(world, StrikingMuse, out _) && !world.HasSelfStatus(BuffHammerTime)) list.Add(StrikingMuse);
            if (CanExecute(world, SubtractivePalette, out _)) list.Add(SubtractivePalette);
        }

        return list;
    }

    public IReadOnlyList<uint> GetDowntimeCandidateActions(SimWorld world, bool isGcdWindow, bool canWeaveOffGcd)
    {
        if (!isGcdWindow)
            return Array.Empty<uint>();

        var list = new List<uint>(3);
        if (CanExecute(world, LandscapeMotif, out _)) list.Add(LandscapeMotif);
        if (CanExecute(world, CreatureMotif, out _)) list.Add(CreatureMotif);
        if (CanExecute(world, WeaponMotif, out _)) list.Add(WeaponMotif);
        return list;
    }

    public double EstimateRemainingResourceValue(SimWorld world)
    {
        double val = world.PrimaryGauge * 12.0;
        val += world.SecondaryGauge * 120.0;
        val += world.GetSelfStatusStacks(BuffSubtractivePalette) * 350.0;
        val += world.GetSelfStatusStacks(BuffHammerTime) * 650.0;
        if (world.HasSelfStatus(BuffStarstruck)) val += 1100.0;
        if (world.HasSelfStatus(BuffRainbowBright)) val += 1000.0;
        if (world.HasSelfStatus(BuffMonochromeTones)) val += 370.0;
        var canvas = world.GetJobInt("pct_canvas");
        if ((canvas & CanvasCreatureMask) != 0) val += 380.0;
        if ((canvas & CanvasWeapon) != 0) val += 380.0;
        if ((canvas & CanvasLandscape) != 0) val += 420.0;
        var creature = world.GetJobInt("pct_creature");
        if ((creature & CreatureMooglePortrait) != 0) val += 1000.0;
        if ((creature & CreatureMadeenPortrait) != 0) val += 1100.0;
        return val;
    }

    public double EstimateHorizonResourceValue(SimWorld world, EncounterLookahead lookahead)
    {
        if (lookahead.MsToFightEnd <= 0)
            return 0.0;

        var killDecay = System.Math.Clamp(lookahead.MsToFightEnd / 15_000.0, 0.0, 1.0);
        var dtEndMs = !lookahead.IsInDowntime && lookahead.MsToNextDowntime <= 18_000 && lookahead.NextDowntimeDurationMs >= 3_000
            ? world.NowMs + lookahead.MsToNextDowntime + lookahead.NextDowntimeDurationMs
            : long.MaxValue;

        double TimedFactor(uint statusId)
        {
            if (!world.SelfStatuses.TryGetValue(statusId, out var st) || st.ExpiresAtMs <= world.NowMs)
                return 0.0;
            if (dtEndMs < long.MaxValue && st.ExpiresAtMs <= dtEndMs + 1500)
                return System.Math.Clamp(lookahead.MsToNextDowntime / 10_000.0, 0.05, 1.0);
            return 1.0;
        }

        double val = world.PrimaryGauge * 12.0 * killDecay;
        val += world.SecondaryGauge * 120.0 * killDecay;
        val += world.GetSelfStatusStacks(BuffSubtractivePalette) * 350.0 * TimedFactor(BuffSubtractivePalette);
        val += world.GetSelfStatusStacks(BuffHammerTime) * 650.0 * TimedFactor(BuffHammerTime);
        if (world.HasSelfStatus(BuffStarstruck)) val += 1100.0 * TimedFactor(BuffStarstruck);
        if (world.HasSelfStatus(BuffRainbowBright)) val += 1000.0 * TimedFactor(BuffRainbowBright);
        if (world.HasSelfStatus(BuffMonochromeTones)) val += 370.0 * TimedFactor(BuffMonochromeTones);

        var canvas = world.GetJobInt("pct_canvas");
        if ((canvas & CanvasCreatureMask) != 0) val += 380.0 * killDecay;
        if ((canvas & CanvasWeapon) != 0) val += 380.0 * killDecay;
        if ((canvas & CanvasLandscape) != 0) val += 420.0 * killDecay;

        var creature = world.GetJobInt("pct_creature");
        if ((creature & CreatureMooglePortrait) != 0) val += 1000.0 * killDecay;
        if ((creature & CreatureMadeenPortrait) != 0) val += 1100.0 * killDecay;

        var remainingGcds = (double)lookahead.MsToFightEnd / System.Math.Max(1500, world.BaseGcdMs);
        val = System.Math.Min(val * killDecay, remainingGcds * 700.0);

        if (lookahead.MsToFightEnd > 30_000
            && lookahead.CurrentRaidBuffRemainMs <= 0
            && lookahead.MsToNextRaidBuff > 0
            && lookahead.MsToNextRaidBuff <= 15_000
            && lookahead.MsToNextRaidBuff < lookahead.MsToNextDowntime)
        {
            val *= 1.08;
        }

        return val;
    }
}
