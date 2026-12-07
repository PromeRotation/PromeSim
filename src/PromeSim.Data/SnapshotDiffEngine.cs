using PromeSim.Core.Data;

namespace PromeSim.Data;

public sealed record ActionDiffEntry(
    uint ActionId,
    string Name,
    string ChangeKind,
    IReadOnlyList<string> ChangedFields);

public sealed record PatchDiffReport(
    string OldBuild,
    string NewBuild,
    IReadOnlyList<ActionDiffEntry> ActionChanges);

/// <summary>
/// 大版本技改快速适配工具：对比两份 Lumina 版本快照，自动标出新增/删除/改冷却/改充能/改描述的技能。
/// </summary>
public static class SnapshotDiffEngine
{
    public static PatchDiffReport Compare(GameDataSnapshot oldSnap, GameDataSnapshot newSnap)
    {
        var changes = new List<ActionDiffEntry>();
        var allIds = oldSnap.Actions.Keys.Union(newSnap.Actions.Keys).OrderBy(id => id);

        foreach (var id in allIds)
        {
            var inOld = oldSnap.Actions.TryGetValue(id, out var oldAct);
            var inNew = newSnap.Actions.TryGetValue(id, out var newAct);

            if (!inOld && inNew && newAct != null)
            {
                changes.Add(new ActionDiffEntry(id, newAct.Name, "Added", [$"Lv{newAct.ClassJobLevel}, Recast={newAct.RecastMs}ms, Charges={newAct.MaxCharges}"]));
                continue;
            }

            if (inOld && !inNew && oldAct != null)
            {
                changes.Add(new ActionDiffEntry(id, oldAct.Name, "Removed", []));
                continue;
            }

            if (oldAct == null || newAct == null)
                continue;

            var diffs = new List<string>();
            if (oldAct.ClassJobLevel != newAct.ClassJobLevel)
                diffs.Add($"Level: {oldAct.ClassJobLevel} -> {newAct.ClassJobLevel}");
            if (oldAct.Cast100ms != newAct.Cast100ms)
                diffs.Add($"CastMs: {oldAct.CastMs} -> {newAct.CastMs}");
            if (oldAct.Recast100ms != newAct.Recast100ms)
                diffs.Add($"RecastMs: {oldAct.RecastMs} -> {newAct.RecastMs}");
            if (oldAct.MaxCharges != newAct.MaxCharges)
                diffs.Add($"MaxCharges: {oldAct.MaxCharges} -> {newAct.MaxCharges}");
            if (oldAct.CooldownGroup != newAct.CooldownGroup)
                diffs.Add($"CooldownGroup: {oldAct.CooldownGroup} -> {newAct.CooldownGroup}");
            if (oldAct.Range != newAct.Range)
                diffs.Add($"Range: {oldAct.Range} -> {newAct.Range}");
            if (oldAct.ActionComboId != newAct.ActionComboId)
                diffs.Add($"ComboId: {oldAct.ActionComboId} -> {newAct.ActionComboId}");
            if (!string.Equals(oldAct.Description, newAct.Description, StringComparison.Ordinal))
                diffs.Add("Description changed (check potency/buff rules)");

            if (diffs.Count > 0)
            {
                changes.Add(new ActionDiffEntry(id, newAct.Name, "Modified", diffs));
            }
        }

        return new PatchDiffReport(oldSnap.GameBuildVersion, newSnap.GameBuildVersion, changes);
    }
}
