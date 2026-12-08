using PromeSim.Core.Engine;

namespace PromeSim.Core.Plugins;

/// <summary>
/// 传递给外部 ACR 插件的通用配置参数，解耦宿主与具体 ACR 内部配置类。
/// 职业或 ACR 专属开关可通过 Extra 键值对扩展传递。
/// </summary>
public sealed class AcrDriverOptions
{
    public string? Label { get; init; }
    public string Opener { get; init; } = "default";
    public bool EnablePotion { get; init; } = true;
    public bool PrePullPotion { get; init; } = false;
    public bool PrePullGapCloser { get; init; } = false;
    public int PotionLeadTimeMs { get; init; } = 2500;
    public bool ReserveGapCloser { get; init; } = true;
    public int ReservedGapCloserCharges { get; init; } = 1;
    public float BurstGcdWindow { get; init; } = 1.25f;
    public float BuffRefreshLeftSec { get; init; } = 15.0f;
    public bool DumpBurstQt { get; init; } = false;
    public bool SaveResourcesQt { get; init; } = false;
    public IReadOnlyDictionary<string, string>? Extra { get; init; }

    public string GetExtraString(string key, string fallback = "")
        => Extra != null && Extra.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val : fallback;

    public bool GetExtraBool(string key, bool fallback = false)
        => Extra != null && Extra.TryGetValue(key, out var val) && bool.TryParse(val, out var parsed) ? parsed : fallback;

    public int GetExtraInt(string key, int fallback = 0)
        => Extra != null && Extra.TryGetValue(key, out var val) && int.TryParse(val, out var parsed) ? parsed : fallback;

    public float GetExtraFloat(string key, float fallback = 0f)
        => Extra != null && Extra.TryGetValue(key, out var val) && float.TryParse(val, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;
}

/// <summary>外部 ACR 源码仓库的 Git 快照信息（可选，供实验账本追溯）。</summary>
public sealed record AcrSourceRepoInfo(string Commit, IReadOnlyList<string> ModifiedFiles);

/// <summary>供参数矩阵扫描使用的单条策略预设。</summary>
public sealed record AcrSweepPreset(
    string LabelSuffix,
    string OpenerKey,
    AcrDriverOptions Options,
    bool ReserveGapCloser = false,
    int ReservedGapCloserCharges = 0,
    int SecondaryReservedCharges = 0,
    float SecondaryDelaySec = 0f);

/// <summary>已注册 ACR 适配器的只读元数据。</summary>
public sealed record AcrAdapterDescriptor(
    string AdapterId,
    string DisplayName,
    string Version,
    IReadOnlyList<string> SupportedJobs,
    bool IsExternal,
    string? AssemblyPath,
    DateTimeOffset? LoadedAtUtc = null,
    DateTimeOffset? FileLastWriteUtc = null);

/// <summary>热重载外部插件的结果摘要。</summary>
public sealed record AcrPluginReloadResult(
    int LoadedExternalCount,
    int UnloadedContexts,
    IReadOnlyList<AcrAdapterDescriptor> Adapters,
    IReadOnlyList<string> Warnings);

/// <summary>
/// 外部 ACR 插件统一契约：第三方或私有 ACR 适配器实现此接口并编译为 DLL，
/// 放入 PromeSim/plugins/ 目录或通过 PROMESIM_PLUGINS_DIR / --plugin 加载即可无缝接入 CLI、Web 与 MCP。
/// </summary>
public interface IAcrAdapterPlugin
{
    string AdapterId { get; }
    string DisplayName { get; }
    string Version => "1.0.0";
    IReadOnlyList<string> SupportedJobs { get; }

    bool SupportsJob(string jobKey)
        => SupportedJobs.Any(j => j.Equals(jobKey, StringComparison.OrdinalIgnoreCase));

    string GetDefaultOpener(string jobKey) => "default";

    IRotationDriver CreateDriver(string jobKey, IJobModule jobModule, AcrDriverOptions options);

    IReadOnlyList<AcrSweepPreset> BuildSweepPresets(string jobKey, bool enablePotion)
        => Array.Empty<AcrSweepPreset>();

    AcrSourceRepoInfo InspectSourceRepo()
        => new("unknown", Array.Empty<string>());

    IReadOnlyDictionary<string, string>? GetDiagnosticSourceHints(string jobKey)
        => null;
}
