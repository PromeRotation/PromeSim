using System.Reflection;
using PromeRotation.Data;
using PromeRotation.Hosting;
using PromeRotation.Rotation;
using PromeSim.Core.Engine;
using PromeSim.Core.Plugins;
using PromeSim.HostShim;

namespace PromeSim.Adapters.PromeBinary;

/// <summary>
/// 通用二进制 PR-ACR 适配器插件：
/// 无需任何源码，直接加载经 Mono.Cecil 重绑定后的第三方 PromeRotation 二进制 DLL，
/// 自动发现全部 [RotationMetadataAttribute] + IRotation 职业入口并桥接为标准 IAcrAdapterPlugin。
/// </summary>
public sealed class PromeBinaryAdapterPlugin : IAcrAdapterPlugin, IDisposable
{
    private static readonly Dictionary<uint, string> JobIdToAbbr = new()
    {
        [19] = "PLD", [20] = "MNK", [21] = "WAR", [22] = "DRG", [23] = "BRD",
        [24] = "WHM", [25] = "BLM", [27] = "SMN", [28] = "SCH", [30] = "NIN",
        [31] = "MCH", [32] = "DRK", [33] = "AST", [34] = "SAM", [35] = "RDM",
        [37] = "GNB", [38] = "DNC", [39] = "RPR", [40] = "SGE", [41] = "VPR",
        [42] = "PCT",
    };

    private readonly RewrittenPrAssembly _loaded;
    private readonly Dictionary<string, DiscoveredRotation> _rotationsByJob = new(StringComparer.OrdinalIgnoreCase);

    public string AdapterId { get; }
    public string DisplayName { get; }
    public string Version { get; }
    public string SourcePath => _loaded.SourcePath;
    public DateTimeOffset FileLastWriteUtc => _loaded.FileLastWriteUtc;
    public IReadOnlyList<string> SupportedJobs { get; }

    public PromeBinaryAdapterPlugin(string dllPath, string? customAdapterId = null)
    {
        _loaded = PromeBinaryRewriter.LoadRewritten(dllPath);
        var asmName = _loaded.Assembly.GetName();
        var baseName = Path.GetFileNameWithoutExtension(dllPath);
        var cleanId = new string(baseName.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        AdapterId = string.IsNullOrWhiteSpace(customAdapterId) ? $"prbin-{cleanId}" : customAdapterId.Trim();
        DisplayName = $"{baseName} (PR-Binary)";
        Version = asmName.Version?.ToString(3) ?? "1.0.0";

        DiscoverRotations();
        SupportedJobs = _rotationsByJob.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string GetDefaultOpener(string jobKey)
    {
        if (_rotationsByJob.TryGetValue(jobKey.Trim(), out var info) && info.OpenerNames.Count > 0)
        {
            var preferred = info.OpenerNames.FirstOrDefault(n =>
                n.Contains("100", StringComparison.OrdinalIgnoreCase)
                || n.Contains("木桩", StringComparison.OrdinalIgnoreCase)
                || n.Contains("DMU", StringComparison.OrdinalIgnoreCase)
                || n.Contains("伊甸", StringComparison.OrdinalIgnoreCase)
                || n.Contains("FRU", StringComparison.OrdinalIgnoreCase)
                || n.Contains("通用", StringComparison.OrdinalIgnoreCase)
                || n.Contains("标准", StringComparison.OrdinalIgnoreCase));
            return preferred ?? info.OpenerNames[0];
        }
        return "default";
    }

    public IRotationDriver CreateDriver(string jobKey, IJobModule jobModule, AcrDriverOptions options)
    {
        var key = jobKey.Trim().ToUpperInvariant();
        if (!_rotationsByJob.TryGetValue(key, out var rotInfo))
            throw new NotSupportedException($"二进制 PR 插件 [{AdapterId}] 未包含职业 {key}（已发现：{string.Join(", ", SupportedJobs)}）");

        return new PromeBinaryRotationDriver(rotInfo, jobModule, options, DisplayName);
    }

    public IReadOnlyList<AcrSweepPreset> BuildSweepPresets(string jobKey, bool enablePotion)
    {
        var key = jobKey.Trim().ToUpperInvariant();
        if (!_rotationsByJob.TryGetValue(key, out var rotInfo))
            return Array.Empty<AcrSweepPreset>();

        var presets = new List<AcrSweepPreset>();
        foreach (var openerName in rotInfo.OpenerNames.Take(4))
        {
            presets.Add(new AcrSweepPreset(
                $"起手:{openerName}",
                openerName,
                new AcrDriverOptions { Opener = openerName, EnablePotion = enablePotion }));
        }
        presets.Add(new AcrSweepPreset(
            "无起手(None)",
            "none",
            new AcrDriverOptions { Opener = "none", EnablePotion = enablePotion }));
        return presets;
    }

    public void Dispose() => _loaded.Dispose();

    private void DiscoverRotations()
    {
        Type[] types;
        try
        {
            types = _loaded.Assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException rtle)
        {
            types = rtle.Types.Where(t => t != null).Cast<Type>().ToArray();
        }

        foreach (var type in types)
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IRotation).IsAssignableFrom(type))
                continue;
            if (type.GetConstructor(Type.EmptyTypes) == null)
                continue;

            var meta = type.GetCustomAttribute<RotationMetadataAttribute>();
            var jobAbbr = ResolveJobAbbreviation(type, meta);
            if (string.IsNullOrWhiteSpace(jobAbbr))
                continue;

            var openerNames = new List<string>();
            var openersProp = type.GetProperty("Openers", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
            if (openersProp?.GetValue(null) is IReadOnlyDictionary<string, Type> openerDict)
            {
                openerNames.AddRange(openerDict.Keys);
            }

            // 若同职业存在多个实现，优先选择 HighEnd / All 范围
            if (_rotationsByJob.TryGetValue(jobAbbr, out var existing))
            {
                var newPriority = meta?.ContentScope is AcrContentScope.HighEnd or AcrContentScope.All ? 2 : 1;
                var oldPriority = existing.ContentScope is AcrContentScope.HighEnd or AcrContentScope.All ? 2 : 1;
                if (newPriority <= oldPriority)
                    continue;
            }

            _rotationsByJob[jobAbbr] = new DiscoveredRotation(
                jobAbbr,
                type,
                meta?.RotationName ?? type.Name,
                meta?.Author ?? "Unknown",
                meta?.ContentScope ?? AcrContentScope.Unspecified,
                openerNames);
        }
    }

    private static string? ResolveJobAbbreviation(Type type, RotationMetadataAttribute? meta)
    {
        if (meta != null && JobIdToAbbr.TryGetValue(meta.JobId, out var fromId))
            return fromId;

        var full = type.FullName ?? type.Name;
        if (full.Contains("Warrior", StringComparison.OrdinalIgnoreCase) || full.Contains(".WAR.", StringComparison.OrdinalIgnoreCase)) return "WAR";
        if (full.Contains("Paladin", StringComparison.OrdinalIgnoreCase) || full.Contains(".PLD.", StringComparison.OrdinalIgnoreCase)) return "PLD";
        if (full.Contains("DarkKnight", StringComparison.OrdinalIgnoreCase) || full.Contains("DrakKnight", StringComparison.OrdinalIgnoreCase) || full.Contains(".DRK.", StringComparison.OrdinalIgnoreCase)) return "DRK";
        if (full.Contains("Gunbreaker", StringComparison.OrdinalIgnoreCase) || full.Contains(".GNB.", StringComparison.OrdinalIgnoreCase)) return "GNB";
        return null;
    }

    internal sealed record DiscoveredRotation(
        string JobAbbreviation,
        Type RotationType,
        string RotationName,
        string Author,
        AcrContentScope ContentScope,
        IReadOnlyList<string> OpenerNames);
}

internal sealed class PromeBinaryRotationDriver : IRotationDriver
{
    private readonly PromeBinaryAdapterPlugin.DiscoveredRotation _rotInfo;
    private readonly IJobModule _jobModule;
    private readonly AcrDriverOptions _options;
    private readonly string _displayPrefix;

    private SimHostContext? _context;
    private IRotation? _rotation;
    private IRotationEventHandler? _eventHandler;
    private IOpener? _opener;
    private List<PAction> _openerQueue = new();
    private int _openerCursor;
    private int _dispatchedTimelineCount;

    public string Name => string.IsNullOrWhiteSpace(_options.Label)
        ? $"{_displayPrefix}-{_rotInfo.JobAbbreviation} ({_rotInfo.RotationName})"
        : _options.Label!;

    public PromeBinaryRotationDriver(
        PromeBinaryAdapterPlugin.DiscoveredRotation rotInfo,
        IJobModule jobModule,
        AcrDriverOptions options,
        string displayPrefix)
    {
        _rotInfo = rotInfo;
        _jobModule = jobModule;
        _options = options;
        _displayPrefix = displayPrefix;
    }

    public void Initialize(SimWorld world)
    {
        _context = new SimHostContext(world, _jobModule);
        _dispatchedTimelineCount = 0;

        using var scope = SimHostScope.Enter(_context);

        // 1. 写入该职业静态 QtList 默认值
        var qtProp = _rotInfo.RotationType.GetProperty("QtList", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        if (qtProp?.GetValue(null) is IReadOnlyDictionary<string, bool> qtDict)
        {
            foreach (var kv in qtDict)
                world.QtStates[kv.Key] = kv.Value;
        }

        // 2. 应用通用开关覆盖（爆发药 / 倾泻爆发 / 攒资源 / Extra 自定义 QT）
        foreach (var key in world.QtStates.Keys.ToList())
        {
            if (key.Contains("爆发药", StringComparison.OrdinalIgnoreCase))
                world.QtStates[key] = _options.EnablePotion;
            else if (key.Contains("倾泻", StringComparison.OrdinalIgnoreCase) && _options.DumpBurstQt)
                world.QtStates[key] = true;
            else if (key.Contains("攒资源", StringComparison.OrdinalIgnoreCase) && _options.SaveResourcesQt)
                world.QtStates[key] = true;
        }

        if (_options.Extra != null)
        {
            foreach (var kv in _options.Extra)
            {
                if (kv.Key.StartsWith("qt:", StringComparison.OrdinalIgnoreCase) && bool.TryParse(kv.Value, out var qv))
                    world.QtStates[kv.Key[3..]] = qv;
            }
        }

        // 3. 实例化二进制 IRotation 并挂载生命周期与事件处理器
        _rotation = (IRotation)Activator.CreateInstance(_rotInfo.RotationType)!;
        _context.CurrentRotation = _rotation;
        if (_rotation is IRotationLifecycle lifecycle)
        {
            try { lifecycle.OnEnterAcr(); } catch { }
        }
        _eventHandler = _rotation.GetEventHandler();

        // 4. 解析起手
        _opener = ResolveOpener();
        _openerQueue = new List<PAction>();
        _openerCursor = 0;
    }

    public IReadOnlyList<ScheduledPrePullAction> GetPrePullActions(SimWorld world)
    {
        if (_context == null || _opener == null)
            return Array.Empty<ScheduledPrePullAction>();

        using var scope = SimHostScope.Enter(_context);
        var handler = new CountDownHandler();
        try
        {
            _opener.InitializeCountdown(handler);
        }
        catch
        {
            return Array.Empty<ScheduledPrePullAction>();
        }

        var list = new List<ScheduledPrePullAction>();
        foreach (var (timeRemainMs, factory) in handler.ScheduledActions)
        {
            try
            {
                var act = factory();
                if (act == null) continue;
                var isItem = act.Type == ActionType.Item || act.ActionId == world.BestPotionItemId || act.ActionId >= 1_000_000;
                if (isItem && !_options.EnablePotion) continue;
                list.Add(new ScheduledPrePullAction(-timeRemainMs, act.ActionId, isItem));
            }
            catch { }
        }
        return list;
    }

    public void OnCombatStart(SimWorld world)
    {
        if (_context == null) return;
        using var scope = SimHostScope.Enter(_context);

        try { _eventHandler?.OnBattleStarted(); } catch { }
        if (_opener != null)
        {
            try { _openerQueue = _opener.InCombatSequence ?? new List<PAction>(); }
            catch { _openerQueue = new List<PAction>(); }
        }
        _openerCursor = 0;
    }

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        if (_context == null || _rotation == null)
            return null;

        using var scope = SimHostScope.Enter(_context);

        // 将新增的施法记录转发给二进制 ACR 订阅的 PromeEventBus.OnActionEffect
        while (_dispatchedTimelineCount < world.Timeline.Count)
        {
            var rec = world.Timeline[_dispatchedTimelineCount++];
            PromeEventBus.DispatchActionEffect(_context, rec.ActionId, (uint)_dispatchedTimelineCount);
        }

        try { _eventHandler?.OnUpdate(); } catch { }
        try { _eventHandler?.OnBattleUpdate(); } catch { }

        // 1. 优先消费二进制 ACR 主动排入 ActionQueueManager 的队列动作
        if (TryDequeueFromHostQueue(world, isGcdReady, canWeaveOffGcd, out var queuedReq))
            return queuedReq;

        // 2. 消费起手序列
        while (_openerCursor < _openerQueue.Count)
        {
            var next = _openerQueue[_openerCursor];
            var isItem = next.Type == ActionType.Item || next.ActionId == world.BestPotionItemId || next.ActionId >= 1_000_000;
            if (isItem && !_options.EnablePotion)
            {
                AdvanceOpener(world);
                continue;
            }

            if (next.Type == ActionType.Gcd)
            {
                if (!isGcdReady)
                    return null;

                if (!_jobModule.CanExecute(world, next.ActionId, out _))
                {
                    AdvanceOpener(world);
                    continue;
                }

                AdvanceOpener(world);
                return new DriverActionRequest(next.ActionId, IsItem: false, IsGcd: true);
            }

            if (canWeaveOffGcd || isGcdReady)
            {
                var executable = isItem
                    ? world.NowMs >= world.PotionReadyAtMs
                    : _jobModule.CanExecute(world, next.ActionId, out _);

                AdvanceOpener(world);
                if (!executable)
                    continue;

                return new DriverActionRequest(next.ActionId, IsItem: isItem, IsGcd: false);
            }

            return null;
        }

        // 3. 常规循环：调用二进制 IRotation 的 NextAlways / NextGcd / NextOffGcd
        if (canWeaveOffGcd)
        {
            var always = SafeCall(() => _rotation.NextAlways());
            if (TryConvertExecutable(world, always, isGcdSlot: false, out var reqAlways))
                return reqAlways;
        }

        if (isGcdReady)
        {
            var gcd = SafeCall(() => _rotation.NextGcd());
            if (TryConvertExecutable(world, gcd, isGcdSlot: true, out var reqGcd))
                return reqGcd;
            // 某些职业（如忍者结印/天地人、召唤即刻队列）在 NextGcd() 中向 ActionQueueManager 入队后返回 null，需立刻消费队列
            if (TryDequeueFromHostQueue(world, isGcdReady, canWeaveOffGcd: true, out var queuedAfterGcd))
                return queuedAfterGcd;
        }

        if (canWeaveOffGcd || isGcdReady)
        {
            var ogcd = SafeCall(() => _rotation.NextOffGcd());
            if (TryConvertExecutable(world, ogcd, isGcdSlot: false, out var reqOgcd))
                return reqOgcd;
            if (TryDequeueFromHostQueue(world, isGcdReady, canWeaveOffGcd: true, out var queuedAfterOgcd))
                return queuedAfterOgcd;
        }

        return null;
    }

    private IOpener? ResolveOpener()
    {
        if (string.Equals(_options.Opener, "none", StringComparison.OrdinalIgnoreCase))
            return null;

        var openersProp = _rotInfo.RotationType.GetProperty("Openers", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
        var openerDict = openersProp?.GetValue(null) as IReadOnlyDictionary<string, Type>;

        if (openerDict is { Count: > 0 } && !string.IsNullOrWhiteSpace(_options.Opener))
        {
            if (openerDict.TryGetValue(_options.Opener, out var exactType))
                return TryCreateOpener(exactType);

            // 模糊匹配（如 lv100 -> WAR_100_DMU_MT / default -> General）
            var token = _options.Opener.Trim();
            var match = openerDict.FirstOrDefault(kv => kv.Key.Contains(token, StringComparison.OrdinalIgnoreCase));
            if (match.Value != null)
                return TryCreateOpener(match.Value);

            if (token.Equals("lv100", StringComparison.OrdinalIgnoreCase))
            {
                var lv100 = openerDict.FirstOrDefault(kv => kv.Key.Contains("100", StringComparison.OrdinalIgnoreCase));
                if (lv100.Value != null)
                    return TryCreateOpener(lv100.Value);
            }
        }

        var fromRotation = SafeCall(() => _rotation!.GetOpener());
        if (fromRotation != null)
            return fromRotation;

        if (openerDict is { Count: > 0 })
        {
            var preferred = openerDict.FirstOrDefault(kv => kv.Key.Contains("100", StringComparison.OrdinalIgnoreCase) || kv.Key.Contains("General", StringComparison.OrdinalIgnoreCase));
            return TryCreateOpener(preferred.Value ?? openerDict.Values.First());
        }

        return null;
    }

    private static IOpener? TryCreateOpener(Type openerType)
    {
        try
        {
            if (typeof(IOpener).IsAssignableFrom(openerType) && openerType.GetConstructor(Type.EmptyTypes) != null)
                return Activator.CreateInstance(openerType) as IOpener;
        }
        catch { }
        return null;
    }

    private bool TryDequeueFromHostQueue(SimWorld world, bool isGcdReady, bool canWeaveOffGcd, out DriverActionRequest req)
    {
        req = default;
        if (_context == null) return false;

        if (canWeaveOffGcd)
        {
            while (_context.AlwaysQueue.Count > 0)
            {
                var act = _context.AlwaysQueue.Dequeue();
                if (TryConvertExecutable(world, act, isGcdSlot: false, out req))
                    return true;
            }
            while (_context.OffGcdQueue.Count > 0)
            {
                var peek = _context.OffGcdQueue.Peek();
                if (TryConvertExecutable(world, peek, isGcdSlot: false, out req))
                {
                    _context.OffGcdQueue.Dequeue();
                    return true;
                }
                _context.OffGcdQueue.Dequeue();
            }
        }

        if (isGcdReady && _context.GcdQueue.Count > 0)
        {
            while (_context.GcdQueue.Count > 0)
            {
                var act = _context.GcdQueue.Dequeue();
                if (TryConvertExecutable(world, act, isGcdSlot: true, out req))
                    return true;
            }
        }

        return false;
    }

    private bool TryConvertExecutable(SimWorld world, PAction? act, bool isGcdSlot, out DriverActionRequest req)
    {
        req = default;
        if (act == null || act.ActionId == 0)
            return false;

        var isItem = act.Type == ActionType.Item || act.ActionId == world.BestPotionItemId || act.ActionId >= 1_000_000;
        if (isItem)
        {
            if (!_options.EnablePotion || world.NowMs < world.PotionReadyAtMs)
                return false;
            req = new DriverActionRequest(act.ActionId, IsItem: true, IsGcd: false);
            return true;
        }

        if (!_jobModule.CanExecute(world, act.ActionId, out _))
            return false;

        req = new DriverActionRequest(act.ActionId, IsItem: false, IsGcd: isGcdSlot);
        return true;
    }

    private void AdvanceOpener(SimWorld world)
    {
        _openerCursor++;
        if (_openerCursor >= _openerQueue.Count)
            world.OpenerHasBeenExecuted = true;
    }

    private static T? SafeCall<T>(Func<T?> fn) where T : class
    {
        try { return fn(); }
        catch { return null; }
    }
}
