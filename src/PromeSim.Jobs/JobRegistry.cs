using PromeSim.Core.Data;
using PromeSim.Core.Engine;

namespace PromeSim.Jobs;

/// <summary>
/// 职业模块与规则表注册中心：按职业缩写（及可选大版本号）解析模块与规则表，覆盖 FFXIV 7.x 全部 21 个战斗职业。
/// </summary>
public sealed class JobRegistry
{
    private readonly Dictionary<string, Func<IJobModule>> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _orderedKeys = new();

    public IReadOnlyList<string> RegisteredJobs => _orderedKeys;

    public static JobRegistry CreateDefault()
    {
        var registry = new JobRegistry();
        // Tanks (4)
        registry.Register("WAR", () => new WarJobModule());
        registry.Register("PLD", () => new PldJobModule());
        registry.Register("DRK", () => new DrkJobModule());
        registry.Register("GNB", () => new GnbJobModule());
        // Melee DPS (6)
        registry.Register("MNK", () => new MnkJobModule());
        registry.Register("DRG", () => new DrgJobModule());
        registry.Register("NIN", () => new NinJobModule());
        registry.Register("SAM", () => new SamJobModule());
        registry.Register("RPR", () => new RprJobModule());
        registry.Register("VPR", () => new VprJobModule());
        // Physical Ranged DPS (3)
        registry.Register("BRD", () => new BrdJobModule());
        registry.Register("MCH", () => new MchJobModule());
        registry.Register("DNC", () => new DncJobModule());
        // Magical Ranged DPS (4)
        registry.Register("BLM", () => new BlmJobModule());
        registry.Register("SMN", () => new SmnJobModule());
        registry.Register("RDM", () => new RdmJobModule());
        registry.Register("PCT", () => new PctJobModule());
        // Healers (4)
        registry.Register("WHM", () => new WhmJobModule());
        registry.Register("SCH", () => new SchJobModule());
        registry.Register("AST", () => new AstJobModule());
        registry.Register("SGE", () => new SgeJobModule());
        return registry;
    }

    public void Register(string jobKey, Func<IJobModule> factory)
    {
        var key = jobKey.Trim().ToUpperInvariant();
        if (!_modules.ContainsKey(key))
            _orderedKeys.Add(key);
        _modules[key] = factory;
    }

    public bool IsRegistered(string jobKey) => !string.IsNullOrWhiteSpace(jobKey) && _modules.ContainsKey(jobKey.Trim());

    public IJobModule CreateModule(string jobKey)
    {
        if (_modules.TryGetValue(jobKey.Trim(), out var factory))
            return factory();

        throw new KeyNotFoundException($"尚未注册职业模块：{jobKey}（已注册：{string.Join(", ", _orderedKeys)}）");
    }

    public static JobRulePack LoadRulePack(string jobsDataDir, string jobKey, string? patchTag = null)
    {
        if (!string.IsNullOrWhiteSpace(patchTag))
        {
            var versioned = Path.Combine(jobsDataDir, $"{jobKey.ToLowerInvariant()}.{patchTag}.json");
            if (File.Exists(versioned))
                return JobRulePack.LoadFromFile(versioned);
        }

        var defaultPath = Path.Combine(jobsDataDir, $"{jobKey.ToLowerInvariant()}.json");
        return JobRulePack.LoadFromFile(defaultPath);
    }
}
