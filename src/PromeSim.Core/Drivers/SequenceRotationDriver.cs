using PromeSim.Core.Engine;

namespace PromeSim.Core.Drivers;

/// <summary>
/// 固定序列驱动器：用于回放手工排轴、FFLogs 导入序列或 Beam Search 搜出的理论最优技能序列。
/// </summary>
public sealed class SequenceRotationDriver : IRotationDriver
{
    private readonly IReadOnlyList<DriverActionRequest> _sequence;
    private readonly IReadOnlyList<ScheduledPrePullAction> _prePull;
    private readonly IJobModule? _jobModule;
    private int _cursor;

    public string Name { get; }

    public bool SupportsDowntimeActions => _jobModule != null;

    public SequenceRotationDriver(
        string name,
        IReadOnlyList<DriverActionRequest> sequence,
        IReadOnlyList<ScheduledPrePullAction>? prePull = null,
        IJobModule? jobModule = null)
    {
        Name = name;
        _sequence = sequence;
        _prePull = prePull ?? Array.Empty<ScheduledPrePullAction>();
        _jobModule = jobModule;
    }

    public void Initialize(SimWorld world)
    {
        _cursor = 0;
    }

    public IReadOnlyList<ScheduledPrePullAction> GetPrePullActions(SimWorld world) => _prePull;

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        if (_cursor >= _sequence.Count)
            return null;

        var next = _sequence[_cursor];
        if (!world.IsBossTargetable)
        {
            if (_jobModule == null)
                return null;
            if (!next.IsItem && !_jobModule.CanExecuteDuringDowntime(world, next.ActionId))
                return null;
        }

        if (next.IsGcd)
        {
            if (!isGcdReady)
                return null;

            _cursor++;
            return next;
        }

        if (!canWeaveOffGcd)
            return null;

        _cursor++;
        return next;
    }
}
