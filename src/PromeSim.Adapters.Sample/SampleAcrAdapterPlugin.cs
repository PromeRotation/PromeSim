using PromeSim.Core.Engine;
using PromeSim.Core.Plugins;
using PromeSim.Jobs;

namespace PromeSim.Adapters.Sample;

/// <summary>
/// 公开仓库内置的基础参考 ACR 插件（支持 WAR / PLD / DRK）。
/// 作用：
/// 1) 保证未安装任何私有外部 ACR 插件时，CLI / Web / MCP / 公开测试开箱即用；
/// 2) 作为第三方开发者编写独立外部 ACR 插件（实现 IAcrAdapterPlugin 并放入 plugins/）的标准范本。
/// </summary>
public sealed class SampleAcrAdapterPlugin : IAcrAdapterPlugin
{
    public string AdapterId => "sample";
    public string DisplayName => "Built-in Sample ACR";
    public string Version => "1.1.0";
    public IReadOnlyList<string> SupportedJobs { get; } =
    [
        "WAR", "PLD", "DRK", "GNB",
        "MNK", "DRG", "NIN", "SAM", "RPR", "VPR",
        "BRD", "MCH", "DNC",
        "BLM", "SMN", "RDM", "PCT",
        "WHM", "SCH", "AST", "SGE",
    ];

    public string GetDefaultOpener(string jobKey) => "default";

    public IRotationDriver CreateDriver(string jobKey, IJobModule jobModule, AcrDriverOptions options)
    {
        var key = jobKey.Trim().ToUpperInvariant();
        return key switch
        {
            "WAR" => new SampleWarRotationDriver(jobModule, options),
            "PLD" => new SamplePldRotationDriver(jobModule, options),
            "DRK" => new SampleDrkRotationDriver(jobModule, options),
            _ => new SampleCandidateRotationDriver(key, jobModule, options),
        };
    }

    public IReadOnlyList<AcrSweepPreset> BuildSweepPresets(string jobKey, bool enablePotion)
    {
        var key = jobKey.Trim().ToUpperInvariant();
        return key switch
        {
            "PLD" =>
            [
                new("默认 | 调停留1层", "default", new AcrDriverOptions { Opener = "default", EnablePotion = enablePotion, ReservedGapCloserCharges = 1 }, SecondaryReservedCharges: 1),
                new("默认 | 调停不留层", "default", new AcrDriverOptions { Opener = "default", EnablePotion = enablePotion, ReservedGapCloserCharges = 0 }, SecondaryReservedCharges: 0),
            ],
            "DRK" =>
            [
                new("默认 | 留蓝3000", "default", new AcrDriverOptions { Opener = "default", EnablePotion = enablePotion, Extra = new Dictionary<string, string> { ["highEndMpReserve"] = "3000" } }),
                new("默认 | 留蓝6000", "default", new AcrDriverOptions { Opener = "default", EnablePotion = enablePotion, Extra = new Dictionary<string, string> { ["highEndMpReserve"] = "6000" } }),
            ],
            _ =>
            [
                new("默认 | 留1猛攻", "default", new AcrDriverOptions { Opener = "default", EnablePotion = enablePotion, ReserveGapCloser = true, ReservedGapCloserCharges = 1 }, ReserveGapCloser: true, ReservedGapCloserCharges: 1),
                new("默认 | 不留猛攻", "default", new AcrDriverOptions { Opener = "default", EnablePotion = enablePotion, ReserveGapCloser = false, ReservedGapCloserCharges = 0 }, ReserveGapCloser: false, ReservedGapCloserCharges: 0),
            ],
        };
    }

    public IReadOnlyDictionary<string, string>? GetDiagnosticSourceHints(string jobKey)
    {
        return jobKey.Trim().ToUpperInvariant() switch
        {
            "WAR" => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["UNCOMBOED_GCD"] = "SampleAcrAdapterPlugin.cs (SampleWarRotationDriver)",
                ["INNER_RELEASE_INCOMPLETE"] = "SampleAcrAdapterPlugin.cs (SampleWarRotationDriver)",
                ["SURGING_TEMPEST_DROPPED"] = "SampleAcrAdapterPlugin.cs (SampleWarRotationDriver)",
                ["RAID_BUFF_NEAR_MISS"] = "SampleAcrAdapterPlugin.cs (SampleWarRotationDriver)",
                ["GCD_CLIP"] = "SampleAcrAdapterPlugin.cs (SampleWarRotationDriver)",
                ["GAUGE_OVERCAP"] = "SampleAcrAdapterPlugin.cs (SampleWarRotationDriver)",
            },
            "PLD" => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["UNCOMBOED_GCD"] = "SampleAcrAdapterPlugin.cs (SamplePldRotationDriver)",
                ["PLD_BLADE_COMBO_INCOMPLETE"] = "SampleAcrAdapterPlugin.cs (SamplePldRotationDriver)",
                ["RAID_BUFF_NEAR_MISS"] = "SampleAcrAdapterPlugin.cs (SamplePldRotationDriver)",
                ["GCD_CLIP"] = "SampleAcrAdapterPlugin.cs (SamplePldRotationDriver)",
            },
            "DRK" => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["UNCOMBOED_GCD"] = "SampleAcrAdapterPlugin.cs (SampleDrkRotationDriver)",
                ["DARKSIDE_DROPPED"] = "SampleAcrAdapterPlugin.cs (SampleDrkRotationDriver)",
                ["DRK_DELIRIUM_INCOMPLETE"] = "SampleAcrAdapterPlugin.cs (SampleDrkRotationDriver)",
                ["RAID_BUFF_NEAR_MISS"] = "SampleAcrAdapterPlugin.cs (SampleDrkRotationDriver)",
                ["GCD_CLIP"] = "SampleAcrAdapterPlugin.cs (SampleDrkRotationDriver)",
            },
            _ => null,
        };
    }
}

internal sealed class SampleWarRotationDriver(IJobModule jobModule, AcrDriverOptions options) : IRotationDriver
{
    public string Name => string.IsNullOrWhiteSpace(options.Label) ? "Sample-WAR" : options.Label!;

    public void Initialize(SimWorld world) { }

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        var isAoe = world.CurrentTargetCount >= 3;

        if (isGcdReady)
        {
            if (jobModule.CanExecute(world, WarJobModule.PrimalRuination, out _))
                return new(WarJobModule.PrimalRuination, false, true);

            if (world.HasSelfStatus(WarJobModule.BuffNascentChaos))
            {
                var chaos = isAoe ? WarJobModule.ChaoticCyclone : WarJobModule.InnerChaos;
                if (jobModule.CanExecute(world, chaos, out _))
                    return new(chaos, false, true);
            }

            if (world.HasSelfStatus(WarJobModule.BuffInnerRelease))
            {
                var spender = isAoe ? WarJobModule.Decimate : WarJobModule.FellCleave;
                if (jobModule.CanExecute(world, spender, out _))
                    return new(spender, false, true);
            }

            if (jobModule.CanExecute(world, WarJobModule.PrimalRend, out _))
                return new(WarJobModule.PrimalRend, false, true);

            if (world.PrimaryGauge >= 90 || (world.PrimaryGauge >= 50 && world.IsInRaidBuffWindow()))
            {
                var spender = isAoe ? WarJobModule.Decimate : WarJobModule.FellCleave;
                if (jobModule.CanExecute(world, spender, out _))
                    return new(spender, false, true);
            }

            if (isAoe)
            {
                if (world.LastComboActionId == WarJobModule.Overpower && jobModule.CanExecute(world, WarJobModule.MythrilTempest, out _))
                    return new(WarJobModule.MythrilTempest, false, true);
                return new(WarJobModule.Overpower, false, true);
            }

            if (world.LastComboActionId == WarJobModule.Maim)
            {
                var refreshMs = (long)(options.BuffRefreshLeftSec * 1000);
                var needEye = world.GetSelfStatusRemainMs(WarJobModule.BuffSurgingTempest) <= refreshMs;
                var finisher = needEye ? WarJobModule.StormsEye : WarJobModule.StormsPath;
                if (jobModule.CanExecute(world, finisher, out _))
                    return new(finisher, false, true);
            }

            if (world.LastComboActionId == WarJobModule.HeavySwing && jobModule.CanExecute(world, WarJobModule.Maim, out _))
                return new(WarJobModule.Maim, false, true);

            return new(WarJobModule.HeavySwing, false, true);
        }

        if (canWeaveOffGcd)
        {
            if (options.EnablePotion && world.NowMs >= world.PotionReadyAtMs && world.HasSelfStatus(WarJobModule.BuffSurgingTempest))
                return new(SimWorld.DefaultPotionItemId, IsItem: true, IsGcd: false);

            if (jobModule.CanExecute(world, WarJobModule.PrimalWrath, out _))
                return new(WarJobModule.PrimalWrath, false, false);

            if (world.HasSelfStatus(WarJobModule.BuffSurgingTempest) && jobModule.CanExecute(world, WarJobModule.InnerRelease, out _))
                return new(WarJobModule.InnerRelease, false, false);

            var uph = isAoe ? WarJobModule.Orogeny : WarJobModule.Upheaval;
            if (world.HasSelfStatus(WarJobModule.BuffSurgingTempest) && jobModule.CanExecute(world, uph, out _))
                return new(uph, false, false);

            if (world.PrimaryGauge <= 50 && !world.HasSelfStatus(WarJobModule.BuffNascentChaos)
                && jobModule.CanExecute(world, WarJobModule.Infuriate, out _))
                return new(WarJobModule.Infuriate, false, false);

            var maxOnslaught = jobModule.ResolveEffectiveMaxCharges(world, WarJobModule.Onslaught);
            var minKeep = options.ReserveGapCloser ? System.Math.Clamp(options.ReservedGapCloserCharges, 0, maxOnslaught) : 0;
            var onslaughtCharges = world.GetCooldownGroup(8, 30_000, maxOnslaught).GetAvailableWholeCharges(world.NowMs);
            if (onslaughtCharges > minKeep && world.HasSelfStatus(WarJobModule.BuffSurgingTempest)
                && jobModule.CanExecute(world, WarJobModule.Onslaught, out _))
                return new(WarJobModule.Onslaught, false, false);
        }

        return null;
    }
}

internal sealed class SamplePldRotationDriver(IJobModule jobModule, AcrDriverOptions options) : IRotationDriver
{
    public string Name => string.IsNullOrWhiteSpace(options.Label) ? "Sample-PLD" : options.Label!;

    public void Initialize(SimWorld world) { }

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        var isAoe = world.CurrentTargetCount >= 3;

        if (isGcdReady)
        {
            if (jobModule.CanExecute(world, PldJobModule.BladeOfValor, out _))
                return new(PldJobModule.BladeOfValor, false, true);
            if (jobModule.CanExecute(world, PldJobModule.BladeOfTruth, out _))
                return new(PldJobModule.BladeOfTruth, false, true);
            if (jobModule.CanExecute(world, PldJobModule.BladeOfFaith, out _))
                return new(PldJobModule.BladeOfFaith, false, true);
            if (jobModule.CanExecute(world, PldJobModule.Confiteor, out _))
                return new(PldJobModule.Confiteor, false, true);
            if (jobModule.CanExecute(world, PldJobModule.GoringBlade, out _))
                return new(PldJobModule.GoringBlade, false, true);

            if (world.HasSelfStatus(PldJobModule.BuffDivineMight))
            {
                var magic = isAoe ? PldJobModule.HolyCircle : PldJobModule.HolySpirit;
                if (jobModule.CanExecute(world, magic, out _))
                    return new(magic, false, true);
            }

            if (!isAoe)
            {
                if (jobModule.CanExecute(world, PldJobModule.Sepulchre, out _))
                    return new(PldJobModule.Sepulchre, false, true);
                if (jobModule.CanExecute(world, PldJobModule.Supplication, out _))
                    return new(PldJobModule.Supplication, false, true);
                if (jobModule.CanExecute(world, PldJobModule.Atonement, out _))
                    return new(PldJobModule.Atonement, false, true);
            }

            if (isAoe)
            {
                if (world.LastComboActionId == PldJobModule.TotalEclipse && jobModule.CanExecute(world, PldJobModule.Prominence, out _))
                    return new(PldJobModule.Prominence, false, true);
                return new(PldJobModule.TotalEclipse, false, true);
            }

            if (world.LastComboActionId == PldJobModule.RiotBlade && jobModule.CanExecute(world, PldJobModule.RoyalAuthority, out _))
                return new(PldJobModule.RoyalAuthority, false, true);
            if (world.LastComboActionId == PldJobModule.FastBlade && jobModule.CanExecute(world, PldJobModule.RiotBlade, out _))
                return new(PldJobModule.RiotBlade, false, true);
            return new(PldJobModule.FastBlade, false, true);
        }

        if (canWeaveOffGcd)
        {
            if (options.EnablePotion && world.NowMs >= world.PotionReadyAtMs && world.NowMs >= 2000)
                return new(SimWorld.DefaultPotionItemId, IsItem: true, IsGcd: false);
            if (jobModule.CanExecute(world, PldJobModule.FightOrFlight, out _))
                return new(PldJobModule.FightOrFlight, false, false);
            if (jobModule.CanExecute(world, PldJobModule.Imperator, out _))
                return new(PldJobModule.Imperator, false, false);
            if (jobModule.CanExecute(world, PldJobModule.BladeOfHonor, out _))
                return new(PldJobModule.BladeOfHonor, false, false);
            if (jobModule.CanExecute(world, PldJobModule.CircleOfScorn, out _))
                return new(PldJobModule.CircleOfScorn, false, false);
            if (jobModule.CanExecute(world, PldJobModule.Expiacion, out _))
                return new(PldJobModule.Expiacion, false, false);

            var keep = System.Math.Clamp(options.ReservedGapCloserCharges, 0, 2);
            var charges = world.GetCooldownGroup(10, 30_000, 2).GetAvailableWholeCharges(world.NowMs);
            if (charges > keep && jobModule.CanExecute(world, PldJobModule.Intervene, out _))
                return new(PldJobModule.Intervene, false, false);
        }

        return null;
    }
}

internal sealed class SampleDrkRotationDriver(IJobModule jobModule, AcrDriverOptions options) : IRotationDriver
{
    public string Name => string.IsNullOrWhiteSpace(options.Label) ? "Sample-DRK" : options.Label!;

    public void Initialize(SimWorld world) { }

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        var isAoe = world.CurrentTargetCount >= 3;

        if (isGcdReady)
        {
            if (world.HasSelfStatus(DrkJobModule.BuffScarletDelirium))
            {
                var del = isAoe ? DrkJobModule.Impalement : DrkJobModule.ScarletDelirium;
                if (jobModule.CanExecute(world, del, out _))
                    return new(del, false, true);
            }

            if (jobModule.CanExecute(world, DrkJobModule.Disesteem, out _))
                return new(DrkJobModule.Disesteem, false, true);

            if (world.PrimaryGauge >= 80 || (world.PrimaryGauge >= 50 && world.IsInRaidBuffWindow()))
            {
                var spender = isAoe ? DrkJobModule.Quietus : DrkJobModule.Bloodspiller;
                if (jobModule.CanExecute(world, spender, out _))
                    return new(spender, false, true);
            }

            if (isAoe)
            {
                if (world.LastComboActionId == DrkJobModule.Unleash && jobModule.CanExecute(world, DrkJobModule.StalwartSoul, out _))
                    return new(DrkJobModule.StalwartSoul, false, true);
                return new(DrkJobModule.Unleash, false, true);
            }

            if (world.LastComboActionId == DrkJobModule.SyphonStrike && jobModule.CanExecute(world, DrkJobModule.Souleater, out _))
                return new(DrkJobModule.Souleater, false, true);
            if (world.LastComboActionId == DrkJobModule.HardSlash && jobModule.CanExecute(world, DrkJobModule.SyphonStrike, out _))
                return new(DrkJobModule.SyphonStrike, false, true);
            return new(DrkJobModule.HardSlash, false, true);
        }

        if (canWeaveOffGcd)
        {
            if (options.EnablePotion && world.NowMs >= world.PotionReadyAtMs && world.NowMs >= 2000)
                return new(SimWorld.DefaultPotionItemId, IsItem: true, IsGcd: false);

            var mpReserve = options.GetExtraInt("highEndMpReserve", 3000);
            var darksideRemainMs = System.Math.Max(0, world.DarksideExpiresAtMs - world.NowMs);
            var edge = isAoe ? DrkJobModule.FloodOfShadow : DrkJobModule.EdgeOfShadow;
            if ((darksideRemainMs < 15_000 || world.Mp >= mpReserve + 3000 || world.IsInRaidBuffWindow())
                && jobModule.CanExecute(world, edge, out _))
                return new(edge, false, false);

            if (jobModule.CanExecute(world, DrkJobModule.LivingShadow, out _))
                return new(DrkJobModule.LivingShadow, false, false);
            if (jobModule.CanExecute(world, DrkJobModule.Delirium, out _))
                return new(DrkJobModule.Delirium, false, false);
            if (jobModule.CanExecute(world, DrkJobModule.SaltedEarth, out _))
                return new(DrkJobModule.SaltedEarth, false, false);
            if (jobModule.CanExecute(world, DrkJobModule.SaltAndDarkness, out _))
                return new(DrkJobModule.SaltAndDarkness, false, false);
            if (jobModule.CanExecute(world, DrkJobModule.CarveAndSpit, out _))
                return new(DrkJobModule.CarveAndSpit, false, false);
            if (jobModule.CanExecute(world, DrkJobModule.Shadowbringer, out _))
                return new(DrkJobModule.Shadowbringer, false, false);
        }

        return null;
    }
}

/// <summary>
/// 通用候选优先级参考驱动：基于各职业 IJobModule.GetCandidateActions 自动驱动全 21 职业，保证无外部插件时开箱即用。
/// </summary>
internal sealed class SampleCandidateRotationDriver(string jobKey, IJobModule jobModule, AcrDriverOptions options) : IRotationDriver
{
    public string Name => string.IsNullOrWhiteSpace(options.Label) ? $"Sample-{jobKey}" : options.Label!;

    public void Initialize(SimWorld world) { }

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        if (canWeaveOffGcd && options.EnablePotion && world.NowMs >= world.PotionReadyAtMs && world.NowMs >= 2000)
            return new(SimWorld.DefaultPotionItemId, IsItem: true, IsGcd: false);

        var candidates = jobModule.GetCandidateActions(world, isGcdReady, canWeaveOffGcd);
        foreach (var id in candidates)
        {
            if (jobModule.CanExecute(world, id, out _))
                return new(id, IsItem: false, IsGcd: isGcdReady);
        }

        return null;
    }
}
