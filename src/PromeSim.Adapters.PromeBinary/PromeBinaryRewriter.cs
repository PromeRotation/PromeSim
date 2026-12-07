using System.Reflection;
using System.Runtime.Loader;
using Mono.Cecil;
using PromeSim.HostShim;

namespace PromeSim.Adapters.PromeBinary;

/// <summary>
/// 基于 Mono.Cecil 的内存程序集重绑定器：
/// 将第三方编译好的 PR 框架二进制 ACR DLL 对 PromeRotation / Dalamud / ImGui / ECommons / FFXIVClientStructs / Lumina 的
/// AssemblyReference 在内存中统一重定向至 PromeSim.HostShim，然后加载进可卸载 AssemblyLoadContext（原 DLL 零修改、零文件锁）。
/// </summary>
public sealed class RewrittenPrAssembly : IDisposable
{
    public Assembly Assembly { get; }
    public string SourcePath { get; }
    public DateTimeOffset FileLastWriteUtc { get; }
    private readonly AssemblyLoadContext _alc;
    private bool _disposed;

    internal RewrittenPrAssembly(Assembly assembly, AssemblyLoadContext alc, string sourcePath, DateTimeOffset fileLastWriteUtc)
    {
        Assembly = assembly;
        _alc = alc;
        SourcePath = sourcePath;
        FileLastWriteUtc = fileLastWriteUtc;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _alc.Unload(); } catch { }
    }
}

public static class PromeBinaryRewriter
{
    private static readonly HashSet<string> RemappedExternalAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "PromeRotation",
        "Dalamud",
        "Dalamud.Bindings.ImGui",
        "ECommons",
        "FFXIVClientStructs",
        "Lumina",
        "Lumina.Excel",
    };

    private static readonly HashSet<string> SharedHostAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "PromeSim.Core",
        "PromeSim.HostShim",
        "PromeSim.Jobs",
        "PromeSim.Data",
    };

    public static RewrittenPrAssembly LoadRewritten(string dllPath)
    {
        var fullPath = Path.GetFullPath(dllPath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"找不到外部 PR ACR DLL：{fullPath}");

        var fileWriteUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(fullPath), TimeSpan.Zero);
        var originalBytes = File.ReadAllBytes(fullPath);

        var rewrittenBytes = RewriteBytesToHostShim(originalBytes);

        var alc = new BinaryPrLoadContext(fullPath);
        using var ms = new MemoryStream(rewrittenBytes, writable: false);
        var asm = alc.LoadFromStream(ms);
        return new RewrittenPrAssembly(asm, alc, fullPath, fileWriteUtc);
    }

    public static byte[] RewriteBytesToHostShim(byte[] originalDllBytes)
    {
        var hostShimAsm = typeof(SimHostScope).Assembly;
        var hostShimName = hostShimAsm.GetName();
        var hostShimVersion = hostShimName.Version ?? new Version(1, 0, 0, 0);
        var hostShimPath = hostShimAsm.Location;

        using var resolver = new HostShimRedirectResolver(hostShimPath);
        using var inputStream = new MemoryStream(originalDllBytes, writable: false);
        using var asmDef = AssemblyDefinition.ReadAssembly(inputStream, new ReaderParameters
        {
            InMemory = true,
            AssemblyResolver = resolver,
        });
        var module = asmDef.MainModule;

        // 1. 先强制解包 CustomAttribute（此时尚未改写名称，Resolver 会把 PromeRotation/Dalamud 等全部映射到 HostShim），
        //    再改写所有 AssemblyNameReference，这样写回时 CustomAttribute 里的 Type/Enum 也会同步指向 PromeSim.HostShim。
        ForceResolveCustomAttributes(asmDef.CustomAttributes);
        ForceResolveCustomAttributes(module.CustomAttributes);
        foreach (var td in module.GetTypes())
        {
            ForceResolveCustomAttributes(td.CustomAttributes);
            foreach (var m in td.Methods) ForceResolveCustomAttributes(m.CustomAttributes);
            foreach (var f in td.Fields) ForceResolveCustomAttributes(f.CustomAttributes);
            foreach (var p in td.Properties) ForceResolveCustomAttributes(p.CustomAttributes);
        }

        AssemblyNameReference? firstShimRef = null;
        foreach (var ar in module.AssemblyReferences)
        {
            if (RemappedExternalAssemblies.Contains(ar.Name))
            {
                ar.Name = "PromeSim.HostShim";
                ar.Version = hostShimVersion;
                ar.PublicKeyToken = Array.Empty<byte>();
                ar.PublicKey = Array.Empty<byte>();
                ar.HasPublicKey = false;
                ar.Culture = string.Empty;
                firstShimRef ??= ar;
            }
        }

        if (firstShimRef != null)
        {
            foreach (var tr in module.GetTypeReferences())
            {
                if (tr.Scope is AssemblyNameReference anr && anr.Name == "PromeSim.HostShim")
                    tr.Scope = firstShimRef;
            }
            foreach (var et in module.ExportedTypes)
            {
                if (et.Scope is AssemblyNameReference anr && anr.Name == "PromeSim.HostShim")
                    et.Scope = firstShimRef;
            }

            // 合并重复的 PromeSim.HostShim 引用行
            for (var i = module.AssemblyReferences.Count - 1; i >= 0; i--)
            {
                var ar = module.AssemblyReferences[i];
                if (ar.Name == "PromeSim.HostShim" && !ReferenceEquals(ar, firstShimRef))
                    module.AssemblyReferences.RemoveAt(i);
            }
        }

        // 2. 重定向通过 Type.GetType("..., PromeRotation") 或 AssemblyName.Name == "PromeRotation" 动态反射查找宿主类型的字符串常量
        RewriteReflectionAssemblyStrings(module);

        // 3. 将二进制 ACR 内对 Environment.TickCount64 / TickCount 的实时墙钟调用重定向至与 SimWorld.NowMs 同步的 SimClock
        RewriteWallClockCalls(module, firstShimRef);

        using var outputStream = new MemoryStream();
        asmDef.Write(outputStream);
        return outputStream.ToArray();
    }

    private static void RewriteWallClockCalls(ModuleDefinition module, AssemblyNameReference? shimRef)
    {
        var simTick64 = module.ImportReference(typeof(SimClock).GetMethod(nameof(SimClock.GetTickCount64))!);
        var simTick32 = module.ImportReference(typeof(SimClock).GetMethod(nameof(SimClock.GetTickCount))!);
        if (shimRef != null)
        {
            simTick64.DeclaringType.Scope = shimRef;
            simTick32.DeclaringType.Scope = shimRef;
        }

        foreach (var td in module.GetTypes())
        {
            foreach (var method in td.Methods)
            {
                if (!method.HasBody) continue;
                var instrs = method.Body.Instructions;
                for (var i = 0; i < instrs.Count; i++)
                {
                    if (instrs[i].Operand is MethodReference mr && mr.DeclaringType.FullName == "System.Environment")
                    {
                        if (mr.Name == "get_TickCount64")
                            instrs[i].Operand = simTick64;
                        else if (mr.Name == "get_TickCount")
                            instrs[i].Operand = simTick32;
                    }
                }
            }
        }
    }

    private static void RewriteReflectionAssemblyStrings(ModuleDefinition module)
    {
        foreach (var td in module.GetTypes())
        {
            foreach (var method in td.Methods)
            {
                if (!method.HasBody) continue;
                var instrs = method.Body.Instructions;
                var usesReflectionLookup = false;
                for (var i = 0; i < instrs.Count; i++)
                {
                    var op = instrs[i].Operand?.ToString();
                    if (op != null && (op.Contains("System.Type::GetType", StringComparison.Ordinal)
                        || op.Contains("System.Reflection.AssemblyName::get_Name", StringComparison.Ordinal)))
                    {
                        usesReflectionLookup = true;
                        break;
                    }
                }

                if (!usesReflectionLookup) continue;

                for (var i = 0; i < instrs.Count; i++)
                {
                    if (instrs[i].OpCode.Code == Mono.Cecil.Cil.Code.Ldstr && instrs[i].Operand is string s)
                    {
                        if (string.Equals(s, "PromeRotation", StringComparison.Ordinal))
                            instrs[i].Operand = "PromeSim.HostShim";
                        else if (string.Equals(s, ", PromeRotation", StringComparison.Ordinal))
                            instrs[i].Operand = ", PromeSim.HostShim";
                        else if (s.EndsWith(", PromeRotation", StringComparison.Ordinal))
                            instrs[i].Operand = s[..^", PromeRotation".Length] + ", PromeSim.HostShim";
                    }
                }
            }
        }
    }

    private static void ForceResolveCustomAttributes(Mono.Collections.Generic.Collection<CustomAttribute> attrs)
    {
        if (attrs.Count == 0) return;
        foreach (var ca in attrs)
        {
            try
            {
                _ = ca.ConstructorArguments;
                _ = ca.Properties;
                _ = ca.Fields;
            }
            catch
            {
                // 保持原样
            }
        }
    }

    private sealed class HostShimRedirectResolver : DefaultAssemblyResolver
    {
        private readonly AssemblyDefinition _hostShimDef;

        public HostShimRedirectResolver(string hostShimDllPath)
        {
            _hostShimDef = AssemblyDefinition.ReadAssembly(hostShimDllPath, new ReaderParameters
            {
                InMemory = true,
                AssemblyResolver = this,
            });
            var dir = Path.GetDirectoryName(hostShimDllPath);
            if (!string.IsNullOrEmpty(dir))
                AddSearchDirectory(dir);
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrEmpty(runtimeDir))
                AddSearchDirectory(runtimeDir);
        }

        public override AssemblyDefinition Resolve(AssemblyNameReference name)
            => Resolve(name, new ReaderParameters { AssemblyResolver = this });

        public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
        {
            if (RemappedExternalAssemblies.Contains(name.Name) || name.Name.Equals("PromeSim.HostShim", StringComparison.OrdinalIgnoreCase))
                return _hostShimDef;

            return base.Resolve(name, parameters);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _hostShimDef.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class BinaryPrLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public BinaryPrLoadContext(string sourceDllPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(sourceDllPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name != null && SharedHostAssemblies.Contains(assemblyName.Name))
                return null;

            var resolved = _resolver.ResolveAssemblyToPath(assemblyName);
            if (resolved == null || !File.Exists(resolved))
                return null;

            var bytes = File.ReadAllBytes(resolved);
            using var ms = new MemoryStream(bytes, writable: false);
            return LoadFromStream(ms);
        }
    }
}
