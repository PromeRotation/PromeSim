using PromeSim.Core.Engine;

namespace PromeSim.HostShim;

public sealed class SimHostContext
{
    public SimWorld World { get; }
    public IJobModule JobModule { get; }

    /// <summary>按仿真实例隔离的 PromeRotation ActionQueue（支持二进制 ACR 写入队列）。</summary>
    public Queue<PromeRotation.Data.PAction> GcdQueue { get; } = new();
    public Queue<PromeRotation.Data.PAction> OffGcdQueue { get; } = new();
    public Queue<PromeRotation.Data.PAction> AlwaysQueue { get; } = new();
    public PromeRotation.Rotation.IRotation? CurrentRotation { get; set; }

    /// <summary>按仿真实例隔离的 PromeEventBus 订阅集合，防止跨仿真串态。</summary>
    public List<Action<PromeRotation.LogSystem.LogSystemActionEffectEvent>> ActionEffectHandlers { get; } = new();
    public List<Action<PromeRotation.LogSystem.LogSystemCastStartEvent>> CastStartHandlers { get; } = new();
    public List<Action<PromeRotation.LogSystem.LogSystemCancelCastEvent>> CancelCastHandlers { get; } = new();
    public List<Action<PromeRotation.LogSystem.LogSystemInterruptCastEvent>> InterruptCastHandlers { get; } = new();
    public List<Action<PromeRotation.LogSystem.LogSystemStatusAddEvent>> StatusAddHandlers { get; } = new();
    public List<Action<PromeRotation.LogSystem.LogSystemStatusRemoveEvent>> StatusRemoveHandlers { get; } = new();
    public List<Action> CountdownHandlers { get; } = new();
    public List<Action> PlayerDiedHandlers { get; } = new();
    public List<Action> PlayerRevivedHandlers { get; } = new();

    public SimHostContext(SimWorld world, IJobModule jobModule)
    {
        World = world;
        JobModule = jobModule;
    }
}

/// <summary>
/// 基于 AsyncLocal 的并发隔离宿主作用域，允许在多核 Parallel.For 寻优中同时驱动多个真实 PR ACR 实例而不串态。
/// </summary>
public static class SimHostScope
{
    private static readonly AsyncLocal<SimHostContext?> CurrentSlot = new();

    public static SimHostContext? Current => CurrentSlot.Value;

    public static SimHostContext RequireCurrent()
        => CurrentSlot.Value ?? throw new InvalidOperationException("当前线程未激活 SimHostScope，请在仿真驱动内调用 SimHostScope.Enter(...)。");

    public static IDisposable Enter(SimWorld world, IJobModule jobModule)
        => Enter(new SimHostContext(world, jobModule));

    public static IDisposable Enter(SimHostContext context)
    {
        var previous = CurrentSlot.Value;
        CurrentSlot.Value = context;
        return new RestoreScope(previous);
    }

    private sealed class RestoreScope(SimHostContext? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CurrentSlot.Value = previous;
        }
    }
}

/// <summary>
/// 与 DES 仿真时间严格同步的确定性虚拟时钟：供 Mono.Cecil 重定向二进制 ACR 内的 Environment.TickCount64 / TickCount 调用，
/// 避免离线仿真高速推进时实时墙钟不前进导致内部冷却/防抖计时器卡死。
/// </summary>
public static class SimClock
{
    private const long BaseTickOffsetMs = 1_000_000L;

    public static long GetTickCount64()
    {
        var ctx = SimHostScope.Current;
        return ctx != null ? BaseTickOffsetMs + ctx.World.NowMs : Environment.TickCount64;
    }

    public static int GetTickCount() => unchecked((int)GetTickCount64());
}
