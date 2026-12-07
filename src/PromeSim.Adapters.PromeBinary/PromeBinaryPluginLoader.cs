using PromeSim.Core.Plugins;

namespace PromeSim.Adapters.PromeBinary;

/// <summary>
/// 扫描并加载二进制 PR 框架 ACR DLL 到 AcrPluginRegistry。
/// 默认搜索顺序：显式路径 (--pr-dll) > 环境变量 PROMESIM_PR_BINARY_DIR > &lt;repoRoot&gt;/plugins/pr-binary。
/// </summary>
public static class PromeBinaryPluginLoader
{
    public static int DiscoverAndRegister(
        AcrPluginRegistry registry,
        string repoRoot,
        IEnumerable<string>? extraPaths = null)
    {
        var paths = new List<string>();
        if (extraPaths != null)
            paths.AddRange(extraPaths.Where(p => !string.IsNullOrWhiteSpace(p)));

        var env = Environment.GetEnvironmentVariable("PROMESIM_PR_BINARY_DIR");
        if (!string.IsNullOrWhiteSpace(env))
        {
            foreach (var seg in env.Split([';', Path.PathSeparator], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                paths.Add(seg);
        }

        var defaultDir = Path.Combine(repoRoot, "plugins", "pr-binary");
        if (Directory.Exists(defaultDir))
            paths.Add(defaultDir);

        var loaded = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in paths)
        {
            var full = Path.GetFullPath(raw);
            IEnumerable<string> dlls;
            if (File.Exists(full))
                dlls = [full];
            else if (Directory.Exists(full))
                dlls = Directory.GetFiles(full, "*.dll", SearchOption.AllDirectories);
            else
                continue;

            foreach (var dll in dlls.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(dll)) continue;
                try
                {
                    var plugin = new PromeBinaryAdapterPlugin(dll);
                    if (plugin.SupportedJobs.Count == 0)
                    {
                        plugin.Dispose();
                        continue;
                    }
                    registry.RegisterExternal(plugin, plugin.SourcePath, plugin.FileLastWriteUtc, plugin);
                    loaded++;
                }
                catch (Exception ex)
                {
                    registry.AddWarning($"加载二进制 PR ACR [{Path.GetFileName(dll)}] 失败：{ex.Message}");
                }
            }
        }

        return loaded;
    }
}
