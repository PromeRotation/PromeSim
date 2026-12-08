using System.Reflection;
using System.Runtime.Loader;
using PromeSim.Core.Engine;

namespace PromeSim.Core.Plugins;

/// <summary>
/// 运行期 ACR 插件注册表与无锁热重载加载器。
/// - 通过可卸载 AssemblyLoadContext + MemoryStream 内存加载 DLL/PDB，避免 Windows 锁住 plugins/ 目录下的文件，
///   外部私有插件项目可在 PromeSim.Web 运行期间直接重新编译并一键热重载。
/// - 共享主进程的 PromeSim.Core / PromeSim.HostShim / PromeSim.Jobs / PromeSim.Data 类型，确保接口与 AsyncLocal 宿主隔离一致。
/// - 解析驱动时优先命中外部加载插件，未安装外部插件时自动回退至内置公开示例适配器。
/// </summary>
public sealed class AcrPluginRegistry
{
    private static readonly HashSet<string> SharedHostAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "PromeSim.Core",
        "PromeSim.HostShim",
        "PromeSim.Jobs",
        "PromeSim.Data",
    };

    private static readonly HashSet<string> IgnoredDllFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "PromeSim.Core.dll",
        "PromeSim.HostShim.dll",
        "PromeSim.Jobs.dll",
        "PromeSim.Data.dll",
        "PromeSim.Adapters.Sample.dll",
    };

    private readonly object _sync = new();
    private readonly List<RegisteredAdapter> _adapters = new();
    private readonly List<AcrPluginLoadContext> _externalContexts = new();
    private readonly List<IDisposable> _externalDisposables = new();
    private readonly List<string> _warnings = new();
    private readonly HashSet<string> _loadedPaths = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Warnings
    {
        get
        {
            lock (_sync)
                return _warnings.ToList();
        }
    }

    public void RegisterBuiltIn(IAcrAdapterPlugin plugin)
    {
        lock (_sync)
            UpsertLocked(plugin, isExternal: false, assemblyPath: null, fileLastWriteUtc: null);
    }

    public void RegisterExternal(
        IAcrAdapterPlugin plugin,
        string? assemblyPath = null,
        DateTimeOffset? fileLastWriteUtc = null,
        IDisposable? disposableOwner = null)
    {
        lock (_sync)
        {
            UpsertLocked(plugin, isExternal: true, assemblyPath: assemblyPath, fileLastWriteUtc: fileLastWriteUtc);
            if (disposableOwner != null)
                _externalDisposables.Add(disposableOwner);
        }
    }

    public void AddWarning(string warning)
    {
        if (string.IsNullOrWhiteSpace(warning)) return;
        lock (_sync)
            _warnings.Add(warning);
    }

    public int LoadFromPath(string path)
    {
        lock (_sync)
            return LoadFromPathLocked(path);
    }

    /// <summary>
    /// 按标准搜索顺序自动发现外部插件：显式路径 > 环境变量 PROMESIM_PLUGINS_DIR > &lt;repoRoot&gt;/plugins。
    /// </summary>
    public int DiscoverDefaultLocations(string repoRoot, IEnumerable<string>? extraPaths = null)
    {
        lock (_sync)
            return DiscoverDefaultLocationsLocked(repoRoot, extraPaths);
    }

    /// <summary>
    /// 卸载全部已加载的外部插件上下文并从磁盘重新读取最新 DLL（内置示例插件保留不动）。
    /// </summary>
    public AcrPluginReloadResult ReloadExternalPlugins(
        string repoRoot,
        IEnumerable<string>? extraPaths = null,
        Func<AcrPluginRegistry, int>? extraExternalLoader = null)
    {
        List<AcrPluginLoadContext> oldContexts;
        List<IDisposable> oldDisposables;
        int loadedExternal;
        IReadOnlyList<AcrAdapterDescriptor> descriptors;
        IReadOnlyList<string> warnings;

        lock (_sync)
        {
            _adapters.RemoveAll(a => a.IsExternal);
            _loadedPaths.Clear();
            _warnings.Clear();

            oldContexts = new List<AcrPluginLoadContext>(_externalContexts);
            _externalContexts.Clear();
            oldDisposables = new List<IDisposable>(_externalDisposables);
            _externalDisposables.Clear();

            loadedExternal = DiscoverDefaultLocationsLocked(repoRoot, extraPaths);
        }

        if (extraExternalLoader != null)
            loadedExternal += extraExternalLoader(this);

        lock (_sync)
        {
            descriptors = BuildDescriptorsLocked();
            warnings = _warnings.ToList();
        }

        foreach (var ctx in oldContexts)
        {
            try { ctx.Unload(); } catch { }
        }
        foreach (var d in oldDisposables)
        {
            try { d.Dispose(); } catch { }
        }

        return new AcrPluginReloadResult(loadedExternal, oldContexts.Count + oldDisposables.Count, descriptors, warnings);
    }

    public IReadOnlyList<AcrAdapterDescriptor> ListAdapters()
    {
        lock (_sync)
            return BuildDescriptorsLocked();
    }

    public IAcrAdapterPlugin Resolve(string jobKey, string? preferredAdapterId = null)
    {
        lock (_sync)
        {
            if (!string.IsNullOrWhiteSpace(preferredAdapterId))
            {
                var exact = _adapters.FirstOrDefault(a =>
                    a.Plugin.AdapterId.Equals(preferredAdapterId.Trim(), StringComparison.OrdinalIgnoreCase));
                if (exact == null)
                    throw new KeyNotFoundException($"未找到指定的 ACR 插件：{preferredAdapterId}（已加载：{string.Join(", ", _adapters.Select(x => x.Plugin.AdapterId))}）");
                if (!exact.Plugin.SupportsJob(jobKey))
                    throw new NotSupportedException($"ACR 插件 [{exact.Plugin.AdapterId}] 不支持职业 {jobKey}（支持：{string.Join(", ", exact.Plugin.SupportedJobs)}）");
                return exact.Plugin;
            }

            // 优先选择外部加载的真实 ACR 插件，其次回退到内置公开示例插件
            var externalMatch = _adapters.FirstOrDefault(a => a.IsExternal && a.Plugin.SupportsJob(jobKey));
            if (externalMatch != null)
                return externalMatch.Plugin;

            var builtInMatch = _adapters.FirstOrDefault(a => !a.IsExternal && a.Plugin.SupportsJob(jobKey));
            if (builtInMatch != null)
                return builtInMatch.Plugin;

            throw new KeyNotFoundException($"没有支持职业 {jobKey} 的 ACR 适配器。请将外部 ACR 插件 DLL 放入 plugins/ 目录或通过 --plugin 指定路径。");
        }
    }

    public IRotationDriver CreateDriver(string jobKey, IJobModule jobModule, AcrDriverOptions options, string? preferredAdapterId = null)
        => Resolve(jobKey, preferredAdapterId).CreateDriver(jobKey, jobModule, options);

    private int DiscoverDefaultLocationsLocked(string repoRoot, IEnumerable<string>? extraPaths)
    {
        var loaded = 0;
        var dirs = new List<string>();

        if (extraPaths != null)
            dirs.AddRange(extraPaths.Where(p => !string.IsNullOrWhiteSpace(p)));

        var envDirs = Environment.GetEnvironmentVariable("PROMESIM_PLUGINS_DIR");
        if (!string.IsNullOrWhiteSpace(envDirs))
        {
            foreach (var seg in envDirs.Split([';', Path.PathSeparator], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                dirs.Add(seg);
        }

        var defaultDir = Path.Combine(repoRoot, "plugins");
        if (Directory.Exists(defaultDir))
            dirs.Add(defaultDir);

        foreach (var d in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
            loaded += LoadFromPathLocked(d);

        return loaded;
    }

    private int LoadFromPathLocked(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return 0;

        var fullPath = Path.GetFullPath(path);
        if (File.Exists(fullPath))
            return LoadAssemblyFileLocked(fullPath);

        if (!Directory.Exists(fullPath))
            return 0;

        var loaded = 0;
        var candidates = new List<string>();
        candidates.AddRange(Directory.GetFiles(fullPath, "*.dll", SearchOption.TopDirectoryOnly));
        foreach (var subDir in Directory.GetDirectories(fullPath))
        {
            var dirName = Path.GetFileName(subDir);
            if (dirName.Equals("ref", StringComparison.OrdinalIgnoreCase)
                || dirName.Equals("runtimes", StringComparison.OrdinalIgnoreCase)
                || dirName.Equals("pr-binary", StringComparison.OrdinalIgnoreCase))
                continue;
            candidates.AddRange(Directory.GetFiles(subDir, "*.dll", SearchOption.TopDirectoryOnly));
        }

        foreach (var dll in candidates.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileName(dll);
            if (IgnoredDllFileNames.Contains(fileName))
                continue;
            loaded += LoadAssemblyFileLocked(dll);
        }

        return loaded;
    }

    private int LoadAssemblyFileLocked(string dllPath)
    {
        if (!_loadedPaths.Add(dllPath))
            return 0;

        AcrPluginLoadContext? alc = null;
        try
        {
            var fileWriteUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(dllPath), TimeSpan.Zero);
            var peBytes = File.ReadAllBytes(dllPath);
            var pdbPath = Path.ChangeExtension(dllPath, ".pdb");
            byte[]? pdbBytes = File.Exists(pdbPath) ? File.ReadAllBytes(pdbPath) : null;

            alc = new AcrPluginLoadContext(dllPath);
            using var peStream = new MemoryStream(peBytes, writable: false);
            using var pdbStream = pdbBytes != null ? new MemoryStream(pdbBytes, writable: false) : null;
            var asm = pdbStream != null
                ? alc.LoadFromStream(peStream, pdbStream)
                : alc.LoadFromStream(peStream);

            var count = 0;
            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException rtle)
            {
                types = rtle.Types.Where(t => t != null).Cast<Type>().ToArray();
            }

            foreach (var type in types)
            {
                if (type.IsAbstract || type.IsInterface || !typeof(IAcrAdapterPlugin).IsAssignableFrom(type))
                    continue;
                if (type.GetConstructor(Type.EmptyTypes) == null)
                    continue;

                if (Activator.CreateInstance(type) is IAcrAdapterPlugin plugin)
                {
                    UpsertLocked(plugin, isExternal: true, assemblyPath: dllPath, fileLastWriteUtc: fileWriteUtc);
                    count++;
                }
            }

            if (count > 0)
            {
                _externalContexts.Add(alc);
            }
            else
            {
                alc.Unload();
            }

            return count;
        }
        catch (Exception ex)
        {
            alc?.Unload();
            _warnings.Add($"加载插件 {Path.GetFileName(dllPath)} 失败：{ex.Message}");
            return 0;
        }
    }

    private void UpsertLocked(IAcrAdapterPlugin plugin, bool isExternal, string? assemblyPath, DateTimeOffset? fileLastWriteUtc)
    {
        var idx = _adapters.FindIndex(a => a.Plugin.AdapterId.Equals(plugin.AdapterId, StringComparison.OrdinalIgnoreCase));
        var entry = new RegisteredAdapter(plugin, isExternal, assemblyPath, DateTimeOffset.UtcNow, fileLastWriteUtc);
        if (idx >= 0)
            _adapters[idx] = entry;
        else
            _adapters.Add(entry);
    }

    private IReadOnlyList<AcrAdapterDescriptor> BuildDescriptorsLocked()
        => _adapters
            .Select(a => new AcrAdapterDescriptor(
                a.Plugin.AdapterId,
                a.Plugin.DisplayName,
                a.Plugin.Version,
                a.Plugin.SupportedJobs,
                a.IsExternal,
                a.AssemblyPath,
                a.LoadedAtUtc,
                a.FileLastWriteUtc))
            .ToList();

    private sealed record RegisteredAdapter(
        IAcrAdapterPlugin Plugin,
        bool IsExternal,
        string? AssemblyPath,
        DateTimeOffset LoadedAtUtc,
        DateTimeOffset? FileLastWriteUtc);

    private sealed class AcrPluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public AcrPluginLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name != null && SharedHostAssemblies.Contains(assemblyName.Name))
                return null;

            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            if (path == null || !File.Exists(path))
                return null;

            // 同理通过 MemoryStream 加载附属依赖，彻底避免 Windows 文件锁
            var bytes = File.ReadAllBytes(path);
            using var stream = new MemoryStream(bytes, writable: false);
            return LoadFromStream(stream);
        }
    }
}
