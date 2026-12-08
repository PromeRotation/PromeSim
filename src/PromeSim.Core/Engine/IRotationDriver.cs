namespace PromeSim.Core.Engine;

public readonly record struct DriverActionRequest(uint ActionId, bool IsItem = false, bool IsGcd = true);

public readonly record struct ScheduledPrePullAction(long TriggerAtMs, uint ActionId, bool IsItem = false);

/// <summary>
/// 决策驱动器抽象：可以是外部插件接入的真实 ACR、手工排轴序列、或寻优器生成的策略。
/// </summary>
public interface IRotationDriver
{
    string Name { get; }

    bool SupportsDowntimeActions => false;

    void Initialize(SimWorld world);

    IReadOnlyList<ScheduledPrePullAction> GetPrePullActions(SimWorld world) => Array.Empty<ScheduledPrePullAction>();

    void OnCombatStart(SimWorld world) { }

    DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd);
}
