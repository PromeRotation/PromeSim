using System.Text.Json;

namespace PromeSim.Core.Data;

public sealed class JobRulePack
{
    public byte JobId { get; set; }
    public string JobAbbreviation { get; set; } = string.Empty;
    public string GameBuildVersion { get; set; } = string.Empty;
    public string DataSource { get; set; } = string.Empty;
    public double DefaultAutoAttackPotency { get; set; } = 90;
    public int DefaultWeaponDelayMs { get; set; } = 3360;
    public int DefaultAnimationLockMs { get; set; } = 600;
    public Dictionary<uint, JobActionRule> Actions { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static JobRulePack LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<JobRulePack>(json, JsonOptions)
            ?? throw new InvalidOperationException($"职业规则表加载失败：{path}");
    }

    public JobActionRule? GetAction(uint actionId) => Actions.TryGetValue(actionId, out var rule) ? rule : null;
}

public enum BuffApplyTiming
{
    OnSnapshot = 0,
    OnApply = 1,
}

public sealed class JobActionRule
{
    public uint Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsGcd { get; set; }
    public bool IsAoe { get; set; }
    public bool IsUtility { get; set; }
    public bool CanUseWithoutTarget { get; set; }
    public double AoeFalloffMultiplier { get; set; } = 1.0;
    public int CastMs { get; set; }
    public int BaseRecastMs { get; set; } = 2500;
    public byte CooldownGroup { get; set; } = 58;
    public int MaxCharges { get; set; } = 1;
    public List<LevelChargeTier>? ChargesByLevel { get; set; }
    public uint ComboFromId { get; set; }
    public bool StartsCombo { get; set; }
    public bool BreaksCombo { get; set; }
    public int ComboWindowMs { get; set; } = 30_000;
    public float Range { get; set; } = 3f;
    public int GaugeCost { get; set; }
    public int GaugeDelta { get; set; }
    public int ComboGaugeDelta { get; set; }
    public int ComboGaugeMinLevel { get; set; }
    public bool GuaranteedCrit { get; set; }
    public bool GuaranteedDirectHit { get; set; }
    public int AnimationLockMs { get; set; } = 600;
    public int ApplicationDelayMs { get; set; }
    public List<LevelPotencyTier>? PotencyByLevel { get; set; }
    public List<LevelPotencyTier>? ComboPotencyByLevel { get; set; }
    public List<StatusGrantRule>? StatusGrants { get; set; }
    public List<StatusGrantRule>? ComboStatusGrants { get; set; }

    public int ResolvePotency(int level, bool comboMatched)
    {
        var list = comboMatched && ComboPotencyByLevel is { Count: > 0 }
            ? ComboPotencyByLevel
            : PotencyByLevel;

        if (list == null || list.Count == 0)
            return 0;

        foreach (var tier in list.OrderByDescending(t => t.MinLevel))
        {
            if (level >= tier.MinLevel)
                return tier.Potency;
        }

        return list[^1].Potency;
    }

    public int ResolveMaxCharges(int level)
    {
        if (ChargesByLevel is { Count: > 0 })
        {
            foreach (var tier in ChargesByLevel.OrderByDescending(t => t.MinLevel))
            {
                if (level >= tier.MinLevel)
                    return tier.Charges;
            }
        }

        return System.Math.Max(1, MaxCharges);
    }
}

public sealed class LevelPotencyTier
{
    public int MinLevel { get; set; }
    public int Potency { get; set; }
}

public sealed class LevelChargeTier
{
    public int MinLevel { get; set; }
    public int Charges { get; set; }
}

public sealed class StatusGrantRule
{
    public uint StatusId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int DurationMs { get; set; }
    public int MaxDurationMs { get; set; }
    public int Stacks { get; set; }
    public bool ExtendExisting { get; set; }
    public BuffApplyTiming Timing { get; set; } = BuffApplyTiming.OnSnapshot;
    /// <summary>首次新挂 Buff 时服务端额外补偿的动作前摇窗口（如暴风碎首次红斩实机约 +1610ms）。</summary>
    public int InitialGraceMs { get; set; }
    public double DamageMultiplier { get; set; } = 1.0;
    public double CritRateBonus { get; set; }
    public double DirectHitRateBonus { get; set; }
}
