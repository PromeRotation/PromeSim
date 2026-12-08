using PromeSim.Core.Data;

namespace PromeSim.Core.Math;

public readonly record struct LevelConstants(int Sub, int Div);

public readonly record struct DamageModifiers(
    double DamageMultiplier,
    double CritRateBonus,
    double DirectHitRateBonus,
    bool GuaranteedCrit,
    bool GuaranteedDirectHit);

/// <summary>
/// FFXIV 7.x 确定性战斗数学模型：精确建模技速 GCD 截断、暴直概率/倍率，以及 6.2+/7.x 必暴直溢流增伤转化。
/// 使用确定性期望值而非随机采样，保证循环寻优可重复且无噪声。
/// </summary>
public static class FfxivDamageMath
{
    public static LevelConstants ResolveLevelConstants(int level, GameDataSnapshot? snapshot = null)
    {
        if (snapshot != null && snapshot.ParamGrows.TryGetValue((uint)level, out var pg) && pg.BaseSpeed > 0 && pg.LevelModifier > 0)
            return new LevelConstants(pg.BaseSpeed, pg.LevelModifier);

        return level switch
        {
            >= 100 => new LevelConstants(420, 2780),
            >= 90 => new LevelConstants(400, 1900),
            >= 80 => new LevelConstants(380, 1300),
            >= 70 => new LevelConstants(364, 900),
            _ => new LevelConstants(364, 900),
        };
    }

    /// <summary>
    /// 计算技能经过技速/咏速与加速 Buff 后的实际复唱毫秒数（按 FFXIV 10ms 向下截断）。
    /// </summary>
    public static int ComputeGcdMs(int baseRecastMs, int speedStat, int level, double hastePercent = 0.0, GameDataSnapshot? snapshot = null)
    {
        var lc = ResolveLevelConstants(level, snapshot);
        var speedScalar = 1000.0 - System.Math.Floor(130.0 * System.Math.Max(0, speedStat - lc.Sub) / lc.Div);
        var gcd1 = System.Math.Floor(speedScalar * baseRecastMs / 1000.0);
        var gcd2 = System.Math.Floor(gcd1 * (100.0 - hastePercent) / 100.0);
        var truncated10ms = (int)(System.Math.Floor(gcd2 / 10.0) * 10.0);
        return System.Math.Max(1500, truncated10ms);
    }

    public static double ComputeCritChance(int critStat, int level, GameDataSnapshot? snapshot = null)
    {
        var lc = ResolveLevelConstants(level, snapshot);
        var permille = System.Math.Floor(200.0 * System.Math.Max(0, critStat - lc.Sub) / lc.Div + 50.0);
        return permille / 1000.0;
    }

    public static double ComputeCritMultiplier(int critStat, int level, GameDataSnapshot? snapshot = null)
    {
        var lc = ResolveLevelConstants(level, snapshot);
        var permille = System.Math.Floor(200.0 * System.Math.Max(0, critStat - lc.Sub) / lc.Div + 1400.0);
        return permille / 1000.0;
    }

    public static double ComputeDirectHitChance(int dhStat, int level, GameDataSnapshot? snapshot = null)
    {
        var lc = ResolveLevelConstants(level, snapshot);
        var permille = System.Math.Floor(550.0 * System.Math.Max(0, dhStat - lc.Sub) / lc.Div);
        return permille / 1000.0;
    }

    public static double ComputeDeterminationMultiplier(int detStat, int level, GameDataSnapshot? snapshot = null)
    {
        var lc = ResolveLevelConstants(level, snapshot);
        var permille = System.Math.Floor(140.0 * System.Math.Max(0, detStat - lc.Sub) / lc.Div + 1000.0);
        return permille / 1000.0;
    }

    public static double ComputeTenacityMultiplier(int tenStat, int level, GameDataSnapshot? snapshot = null)
    {
        var lc = ResolveLevelConstants(level, snapshot);
        var permille = System.Math.Floor(112.0 * System.Math.Max(0, tenStat - lc.Sub) / lc.Div + 1000.0);
        return permille / 1000.0;
    }

    /// <summary>
    /// 计算单次攻击相对于「无暴直基准 1.0 倍率」的期望总倍率（含增伤、信念/坚韧、暴击、直击、必暴直及团辅溢流转化）。
    /// </summary>
    public static double ComputeExpectedMultiplier(
        PlayerStats stats,
        DamageModifiers mods,
        GameDataSnapshot? snapshot = null)
    {
        var critMult = ComputeCritMultiplier(stats.CriticalHit, stats.Level, snapshot);
        var baseCritRate = ComputeCritChance(stats.CriticalHit, stats.Level, snapshot);
        var baseDhRate = ComputeDirectHitChance(stats.DirectHit, stats.Level, snapshot);
        var detMult = ComputeDeterminationMultiplier(stats.Determination, stats.Level, snapshot);
        var tenMult = ComputeTenacityMultiplier(stats.Tenacity, stats.Level, snapshot);

        double critExpected;
        if (mods.GuaranteedCrit)
        {
            // FFXIV 6.2+ 规则：必暴技能吃自身基础暴击倍率，且额外的暴击率团辅按 (critMult - 1) 线性转为增伤。
            var autoCritBuffBonus = 1.0 + System.Math.Max(0.0, mods.CritRateBonus) * (critMult - 1.0);
            critExpected = critMult * autoCritBuffBonus;
        }
        else
        {
            var totalCritRate = System.Math.Clamp(baseCritRate + mods.CritRateBonus, 0.0, 1.0);
            critExpected = 1.0 + totalCritRate * (critMult - 1.0);
        }

        double dhExpected;
        if (mods.GuaranteedDirectHit)
        {
            // FFXIV 6.2+ 规则：必直技能固定 1.25x，且自身面板直击率与直击率团辅均按 0.25 线性转为增伤。
            var autoDhBonus = 1.0 + System.Math.Max(0.0, baseDhRate + mods.DirectHitRateBonus) * 0.25;
            dhExpected = 1.25 * autoDhBonus;
        }
        else
        {
            var totalDhRate = System.Math.Clamp(baseDhRate + mods.DirectHitRateBonus, 0.0, 1.0);
            dhExpected = 1.0 + totalDhRate * 0.25;
        }

        return mods.DamageMultiplier * detMult * tenMult * critExpected * dhExpected;
    }

    /// <summary>
    /// 折算成「等效期望威力（Effective Potency）」，可直接跨技能、跨技速、跨团辅对齐方案对比。
    /// </summary>
    public static double ComputeEffectivePotency(
        double rawPotency,
        PlayerStats stats,
        DamageModifiers mods,
        int targetCount = 1,
        bool isAoe = false,
        double aoeFalloffMultiplier = 1.0,
        GameDataSnapshot? snapshot = null)
    {
        if (rawPotency <= 0 || targetCount <= 0)
            return 0.0;

        var hitPotency = !isAoe || targetCount == 1
            ? rawPotency
            : rawPotency + (targetCount - 1) * rawPotency * aoeFalloffMultiplier;

        return hitPotency * ComputeExpectedMultiplier(stats, mods, snapshot);
    }
}

public sealed class PlayerStats
{
    public int Level { get; init; } = 100;
    public byte JobId { get; init; } = 21;
    /// <summary>7.x Lv100 典型坦克 2.50 GCD 面板基准（可自由覆盖）。</summary>
    public int SkillSpeed { get; init; } = 420;
    public int CriticalHit { get; init; } = 2850;
    public int DirectHit { get; init; } = 1350;
    public int Determination { get; init; } = 2100;
    public int Tenacity { get; init; } = 750;
    /// <summary>网络往返与帧延迟附加的动画锁税（毫秒），默认 50ms（单锁 650ms，双插需 1300ms）。</summary>
    public int NetworkLockTaxMs { get; init; } = 50;
    /// <summary>爆发药主属性等效伤害倍率（典型 HQ 宝药约 +8% ~ +9%）。</summary>
    public double PotionDamageMultiplier { get; init; } = 1.085;
    public int PotionDurationMs { get; init; } = 30000;
    public int PotionCooldownMs { get; init; } = 270000;
    /// <summary>7.x 实机验证爆发药动画锁已缩短至 ~600ms（叠加网络税约 650ms，可在单 GCD 内双插）。</summary>
    public int PotionAnimationLockMs { get; init; } = 600;
    /// <summary>7.x FFLogs 实测爆发药 Buff 49 生效延迟中位数（623~625ms）。</summary>
    public int PotionApplicationDelayMs { get; init; } = 624;
    /// <summary>平 A 威力与武器间隔（可由 JobRulePack 覆盖）。</summary>
    public double AutoAttackPotency { get; init; } = 90.0;
    public int WeaponDelayMs { get; init; } = 3360;
    /// <summary>是否模拟平 A。</summary>
    public bool IncludeAutoAttacks { get; init; } = true;

    public PlayerStats WithSkillSpeed(int skillSpeed) => new()
    {
        Level = Level,
        JobId = JobId,
        SkillSpeed = skillSpeed,
        CriticalHit = CriticalHit,
        DirectHit = DirectHit,
        Determination = Determination,
        Tenacity = Tenacity,
        NetworkLockTaxMs = NetworkLockTaxMs,
        PotionDamageMultiplier = PotionDamageMultiplier,
        PotionDurationMs = PotionDurationMs,
        PotionCooldownMs = PotionCooldownMs,
        PotionAnimationLockMs = PotionAnimationLockMs,
        PotionApplicationDelayMs = PotionApplicationDelayMs,
        AutoAttackPotency = AutoAttackPotency,
        WeaponDelayMs = WeaponDelayMs,
        IncludeAutoAttacks = IncludeAutoAttacks,
    };

    public static PlayerStats CreateDefaultForLevel(int level, byte jobId = 21) => level switch
    {
        <= 70 => new PlayerStats { Level = 70, JobId = jobId, SkillSpeed = 364, CriticalHit = 1500, DirectHit = 800, Determination = 1100, Tenacity = 550 },
        <= 80 => new PlayerStats { Level = 80, JobId = jobId, SkillSpeed = 380, CriticalHit = 1900, DirectHit = 1000, Determination = 1450, Tenacity = 600 },
        <= 90 => new PlayerStats { Level = 90, JobId = jobId, SkillSpeed = 400, CriticalHit = 2400, DirectHit = 1200, Determination = 1800, Tenacity = 700 },
        _ => new PlayerStats { Level = System.Math.Clamp(level, 1, 100), JobId = jobId, SkillSpeed = 420, CriticalHit = 2850, DirectHit = 1350, Determination = 2100, Tenacity = 750 },
    };
}
