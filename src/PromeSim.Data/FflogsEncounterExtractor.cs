using System.Text.Json;
using PromeSim.Core.Engine;

namespace PromeSim.Data;

/// <summary>
/// 从 FFLogs v1 战斗报告自动提取副本时间轴：
/// 精确识别 targetabilityupdate（Boss 上天/落地）、多目标数量变化、跨阶段无 tg=0 转场补全与实机团辅窗口。
/// </summary>
public static class FflogsEncounterExtractor
{
    public static async Task<EncounterTimelineDocument> ExtractFromFightAsync(
        FflogsV1Client client,
        string reportCode,
        int fightId,
        int? friendlyActorId = null,
        CancellationToken ct = default)
    {
        using var fightsDoc = await client.FetchReportFightsAsync(reportCode, ct);
        var root = fightsDoc.RootElement;

        if (!root.TryGetProperty("fights", out var fightsEl) || fightsEl.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"报告 {reportCode} 未包含 fights 列表。");

        JsonElement? matchedFight = null;
        foreach (var f in fightsEl.EnumerateArray())
        {
            if (f.TryGetProperty("id", out var idEl) && idEl.GetInt32() == fightId)
            {
                matchedFight = f;
                break;
            }
        }

        if (matchedFight == null)
            throw new ArgumentException($"报告 {reportCode} 中未找到 Fight ID = {fightId}。", nameof(fightId));

        var fight = matchedFight.Value;
        var startMs = fight.GetProperty("start_time").GetInt64();
        var endMs = fight.GetProperty("end_time").GetInt64();
        var name = fight.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? "Unknown") : "Unknown";
        var isKill = fight.TryGetProperty("kill", out var killEl) && killEl.ValueKind == JsonValueKind.True;
        var encounterId = fight.TryGetProperty("boss", out var bossEl) && bossEl.TryGetInt32(out var encId) ? encId : 0;

        var bossActorIds = CollectFightBossActorIds(root, fightId);

        const string targetabilityFilter = "type=\"targetabilityupdate\" or type=\"death\"";
        var enemyEvents = await client.FetchEventsAsync(
            reportCode,
            "summary",
            startMs,
            endMs,
            sourceId: null,
            hostility: 1,
            filter: targetabilityFilter,
            ct: ct);

        var buffFilter = KnownRaidBuffCatalog.BuildFflogsAbilityFilter(
            isEnemyDebuff: false,
            includeSingleTarget: friendlyActorId.HasValue);
        var friendlyBuffEvents = await client.FetchEventsAsync(
            reportCode,
            "buffs",
            startMs,
            endMs,
            sourceId: null,
            hostility: 0,
            filter: buffFilter,
            ct: ct);

        var debuffFilter = KnownRaidBuffCatalog.BuildFflogsAbilityFilter(
            isEnemyDebuff: true,
            includeSingleTarget: true);
        var enemyDebuffEvents = await client.FetchEventsAsync(
            reportCode,
            "debuffs",
            startMs,
            endMs,
            sourceId: null,
            hostility: 1,
            filter: debuffFilter,
            ct: ct);

        // 绝本等跨阶段切换新 Boss 时，旧 Boss 被击杀/退场可能不发 targetable=0；
        // 检测隐式阶段切换并用 damage-done 精确定位旧 Boss 最后受击时刻。
        var syntheticZeroHits = await ResolveImplicitPhaseEndHitsAsync(
            client,
            reportCode,
            startMs,
            endMs,
            enemyEvents,
            bossActorIds,
            ct);

        var doc = ExtractFromRawEvents(
            name,
            reportCode,
            fightId,
            isKill,
            startMs,
            endMs,
            enemyEvents,
            friendlyBuffEvents,
            enemyDebuffEvents,
            preferredTargetActorId: null,
            bossActorIds: bossActorIds,
            friendlyActorId: friendlyActorId,
            implicitEndRelMsByTarget: syntheticZeroHits);

        if (encounterId > 0 && KnownUltimateCatalog.TryGetByEncounterId(encounterId, out var ult))
        {
            doc.Level = ult.Level;
            doc.DutyKey = ult.DutyKey;
            doc.DutyName = ult.DutyName;
            doc.Category = ult.Category;
        }
        else
        {
            doc.Category = "Raid";
        }

        return doc;
    }

    private static HashSet<int> CollectFightBossActorIds(JsonElement root, int fightId)
    {
        var bosses = new HashSet<int>();
        var allEnemies = new HashSet<int>();
        if (!root.TryGetProperty("enemies", out var enemiesEl) || enemiesEl.ValueKind != JsonValueKind.Array)
            return bosses;

        foreach (var enemy in enemiesEl.EnumerateArray())
        {
            if (!enemy.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var id))
                continue;
            if (!enemy.TryGetProperty("fights", out var fArr) || fArr.ValueKind != JsonValueKind.Array)
                continue;

            var inFight = false;
            foreach (var fe in fArr.EnumerateArray())
            {
                if (fe.TryGetProperty("id", out var fidEl) && fidEl.TryGetInt32(out var fid) && fid == fightId)
                {
                    inFight = true;
                    break;
                }
            }

            if (!inFight)
                continue;

            allEnemies.Add(id);
            var type = enemy.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
            if (string.Equals(type, "Boss", StringComparison.OrdinalIgnoreCase))
                bosses.Add(id);
        }

        return bosses.Count > 0 ? bosses : allEnemies;
    }

    private static async Task<Dictionary<(int TargetId, int InstanceId), long>> ResolveImplicitPhaseEndHitsAsync(
        FflogsV1Client client,
        string reportCode,
        long fightStartMs,
        long fightEndMs,
        IReadOnlyList<JsonElement> enemyEvents,
        HashSet<int> bossActorIds,
        CancellationToken ct)
    {
        var result = new Dictionary<(int TargetId, int InstanceId), long>();
        var parsed = ParseEnemyStateEvents(enemyEvents, fightStartMs, fightEndMs - fightStartMs, bossActorIds);
        if (parsed.Count == 0)
            return result;

        var active = new Dictionary<(int TargetId, int InstanceId), long>();
        var initialKey = InferInitialTargetKey(parsed);
        if (initialKey.HasValue)
            active[initialKey.Value] = 0;

        long lastTransitionRelMs = 0;

        for (var i = 0; i < parsed.Count;)
        {
            var curRel = parsed[i].RelMs;
            var newlyActivated = new List<(int TargetId, int InstanceId)>();
            var deactivatedThisTick = new HashSet<(int TargetId, int InstanceId)>();

            while (i < parsed.Count && parsed[i].RelMs == curRel)
            {
                var ev = parsed[i];
                var key = (ev.TargetId, ev.InstanceId);
                if (ev.IsTargetableEvent)
                {
                    if (ev.TargetableValue)
                    {
                        if (!active.ContainsKey(key))
                            newlyActivated.Add(key);
                        active[key] = curRel;
                    }
                    else
                    {
                        active.Remove(key);
                        deactivatedThisTick.Add(key);
                    }
                }
                else if (ev.IsDeath)
                {
                    active.Remove(key);
                    deactivatedThisTick.Add(key);
                }

                i++;
            }

            // 当出现“新 Boss ID 突然变成 targetable=1，而之前已有其它 Boss ID 未收到 tg=0/death”时，
            // 检查旧 Boss 在 [lastTransition, curRel] 内的最后一次受击时间，补全隐式退场。
            if (newlyActivated.Count > 0)
            {
                var newIds = newlyActivated.Select(k => k.TargetId).ToHashSet();
                var staleCandidates = active.Keys
                    .Where(k => !newIds.Contains(k.TargetId) && !deactivatedThisTick.Contains(k) && active[k] < curRel)
                    .ToList();

                if (staleCandidates.Count > 0 && curRel - lastTransitionRelMs >= 5_000)
                {
                    var probeStartAbs = fightStartMs + System.Math.Max(lastTransitionRelMs, curRel - 120_000);
                    var probeEndAbs = fightStartMs + curRel;
                    var staleTargetIds = staleCandidates.Select(c => c.TargetId).ToHashSet();
                    var dmgEvents = await client.FetchEventsAsync(
                        reportCode,
                        "damage-done",
                        probeStartAbs,
                        probeEndAbs,
                        sourceId: null,
                        hostility: 0,
                        filter: null,
                        ct: ct);

                    var lastHitByTarget = new Dictionary<int, long>();
                    foreach (var d in dmgEvents)
                    {
                        if (!d.TryGetProperty("timestamp", out var tsEl))
                            continue;
                        if (!d.TryGetProperty("targetID", out var tidEl) || !tidEl.TryGetInt32(out var tid))
                            continue;
                        if (!staleTargetIds.Contains(tid))
                            continue;
                        var rel = tsEl.GetInt64() - fightStartMs;
                        if (!lastHitByTarget.TryGetValue(tid, out var prev) || rel > prev)
                            lastHitByTarget[tid] = rel;
                    }

                    foreach (var stale in staleCandidates)
                    {
                        if (lastHitByTarget.TryGetValue(stale.TargetId, out var lastHitRel)
                            && curRel - lastHitRel >= 3_000)
                        {
                            result[stale] = lastHitRel;
                            active.Remove(stale);
                        }
                    }
                }
            }

            lastTransitionRelMs = curRel;
        }

        return result;
    }

    public static EncounterTimelineDocument ExtractFromRawEvents(
        string encounterName,
        string reportCode,
        int fightId,
        bool isKill,
        long fightStartMs,
        long fightEndMs,
        IReadOnlyList<JsonElement> enemyEvents,
        IReadOnlyList<JsonElement> friendlyBuffEvents,
        IReadOnlyList<JsonElement> enemyDebuffEvents,
        int? preferredTargetActorId = null,
        IReadOnlySet<int>? bossActorIds = null,
        int? friendlyActorId = null,
        IReadOnlyDictionary<(int TargetId, int InstanceId), long>? implicitEndRelMsByTarget = null)
    {
        var durationMs = System.Math.Max(1_000L, fightEndMs - fightStartMs);
        var (downtimes, targetCounts) = ParseTargetabilityAndCounts(
            enemyEvents,
            fightStartMs,
            durationMs,
            isKill,
            preferredTargetActorId,
            bossActorIds,
            implicitEndRelMsByTarget);

        var explicitBuffs = ParseRaidBuffWindows(
            friendlyBuffEvents,
            enemyDebuffEvents,
            fightStartMs,
            durationMs,
            friendlyActorId);

        var durSec = System.Math.Round(durationMs / 1000.0, 2);
        var phases = EncounterTimelineCodec.BuildPhasesFromDowntimes(downtimes, durSec);

        return new EncounterTimelineDocument
        {
            Id = $"{reportCode}_f{fightId}".ToLowerInvariant(),
            Name = $"{encounterName} ({reportCode}#f{fightId})",
            Source = $"FFLogs v1 ({reportCode}#f{fightId})",
            DurationSec = durSec,
            DelayPeriodicPartyBuffsAcrossDowntime = false,
            Downtimes = downtimes,
            Phases = phases,
            TargetCounts = targetCounts,
            ExplicitPartyBuffs = explicitBuffs,
        };
    }

    private readonly record struct EnemyStateEvent(
        long RelMs,
        int TargetId,
        int InstanceId,
        bool IsTargetableEvent,
        bool TargetableValue,
        bool IsDeath);

    private static List<EnemyStateEvent> ParseEnemyStateEvents(
        IReadOnlyList<JsonElement> enemyEvents,
        long fightStartMs,
        long durationMs,
        IReadOnlySet<int>? bossActorIds)
    {
        var events = new List<EnemyStateEvent>();

        foreach (var ev in enemyEvents)
        {
            if (!ev.TryGetProperty("type", out var typeEl) || !ev.TryGetProperty("timestamp", out var tsEl))
                continue;

            var type = typeEl.GetString();
            var relMs = tsEl.GetInt64() - fightStartMs;
            if (relMs < -5000 || relMs > durationMs + 5000)
                continue;

            var targetId = ev.TryGetProperty("targetID", out var tidEl) && tidEl.TryGetInt32(out var tid) ? tid : 0;
            var rawInst = ev.TryGetProperty("targetInstance", out var instEl) && instEl.TryGetInt32(out var inst) ? inst : 0;
            if (targetId == 0 && ev.TryGetProperty("sourceID", out var sidEl) && sidEl.TryGetInt32(out var sid))
                targetId = sid;

            if (targetId == 0)
                continue;

            if (bossActorIds is { Count: > 0 } && !bossActorIds.Contains(targetId))
                continue;

            var instanceId = rawInst <= 0 ? 1 : rawInst;
            var clampedRel = System.Math.Clamp(relMs, 0, durationMs);

            if (string.Equals(type, "targetabilityupdate", StringComparison.OrdinalIgnoreCase))
            {
                var targetable = ev.TryGetProperty("targetable", out var tgEl) && tgEl.TryGetInt32(out var tg) && tg != 0;
                events.Add(new EnemyStateEvent(clampedRel, targetId, instanceId, true, targetable, false));
            }
            else if (string.Equals(type, "death", StringComparison.OrdinalIgnoreCase))
            {
                events.Add(new EnemyStateEvent(clampedRel, targetId, instanceId, false, false, true));
            }
        }

        events.Sort((a, b) => a.RelMs.CompareTo(b.RelMs));
        return events;
    }

    private static (int TargetId, int InstanceId)? InferInitialTargetKey(List<EnemyStateEvent> events)
    {
        var activatedBefore = new HashSet<(int TargetId, int InstanceId)>();
        foreach (var ev in events)
        {
            var key = (ev.TargetId, ev.InstanceId);
            if (ev.IsTargetableEvent && ev.TargetableValue)
            {
                activatedBefore.Add(key);
            }
            else if ((ev.IsTargetableEvent && !ev.TargetableValue) || ev.IsDeath)
            {
                if (!activatedBefore.Contains(key))
                    return key;
            }
        }

        return events.Count > 0 ? (events[0].TargetId, events[0].InstanceId) : null;
    }

    private static (List<DowntimeTimelineItem> Downtimes, List<TargetCountTimelineItem> TargetCounts) ParseTargetabilityAndCounts(
        IReadOnlyList<JsonElement> enemyEvents,
        long fightStartMs,
        long durationMs,
        bool isKill,
        int? preferredTargetActorId,
        IReadOnlySet<int>? bossActorIds,
        IReadOnlyDictionary<(int TargetId, int InstanceId), long>? implicitEndRelMsByTarget)
    {
        var events = ParseEnemyStateEvents(enemyEvents, fightStartMs, durationMs, bossActorIds);

        if (implicitEndRelMsByTarget is { Count: > 0 })
        {
            foreach (var (key, endRelMs) in implicitEndRelMsByTarget)
            {
                events.Add(new EnemyStateEvent(
                    System.Math.Clamp(endRelMs, 0, durationMs),
                    key.TargetId,
                    key.InstanceId <= 0 ? 1 : key.InstanceId,
                    IsTargetableEvent: true,
                    TargetableValue: false,
                    IsDeath: false));
            }

            events.Sort((a, b) => a.RelMs.CompareTo(b.RelMs));
        }

        var downtimes = new List<DowntimeTimelineItem>();
        var targetCounts = new List<TargetCountTimelineItem> { new() { StartSec = 0, TargetCount = 1 } };

        if (events.Count == 0)
            return (downtimes, targetCounts);

        var activeTargets = new HashSet<(int TargetId, int InstanceId)>();
        if (preferredTargetActorId.HasValue)
        {
            foreach (var ev in events)
            {
                if (ev.TargetId == preferredTargetActorId.Value)
                {
                    activeTargets.Add((ev.TargetId, ev.InstanceId));
                    break;
                }
            }
        }
        if (activeTargets.Count == 0)
        {
            var initial = InferInitialTargetKey(events);
            if (initial.HasValue)
                activeTargets.Add(initial.Value);
        }

        long? downtimeStartMs = null;
        int lastRecordedCount = 1;

        for (var i = 0; i < events.Count;)
        {
            var curMs = events[i].RelMs;
            while (i < events.Count && events[i].RelMs == curMs)
            {
                var item = events[i];
                var key = (item.TargetId, item.InstanceId);
                if (item.IsTargetableEvent)
                {
                    if (item.TargetableValue)
                        activeTargets.Add(key);
                    else
                        activeTargets.Remove(key);
                }
                else if (item.IsDeath)
                {
                    activeTargets.Remove(key);
                }
                i++;
            }

            if (activeTargets.Count == 0)
            {
                downtimeStartMs ??= curMs;
            }
            else
            {
                if (downtimeStartMs.HasValue)
                {
                    if (curMs - downtimeStartMs.Value >= 1500)
                    {
                        downtimes.Add(new DowntimeTimelineItem
                        {
                            StartSec = System.Math.Round(downtimeStartMs.Value / 1000.0, 2),
                            EndSec = System.Math.Round(curMs / 1000.0, 2),
                            Label = "Boss 上天/不可选中",
                            Kind = "Untargetable",
                            ClearsTargetDebuffs = true,
                        });
                    }
                    downtimeStartMs = null;
                }

                if (activeTargets.Count != lastRecordedCount)
                {
                    lastRecordedCount = activeTargets.Count;
                    targetCounts.Add(new TargetCountTimelineItem
                    {
                        StartSec = System.Math.Round(curMs / 1000.0, 2),
                        TargetCount = lastRecordedCount,
                    });
                }
            }
        }

        if (downtimeStartMs.HasValue && !isKill && durationMs - downtimeStartMs.Value >= 2000)
        {
            downtimes.Add(new DowntimeTimelineItem
            {
                StartSec = System.Math.Round(downtimeStartMs.Value / 1000.0, 2),
                EndSec = System.Math.Round(durationMs / 1000.0, 2),
                Label = "战斗结束前不可选中",
                Kind = "Untargetable",
                ClearsTargetDebuffs = true,
            });
        }

        return (downtimes, targetCounts);
    }

    private static List<ExplicitPartyBuffTimelineItem> ParseRaidBuffWindows(
        IReadOnlyList<JsonElement> friendlyBuffEvents,
        IReadOnlyList<JsonElement> enemyDebuffEvents,
        long fightStartMs,
        long durationMs,
        int? friendlyActorId)
    {
        var rawIntervals = new Dictionary<uint, List<(long StartMs, long EndMs)>>();

        CollectIntervals(friendlyBuffEvents, isEnemyDebuff: false, fightStartMs, durationMs, friendlyActorId, rawIntervals);
        CollectIntervals(enemyDebuffEvents, isEnemyDebuff: true, fightStartMs, durationMs, friendlyActorId: null, rawIntervals);

        var result = new List<ExplicitPartyBuffTimelineItem>();
        foreach (var (statusId, intervals) in rawIntervals)
        {
            if (!KnownRaidBuffCatalog.TryGet(statusId, out var tpl) || intervals.Count == 0)
                continue;

            intervals.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));
            var curStart = intervals[0].StartMs;
            var curEnd = intervals[0].EndMs;

            for (var i = 1; i < intervals.Count; i++)
            {
                var next = intervals[i];
                if (next.StartMs <= curEnd + 1500)
                {
                    curEnd = System.Math.Max(curEnd, next.EndMs);
                }
                else
                {
                    EmitBuff(result, tpl, curStart, curEnd);
                    curStart = next.StartMs;
                    curEnd = next.EndMs;
                }
            }

            EmitBuff(result, tpl, curStart, curEnd);
        }

        return result.OrderBy(x => x.StartSec).ThenBy(x => x.StatusId).ToList();
    }

    private static void EmitBuff(List<ExplicitPartyBuffTimelineItem> result, RaidBuffTemplate tpl, long startMs, long endMs)
    {
        if (endMs <= startMs + 500)
            return;

        result.Add(new ExplicitPartyBuffTimelineItem
        {
            StatusId = tpl.StatusId,
            Name = tpl.Name,
            StartSec = System.Math.Round(startMs / 1000.0, 2),
            EndSec = System.Math.Round(endMs / 1000.0, 2),
            DamageMultiplier = tpl.DamageMultiplier,
            CritRateBonus = tpl.CritRateBonus,
            DirectHitRateBonus = tpl.DirectHitRateBonus,
            IsTargetDebuff = tpl.IsTargetDebuff,
        });
    }

    private static void CollectIntervals(
        IReadOnlyList<JsonElement> events,
        bool isEnemyDebuff,
        long fightStartMs,
        long durationMs,
        int? friendlyActorId,
        Dictionary<uint, List<(long StartMs, long EndMs)>> rawIntervals)
    {
        var openStarts = new Dictionary<(uint StatusId, int TargetId), long>();

        foreach (var ev in events)
        {
            if (!ev.TryGetProperty("type", out var typeEl) || !ev.TryGetProperty("timestamp", out var tsEl))
                continue;
            if (!ev.TryGetProperty("ability", out var abEl) || !abEl.TryGetProperty("guid", out var guidEl))
                continue;

            var statusId = KnownRaidBuffCatalog.NormalizeFflogsStatusId(guidEl.GetUInt32());
            if (!KnownRaidBuffCatalog.TryGet(statusId, out var tpl))
                continue;
            if (tpl.IsTargetDebuff != isEnemyDebuff)
                continue;

            var targetId = ev.TryGetProperty("targetID", out var tidEl) && tidEl.TryGetInt32(out var tid) ? tid : 0;
            if (!isEnemyDebuff)
            {
                if (friendlyActorId.HasValue)
                {
                    if (targetId != friendlyActorId.Value)
                        continue;
                }
                else if (tpl.IsSingleTarget)
                {
                    continue;
                }
            }

            var type = typeEl.GetString() ?? string.Empty;
            var relMs = System.Math.Clamp(tsEl.GetInt64() - fightStartMs, 0, durationMs);
            var key = (statusId, targetId);

            if (type.Equals("applybuff", StringComparison.OrdinalIgnoreCase)
                || type.Equals("applydebuff", StringComparison.OrdinalIgnoreCase))
            {
                openStarts[key] = relMs;
            }
            else if (type.Equals("removebuff", StringComparison.OrdinalIgnoreCase)
                || type.Equals("removedebuff", StringComparison.OrdinalIgnoreCase))
            {
                if (openStarts.Remove(key, out var startMs))
                {
                    AddInterval(rawIntervals, statusId, startMs, relMs);
                }
            }
        }

        foreach (var (key, startMs) in openStarts)
        {
            var fallbackDur = KnownRaidBuffCatalog.TryGet(key.StatusId, out var tpl) ? tpl.DefaultDurationMs : 20_000;
            AddInterval(rawIntervals, key.StatusId, startMs, System.Math.Min(durationMs, startMs + fallbackDur));
        }
    }

    private static void AddInterval(
        Dictionary<uint, List<(long StartMs, long EndMs)>> dict,
        uint statusId,
        long startMs,
        long endMs)
    {
        if (endMs <= startMs)
            return;
        if (!dict.TryGetValue(statusId, out var list))
        {
            list = new List<(long, long)>();
            dict[statusId] = list;
        }
        list.Add((startMs, endMs));
    }
}
