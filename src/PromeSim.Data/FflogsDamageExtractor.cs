using System.Text.Json;
using PromeSim.Core.Engine;
using PromeSim.Core.Mitigation;

namespace PromeSim.Data;

/// <summary>
/// 从 FFLogs v1 战斗日志提取 Boss 伤害事件轴：
/// 精确配对 calculateddamage（减伤快照时刻）与 damage（实伤结算与完整 unmitigatedAmount），自动聚簇 AOE/死刑/分摊分散与分离平 A。
/// </summary>
public static class FflogsDamageExtractor
{
    private static readonly HashSet<string> TankJobs = new(StringComparer.OrdinalIgnoreCase)
    {
        "Warrior", "Paladin", "DarkKnight", "Gunbreaker",
        "WAR", "PLD", "DRK", "GNB",
    };

    private static readonly HashSet<string> IgnoredFriendlyTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "LimitBreak", "Pet", "NPC", "Unknown",
    };

    public static async Task<EncounterDamageTimeline> ExtractFromFightAsync(
        FflogsV1Client client,
        string reportCode,
        int fightId,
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
        var encounterId = fight.TryGetProperty("boss", out var bossEl) && bossEl.TryGetInt32(out var encId) ? encId : 0;

        var partyMembers = CollectPartyMembers(root, fightId);
        var damageEvents = await client.FetchEventsAsync(
            reportCode,
            "damage-taken",
            startMs,
            endMs,
            sourceId: null,
            hostility: 0,
            filter: null,
            ct: ct);

        var debuffEvents = await client.FetchEventsAsync(
            reportCode,
            "debuffs",
            startMs,
            endMs,
            sourceId: null,
            hostility: 0,
            filter: null,
            ct: ct);

        return ExtractFromRawEvents(
            name,
            reportCode,
            fightId,
            encounterId,
            startMs,
            endMs,
            partyMembers,
            damageEvents,
            debuffEvents);
    }

    private static Dictionary<int, (string Job, bool IsTank)> CollectPartyMembers(JsonElement root, int fightId)
    {
        var result = new Dictionary<int, (string Job, bool IsTank)>();
        if (!root.TryGetProperty("friendlies", out var friendsEl) || friendsEl.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var fr in friendsEl.EnumerateArray())
        {
            if (!fr.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var id))
                continue;
            var job = fr.TryGetProperty("type", out var typeEl) ? (typeEl.GetString() ?? string.Empty) : string.Empty;
            if (string.IsNullOrWhiteSpace(job) || IgnoredFriendlyTypes.Contains(job))
                continue;

            if (!fr.TryGetProperty("fights", out var fArr) || fArr.ValueKind != JsonValueKind.Array)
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

            if (inFight)
                result[id] = (job, TankJobs.Contains(job));
        }

        return result;
    }

    private sealed record RawDamageHit(
        long SnapshotRelMs,
        long HitRelMs,
        uint AbilityId,
        string AbilityName,
        DamageAttribute Attribute,
        int TargetId,
        bool IsTank,
        int RawDamage,
        int ActualDamage,
        double Multiplier,
        bool IsTick);

    private sealed record TankVulnApplication(
        int TargetId,
        uint StatusId,
        string Name,
        string VulnType,
        long ApplyRelMs,
        double DurationSec);

    public static EncounterDamageTimeline ExtractFromRawEvents(
        string encounterName,
        string reportCode,
        int fightId,
        int encounterId,
        long fightStartMs,
        long fightEndMs,
        IReadOnlyDictionary<int, (string Job, bool IsTank)> partyMembers,
        IReadOnlyList<JsonElement> damageTakenEvents,
        IReadOnlyList<JsonElement>? debuffEvents = null)
    {
        var durationMs = System.Math.Max(1_000L, fightEndMs - fightStartMs);
        var durationSec = System.Math.Round(durationMs / 1000.0, 2);

        // 第一遍：索引 calculateddamage 快照时间（按 packetID 与 (abilityId, targetID) 两套索引）
        var snapByPacket = new Dictionary<(uint AbilityId, int TargetId, long PacketId), long>();
        var snapByTarget = new Dictionary<(uint AbilityId, int TargetId), List<long>>();

        foreach (var ev in damageTakenEvents)
        {
            if (!ev.TryGetProperty("type", out var typeEl) || !string.Equals(typeEl.GetString(), "calculateddamage", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!ev.TryGetProperty("timestamp", out var tsEl))
                continue;
            if (!ev.TryGetProperty("ability", out var abEl) || !abEl.TryGetProperty("guid", out var guidEl))
                continue;

            var tid = ev.TryGetProperty("targetID", out var tidEl) && tidEl.TryGetInt32(out var t) ? t : 0;
            if (!partyMembers.ContainsKey(tid))
                continue;

            var abId = guidEl.GetUInt32();
            var relMs = tsEl.GetInt64() - fightStartMs;

            if (ev.TryGetProperty("packetID", out var pktEl) && pktEl.TryGetInt64(out var pkt))
                snapByPacket[(abId, tid, pkt)] = relMs;

            var key = (abId, tid);
            if (!snapByTarget.TryGetValue(key, out var list))
            {
                list = new List<long>();
                snapByTarget[key] = list;
            }
            list.Add(relMs);
        }

        foreach (var list in snapByTarget.Values)
            list.Sort();

        // 第二遍：读取 damage 事件并与最近的 calculateddamage 配对
        var allHits = new List<RawDamageHit>();
        foreach (var ev in damageTakenEvents)
        {
            if (!ev.TryGetProperty("type", out var typeEl) || !string.Equals(typeEl.GetString(), "damage", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!ev.TryGetProperty("timestamp", out var tsEl))
                continue;
            if (!ev.TryGetProperty("ability", out var abEl) || !abEl.TryGetProperty("guid", out var guidEl))
                continue;

            var tid = ev.TryGetProperty("targetID", out var tidEl) && tidEl.TryGetInt32(out var t) ? t : 0;
            if (!partyMembers.TryGetValue(tid, out var role))
                continue;

            var abId = guidEl.GetUInt32();
            var abName = abEl.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? $"Action-{abId}") : $"Action-{abId}";
            var abType = abEl.TryGetProperty("type", out var atEl) && atEl.TryGetInt32(out var atVal) ? atVal : 0;
            var hitRelMs = System.Math.Clamp(tsEl.GetInt64() - fightStartMs, 0, durationMs);
            var isTick = ev.TryGetProperty("tick", out var tickEl) && tickEl.ValueKind == JsonValueKind.True;

            var amount = ev.TryGetProperty("amount", out var amtEl) && amtEl.TryGetInt32(out var a) ? a : 0;
            var absorbed = ev.TryGetProperty("absorbed", out var absEl) && absEl.TryGetInt32(out var abv) ? abv : 0;
            var mult = ev.TryGetProperty("multiplier", out var mEl) && mEl.TryGetDouble(out var mv) && mv > 0 ? mv : 1.0;

            var raw = 0;
            if (ev.TryGetProperty("unmitigatedAmount", out var rawEl) && rawEl.TryGetInt32(out var rv) && rv > 0)
            {
                raw = rv;
            }
            else if (amount + absorbed > 0 && mult > 0.05)
            {
                raw = (int)System.Math.Round((amount + absorbed) / mult);
            }

            long snapRelMs = System.Math.Max(0, hitRelMs - 700);
            if (ev.TryGetProperty("packetID", out var pktEl) && pktEl.TryGetInt64(out var pkt)
                && snapByPacket.TryGetValue((abId, tid, pkt), out var pktSnap))
            {
                snapRelMs = System.Math.Max(0, pktSnap);
            }
            else if (snapByTarget.TryGetValue((abId, tid), out var candSnaps))
            {
                for (var i = candSnaps.Count - 1; i >= 0; i--)
                {
                    var s = candSnaps[i];
                    if (s <= hitRelMs + 100 && hitRelMs - s <= 3_500)
                    {
                        snapRelMs = System.Math.Max(0, s);
                        break;
                    }
                }
            }

            allHits.Add(new RawDamageHit(
                snapRelMs,
                hitRelMs,
                abId,
                abName,
                MapDamageAttribute(abType),
                tid,
                role.IsTank,
                raw,
                amount,
                mult,
                isTick));
        }

        // 第一点五遍：解析坦克易伤 Debuff (applydebuff / applydebuffstack / refreshdebuff 配对 removedebuff)
        var tankVulns = ParseTankVulnApplications(debuffEvents, partyMembers, fightStartMs, fightEndMs);
        var orderedTankIds = partyMembers
            .Where(kv => kv.Value.IsTank)
            .Select(kv => kv.Key)
            .OrderBy(id => id)
            .ToList();

        // 识别平 A 技能并汇总到 AutoAttackProfile
        var autoAttackIds = DetectAutoAttackAbilityIds(allHits);
        var autoHits = allHits.Where(h => autoAttackIds.Contains(h.AbilityId) && h.RawDamage > 0).ToList();
        var autoProfile = BuildAutoAttackProfile(autoHits);

        // 按 (AbilityId, IsTick) 分组并聚簇 650ms 内的同波次命中
        var level = 100;
        var dutyKey = string.Empty;
        var dutyName = string.Empty;
        if (encounterId > 0 && KnownUltimateCatalog.TryGetByEncounterId(encounterId, out var ult))
        {
            level = ult.Level;
            dutyKey = ult.DutyKey;
            dutyName = ult.DutyName;
        }

        var mechanicEvents = new List<BossDamageEvent>();
        foreach (var group in allHits
            .Where(h => !autoAttackIds.Contains(h.AbilityId))
            .GroupBy(h => (h.AbilityId, h.IsTick)))
        {
            var ordered = group.OrderBy(h => h.HitRelMs).ToList();
            var cluster = new List<RawDamageHit>();
            long clusterStartMs = 0;

            foreach (var hit in ordered)
            {
                if (cluster.Count == 0)
                {
                    cluster.Add(hit);
                    clusterStartMs = hit.HitRelMs;
                }
                else if (hit.HitRelMs - clusterStartMs <= 650)
                {
                    cluster.Add(hit);
                }
                else
                {
                    EmitCluster(cluster, level, orderedTankIds, tankVulns, mechanicEvents);
                    cluster.Clear();
                    cluster.Add(hit);
                    clusterStartMs = hit.HitRelMs;
                }
            }

            if (cluster.Count > 0)
                EmitCluster(cluster, level, orderedTankIds, tankVulns, mechanicEvents);
        }

        mechanicEvents.Sort((a, b) =>
        {
            var cmp = a.HitSec.CompareTo(b.HitSec);
            return cmp != 0 ? cmp : a.SnapshotSec.CompareTo(b.SnapshotSec);
        });

        return new EncounterDamageTimeline
        {
            Id = $"{reportCode}_f{fightId}".ToLowerInvariant(),
            Name = $"{encounterName} ({reportCode}#f{fightId})",
            Source = $"FFLogs v1 ({reportCode}#f{fightId})",
            Level = level,
            DutyKey = dutyKey,
            DutyName = dutyName,
            DurationSec = durationSec,
            PartyJobs = partyMembers.Values.Select(v => v.Job).OrderBy(j => j, StringComparer.OrdinalIgnoreCase).ToList(),
            AutoAttacks = autoProfile,
            Events = mechanicEvents,
        };
    }

    private static void EmitCluster(
        List<RawDamageHit> cluster,
        int level,
        List<int> orderedTankIds,
        List<TankVulnApplication> tankVulns,
        List<BossDamageEvent> output)
    {
        // 过滤纯 0 伤害机制标记（无原伤、无实伤、无盾吸收）
        if (cluster.All(h => h.RawDamage <= 0 && h.ActualDamage <= 0))
            return;

        var first = cluster[0];
        var snapMs = cluster.Min(h => h.SnapshotRelMs);
        var hitMs = Median(cluster.Select(h => (double)h.HitRelMs));

        var uniqueTargets = cluster.Select(h => h.TargetId).Distinct().Count();
        var tankTargets = cluster.Where(h => h.IsTank).Select(h => h.TargetId).Distinct().Count();
        var nonTankTargets = cluster.Where(h => !h.IsTank).Select(h => h.TargetId).Distinct().Count();

        var nonTankRaws = cluster.Where(h => !h.IsTank && h.RawDamage > 0).Select(h => (double)h.RawDamage).ToList();
        var tankRaws = cluster.Where(h => h.IsTank && h.RawDamage > 0).Select(h => (double)h.RawDamage).ToList();
        var allRaws = cluster.Where(h => h.RawDamage > 0).Select(h => (double)h.RawDamage).ToList();

        var nonTankRaw = nonTankRaws.Count > 0 ? (int)System.Math.Round(Percentile(nonTankRaws, 0.75)) : 0;
        var tankRaw = tankRaws.Count > 0 ? (int)System.Math.Round(Percentile(tankRaws, 0.75)) : 0;
        if (nonTankRaw == 0 && tankRaw == 0 && allRaws.Count == 0)
            return;

        var obsActual = (int)System.Math.Round(Median(cluster.Select(h => (double)h.ActualDamage)));
        var multSamples = cluster.Where(h => h.Multiplier > 0.01 && h.Multiplier <= 1.5).Select(h => h.Multiplier).ToList();
        var obsMult = multSamples.Count > 0 ? System.Math.Round(Median(multSamples), 3) : 1.0;

        var tbThreshold = level <= 70 ? 45_000 : level <= 80 ? 90_000 : level <= 90 ? 150_000 : 220_000;
        BossDamageCategory category;
        if (first.IsTick)
            category = BossDamageCategory.BleedTick;
        else if (uniqueTargets >= 5)
            category = BossDamageCategory.Raidwide;
        else if (nonTankTargets == 0 && tankTargets >= 1 && tankRaw >= tbThreshold)
            category = BossDamageCategory.Tankbuster;
        else if (uniqueTargets >= 2)
            category = BossDamageCategory.StackOrSpread;
        else if (tankTargets == 1 && tankRaw >= tbThreshold)
            category = BossDamageCategory.Tankbuster;
        else
            category = BossDamageCategory.StackOrSpread;

        var primaryTankSlot = 0;
        if (tankTargets == 1)
        {
            var firstTankId = cluster.First(h => h.IsTank).TargetId;
            var slotIdx = orderedTankIds.IndexOf(firstTankId);
            if (slotIdx >= 0)
                primaryTankSlot = slotIdx + 1;
        }

        var inflictsVuln = false;
        var vulnType = string.Empty;
        var vulnName = string.Empty;
        var vulnDurSec = 0.0;
        if (tankTargets >= 1 && (category == BossDamageCategory.Tankbuster || nonTankTargets == 0) && tankVulns.Count > 0)
        {
            var hitTanks = cluster.Where(h => h.IsTank).Select(h => h.TargetId).ToHashSet();
            var hitCenterMs = (long)System.Math.Round(hitMs);
            var matched = tankVulns
                .Where(v => hitTanks.Contains(v.TargetId)
                    && v.ApplyRelMs >= hitCenterMs - 500
                    && v.ApplyRelMs <= hitCenterMs + 1500)
                .OrderByDescending(v => v.DurationSec > 0.05 ? 1 : 0)
                .ThenByDescending(v => v.DurationSec)
                .FirstOrDefault();

            if (matched != null)
            {
                inflictsVuln = true;
                vulnType = matched.VulnType;
                vulnName = matched.Name;
                vulnDurSec = matched.DurationSec;
            }
        }

        output.Add(new BossDamageEvent
        {
            SnapshotSec = System.Math.Round(snapMs / 1000.0, 2),
            HitSec = System.Math.Round(hitMs / 1000.0, 2),
            AbilityId = first.AbilityId,
            AbilityName = first.AbilityName,
            DamageType = first.Attribute.ToString(),
            Category = category.ToString(),
            HitCount = cluster.Count,
            UniqueTargets = uniqueTargets,
            TankTargets = tankTargets,
            NonTankTargets = nonTankTargets,
            NonTankRawDamage = nonTankRaw,
            TankRawDamage = tankRaw,
            ObservedActualDamage = obsActual,
            ObservedMultiplier = obsMult,
            IsDotTick = first.IsTick,
            InflictsTankVuln = inflictsVuln,
            TankVulnType = vulnType,
            TankVulnName = vulnName,
            TankVulnDurationSec = vulnDurSec,
            PrimaryTankSlot = primaryTankSlot,
        });
    }

    private static List<TankVulnApplication> ParseTankVulnApplications(
        IReadOnlyList<JsonElement>? debuffEvents,
        IReadOnlyDictionary<int, (string Job, bool IsTank)> partyMembers,
        long fightStartMs,
        long fightEndMs)
    {
        var result = new List<TankVulnApplication>();
        if (debuffEvents == null || debuffEvents.Count == 0)
            return result;

        var rawApplies = new List<(int TargetId, uint StatusId, string Name, string VulnType, long Ts)>();
        var removalsByKey = new Dictionary<(int TargetId, uint StatusId), List<long>>();

        foreach (var ev in debuffEvents)
        {
            if (!ev.TryGetProperty("type", out var typeEl) || !ev.TryGetProperty("timestamp", out var tsEl))
                continue;
            var evType = typeEl.GetString() ?? string.Empty;
            var tid = ev.TryGetProperty("targetID", out var tidEl) && tidEl.TryGetInt32(out var t) ? t : 0;
            if (!partyMembers.TryGetValue(tid, out var role) || !role.IsTank)
                continue;
            if (!ev.TryGetProperty("ability", out var abEl) || !abEl.TryGetProperty("guid", out var guidEl))
                continue;

            var statusId = guidEl.GetUInt32();
            var ts = tsEl.GetInt64();

            if (string.Equals(evType, "removedebuff", StringComparison.OrdinalIgnoreCase))
            {
                var key = (tid, statusId);
                if (!removalsByKey.TryGetValue(key, out var remList))
                {
                    remList = new List<long>();
                    removalsByKey[key] = remList;
                }
                remList.Add(ts);
                continue;
            }

            if (!string.Equals(evType, "applydebuff", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(evType, "applydebuffstack", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(evType, "refreshdebuff", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = abEl.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
            var vulnType = ClassifyTankVulnDebuff(name);
            if (string.IsNullOrEmpty(vulnType))
                continue;

            rawApplies.Add((tid, statusId, name, vulnType, ts));
        }

        foreach (var remList in removalsByKey.Values)
            remList.Sort();

        foreach (var ap in rawApplies)
        {
            double durSec;
            if (removalsByKey.TryGetValue((ap.TargetId, ap.StatusId), out var rems))
            {
                long? matchedRem = null;
                foreach (var r in rems)
                {
                    if (r >= ap.Ts)
                    {
                        matchedRem = r;
                        break;
                    }
                }
                durSec = matchedRem.HasValue
                    ? System.Math.Round((matchedRem.Value - ap.Ts) / 1000.0, 1)
                    : System.Math.Clamp(System.Math.Round((fightEndMs - ap.Ts) / 1000.0, 1), 0.0, 30.0);
            }
            else
            {
                durSec = System.Math.Clamp(System.Math.Round((fightEndMs - ap.Ts) / 1000.0, 1), 0.0, 30.0);
            }

            result.Add(new TankVulnApplication(
                ap.TargetId,
                ap.StatusId,
                ap.Name,
                ap.VulnType,
                ap.Ts - fightStartMs,
                durSec));
        }

        return result;
    }

    public static string ClassifyTankVulnDebuff(string? debuffName)
    {
        if (string.IsNullOrWhiteSpace(debuffName))
            return string.Empty;

        var n = debuffName.Trim();
        if (n.Contains("Damage Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("伤害降低", StringComparison.OrdinalIgnoreCase)
            || n.Contains("衰弱", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Weakness", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Brink of Death", StringComparison.OrdinalIgnoreCase)
            || n.Contains("死而不僵", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Walking Dead", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Bind", StringComparison.OrdinalIgnoreCase)
            || n.Contains("混乱", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        if (n.Contains("Physical Vulnerability Up", StringComparison.OrdinalIgnoreCase)
            || n.Contains("物理受伤加重", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Slashing Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Piercing Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Blunt Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("斩击耐性", StringComparison.OrdinalIgnoreCase)
            || n.Contains("突刺耐性", StringComparison.OrdinalIgnoreCase)
            || n.Contains("打击耐性", StringComparison.OrdinalIgnoreCase))
        {
            return "Physical";
        }

        if (n.Contains("Magic Vulnerability Up", StringComparison.OrdinalIgnoreCase)
            || n.Contains("魔法受伤加重", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Lightning Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Fire Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Ice Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Wind Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Earth Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Water Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Dark Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Light Resistance Down", StringComparison.OrdinalIgnoreCase)
            || n.Contains("属性耐性", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Resistance Down", StringComparison.OrdinalIgnoreCase))
        {
            return "Magic";
        }

        if (n.Contains("Vulnerability Up", StringComparison.OrdinalIgnoreCase)
            || n.Contains("受伤加重", StringComparison.OrdinalIgnoreCase)
            || n.Contains("易伤", StringComparison.OrdinalIgnoreCase))
        {
            return "All";
        }

        return string.Empty;
    }

    private static HashSet<uint> DetectAutoAttackAbilityIds(List<RawDamageHit> hits)
    {
        var ids = new HashSet<uint>();
        foreach (var g in hits.GroupBy(h => h.AbilityId))
        {
            var list = g.ToList();
            var name = list[0].AbilityName;
            var isAutoName = name.Equals("攻击", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Attack", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Shot", StringComparison.OrdinalIgnoreCase);

            if (isAutoName && list.Count >= 10 && !list[0].IsTick)
                ids.Add(g.Key);
        }
        return ids;
    }

    private static AutoAttackProfile BuildAutoAttackProfile(List<RawDamageHit> autoHits)
    {
        if (autoHits.Count == 0)
            return new AutoAttackProfile();

        var ordered = autoHits.OrderBy(h => h.HitRelMs).ToList();
        var tankRaws = ordered.Where(h => h.IsTank).Select(h => (double)h.RawDamage).ToList();
        var allRaws = ordered.Select(h => (double)h.RawDamage).ToList();
        var medRaw = (int)System.Math.Round(Median(tankRaws.Count > 0 ? tankRaws : allRaws));
        var maxRaw = (int)(tankRaws.Count > 0 ? tankRaws.Max() : allRaws.Max());

        var intervals = new List<double>();
        for (var i = 1; i < ordered.Count; i++)
        {
            var diffSec = (ordered[i].HitRelMs - ordered[i - 1].HitRelMs) / 1000.0;
            if (diffSec is >= 0.5 and <= 6.0)
                intervals.Add(diffSec);
        }

        return new AutoAttackProfile
        {
            TotalHits = ordered.Count,
            MedianTankRawDamage = medRaw,
            MaxTankRawDamage = maxRaw,
            AverageIntervalSec = intervals.Count > 0 ? System.Math.Round(intervals.Average(), 2) : 0.0,
        };
    }

    private static DamageAttribute MapDamageAttribute(int abilityType) => abilityType switch
    {
        128 => DamageAttribute.Physical,
        1024 => DamageAttribute.Magic,
        1 or 32 => DamageAttribute.Darkness,
        _ => DamageAttribute.Unknown,
    };

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        if (sorted.Count == 0) return 0;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) * 0.5;
    }

    private static double Percentile(List<double> values, double p)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        var idx = System.Math.Clamp((int)System.Math.Ceiling(p * values.Count) - 1, 0, values.Count - 1);
        return values[idx];
    }
}
