using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using PromeSim.Core.Engine;

namespace PromeSim.Core.Mitigation;

public enum TankbusterStrategy
{
    Auto = 0,
    MtInvuln = 1,
    StInvuln = 2,
    SwapMtFirst = 3,
    SwapStFirst = 4,
    MtMit = 5,
    StMit = 6,
    BothMit = 7,
    BothInvuln = 8,
}

public sealed record LockedMitigationCast(string SkillKey, string MemberLabel, double CastSec);

public sealed record TankbusterClusterOverride(int ClusterId, string Strategy);

public sealed class MitigationSolveOptions
{
    public List<string>? PartyJobs { get; set; }
    public int? SquishyMaxHp { get; set; }
    public int? TankMaxHp { get; set; }
    public double SafetyMarginPct { get; set; } = 0.15;
    public bool IncludeRaidwides { get; set; } = true;
    public bool IncludeTankbusters { get; set; } = true;
    public bool EnableEarlyCastLookahead { get; set; } = true;
    public int MinRaidRawDamageThreshold { get; set; }
    public List<LockedMitigationCast> LockedCasts { get; set; } = new();
    public List<TankbusterClusterOverride> TankbusterOverrides { get; set; } = new();
}

public sealed class ScheduledMitigationCast
{
    public string CastId { get; set; } = string.Empty;
    public double CastSec { get; set; }
    public double EffectiveStartSec { get; set; }
    public double EffectiveEndSec { get; set; }
    public string MemberLabel { get; set; } = string.Empty;
    public string JobCode { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string SkillKey { get; set; } = string.Empty;
    public uint ActionId { get; set; }
    public string SkillName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public double CooldownSec { get; set; }
    public double DurationSec { get; set; }
    public double GcdTax { get; set; }
    public bool IsLocked { get; set; }
    public bool IsEarlyCast { get; set; }
    public double EarlyCastSec { get; set; }
    public int CoveredCheckpointCount { get; set; }
    public List<string> CoveredMechanics { get; set; } = new();
    public string Reason { get; set; } = string.Empty;
}

public sealed class MitigationCheckpointReport
{
    public int Index { get; set; }
    public string Line { get; set; } = "Raid";
    public double SnapshotSec { get; set; }
    public double HitSec { get; set; }
    public string Label { get; set; } = string.Empty;
    public string DamageType { get; set; } = nameof(DamageAttribute.Unknown);
    public string Category { get; set; } = nameof(BossDamageCategory.Raidwide);
    public bool IsScriptedMechanic { get; set; }
    public string ScriptedNote { get; set; } = string.Empty;
    public int RawDamage { get; set; }
    public int EffectiveRawDamage { get; set; }
    public double CombinedMultiplier { get; set; } = 1.0;
    public int ShieldAbsorbed { get; set; }
    public int NetDamage { get; set; }
    public int HpBefore { get; set; }
    public int HpAfter { get; set; }
    public double HpAfterPct { get; set; }
    public string Status { get; set; } = "Safe";
    public List<string> ActiveMitigations { get; set; } = new();
    public List<string> HealingUsed { get; set; } = new();
    public int TankClusterId { get; set; }
    public string TankAssignee { get; set; } = string.Empty;
    public string TankStrategy { get; set; } = string.Empty;
    public bool InflictsTankVuln { get; set; }
    public string TankVulnType { get; set; } = string.Empty;
    public string TankVulnName { get; set; } = string.Empty;
    public double TankVulnDurationSec { get; set; }
    public bool IsVulnViolation { get; set; }
    public string VulnNote { get; set; } = string.Empty;
}

public sealed class TankbusterClusterSummary
{
    public int ClusterId { get; set; }
    public double StartSec { get; set; }
    public double EndSec { get; set; }
    public int HitCount { get; set; }
    public string Label { get; set; } = string.Empty;
    public int MaxRawDamage { get; set; }
    public bool IsDualTankHit { get; set; }
    public string RequestedStrategy { get; set; } = nameof(TankbusterStrategy.Auto);
    public string AppliedStrategy { get; set; } = nameof(TankbusterStrategy.Auto);
    public string WorstStatus { get; set; } = "Safe";
    public bool InflictsTankVuln { get; set; }
    public string TankVulnType { get; set; } = string.Empty;
    public string TankVulnName { get; set; } = string.Empty;
    public double TankVulnDurationSec { get; set; }
    public bool RequiresSwapOrInvuln { get; set; }
}

public sealed class MitigationPlanSummary
{
    public string TimelineId { get; set; } = string.Empty;
    public string TimelineName { get; set; } = string.Empty;
    public int Level { get; set; } = 100;
    public double DurationSec { get; set; }
    public List<string> PartySlots { get; set; } = new();
    public int SquishyMaxHp { get; set; }
    public int TankMaxHp { get; set; }
    public double SafetyMarginPct { get; set; }
    public int TotalRaidCheckpoints { get; set; }
    public int RaidSafeCount { get; set; }
    public int RaidWarningCount { get; set; }
    public int RaidLethalCount { get; set; }
    public int TotalTankCheckpoints { get; set; }
    public int TankSafeCount { get; set; }
    public int TankWarningCount { get; set; }
    public int TankLethalCount { get; set; }
    public int ScriptedMechanicCount { get; set; }
    public int TotalScheduledCasts { get; set; }
    public double HealerGcdTaxCount { get; set; }
    public int EarlyCastCount { get; set; }
    public int MultiWaveDoubleDipCount { get; set; }
    public double ElapsedMs { get; set; }
}

public sealed class MitigationPlanResult
{
    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public MitigationPlanSummary Summary { get; set; } = new();
    public List<ScheduledMitigationCast> Casts { get; set; } = new();
    public List<MitigationCheckpointReport> Checkpoints { get; set; } = new();
    public List<TankbusterClusterSummary> TankClusters { get; set; } = new();

    public static string SerializeJson(MitigationPlanResult result)
        => JsonSerializer.Serialize(result, WriteJsonOptions);

    public static void SaveJsonFile(MitigationPlanResult result, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, SerializeJson(result));
    }
}

public static class MitigationSolver
{
    private static readonly string[] DefaultParty =
        ["WAR", "DRK", "AST", "SCH", "SAM", "RPR", "BRD", "PCT"];

    private sealed class InternalCheckpoint
    {
        public int Index { get; set; }
        public string Line { get; set; } = "Raid";
        public double SnapshotSec { get; set; }
        public double HitSec { get; set; }
        public string Label { get; set; } = string.Empty;
        public string DamageType { get; set; } = nameof(DamageAttribute.Magic);
        public string Category { get; set; } = nameof(BossDamageCategory.Raidwide);
        public int NonTankTargets { get; set; }
        public int RawDamage { get; set; }
        public int EffectiveRawDamage { get; set; }
        public bool IsScripted { get; set; }
        public string ScriptedNote { get; set; } = string.Empty;
        public bool RequiresTankLb3 { get; set; }
        public double ObservedMultiplier { get; set; } = 1.0;
        public int OwnerTankIndex { get; set; } = -1;
        public int TankClusterId { get; set; }
        public string TankAssignee { get; set; } = string.Empty;
        public string TankStrategy { get; set; } = string.Empty;
        public bool AllowInvuln { get; set; } = true;
        public bool ForceInvuln { get; set; }
        public bool InflictsTankVuln { get; set; }
        public string TankVulnType { get; set; } = string.Empty;
        public string TankVulnName { get; set; } = string.Empty;
        public double TankVulnDurationSec { get; set; }
        public bool IsVulnViolation { get; set; }
        public string VulnWarningNote { get; set; } = string.Empty;
        public double DangerScore { get; set; }
        public List<string> HealingUsed { get; } = new();
    }

    private sealed class InternalCast
    {
        public string CastId { get; set; } = string.Empty;
        public PartyMemberSlot Member { get; set; } = default!;
        public MitigationSkillSpec Skill { get; set; } = default!;
        public double CastSec { get; set; }
        public double EffectiveStartSec { get; set; }
        public double EffectiveEndSec { get; set; }
        public int TargetTankIndex { get; set; } = -1;
        public bool IsLocked { get; set; }
        public bool IsEarlyCast { get; set; }
        public double EarlyCastSec { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    private sealed record MemberSkillCandidate(PartyMemberSlot Member, MitigationSkillSpec Skill);

    public static MitigationPlanResult Solve(
        EncounterDamageTimeline timeline,
        MitigationCatalog catalog,
        EncounterProfile? encounter = null,
        MitigationSolveOptions? options = null)
    {
        var sw = Stopwatch.StartNew();
        options ??= new MitigationSolveOptions();

        var level = System.Math.Clamp(timeline.Level > 0 ? timeline.Level : (encounter?.Level ?? 100), 1, 100);
        var squishyMaxHp = options.SquishyMaxHp ?? MitigationCatalog.GetDefaultSquishyHp(level);
        var tankMaxHp = options.TankMaxHp ?? MitigationCatalog.GetDefaultTankHp(level);
        var margin = System.Math.Clamp(options.SafetyMarginPct, 0.01, 0.50);
        var minRaidThreshold = options.MinRaidRawDamageThreshold > 0
            ? options.MinRaidRawDamageThreshold
            : (int)System.Math.Round(squishyMaxHp * 0.12);

        var rawParty = options.PartyJobs is { Count: > 0 }
            ? options.PartyJobs
            : (timeline.PartyJobs is { Count: > 0 } ? timeline.PartyJobs : DefaultParty.ToList());
        var party = MitigationCatalog.BuildPartySlots(rawParty);

        var memberSkills = new List<MemberSkillCandidate>();
        foreach (var member in party)
        {
            foreach (var skill in catalog.GetSkillsForMember(member, level))
                memberSkills.Add(new MemberSkillCandidate(member, skill));
        }

        var raidCheckpoints = options.IncludeRaidwides
            ? BuildRaidCheckpoints(timeline, squishyMaxHp)
            : new List<InternalCheckpoint>();
        var (tankCheckpoints, tankClusters) = options.IncludeTankbusters
            ? BuildTankCheckpoints(timeline, tankMaxHp, party, options.TankbusterOverrides)
            : (new List<InternalCheckpoint>(), new List<TankbusterClusterSummary>());

        var scheduled = new List<InternalCast>();
        var castsByMemberSkill = new Dictionary<(int MemberIndex, string SkillKey), List<InternalCast>>();

        void AddCast(InternalCast cast)
        {
            scheduled.Add(cast);
            var key = (cast.Member.Index, cast.Skill.Key);
            if (!castsByMemberSkill.TryGetValue(key, out var list))
            {
                list = new List<InternalCast>();
                castsByMemberSkill[key] = list;
            }
            list.Add(cast);
            list.Sort((a, b) => a.CastSec.CompareTo(b.CastSec));
        }

        bool CanSchedule(PartyMemberSlot member, MitigationSkillSpec skill, double castSec, double? coverSnapshotSec = null)
        {
            if (castSec < 0 || castSec > timeline.DurationSec + 5.0)
                return false;

            if (encounter != null)
            {
                var castMs = (long)System.Math.Round(castSec * 1000.0);
                if (!encounter.IsPlayerActionable(castMs))
                    return false;

                if (skill.IsTargetDebuff)
                {
                    if (!encounter.IsBossTargetable(castMs))
                        return false;
                    if (coverSnapshotSec.HasValue)
                    {
                        var snapMs = (long)System.Math.Round(coverSnapshotSec.Value * 1000.0);
                        foreach (var dt in encounter.Downtimes)
                        {
                            if (dt.ClearsTargetDebuffs && dt.StartMs >= castMs && dt.StartMs <= snapMs)
                                return false;
                        }
                    }
                }
            }

            if (!castsByMemberSkill.TryGetValue((member.Index, skill.Key), out var existing) || existing.Count == 0)
                return true;

            if (skill.Charges <= 1)
            {
                foreach (var c in existing)
                {
                    if (System.Math.Abs(castSec - c.CastSec) < skill.CooldownSec - 0.05)
                        return false;
                }
                return true;
            }

            // 多充能技能：模拟按时间顺序的充能变化，保证可用层数始终 >= 0
            var times = new List<double>(existing.Count + 1);
            foreach (var c in existing)
                times.Add(c.CastSec);
            times.Add(castSec);
            times.Sort();

            var nextRecharge = new double[skill.Charges];
            for (var i = 0; i < nextRecharge.Length; i++)
                nextRecharge[i] = 0.0;

            foreach (var t in times)
            {
                var readyIdx = -1;
                var earliest = double.MaxValue;
                for (var i = 0; i < nextRecharge.Length; i++)
                {
                    if (nextRecharge[i] <= t + 0.05 && nextRecharge[i] < earliest)
                    {
                        earliest = nextRecharge[i];
                        readyIdx = i;
                    }
                }
                if (readyIdx < 0)
                    return false;
                nextRecharge[readyIdx] = System.Math.Max(t, nextRecharge[readyIdx]) + skill.CooldownSec;
            }
            return true;
        }

        // 0. 先落位用户锁定的技能
        foreach (var locked in options.LockedCasts)
        {
            if (!catalog.TryGetSkill(locked.SkillKey, out var spec))
                continue;
            var member = party.FirstOrDefault(p =>
                string.Equals(p.DisplayLabel, locked.MemberLabel, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.JobCode, MitigationCatalog.NormalizeJobCode(locked.MemberLabel), StringComparison.OrdinalIgnoreCase));
            if (member == null)
                continue;
            if (!CanSchedule(member, spec, locked.CastSec))
                continue;

            AddCast(new InternalCast
            {
                Member = member,
                Skill = spec,
                CastSec = locked.CastSec,
                EffectiveStartSec = locked.CastSec + spec.LeadTimeSec,
                EffectiveEndSec = locked.CastSec + spec.DurationSec,
                IsLocked = true,
                Reason = "用户锁定技能",
            });
        }

        // 辅助计算当前波次所受减伤与护盾
        (double Mult, int Shield, bool HasInvuln, HashSet<string> StackGroups, HashSet<(int, string)> MemberSkillsActive)
            EvaluateCoverage(InternalCheckpoint cp, int targetMaxHp)
        {
            var mult = 1.0;
            var shield = 0;
            var hasInvuln = false;
            var stackGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var activeKeys = new HashSet<(int, string)>();

            foreach (var cast in scheduled)
            {
                if (cp.Line == "Raid" && !string.Equals(cast.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (cp.Line == "Tank" && string.Equals(cast.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase)
                    && cp.OwnerTankIndex >= 0 && cast.Member.Index != cp.OwnerTankIndex)
                    continue;
                if (cp.Line == "Tank" && string.Equals(cast.Skill.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase)
                    && cast.TargetTankIndex >= 0 && cp.OwnerTankIndex >= 0 && cast.TargetTankIndex != cp.OwnerTankIndex)
                    continue;

                if (cp.SnapshotSec < cast.EffectiveStartSec - 0.05 || cp.SnapshotSec > cast.EffectiveEndSec - 0.15)
                    continue;

                activeKeys.Add((cast.Member.Index, cast.Skill.Key));
                if (!string.IsNullOrWhiteSpace(cast.Skill.StackGroup))
                    stackGroups.Add(cast.Skill.StackGroup);

                if (cast.Skill.IsInvuln)
                    hasInvuln = true;

                var mit = cast.Skill.GetMitigationFor(cp.DamageType);
                if (mit > 0)
                    mult *= (1.0 - mit);

                if (cast.Skill.ShieldMaxHpPct > 0 || cast.Skill.ShieldHpAtLv100 > 0)
                    shield += MitigationCatalog.ComputeShieldHp(cast.Skill, targetMaxHp, level);
            }

            return (mult, shield, hasInvuln, stackGroups, activeKeys);
        }

        int EstimateNetDamage(InternalCheckpoint cp, int targetMaxHp)
        {
            if (cp.IsScripted)
                return cp.EffectiveRawDamage;
            var cov = EvaluateCoverage(cp, targetMaxHp);
            if (cov.HasInvuln)
                return 0;
            var mitigated = (int)System.Math.Round(cp.EffectiveRawDamage * cov.Mult);
            return System.Math.Max(0, mitigated - cov.Shield);
        }

        // 1A. Stage 1A: 全团减伤与群体盾排轴 (先处理强制 坦克 LB3，再做 MRV 最受约束优先)
        var lb3LastCastSec = -120.0;
        var lb3Member = party.FirstOrDefault(p => p.Role == "Tank") ?? party.FirstOrDefault();
        if (lb3Member != null)
        {
            var lb3Spec = new MitigationSkillSpec
            {
                Key = "tank_lb3",
                ActionId = 0,
                Name = "坦克 LB3",
                Job = "ALL_TANK",
                MinLevel = 1,
                MaxLevel = 100,
                Scope = "Raid",
                Category = "RaidMit",
                CooldownSec = 120,
                Charges = 1,
                DurationSec = 8,
                LeadTimeSec = 1.5,
                PhysicalMit = 0.80,
                MagicMit = 0.80,
                DarknessMit = 0.80,
                Priority = 5,
            };
            foreach (var cp in raidCheckpoints)
            {
                if (!cp.RequiresTankLb3)
                    continue;
                if (cp.SnapshotSec - lb3LastCastSec < 6.0)
                    continue;
                var castSec = System.Math.Max(0.0, cp.SnapshotSec - lb3Spec.LeadTimeSec);
                lb3LastCastSec = castSec;
                AddCast(new InternalCast
                {
                    Member = lb3Member,
                    Skill = lb3Spec,
                    CastSec = castSec,
                    EffectiveStartSec = castSec + lb3Spec.LeadTimeSec,
                    EffectiveEndSec = castSec + lb3Spec.DurationSec,
                    Reason = $"机制强制 坦克 LB3 (80% 减伤, 实测倍率 {cp.ObservedMultiplier:F2})",
                });
            }
        }

        var maxAllowedRaidHit = (int)System.Math.Floor(squishyMaxHp * (1.0 - margin));
        ComputeRaidDangerScores(raidCheckpoints);

        var sortedRaidTargets = raidCheckpoints
            .Where(c => !c.IsScripted && c.RawDamage >= minRaidThreshold)
            .OrderByDescending(c => c.DangerScore)
            .ToList();

        // Pass 1: 优先仅使用 oGCD (GcdTax == 0); Pass 2: 若仍有单发超出致死线，允许 GCD 盾 (Spreadlo/意气/阳星盾/均衡预后II)
        for (var pass = 0; pass < 2; pass++)
        {
            var allowGcd = pass == 1;
            foreach (var cp in sortedRaidTargets)
            {
                var targetBudget = allowGcd
                    ? maxAllowedRaidHit
                    : (cp.DangerScore > cp.RawDamage * 1.25 ? (int)System.Math.Round(squishyMaxHp * 0.55) : maxAllowedRaidHit);

                for (var iter = 0; iter < 6; iter++)
                {
                    var currentNet = EstimateNetDamage(cp, squishyMaxHp);
                    if (currentNet <= targetBudget)
                        break;

                    var cov = EvaluateCoverage(cp, squishyMaxHp);
                    BestCandidate? best = null;

                    foreach (var cand in memberSkills)
                    {
                        var sk = cand.Skill;
                        if (!string.Equals(sk.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!allowGcd && sk.GcdTax > 0)
                            continue;
                        if (allowGcd && sk.GcdTax <= 0)
                            continue;

                        var mitVal = sk.GetMitigationFor(cp.DamageType);
                        var shieldVal = MitigationCatalog.ComputeShieldHp(sk, squishyMaxHp, level);
                        if (mitVal <= 0 && shieldVal <= 0)
                            continue;

                        if (cov.MemberSkillsActive.Contains((cand.Member.Index, sk.Key)))
                            continue;
                        if (!string.IsNullOrWhiteSpace(sk.StackGroup) && cov.StackGroups.Contains(sk.StackGroup))
                            continue;

                        var latestCast = cp.SnapshotSec - sk.LeadTimeSec;
                        var earliestCast = System.Math.Max(0.0, cp.SnapshotSec - sk.DurationSec + 1.5);
                        if (latestCast < 0 || earliestCast > latestCast)
                            continue;

                        var candidateTimes = BuildCandidateCastTimes(cp, sk, raidCheckpoints, maxAllowedRaidHit, earliestCast, latestCast);
                        foreach (var castSec in candidateTimes)
                        {
                            if (!CanSchedule(cand.Member, sk, castSec, cp.SnapshotSec))
                                continue;

                            var effStart = castSec + sk.LeadTimeSec;
                            var effEnd = castSec + sk.DurationSec;

                            var preventedOnTarget = 0.0;
                            var preventedOnOthers = 0.0;
                            var coveredList = new List<InternalCheckpoint>();

                            foreach (var other in raidCheckpoints)
                            {
                                if (other.IsScripted || other.RawDamage < minRaidThreshold)
                                    continue;
                                if (other.SnapshotSec < effStart - 0.05 || other.SnapshotSec > effEnd - 0.50)
                                    continue;

                                var otherCov = EvaluateCoverage(other, squishyMaxHp);
                                if (!string.IsNullOrWhiteSpace(sk.StackGroup) && otherCov.StackGroups.Contains(sk.StackGroup))
                                    continue;

                                var curNetOther = EstimateNetDamage(other, squishyMaxHp);
                                if (curNetOther <= squishyMaxHp * 0.15)
                                    continue;

                                var afterMit = (int)System.Math.Round(other.EffectiveRawDamage * otherCov.Mult * (1.0 - mitVal));
                                var newNetOther = System.Math.Max(0, afterMit - (otherCov.Shield + shieldVal));
                                var saved = System.Math.Max(0, curNetOther - newNetOther);
                                if (saved <= 0)
                                    continue;

                                coveredList.Add(other);
                                if (other.Index == cp.Index)
                                    preventedOnTarget += saved;
                                else
                                    preventedOnOthers += saved;
                            }

                            if (preventedOnTarget <= 0)
                                continue;

                            // 提前施放 CD 预判加分：若提前施放能使该技能 CD 赶上下一波高危全屏，而最晚施放会错过
                            var earlySavedSec = System.Math.Max(0.0, latestCast - castSec);
                            var earlyBonus = 0.0;
                            InternalCheckpoint? earlyTarget = null;
                            if (options.EnableEarlyCastLookahead && earlySavedSec >= 0.8 && sk.CooldownSec >= 45)
                            {
                                foreach (var future in raidCheckpoints)
                                {
                                    if (future.IsScripted || future.SnapshotSec <= effEnd)
                                        continue;
                                    if (future.RawDamage <= maxAllowedRaidHit)
                                        continue;

                                    var neededBy = future.SnapshotSec - sk.LeadTimeSec;
                                    if (castSec + sk.CooldownSec <= neededBy + 0.05 && latestCast + sk.CooldownSec > neededBy + 0.05)
                                    {
                                        earlyTarget = future;
                                        earlyBonus = future.RawDamage * 0.45;
                                        break;
                                    }
                                }
                            }

                            // 防止用 180s/120s 大招浪费在轻伤害上，也鼓励用 30s/60s 短 CD 技能
                            var costFactor = 1.0 + sk.GcdTax * 4.0 + sk.Priority * 0.018 + (sk.CooldownSec / 120.0) * 0.12;
                            var score = (preventedOnTarget * 1.2 + preventedOnOthers * 0.95 + earlyBonus) / costFactor;

                            if (best == null || score > best.Score)
                            {
                                best = new BestCandidate(
                                    cand.Member,
                                    sk,
                                    castSec,
                                    effStart,
                                    effEnd,
                                    score,
                                    earlyTarget != null,
                                    earlyTarget != null ? earlySavedSec : 0.0,
                                    earlyTarget,
                                    coveredList);
                            }
                        }
                    }

                    if (best == null)
                        break;

                    var reason = BuildRaidCastReason(best);
                    AddCast(new InternalCast
                    {
                        Member = best.Member,
                        Skill = best.Skill,
                        CastSec = best.CastSec,
                        EffectiveStartSec = best.EffectiveStartSec,
                        EffectiveEndSec = best.EffectiveEndSec,
                        IsEarlyCast = best.IsEarlyCast,
                        EarlyCastSec = best.EarlyCastSec,
                        Reason = reason,
                    });
                }
            }
        }

        // 1B. Stage 1B: 死刑减伤排轴（按时间先后逐组解析：易伤必换T或无敌、跨组避易伤、无敌优先、其次 40%+20%+短减伤）
        var maxAllowedTankHit = (int)System.Math.Floor(tankMaxHp * (1.0 - margin));
        var tankMembers = party.Where(p => p.Role == "Tank").ToList();
        if (tankMembers.Count > 0)
        {
            var mtSlot = tankMembers[0];
            var stSlot = tankMembers.Count > 1 ? tankMembers[1] : mtSlot;
            var activeVulns = new List<(int TankIndex, string VulnType, double ExpiresAtSec, string Name)>();
            var lastSingleTankIdx = -1;

            (int TankIndex, string VulnType, double ExpiresAtSec, string Name)? FindActiveVuln(int tankIdx, string damageType, double snapSec)
            {
                for (var vi = activeVulns.Count - 1; vi >= 0; vi--)
                {
                    var v = activeVulns[vi];
                    if (v.TankIndex == tankIdx && v.ExpiresAtSec - 0.05 > snapSec && DoesVulnApply(v.VulnType, damageType))
                        return v;
                }
                return null;
            }

            void RecordVuln(InternalCheckpoint tb)
            {
                if (tb.InflictsTankVuln && tb.TankVulnDurationSec > 0.2 && tb.OwnerTankIndex >= 0)
                    activeVulns.Add((tb.OwnerTankIndex, tb.TankVulnType, tb.HitSec + tb.TankVulnDurationSec, tb.TankVulnName));
            }

            bool TryScheduleInvulnForHits(PartyMemberSlot tank, List<InternalCheckpoint> hits, bool requireCoverAll, HashSet<int> coveredIds)
            {
                if (hits.Count == 0)
                    return false;
                var invulnCand = memberSkills.FirstOrDefault(ms => ms.Member.Index == tank.Index && ms.Skill.IsInvuln);
                if (invulnCand == null)
                    return false;

                var firstSnap = hits[0].SnapshotSec;
                var castSec = System.Math.Max(0.0, firstSnap - invulnCand.Skill.LeadTimeSec);
                var effStart = castSec + invulnCand.Skill.LeadTimeSec;
                var effEnd = castSec + invulnCand.Skill.DurationSec;

                if (requireCoverAll && hits[^1].SnapshotSec > effEnd - 0.30)
                    return false;
                if (!CanSchedule(tank, invulnCand.Skill, castSec))
                    return false;

                var coveredCount = 0;
                foreach (var h in hits)
                {
                    if (h.SnapshotSec >= effStart - 0.05 && h.SnapshotSec <= effEnd - 0.30)
                    {
                        coveredIds.Add(h.Index);
                        coveredCount++;
                    }
                }
                if (coveredCount == 0)
                    return false;

                AddCast(new InternalCast
                {
                    Member = tank,
                    Skill = invulnCand.Skill,
                    CastSec = castSec,
                    EffectiveStartSec = effStart,
                    EffectiveEndSec = effEnd,
                    TargetTankIndex = tank.Index,
                    Reason = coveredCount > 1
                        ? $"死刑无敌→{tank.DisplayLabel} 覆盖 {coveredCount} 连击 ({hits[0].SnapshotSec:F1}s~{hits[^1].SnapshotSec:F1}s)"
                        : $"死刑无敌→{tank.DisplayLabel} ({hits[0].Label})",
                });
                return true;
            }

            void ApplyPersonalMits(InternalCheckpoint tb, PartyMemberSlot targetOwner)
            {
                var sameTankBurstHits = tankCheckpoints.Count(x =>
                    !x.IsScripted
                    && x.SnapshotSec >= tb.SnapshotSec - 4.5
                    && x.SnapshotSec <= tb.SnapshotSec + 6.5
                    && (x.OwnerTankIndex == targetOwner.Index || (x.TankClusterId == tb.TankClusterId && x.OwnerTankIndex < 0)));
                var perHitTargetBudget = sameTankBurstHits >= 2
                    ? System.Math.Min(maxAllowedTankHit, (int)System.Math.Round(tankMaxHp * (1.0 - margin) / System.Math.Min(sameTankBurstHits, 2.25)))
                    : maxAllowedTankHit;

                for (var iter = 0; iter < 8; iter++)
                {
                    var curNet = EstimateNetDamage(tb, tankMaxHp);
                    if (curNet <= perHitTargetBudget)
                        break;

                    var cov = EvaluateCoverage(tb, tankMaxHp);
                    InternalCast? bestTankCast = null;
                    var bestScore = double.MinValue;

                    // 第一轮优先使用 TankSelf / TankSingle (oGCD)；若全用完仍致死或连续多段死刑远超单段预算，才允许紧急借用 oGCD RaidMit
                    for (var pass = 0; pass < 2 && bestTankCast == null; pass++)
                    {
                        var allowRaidEmergency = pass == 1 && (curNet >= tankMaxHp || (sameTankBurstHits >= 2 && curNet > perHitTargetBudget * 1.15));
                        if (pass == 1 && !allowRaidEmergency)
                            break;

                        foreach (var cand in memberSkills)
                        {
                            var sk = cand.Skill;
                            var isOwn = string.Equals(sk.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && cand.Member.Index == targetOwner.Index;
                            var isSingle = string.Equals(sk.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase);
                            var isRaidEmergency = allowRaidEmergency
                                && string.Equals(sk.Scope, "Raid", StringComparison.OrdinalIgnoreCase)
                                && string.Equals(sk.Category, "RaidMit", StringComparison.OrdinalIgnoreCase)
                                && sk.GcdTax <= 0;
                            if (!isOwn && !isSingle && !isRaidEmergency)
                                continue;
                            if (sk.IsInvuln || sk.GcdTax > 0)
                                continue;
                            if (cov.MemberSkillsActive.Contains((cand.Member.Index, sk.Key)))
                                continue;
                            if (isRaidEmergency && !string.IsNullOrWhiteSpace(sk.StackGroup) && cov.StackGroups.Contains(sk.StackGroup))
                                continue;

                            var mitVal = sk.GetMitigationFor(tb.DamageType);
                            var shieldVal = MitigationCatalog.ComputeShieldHp(sk, tankMaxHp, level);
                            if (mitVal <= 0 && shieldVal <= 0)
                                continue;

                            // 换 T 集群保护：若施法坦克自己 12s 内（或同集群后续命中）也要接死刑，不把单保提前交出去
                            if (string.Equals(sk.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase)
                                && cand.Member.Role == "Tank"
                                && cand.Member.Index != targetOwner.Index)
                            {
                                var selfUpcomingTb = tankCheckpoints.Any(x =>
                                    !x.IsScripted
                                    && x.SnapshotSec > tb.SnapshotSec + 0.1
                                    && x.SnapshotSec <= tb.SnapshotSec + System.Math.Min(12.0, sk.CooldownSec - 0.5)
                                    && (x.OwnerTankIndex == cand.Member.Index || (x.TankClusterId == tb.TankClusterId && x.OwnerTankIndex < 0)));
                                if (selfUpcomingTb)
                                    continue;
                            }

                            var castSec = System.Math.Max(0.0, tb.SnapshotSec - sk.LeadTimeSec);
                            if (!CanSchedule(cand.Member, sk, castSec, tb.SnapshotSec))
                                continue;

                            var effStart = castSec + sk.LeadTimeSec;
                            var effEnd = castSec + sk.DurationSec;
                            var afterMit = (int)System.Math.Round(tb.EffectiveRawDamage * cov.Mult * (1.0 - mitVal));
                            var newNet = System.Math.Max(0, afterMit - (cov.Shield + shieldVal));
                            var saved = System.Math.Max(0, curNet - newNet);
                            if (saved <= 0)
                                continue;

                            var multiHitCount = tankCheckpoints.Count(x =>
                                x.OwnerTankIndex == targetOwner.Index && x.SnapshotSec >= effStart - 0.05 && x.SnapshotSec <= effEnd - 0.3);
                            var score = (saved * (1.0 + 0.35 * System.Math.Max(0, multiHitCount - 1))) / (1.0 + sk.Priority * 0.02);

                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestTankCast = new InternalCast
                                {
                                    Member = cand.Member,
                                    Skill = sk,
                                    CastSec = castSec,
                                    EffectiveStartSec = effStart,
                                    EffectiveEndSec = effEnd,
                                    TargetTankIndex = isRaidEmergency ? -1 : targetOwner.Index,
                                    Reason = isRaidEmergency
                                        ? $"死刑紧急团队减伤→{targetOwner.DisplayLabel} ({tb.Label})"
                                        : (multiHitCount > 1
                                            ? $"坦克减伤→{targetOwner.DisplayLabel} 覆盖 {multiHitCount} 次 ({tb.Label})"
                                            : $"坦克死刑减伤→{targetOwner.DisplayLabel} ({tb.Label})"),
                                };
                            }
                        }
                    }

                    if (bestTankCast == null)
                        break;
                    AddCast(bestTankCast);
                }
            }

            var invulnCoveredIds = new HashSet<int>();
            var orderedClusters = tankClusters.OrderBy(c => c.StartSec).ThenBy(c => c.ClusterId).ToList();

            foreach (var cl in orderedClusters)
            {
                var clHits = tankCheckpoints
                    .Where(x => !x.IsScripted && x.TankClusterId == cl.ClusterId)
                    .OrderBy(x => x.SnapshotSec)
                    .ThenBy(x => x.Index)
                    .ToList();
                if (clHits.Count == 0)
                    continue;

                var isAuto = string.Equals(cl.RequestedStrategy, nameof(TankbusterStrategy.Auto), StringComparison.OrdinalIgnoreCase);

                if (!isAuto)
                {
                    // 用户手动指定的打法：尊重用户指派，按各坦分组施加无敌/减伤，并记录真实易伤
                    foreach (var tankGrp in clHits.GroupBy(h => h.OwnerTankIndex))
                    {
                        var owner = party.FirstOrDefault(p => p.Index == tankGrp.Key) ?? mtSlot;
                        var hitsForTank = tankGrp.ToList();
                        if (hitsForTank.Any(h => h.ForceInvuln))
                        {
                            for (var i = 0; i < hitsForTank.Count; i++)
                            {
                                if (invulnCoveredIds.Contains(hitsForTank[i].Index))
                                    continue;
                                TryScheduleInvulnForHits(owner, hitsForTank.Skip(i).ToList(), requireCoverAll: false, invulnCoveredIds);
                            }
                        }

                        foreach (var h in hitsForTank)
                        {
                            if (!invulnCoveredIds.Contains(h.Index))
                                ApplyPersonalMits(h, owner);
                            RecordVuln(h);
                        }
                    }
                    continue;
                }

                if (cl.IsDualTankHit && tankMembers.Count >= 2 && stSlot.Index != mtSlot.Index)
                {
                    // 双坦同吃：先检查同一时刻若为不同属性双点名（如 P5 暗光双翼），且某坦已有对应易伤，则交换双坦目标
                    foreach (var simGrp in clHits.GroupBy(h => System.Math.Round(h.SnapshotSec, 1)))
                    {
                        var pair = simGrp.ToList();
                        if (pair.Count == 2 && pair[0].OwnerTankIndex != pair[1].OwnerTankIndex
                            && !string.Equals(pair[0].DamageType, pair[1].DamageType, StringComparison.OrdinalIgnoreCase))
                        {
                            var h0 = pair[0];
                            var h1 = pair[1];
                            var bad0 = FindActiveVuln(h0.OwnerTankIndex, h0.DamageType, h0.SnapshotSec) != null;
                            var bad1 = FindActiveVuln(h1.OwnerTankIndex, h1.DamageType, h1.SnapshotSec) != null;
                            var swapOk0 = FindActiveVuln(h1.OwnerTankIndex, h0.DamageType, h0.SnapshotSec) == null;
                            var swapOk1 = FindActiveVuln(h0.OwnerTankIndex, h1.DamageType, h1.SnapshotSec) == null;
                            if ((bad0 || bad1) && swapOk0 && swapOk1)
                            {
                                (h0.OwnerTankIndex, h1.OwnerTankIndex) = (h1.OwnerTankIndex, h0.OwnerTankIndex);
                                (h0.TankAssignee, h1.TankAssignee) = (h1.TankAssignee, h0.TankAssignee);
                            }
                        }
                    }

                    var mtInvulned = false;
                    var stInvulned = false;
                    foreach (var tankGrp in clHits.GroupBy(h => h.OwnerTankIndex))
                    {
                        var owner = party.FirstOrDefault(p => p.Index == tankGrp.Key) ?? mtSlot;
                        var hitsForTank = tankGrp.ToList();
                        var needsInvuln = false;

                        // 模拟本坦依次吃下自己的连击，判断是否会在易伤期间吃第二下或单发超致死
                        var simVulnUntil = -1.0;
                        var simVulnType = string.Empty;
                        foreach (var h in hitsForTank)
                        {
                            if (FindActiveVuln(owner.Index, h.DamageType, h.SnapshotSec) != null
                                || (simVulnUntil - 0.05 > h.SnapshotSec && DoesVulnApply(simVulnType, h.DamageType))
                                || EstimateNetDamage(h, tankMaxHp) >= tankMaxHp * 2.4)
                            {
                                needsInvuln = true;
                                break;
                            }
                            if (h.InflictsTankVuln && h.TankVulnDurationSec > 0.2)
                            {
                                simVulnUntil = h.HitSec + h.TankVulnDurationSec;
                                simVulnType = h.TankVulnType;
                            }
                        }

                        if (needsInvuln && TryScheduleInvulnForHits(owner, hitsForTank, requireCoverAll: true, invulnCoveredIds))
                        {
                            if (owner.Index == mtSlot.Index) mtInvulned = true;
                            else stInvulned = true;
                        }
                        else if (needsInvuln && hitsForTank.Count > 1)
                        {
                            // 若单次无敌不能覆盖整组（如超过10s），至少对处于易伤中的命中尝试无敌
                            for (var i = 0; i < hitsForTank.Count; i++)
                            {
                                if (invulnCoveredIds.Contains(hitsForTank[i].Index))
                                    continue;
                                var h = hitsForTank[i];
                                if (FindActiveVuln(owner.Index, h.DamageType, h.SnapshotSec) != null || i > 0 && hitsForTank[0].InflictsTankVuln)
                                {
                                    if (TryScheduleInvulnForHits(owner, hitsForTank.Skip(i).ToList(), requireCoverAll: false, invulnCoveredIds))
                                    {
                                        if (owner.Index == mtSlot.Index) mtInvulned = true;
                                        else stInvulned = true;
                                    }
                                }
                            }
                        }

                        foreach (var h in hitsForTank)
                        {
                            if (!invulnCoveredIds.Contains(h.Index))
                                ApplyPersonalMits(h, owner);
                            RecordVuln(h);
                        }

                        if (hitsForTank.Count >= 2 && hitsForTank.Sum(h => invulnCoveredIds.Contains(h.Index) ? 0 : EstimateNetDamage(h, tankMaxHp)) >= tankMaxHp * 1.55)
                        {
                            if (TryScheduleInvulnForHits(owner, hitsForTank, requireCoverAll: true, invulnCoveredIds)
                                || TryScheduleInvulnForHits(owner, hitsForTank, requireCoverAll: false, invulnCoveredIds))
                            {
                                if (owner.Index == mtSlot.Index) mtInvulned = true;
                                else stInvulned = true;
                            }
                        }
                    }

                    var dualStrat = (mtInvulned && stInvulned) ? nameof(TankbusterStrategy.BothInvuln)
                        : mtInvulned ? nameof(TankbusterStrategy.MtInvuln)
                        : stInvulned ? nameof(TankbusterStrategy.StInvuln)
                        : nameof(TankbusterStrategy.BothMit);
                    cl.AppliedStrategy = dualStrat;
                    foreach (var h in clHits)
                        h.TankStrategy = dualStrat;
                    continue;
                }

                // 单坦死刑（单段或多段连击）
                var firstHit = clHits[0];
                var mtVuln0 = FindActiveVuln(mtSlot.Index, firstHit.DamageType, firstHit.SnapshotSec);
                var stVuln0 = stSlot.Index != mtSlot.Index ? FindActiveVuln(stSlot.Index, firstHit.DamageType, firstHit.SnapshotSec) : mtVuln0;
                var mtClean = mtVuln0 == null;
                var stClean = stSlot.Index != mtSlot.Index && stVuln0 == null;

                PartyMemberSlot preferredTank;
                if (mtClean && !stClean)
                    preferredTank = mtSlot;
                else if (!mtClean && stClean)
                    preferredTank = stSlot;
                else if (mtClean && stClean)
                    preferredTank = (lastSingleTankIdx == mtSlot.Index && stSlot.Index != mtSlot.Index) ? stSlot : mtSlot;
                else
                    preferredTank = (stVuln0 != null && mtVuln0 != null && stVuln0.Value.ExpiresAtSec < mtVuln0.Value.ExpiresAtSec) ? stSlot : mtSlot;

                var secondaryTank = preferredTank.Index == mtSlot.Index ? stSlot : mtSlot;
                var clusterTotalRaw = clHits.Sum(h => h.EffectiveRawDamage);
                var clusterNeedsSpecial = cl.RequiresSwapOrInvuln
                    || firstHit.EffectiveRawDamage >= tankMaxHp * 1.85
                    || (clHits.Count >= 2 && clusterTotalRaw >= tankMaxHp * 2.5)
                    || (!mtClean && !stClean);

                // 优先级 1：附带易伤连击 / 超重死刑 / 双坦均在易伤中 -> 优先由干净坦克用无敌全覆盖整组
                if (clusterNeedsSpecial)
                {
                    PartyMemberSlot? invulnChosen = null;
                    if (TryScheduleInvulnForHits(preferredTank, clHits, requireCoverAll: true, invulnCoveredIds))
                        invulnChosen = preferredTank;
                    else if (secondaryTank.Index != preferredTank.Index && TryScheduleInvulnForHits(secondaryTank, clHits, requireCoverAll: true, invulnCoveredIds))
                        invulnChosen = secondaryTank;

                    if (invulnChosen != null)
                    {
                        var invStrat = invulnChosen.Index == mtSlot.Index
                            ? nameof(TankbusterStrategy.MtInvuln)
                            : nameof(TankbusterStrategy.StInvuln);
                        foreach (var h in clHits)
                        {
                            h.OwnerTankIndex = invulnChosen.Index;
                            h.TankAssignee = invulnChosen.DisplayLabel;
                            h.TankStrategy = invStrat;
                            if (!invulnCoveredIds.Contains(h.Index))
                                ApplyPersonalMits(h, invulnChosen);
                            RecordVuln(h);
                        }
                        cl.AppliedStrategy = invStrat;
                        lastSingleTankIdx = invulnChosen.Index;
                        continue;
                    }
                }

                // 优先级 2：附带易伤的多段连击且无法全无敌 -> Auto 强制自动切换为换 T 各吃（MT→ST 或 ST→MT）
                if (cl.RequiresSwapOrInvuln && stSlot.Index != mtSlot.Index)
                {
                    var swapStrat = preferredTank.Index == mtSlot.Index
                        ? nameof(TankbusterStrategy.SwapMtFirst)
                        : nameof(TankbusterStrategy.SwapStFirst);
                    var prevTank = preferredTank;

                    for (var hIdx = 0; hIdx < clHits.Count; hIdx++)
                    {
                        var h = clHits[hIdx];
                        PartyMemberSlot chosen;
                        if (hIdx == 0)
                        {
                            chosen = preferredTank;
                        }
                        else
                        {
                            var altOfPrev = prevTank.Index == mtSlot.Index ? stSlot : mtSlot;
                            var prevCleanNow = FindActiveVuln(prevTank.Index, h.DamageType, h.SnapshotSec) == null;
                            var altCleanNow = FindActiveVuln(altOfPrev.Index, h.DamageType, h.SnapshotSec) == null;

                            if (!prevCleanNow && altCleanNow)
                                chosen = altOfPrev;
                            else if (prevCleanNow && !altCleanNow)
                                chosen = prevTank;
                            else
                                chosen = altOfPrev;
                        }

                        h.OwnerTankIndex = chosen.Index;
                        h.TankAssignee = chosen.DisplayLabel;
                        h.TankStrategy = swapStrat;

                        ApplyPersonalMits(h, chosen);
                        if (EstimateNetDamage(h, tankMaxHp) >= tankMaxHp)
                            TryScheduleInvulnForHits(chosen, new List<InternalCheckpoint> { h }, requireCoverAll: false, invulnCoveredIds);

                        RecordVuln(h);
                        prevTank = chosen;
                    }

                    cl.AppliedStrategy = swapStrat;
                    lastSingleTankIdx = prevTank.Index;
                    continue;
                }

                // 优先级 3：普通单下或无叠层易伤的连击 -> 分配给干净坦克，减伤覆盖，若仍致死则转交另一位干净坦克
                var activeOwner = preferredTank;
                foreach (var h in clHits)
                {
                    h.OwnerTankIndex = activeOwner.Index;
                    h.TankAssignee = activeOwner.DisplayLabel;
                    ApplyPersonalMits(h, activeOwner);
                }

                var totalClusterNet = clHits.Sum(h => invulnCoveredIds.Contains(h.Index) ? 0 : EstimateNetDamage(h, tankMaxHp));
                var anyLethal = clHits.Any(h => !invulnCoveredIds.Contains(h.Index) && EstimateNetDamage(h, tankMaxHp) >= tankMaxHp)
                    || (clHits.Count >= 2 && totalClusterNet >= tankMaxHp * 1.05);
                if (anyLethal && secondaryTank.Index != activeOwner.Index)
                {
                    var altCleanAll = clHits.All(h => FindActiveVuln(secondaryTank.Index, h.DamageType, h.SnapshotSec) == null);
                    var hasBigMit = memberSkills.Any(ms =>
                        ms.Member.Index == secondaryTank.Index
                        && string.Equals(ms.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase)
                        && !ms.Skill.IsInvuln
                        && ms.Skill.GetMitigationFor(firstHit.DamageType) >= 0.30
                        && CanSchedule(secondaryTank, ms.Skill, System.Math.Max(0.0, firstHit.SnapshotSec - ms.Skill.LeadTimeSec)));
                    if (altCleanAll && hasBigMit)
                    {
                        activeOwner = secondaryTank;
                        foreach (var h in clHits)
                        {
                            h.OwnerTankIndex = activeOwner.Index;
                            h.TankAssignee = activeOwner.DisplayLabel;
                            ApplyPersonalMits(h, activeOwner);
                        }
                    }
                    else
                    {
                        // 减伤全交完仍致命，尝试当前或另一位干净坦开无敌兜底
                        if (!TryScheduleInvulnForHits(activeOwner, clHits, requireCoverAll: false, invulnCoveredIds) && altCleanAll)
                        {
                            if (TryScheduleInvulnForHits(secondaryTank, clHits, requireCoverAll: false, invulnCoveredIds))
                            {
                                activeOwner = secondaryTank;
                                foreach (var h in clHits)
                                {
                                    h.OwnerTankIndex = activeOwner.Index;
                                    h.TankAssignee = activeOwner.DisplayLabel;
                                }
                            }
                        }
                    }
                }

                var usedInvuln = clHits.Any(h => invulnCoveredIds.Contains(h.Index));
                var finalStrat = usedInvuln
                    ? (activeOwner.Index == mtSlot.Index ? nameof(TankbusterStrategy.MtInvuln) : nameof(TankbusterStrategy.StInvuln))
                    : (activeOwner.Index == mtSlot.Index ? nameof(TankbusterStrategy.MtMit) : nameof(TankbusterStrategy.StMit));
                cl.AppliedStrategy = finalStrat;
                foreach (var h in clHits)
                {
                    h.TankStrategy = finalStrat;
                    RecordVuln(h);
                }
                lastSingleTankIdx = activeOwner.Index;
            }
        }

        // 2. Stage 2: 按时间正序做全团连续血线仿真与自动排奶
        var reports = new List<MitigationCheckpointReport>(raidCheckpoints.Count + tankCheckpoints.Count);
        var raidSafe = 0;
        var raidWarn = 0;
        var raidLethal = 0;
        var scriptedCount = 0;

        var hp = squishyMaxHp;
        var prevHitSec = 0.0;
        var minSafetyHp = (int)System.Math.Ceiling(squishyMaxHp * margin);

        // 预先统计全团已排减伤技能顺带提供的 HoT / 即时奶量
        var scheduledHealEvents = new List<(double TimeSec, int HealAmount, string Label)>();
        foreach (var c in scheduled)
        {
            if (!string.Equals(c.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
                continue;
            var instant = MitigationCatalog.ComputeHealHp(c.Skill, level);
            var hot = MitigationCatalog.ComputeHotTotalHp(c.Skill, level);
            if (instant > 0)
                scheduledHealEvents.Add((c.CastSec + 0.8, instant, $"{c.Member.JobCode}:{c.Skill.Name}"));
            if (hot > 0)
                scheduledHealEvents.Add((System.Math.Min(timeline.DurationSec, c.CastSec + c.Skill.DurationSec * 0.5), hot, $"{c.Member.JobCode}:{c.Skill.Name}(HoT)"));
        }

        for (var cpIdx = 0; cpIdx < raidCheckpoints.Count; cpIdx++)
        {
            var cp = raidCheckpoints[cpIdx];
            var dt = System.Math.Max(0.0, cp.HitSec - prevHitSec);
            var passiveRegen = (int)System.Math.Round(squishyMaxHp * 0.01 * (dt / 3.0));
            hp = System.Math.Min(squishyMaxHp, hp + passiveRegen);

            foreach (var he in scheduledHealEvents)
            {
                if (he.TimeSec > prevHitSec && he.TimeSec <= cp.HitSec)
                {
                    hp = System.Math.Min(squishyMaxHp, hp + he.HealAmount);
                    cp.HealingUsed.Add($"{he.Label}(+{he.HealAmount / 1000.0:F0}k)");
                }
            }

            var cov = EvaluateCoverage(cp, squishyMaxHp);
            var shield = cp.IsScripted ? 0 : cov.Shield;
            var netDmg = cp.IsScripted
                ? cp.EffectiveRawDamage
                : System.Math.Max(0, (int)System.Math.Round(cp.EffectiveRawDamage * cov.Mult) - shield);

            // 前瞻 4.5s 内的连续高频判定，避免多段连击在中间来不及读条抬血
            var lookaheadBurstNet = netDmg;
            for (var nx = cpIdx + 1; nx < raidCheckpoints.Count; nx++)
            {
                var nextCp = raidCheckpoints[nx];
                if (nextCp.IsScripted || nextCp.HitSec - cp.HitSec > 4.5)
                    break;
                var nextCov = EvaluateCoverage(nextCp, squishyMaxHp);
                var nextNet = System.Math.Max(0, (int)System.Math.Round(nextCp.EffectiveRawDamage * nextCov.Mult) - nextCov.Shield);
                lookaheadBurstNet += nextNet;
            }

            // 若预计吃下本波(及 2.5s 内连击)后血量低于安全线且当前血量不满，自动排入 oGCD / GCD 群奶抬血
            if (!cp.IsScripted && hp + shield - lookaheadBurstNet < minSafetyHp && hp < squishyMaxHp)
            {
                for (var healPass = 0; healPass < 2; healPass++)
                {
                    var allowGcdHeal = healPass == 1;
                    for (var hIter = 0; hIter < 4; hIter++)
                    {
                        if (hp + shield - lookaheadBurstNet >= minSafetyHp || hp >= squishyMaxHp)
                            break;

                        MemberSkillCandidate? bestHeal = null;
                        var bestHealScore = double.MinValue;
                        var bestCastSec = 0.0;

                        foreach (var cand in memberSkills)
                        {
                            var sk = cand.Skill;
                            if (!string.Equals(sk.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (sk.Category is not ("RaidHealOgcd" or "RaidHealGcd")
                                && !(allowGcdHeal && sk.Category == "RaidShield" && sk.GcdTax > 0))
                                continue;
                            if (!allowGcdHeal && sk.GcdTax > 0)
                                continue;
                            if (allowGcdHeal && sk.GcdTax <= 0)
                                continue;

                            var healVal = MitigationCatalog.ComputeHealHp(sk, level) + MitigationCatalog.ComputeHotTotalHp(sk, level);
                            if (healVal <= 0)
                                continue;

                            var castSec = System.Math.Max(0.0, cp.HitSec - System.Math.Max(1.0, sk.LeadTimeSec));
                            if (castSec <= prevHitSec - 5.0 && sk.LeadTimeSec < 5.0)
                                castSec = System.Math.Max(0.0, prevHitSec + 0.5);
                            // 若该时段已有同技能（例如连续 GCD 群奶），往前回退一个 CD/GCD 寻找空档
                            while (castSec >= System.Math.Max(0.0, prevHitSec + 0.1) && !CanSchedule(cand.Member, sk, castSec))
                            {
                                if (sk.CooldownSec > 10.0)
                                    break;
                                castSec -= System.Math.Max(2.5, sk.CooldownSec);
                            }
                            if (!CanSchedule(cand.Member, sk, castSec))
                                continue;

                            var score = healVal / (1.0 + sk.GcdTax * 5.0 + sk.Priority * 0.03 + (sk.CooldownSec / 180.0) * 0.35);
                            if (score > bestHealScore)
                            {
                                bestHealScore = score;
                                bestHeal = cand;
                                bestCastSec = castSec;
                            }
                        }

                        if (bestHeal == null)
                            break;

                        var healAmount = MitigationCatalog.ComputeHealHp(bestHeal.Skill, level)
                            + MitigationCatalog.ComputeHotTotalHp(bestHeal.Skill, level)
                            + (bestHeal.Skill.GcdTax > 0 ? MitigationCatalog.ComputeShieldHp(bestHeal.Skill, squishyMaxHp, level) : 0);
                        hp = System.Math.Min(squishyMaxHp, hp + healAmount);
                        cp.HealingUsed.Add($"{bestHeal.Member.JobCode}:{bestHeal.Skill.Name}(+{healAmount / 1000.0:F0}k)");

                        AddCast(new InternalCast
                        {
                            Member = bestHeal.Member,
                            Skill = bestHeal.Skill,
                            CastSec = bestCastSec,
                            EffectiveStartSec = bestCastSec + bestHeal.Skill.LeadTimeSec,
                            EffectiveEndSec = bestCastSec + bestHeal.Skill.DurationSec,
                            Reason = bestHeal.Skill.GcdTax > 0
                                ? $"GCD 群奶补足血线 ({cp.Label})"
                                : $"oGCD 群奶抬血 ({cp.Label})",
                        });
                    }
                }
            }

            var hpBefore = hp;
            var hpAfter = System.Math.Min(squishyMaxHp, hp + shield - netDmg);
            var hpAfterPct = hpAfter * 100.0 / squishyMaxHp;

            string status;
            if (cp.IsScripted)
            {
                status = "Scripted";
                scriptedCount++;
            }
            else if (hpAfter <= 0)
            {
                status = "Lethal";
                raidLethal++;
            }
            else if (hpAfter < minSafetyHp)
            {
                status = "Warning";
                raidWarn++;
            }
            else
            {
                status = "Safe";
                raidSafe++;
            }

            var activeMits = scheduled
                .Where(c => string.Equals(c.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase)
                    && cp.SnapshotSec >= c.EffectiveStartSec - 0.05
                    && cp.SnapshotSec <= c.EffectiveEndSec - 0.15
                    && (c.Skill.GetMitigationFor(cp.DamageType) > 0 || c.Skill.ShieldMaxHpPct > 0 || c.Skill.ShieldHpAtLv100 > 0))
                .Select(c => $"{c.Member.JobCode}:{c.Skill.Name}")
                .ToList();

            reports.Add(new MitigationCheckpointReport
            {
                Index = cp.Index,
                Line = "Raid",
                SnapshotSec = cp.SnapshotSec,
                HitSec = cp.HitSec,
                Label = cp.Label,
                DamageType = cp.DamageType,
                Category = cp.Category,
                IsScriptedMechanic = cp.IsScripted,
                ScriptedNote = cp.ScriptedNote,
                RawDamage = cp.RawDamage,
                EffectiveRawDamage = cp.EffectiveRawDamage,
                CombinedMultiplier = System.Math.Round(cov.Mult, 3),
                ShieldAbsorbed = shield,
                NetDamage = netDmg,
                HpBefore = hpBefore,
                HpAfter = hpAfter,
                HpAfterPct = System.Math.Round(hpAfterPct, 1),
                Status = status,
                ActiveMitigations = activeMits,
                HealingUsed = cp.HealingUsed.ToList(),
            });

            hp = hpAfter <= 0 ? (int)(squishyMaxHp * 0.5) : hpAfter;
            prevHitSec = cp.HitSec;
        }

        // 坦克线连续血量仿真（按坦克分槽追踪真实掉血、可消耗盾池、段间自然与技能回血、单保插空抬血、真实易伤状态追踪）
        var tankSafe = 0;
        var tankWarn = 0;
        var tankLethal = 0;
        var minTankSafety = (int)System.Math.Ceiling(tankMaxHp * margin);
        var activeEvalVulns = new List<(int TankIndex, string VulnType, double ExpiresAtSec, string Name)>();
        var orderedTankCheckpoints = tankCheckpoints.OrderBy(x => x.HitSec).ThenBy(x => x.Index).ToList();

        var tankHp = new Dictionary<int, int>();
        var tankPrevHitSec = new Dictionary<int, double>();
        var remainingShieldByCast = new Dictionary<(int CastIdx, int TankIdx), int>();
        var consumedBuiltInHealCast = new HashSet<(int CastIdx, int TankIdx)>();

        // 收集全团线已排入的 Raid 即时治疗/HoT，供后续坦克段间血线恢复参考
        var raidHealEventsForTanks = new List<(double TimeSec, double EndSec, int InstantAmount, int HotTotalAmount, string Label)>();
        foreach (var c in scheduled)
        {
            if (!string.Equals(c.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
                continue;
            var instant = MitigationCatalog.ComputeHealHp(c.Skill, level);
            var hot = MitigationCatalog.ComputeHotTotalHp(c.Skill, level);
            if (instant > 0 || hot > 0)
            {
                raidHealEventsForTanks.Add((
                    c.CastSec + 0.8,
                    System.Math.Min(timeline.DurationSec, c.CastSec + System.Math.Max(1.0, c.Skill.DurationSec)),
                    instant,
                    hot,
                    $"{c.Member.JobCode}:{c.Skill.Name}"));
            }
        }

        for (var tbIdx = 0; tbIdx < orderedTankCheckpoints.Count; tbIdx++)
        {
            var tb = orderedTankCheckpoints[tbIdx];
            var tankKey = tb.OwnerTankIndex;
            var prevSec = tankPrevHitSec.TryGetValue(tankKey, out var ps) ? ps : -100.0;
            var dt = prevSec < -50.0 ? 999.0 : System.Math.Max(0.0, tb.HitSec - prevSec);

            var tbHeals = new List<string>();
            int tHp;
            if (dt >= 12.0)
            {
                // 两次独立死刑间隔 >= 12s，默认自然回满至满血
                tHp = tankMaxHp;
            }
            else
            {
                tHp = tankHp.TryGetValue(tankKey, out var curHp) ? curHp : tankMaxHp;

                // 1) 段间基础自然/小仙女/贤炮/1-2-3 战续恢复 (~1.2% MaxHP/s)
                var ambientHeal = (int)System.Math.Round(tankMaxHp * 0.012 * dt);
                if (ambientHeal > 0 && tHp < tankMaxHp)
                    tHp = System.Math.Min(tankMaxHp, tHp + ambientHeal);

                // 2) 全团线刚好落在此间隙内的群奶 / HoT
                foreach (var rh in raidHealEventsForTanks)
                {
                    if (rh.InstantAmount > 0 && rh.TimeSec > prevSec && rh.TimeSec <= tb.HitSec && tHp < tankMaxHp)
                    {
                        tHp = System.Math.Min(tankMaxHp, tHp + rh.InstantAmount);
                        tbHeals.Add($"{rh.Label}(+{rh.InstantAmount / 1000.0:F0}k 团奶)");
                    }
                    if (rh.HotTotalAmount > 0 && rh.EndSec > prevSec && rh.TimeSec < tb.HitSec && tHp < tankMaxHp)
                    {
                        var overlap = System.Math.Min(tb.HitSec, rh.EndSec) - System.Math.Max(prevSec, rh.TimeSec);
                        var dur = System.Math.Max(1.0, rh.EndSec - rh.TimeSec);
                        if (overlap > 0.2)
                        {
                            var hotPart = (int)System.Math.Round(rh.HotTotalAmount * (overlap / dur));
                            if (hotPart > 0)
                                tHp = System.Math.Min(tankMaxHp, tHp + hotPart);
                        }
                    }
                }

                // 3) 覆盖当前窗口的坦克自回/单奶 HoT（极光/以太契约/泰然自若/圣盾阵/河流神之瓶/苏生之炎）
                foreach (var c in scheduled)
                {
                    if (!string.Equals(c.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(c.Skill.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (string.Equals(c.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && c.Member.Index != tankKey)
                        continue;
                    if (string.Equals(c.Skill.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase) && c.TargetTankIndex >= 0 && c.TargetTankIndex != tankKey)
                        continue;

                    var hotTotal = MitigationCatalog.ComputeHotTotalHp(c.Skill, level);
                    if (hotTotal <= 0)
                        continue;
                    var hotStart = c.CastSec + 0.5;
                    var hotEnd = c.CastSec + System.Math.Max(1.0, c.Skill.DurationSec);
                    if (hotEnd > prevSec && hotStart < tb.HitSec && tHp < tankMaxHp)
                    {
                        var overlap = System.Math.Min(tb.HitSec, hotEnd) - System.Math.Max(prevSec, hotStart);
                        var dur = System.Math.Max(1.0, hotEnd - hotStart);
                        if (overlap > 0.2)
                        {
                            var hotPart = (int)System.Math.Round(hotTotal * (overlap / dur));
                            if (hotPart > 0)
                                tHp = System.Math.Min(tankMaxHp, tHp + hotPart);
                        }
                    }
                }

                // 4) TankPersonal 附带的一次性即时回血（如刚玉余韵 36k / 暗影卫 45k / 原初血气 35k / 生命回生法 25k / 白牛 32k / 擢升 28k）
                for (var ci = 0; ci < scheduled.Count; ci++)
                {
                    if (tHp >= tankMaxHp)
                        break;
                    var c = scheduled[ci];
                    if (c.Skill.Category == "TankHealOgcd")
                        continue;
                    if (string.Equals(c.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (string.Equals(c.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && c.Member.Index != tankKey)
                        continue;
                    if (string.Equals(c.Skill.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase) && c.TargetTankIndex >= 0 && c.TargetTankIndex != tankKey)
                        continue;
                    if (tb.SnapshotSec < c.EffectiveStartSec - 0.05 || tb.SnapshotSec > c.EffectiveEndSec - 0.15)
                        continue;
                    if (consumedBuiltInHealCast.Contains((ci, tankKey)))
                        continue;

                    var builtInHeal = MitigationCatalog.ComputeHealHp(c.Skill, level);
                    if (builtInHeal > 0)
                    {
                        consumedBuiltInHealCast.Add((ci, tankKey));
                        tHp = System.Math.Min(tankMaxHp, tHp + builtInHeal);
                        tbHeals.Add($"{c.Member.JobCode}:{c.Skill.Name}(+{builtInHeal / 1000.0:F0}k)");
                    }
                }
            }

            var cov = EvaluateCoverage(tb, tankMaxHp);
            var invulnKeepsHp = cov.HasInvuln && scheduled.Any(c =>
                c.Skill.IsInvuln
                && c.Skill.Key == "pld_hallowed_ground"
                && (c.Member.Index == tankKey || c.TargetTankIndex == tankKey)
                && tb.SnapshotSec >= c.EffectiveStartSec - 0.05
                && tb.SnapshotSec <= c.EffectiveEndSec - 0.15);

            (int TankIndex, string VulnType, double ExpiresAtSec, string Name)? matchedVuln = null;
            for (var vi = activeEvalVulns.Count - 1; vi >= 0; vi--)
            {
                var v = activeEvalVulns[vi];
                if (v.TankIndex == tb.OwnerTankIndex && v.ExpiresAtSec - 0.05 > tb.SnapshotSec && DoesVulnApply(v.VulnType, tb.DamageType))
                {
                    matchedVuln = v;
                    break;
                }
            }

            // 可消耗单盾/团盾池：同一施法提供的护盾在多段连击中只能消耗一次，未耗尽的余量才会结转到下一段
            int ConsumeCoveringShields(int rawMitigatedDamage)
            {
                if (tb.IsScripted || cov.HasInvuln || rawMitigatedDamage <= 0)
                    return 0;

                var absorbedTotal = 0;
                var dmgLeft = rawMitigatedDamage;
                for (var ci = 0; ci < scheduled.Count && dmgLeft > 0; ci++)
                {
                    var c = scheduled[ci];
                    if (string.Equals(c.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && c.Member.Index != tankKey)
                        continue;
                    if (string.Equals(c.Skill.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase) && c.TargetTankIndex >= 0 && c.TargetTankIndex != tankKey)
                        continue;
                    if (tb.SnapshotSec < c.EffectiveStartSec - 0.05 || tb.SnapshotSec > c.EffectiveEndSec - 0.15)
                        continue;

                    var fullShield = MitigationCatalog.ComputeShieldHp(c.Skill, tankMaxHp, level);
                    if (fullShield <= 0)
                        continue;

                    var poolKey = (ci, tankKey);
                    if (!remainingShieldByCast.TryGetValue(poolKey, out var rem))
                        rem = fullShield;

                    if (rem <= 0)
                        continue;

                    var used = System.Math.Min(rem, dmgLeft);
                    remainingShieldByCast[poolKey] = rem - used;
                    absorbedTotal += used;
                    dmgLeft -= used;
                }
                return absorbedTotal;
            }

            int mitigatedPreShield;
            if (tb.IsScripted)
            {
                mitigatedPreShield = tb.EffectiveRawDamage;
            }
            else if (cov.HasInvuln)
            {
                mitigatedPreShield = 0;
                if (matchedVuln != null)
                    tb.VulnWarningNote = $"无敌免疫易伤 ({matchedVuln.Value.Name})";
            }
            else if (matchedVuln != null)
            {
                tb.IsVulnViolation = true;
                tb.VulnWarningNote = $"易伤致死：{matchedVuln.Value.Name} 未消退期间重复吃死刑（需换T或无敌）";
                var vulnRaw = tb.EffectiveRawDamage * 5;
                mitigatedPreShield = System.Math.Max(tankMaxHp + 1, (int)System.Math.Round(vulnRaw * cov.Mult));
            }
            else
            {
                mitigatedPreShield = (int)System.Math.Round(tb.EffectiveRawDamage * cov.Mult);
            }

            var shieldUsed = ConsumeCoveringShields(mitigatedPreShield);
            var netDmg = tb.IsScripted
                ? tb.EffectiveRawDamage
                : (cov.HasInvuln ? 0 : System.Math.Max(0, mitigatedPreShield - shieldUsed));

            // 5) 段间/战前主动插空单保抬血与预盾（Pass 0 仅在残血时用 oGCD 抬血；Pass 1 在仍致死/危险时允许 GCD 单奶或战前单盾）
            if (!tb.IsScripted && !cov.HasInvuln && !tb.IsVulnViolation && tHp - netDmg < minTankSafety)
            {
                var maxOgcdWeaves = dt < 12.0 ? System.Math.Max(1, (int)System.Math.Floor(dt / 0.8)) : 0;
                var maxGcdWeaves = dt < 12.0 ? System.Math.Max(1, (int)System.Math.Floor(dt / 2.4)) : 1;
                var gapWeaveCount = new Dictionary<(int MemberIdx, bool IsGcd), int>();

                for (var healPass = 0; healPass < 2; healPass++)
                {
                    var allowGcdSingle = healPass == 1;
                    if (!allowGcdSingle && (dt >= 12.0 || tHp >= tankMaxHp))
                        continue;
                    if (allowGcdSingle && dt < 1.8)
                        continue;

                    for (var gIter = 0; gIter < 4; gIter++)
                    {
                        if (tHp - netDmg >= minTankSafety)
                            break;

                        MemberSkillCandidate? bestGapHeal = null;
                        var bestGapScore = double.MinValue;
                        var bestGapCastSec = 0.0;
                        var bestGapAmt = 0;

                        foreach (var cand in memberSkills)
                        {
                            var sk = cand.Skill;
                            if (!allowGcdSingle && sk.Category != "TankHealOgcd")
                                continue;
                            if (allowGcdSingle && sk.Category != "TankHealGcd")
                                continue;
                            var isOwn = string.Equals(sk.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && cand.Member.Index == tb.OwnerTankIndex;
                            var isSingle = string.Equals(sk.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase);
                            if (!isOwn && !isSingle)
                                continue;

                            var instant = MitigationCatalog.ComputeHealHp(sk, level);
                            var hot = MitigationCatalog.ComputeHotTotalHp(sk, level);
                            var shieldGcd = allowGcdSingle ? MitigationCatalog.ComputeShieldHp(sk, tankMaxHp, level) : 0;

                            // 满血状态只允许加单盾（鼓舞/均衡诊断），不浪费纯治疗
                            if (tHp >= tankMaxHp && shieldGcd <= 0)
                                continue;

                            var limitInGap = allowGcdSingle
                                ? (sk.LeadTimeSec <= 0.8 ? 1 + System.Math.Max(0, (int)System.Math.Floor((dt - 0.35) / 2.5)) : maxGcdWeaves)
                                : maxOgcdWeaves;
                            var usedInGap = gapWeaveCount.TryGetValue((cand.Member.Index, allowGcdSingle), out var gc) ? gc : 0;
                            if (usedInGap >= limitInGap)
                                continue;

                            var stepSec = allowGcdSingle ? 2.5 : 0.70;
                            var latestValidCast = tb.HitSec - (allowGcdSingle ? sk.LeadTimeSec : 0.25);
                            var earliestGapCast = dt >= 12.0 ? tb.HitSec - sk.LeadTimeSec - 1.5 : prevSec + (allowGcdSingle && sk.LeadTimeSec <= 0.8 ? 0.30 : 0.55);
                            var castSec = System.Math.Min(latestValidCast, earliestGapCast + usedInGap * stepSec);
                            if (castSec < 0 || (dt < 12.0 && castSec <= prevSec + 0.15) || castSec > tb.HitSec - 0.15)
                                continue;
                            if (!CanSchedule(cand.Member, sk, castSec))
                            {
                                if (latestValidCast > castSec + 0.05 && CanSchedule(cand.Member, sk, latestValidCast))
                                    castSec = latestValidCast;
                                else
                                    continue;
                            }

                            var remainingWindow = System.Math.Max(0.2, tb.HitSec - castSec);
                            var effectiveHot = hot > 0
                                ? (int)System.Math.Round(hot * System.Math.Min(1.0, remainingWindow / System.Math.Max(1.0, sk.DurationSec)))
                                : 0;
                            var healApplied = tHp < tankMaxHp ? System.Math.Min(tankMaxHp - tHp, instant + effectiveHot) : 0;
                            var effectiveAmt = healApplied + shieldGcd;
                            if (effectiveAmt <= 0)
                                continue;

                            var score = effectiveAmt / (1.0 + sk.GcdTax * 4.0 + sk.Priority * 0.02 + (sk.CooldownSec / 180.0) * 0.40);
                            if (score > bestGapScore)
                            {
                                bestGapScore = score;
                                bestGapHeal = cand;
                                bestGapCastSec = castSec;
                                bestGapAmt = effectiveAmt;
                            }
                        }

                        if (bestGapHeal == null)
                            break;

                        var shieldPart = allowGcdSingle ? MitigationCatalog.ComputeShieldHp(bestGapHeal.Skill, tankMaxHp, level) : 0;
                        var healPart = System.Math.Max(0, bestGapAmt - shieldPart);
                        if (healPart > 0)
                            tHp = System.Math.Min(tankMaxHp, tHp + healPart);
                        if (shieldPart > 0)
                        {
                            shieldUsed += shieldPart;
                            netDmg = System.Math.Max(0, netDmg - shieldPart);
                        }
                        var kGap = (bestGapHeal.Member.Index, allowGcdSingle);
                        gapWeaveCount[kGap] = (gapWeaveCount.TryGetValue(kGap, out var curGc) ? curGc : 0) + 1;
                        tbHeals.Add($"{bestGapHeal.Member.JobCode}:{bestGapHeal.Skill.Name}(+{bestGapAmt / 1000.0:F0}k {(allowGcdSingle ? (shieldPart > 0 && healPart == 0 ? "战前单盾" : "GCD单奶") : "间歇抬血")})");
                        AddCast(new InternalCast
                        {
                            Member = bestGapHeal.Member,
                            Skill = bestGapHeal.Skill,
                            CastSec = bestGapCastSec,
                            EffectiveStartSec = bestGapCastSec + bestGapHeal.Skill.LeadTimeSec,
                            EffectiveEndSec = bestGapCastSec + bestGapHeal.Skill.DurationSec,
                            TargetTankIndex = tb.OwnerTankIndex,
                            Reason = allowGcdSingle
                                ? $"死刑段间/战前 GCD 单保 ({tb.Label})"
                                : $"连续死刑段间单奶抬血 ({tb.Label})",
                        });
                    }
                }
            }

            var hpBefore = tHp;
            var hpAfter = cov.HasInvuln ? (invulnKeepsHp ? hpBefore : 1) : (hpBefore - netDmg);
            var hpAfterPct = hpAfter * 100.0 / tankMaxHp;

            string status;
            if (tb.IsScripted)
            {
                status = "Scripted";
                scriptedCount++;
            }
            else if (tb.IsVulnViolation || (!cov.HasInvuln && hpAfter <= 0))
            {
                status = "Lethal";
                tankLethal++;
            }
            else if (!cov.HasInvuln && hpAfter < minTankSafety)
            {
                status = "Warning";
                tankWarn++;
            }
            else
            {
                status = "Safe";
                tankSafe++;
            }

            if (tb.InflictsTankVuln && tb.TankVulnDurationSec > 0.2 && tb.OwnerTankIndex >= 0)
                activeEvalVulns.Add((tb.OwnerTankIndex, tb.TankVulnType, tb.HitSec + tb.TankVulnDurationSec, tb.TankVulnName));

            tankHp[tankKey] = hpAfter <= 0 ? (int)(tankMaxHp * 0.5) : hpAfter;
            tankPrevHitSec[tankKey] = tb.HitSec;

            var activeMits = scheduled
                .Where(c => (string.Equals(c.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase)
                        || (string.Equals(c.Skill.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && c.Member.Index == tb.OwnerTankIndex)
                        || (string.Equals(c.Skill.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase) && (c.TargetTankIndex < 0 || c.TargetTankIndex == tb.OwnerTankIndex)))
                    && tb.SnapshotSec >= c.EffectiveStartSec - 0.05
                    && tb.SnapshotSec <= c.EffectiveEndSec - 0.15)
                .Select(c => $"{c.Member.JobCode}:{c.Skill.Name}")
                .ToList();

            // 集群结束后的无敌/残血擦屁股单奶：若本坦 12s 内还有下一段死刑（尤其多段无敌连击），延迟到最后一段吃完再放天赐/单奶
            var hasNextSameTankHit = orderedTankCheckpoints
                .Skip(tbIdx + 1)
                .Any(nx => !nx.IsScripted && nx.OwnerTankIndex == tankKey && nx.HitSec - tb.HitSec < 12.0);
            if (!tb.IsScripted && !hasNextSameTankHit && ((cov.HasInvuln && !invulnKeepsHp) || hpAfter < tankMaxHp * 0.45))
            {
                var healCastSec = System.Math.Min(timeline.DurationSec, tb.HitSec + 1.0);
                var alreadyHealedRecently = scheduled.Any(c =>
                    c.Skill.Category == "TankHealOgcd"
                    && c.TargetTankIndex == tb.OwnerTankIndex
                    && System.Math.Abs(c.CastSec - healCastSec) <= 5.0);

                if (!alreadyHealedRecently)
                {
                    MemberSkillCandidate? bestTbHeal = null;
                    var bestTbHealScore = double.MinValue;
                    foreach (var cand in memberSkills)
                    {
                        var sk = cand.Skill;
                        if (sk.Category != "TankHealOgcd")
                            continue;
                        var isOwn = string.Equals(sk.Scope, "TankSelf", StringComparison.OrdinalIgnoreCase) && cand.Member.Index == tb.OwnerTankIndex;
                        var isSingle = string.Equals(sk.Scope, "TankSingle", StringComparison.OrdinalIgnoreCase);
                        if (!isOwn && !isSingle)
                            continue;
                        if (!CanSchedule(cand.Member, sk, healCastSec))
                            continue;

                        var healVal = MitigationCatalog.ComputeHealHp(sk, level) + MitigationCatalog.ComputeHotTotalHp(sk, level);
                        if (healVal <= 0)
                            continue;

                        // 无敌后优先用天赐/先天禀赋/泰然自若等大单奶
                        var invulnBonus = cov.HasInvuln && sk.Key is "whm_benediction" or "ast_essential_dignity" or "war_equilibrium" ? 1.5 : 1.0;
                        var score = (healVal * invulnBonus) / (1.0 + sk.Priority * 0.02);
                        if (score > bestTbHealScore)
                        {
                            bestTbHealScore = score;
                            bestTbHeal = cand;
                        }
                    }

                    if (bestTbHeal != null)
                    {
                        var amt = MitigationCatalog.ComputeHealHp(bestTbHeal.Skill, level)
                            + MitigationCatalog.ComputeHotTotalHp(bestTbHeal.Skill, level);
                        tbHeals.Add($"{bestTbHeal.Member.JobCode}:{bestTbHeal.Skill.Name}(+{amt / 1000.0:F0}k)");
                        AddCast(new InternalCast
                        {
                            Member = bestTbHeal.Member,
                            Skill = bestTbHeal.Skill,
                            CastSec = healCastSec,
                            EffectiveStartSec = healCastSec + bestTbHeal.Skill.LeadTimeSec,
                            EffectiveEndSec = healCastSec + bestTbHeal.Skill.DurationSec,
                            TargetTankIndex = tb.OwnerTankIndex,
                            Reason = cov.HasInvuln ? $"无敌后单保抬血 ({tb.Label})" : $"死刑后单奶抬血 ({tb.Label})",
                        });
                    }
                }
            }

            reports.Add(new MitigationCheckpointReport
            {
                Index = tb.Index,
                Line = "Tank",
                SnapshotSec = tb.SnapshotSec,
                HitSec = tb.HitSec,
                Label = tb.Label,
                DamageType = tb.DamageType,
                Category = tb.Category,
                IsScriptedMechanic = tb.IsScripted,
                ScriptedNote = tb.ScriptedNote,
                RawDamage = tb.RawDamage,
                EffectiveRawDamage = tb.EffectiveRawDamage,
                CombinedMultiplier = cov.HasInvuln ? 0.0 : System.Math.Round(cov.Mult, 3),
                ShieldAbsorbed = shieldUsed,
                NetDamage = netDmg,
                HpBefore = hpBefore,
                HpAfter = hpAfter,
                HpAfterPct = System.Math.Round(hpAfterPct, 1),
                Status = status,
                ActiveMitigations = activeMits,
                HealingUsed = tbHeals,
                TankClusterId = tb.TankClusterId,
                TankAssignee = tb.TankAssignee,
                TankStrategy = tb.TankStrategy,
                InflictsTankVuln = tb.InflictsTankVuln,
                TankVulnType = tb.TankVulnType,
                TankVulnName = tb.TankVulnName,
                TankVulnDurationSec = tb.TankVulnDurationSec,
                IsVulnViolation = tb.IsVulnViolation,
                VulnNote = tb.VulnWarningNote,
            });
        }

        // 汇总每个死刑集群的最差状态
        foreach (var cl in tankClusters)
        {
            var clReports = reports.Where(r => r.Line == "Tank" && r.TankClusterId == cl.ClusterId).ToList();
            if (clReports.Any(r => r.Status == "Lethal"))
                cl.WorstStatus = "Lethal";
            else if (clReports.Any(r => r.Status == "Warning"))
                cl.WorstStatus = "Warning";
            else if (clReports.All(r => r.Status == "Scripted"))
                cl.WorstStatus = "Scripted";
            else
                cl.WorstStatus = "Safe";
        }

        // 整理输出 Casts 与覆盖统计
        scheduled.Sort((a, b) => a.CastSec.CompareTo(b.CastSec));
        var castOutputs = new List<ScheduledMitigationCast>(scheduled.Count);
        var doubleDipCount = 0;
        var earlyCastCount = 0;
        var gcdTaxTotal = 0.0;

        for (var i = 0; i < scheduled.Count; i++)
        {
            var c = scheduled[i];
            var coveredNames = new List<string>();
            if (string.Equals(c.Skill.Scope, "Raid", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var cp in raidCheckpoints)
                {
                    if (cp.SnapshotSec >= c.EffectiveStartSec - 0.05 && cp.SnapshotSec <= c.EffectiveEndSec - 0.15)
                        coveredNames.Add($"{cp.SnapshotSec:F1}s {cp.Label}");
                }
            }
            else
            {
                foreach (var tb in tankCheckpoints)
                {
                    if ((c.TargetTankIndex < 0 || tb.OwnerTankIndex == c.TargetTankIndex)
                        && tb.SnapshotSec >= c.EffectiveStartSec - 0.05 && tb.SnapshotSec <= c.EffectiveEndSec - 0.15)
                        coveredNames.Add($"{tb.SnapshotSec:F1}s {tb.Label}");
                }
            }

            if (coveredNames.Count >= 2)
                doubleDipCount++;
            if (c.IsEarlyCast)
                earlyCastCount++;
            gcdTaxTotal += c.Skill.GcdTax;

            castOutputs.Add(new ScheduledMitigationCast
            {
                CastId = $"c{i + 1:D3}",
                CastSec = System.Math.Round(c.CastSec, 2),
                EffectiveStartSec = System.Math.Round(c.EffectiveStartSec, 2),
                EffectiveEndSec = System.Math.Round(c.EffectiveEndSec, 2),
                MemberLabel = c.Member.DisplayLabel,
                JobCode = c.Member.JobCode,
                Role = c.Member.Role,
                SkillKey = c.Skill.Key,
                ActionId = c.Skill.ActionId,
                SkillName = c.Skill.Name,
                Category = c.Skill.Category,
                Scope = c.Skill.Scope,
                CooldownSec = c.Skill.CooldownSec,
                DurationSec = c.Skill.DurationSec,
                GcdTax = c.Skill.GcdTax,
                IsLocked = c.IsLocked,
                IsEarlyCast = c.IsEarlyCast,
                EarlyCastSec = System.Math.Round(c.EarlyCastSec, 2),
                CoveredCheckpointCount = coveredNames.Count,
                CoveredMechanics = coveredNames,
                Reason = c.Reason,
            });
        }

        reports.Sort((a, b) => a.SnapshotSec.CompareTo(b.SnapshotSec));
        sw.Stop();

        return new MitigationPlanResult
        {
            Summary = new MitigationPlanSummary
            {
                TimelineId = timeline.Id,
                TimelineName = timeline.Name,
                Level = level,
                DurationSec = timeline.DurationSec,
                PartySlots = party.Select(p => p.DisplayLabel).ToList(),
                SquishyMaxHp = squishyMaxHp,
                TankMaxHp = tankMaxHp,
                SafetyMarginPct = margin,
                TotalRaidCheckpoints = raidCheckpoints.Count,
                RaidSafeCount = raidSafe,
                RaidWarningCount = raidWarn,
                RaidLethalCount = raidLethal,
                TotalTankCheckpoints = tankCheckpoints.Count,
                TankSafeCount = tankSafe,
                TankWarningCount = tankWarn,
                TankLethalCount = tankLethal,
                ScriptedMechanicCount = scriptedCount,
                TotalScheduledCasts = castOutputs.Count,
                HealerGcdTaxCount = System.Math.Round(gcdTaxTotal, 1),
                EarlyCastCount = earlyCastCount,
                MultiWaveDoubleDipCount = doubleDipCount,
                ElapsedMs = System.Math.Round(sw.Elapsed.TotalMilliseconds, 1),
            },
            Casts = castOutputs,
            Checkpoints = reports,
            TankClusters = tankClusters,
        };
    }

    private sealed record BestCandidate(
        PartyMemberSlot Member,
        MitigationSkillSpec Skill,
        double CastSec,
        double EffectiveStartSec,
        double EffectiveEndSec,
        double Score,
        bool IsEarlyCast,
        double EarlyCastSec,
        InternalCheckpoint? EarlyTarget,
        List<InternalCheckpoint> CoveredCheckpoints);

    private static List<double> BuildCandidateCastTimes(
        InternalCheckpoint cp,
        MitigationSkillSpec sk,
        List<InternalCheckpoint> raidCheckpoints,
        int maxAllowedRaidHit,
        double earliestCast,
        double latestCast)
    {
        // 先计算高危波次列表，供候选施放时间生成“提前施放刚好转好 CD”的精确时刻
        var highDangerRaid = raidCheckpoints.Where(c => !c.IsScripted && c.RawDamage > maxAllowedRaidHit).ToList();
        var list = new List<double> { latestCast, earliestCast };
        foreach (var other in raidCheckpoints)
        {
            if (other.IsScripted || other.Index == cp.Index)
                continue;
            if (other.SnapshotSec < cp.SnapshotSec - sk.DurationSec + 0.5
                || other.SnapshotSec > cp.SnapshotSec + sk.DurationSec - 0.5)
                continue;

            var t1 = System.Math.Clamp(other.SnapshotSec - sk.LeadTimeSec, earliestCast, latestCast);
            var t2 = System.Math.Clamp(other.SnapshotSec - sk.DurationSec + 0.55, earliestCast, latestCast);
            AddUniqueTime(list, t1);
            AddUniqueTime(list, t2);
        }

        if (sk.CooldownSec >= 45)
        {
            foreach (var future in highDangerRaid)
            {
                if (future.SnapshotSec <= cp.SnapshotSec + sk.DurationSec)
                    continue;
                var exactEarly = future.SnapshotSec - sk.LeadTimeSec - sk.CooldownSec;
                if (exactEarly >= earliestCast - 0.05 && exactEarly <= latestCast + 0.05)
                    AddUniqueTime(list, System.Math.Clamp(exactEarly, earliestCast, latestCast));
            }
        }

        var midEarly = System.Math.Clamp(earliestCast + 0.5, earliestCast, latestCast);
        AddUniqueTime(list, midEarly);
        return list;
    }

    private static void AddUniqueTime(List<double> list, double t)
    {
        foreach (var x in list)
        {
            if (System.Math.Abs(x - t) < 0.2)
                return;
        }
        list.Add(t);
    }

    private static string BuildRaidCastReason(BestCandidate best)
    {
        if (best.IsEarlyCast && best.EarlyTarget != null)
        {
            var covStr = best.CoveredCheckpoints.Count > 1 ? $"（同时覆盖 {best.CoveredCheckpoints.Count} 波）" : string.Empty;
            return $"提前 {best.EarlyCastSec:F1}s 施放以转好 CD 应对 {best.EarlyTarget.SnapshotSec:F1}s {best.EarlyTarget.Label}{covStr}";
        }

        if (best.CoveredCheckpoints.Count > 1)
        {
            var first = best.CoveredCheckpoints[0].SnapshotSec;
            var last = best.CoveredCheckpoints[^1].SnapshotSec;
            return $"覆盖 {best.CoveredCheckpoints.Count} 波 ({first:F1}s~{last:F1}s)";
        }

        return $"减伤覆盖 {best.CoveredCheckpoints[0].SnapshotSec:F1}s {best.CoveredCheckpoints[0].Label}";
    }

    private static List<InternalCheckpoint> BuildRaidCheckpoints(EncounterDamageTimeline timeline, int squishyMaxHp)
    {
        var ordered = timeline.Events
            .Where(e => e.NonTankRawDamage > 0 && e.NonTankTargets > 0)
            .OrderBy(e => e.SnapshotSec)
            .ToList();

        var result = new List<InternalCheckpoint>();
        foreach (var ev in ordered)
        {
            var hitsPerTarget = System.Math.Max(1, (int)System.Math.Round((double)ev.HitCount / System.Math.Max(1, ev.UniqueTargets)));
            var singleHitRaw = ev.NonTankRawDamage;
            var isScripted = singleHitRaw >= 5_000_000
                || (string.Equals(ev.DamageType, nameof(DamageAttribute.Darkness), StringComparison.OrdinalIgnoreCase)
                    && singleHitRaw > squishyMaxHp * 2.0
                    && ev.ObservedActualDamage > 0
                    && ev.ObservedActualDamage < singleHitRaw * 0.55);
            var requiresLb3 = !isScripted
                && singleHitRaw > squishyMaxHp * 2.5
                && ev.ObservedMultiplier > 0.05
                && ev.ObservedMultiplier <= 0.24;
            var singleEffRaw = isScripted
                ? (ev.ObservedActualDamage > 0 ? System.Math.Min(ev.ObservedActualDamage, (int)(squishyMaxHp * 0.90)) : 0)
                : singleHitRaw;
            var note = !isScripted
                ? string.Empty
                : (singleHitRaw >= 5_000_000 ? "9999999 机制特殊判定" : "暗属性机制/LB3 特殊判定");

            // 若 FFLogs 记录的 unmitigatedAmount 为分摊/距离衰减前数值（原伤*实测倍率 - 实伤 > 115% 非坦血量），按实伤反推有效裸伤
            if (!isScripted && !requiresLb3 && ev.ObservedActualDamage > 0 && ev.ObservedActualDamage < squishyMaxHp
                && ev.ObservedMultiplier >= 0.35
                && (singleHitRaw * ev.ObservedMultiplier - ev.ObservedActualDamage) > squishyMaxHp * 1.15)
            {
                var calibrated = (int)System.Math.Round((ev.ObservedActualDamage + squishyMaxHp * 0.20) / System.Math.Clamp(ev.ObservedMultiplier, 0.35, 1.0));
                singleEffRaw = System.Math.Min(singleHitRaw, System.Math.Max(ev.ObservedActualDamage, calibrated));
                note = $"按实伤校准 (FFLogs原伤 {singleHitRaw:N0} 含分摊/衰减前数值)";
            }

            var expandCount = isScripted ? 1 : System.Math.Min(hitsPerTarget, 8);
            for (var sub = 0; sub < expandCount; sub++)
            {
                var snap = System.Math.Round(ev.SnapshotSec + sub * 0.85, 2);
                var hit = System.Math.Round(ev.HitSec + sub * 0.85, 2);
                var label = expandCount > 1 ? $"{ev.AbilityName}#{sub + 1}" : ev.AbilityName;

                if (expandCount == 1 && result.Count > 0 && !isScripted && !result[^1].IsScripted && System.Math.Abs(snap - result[^1].SnapshotSec) <= 0.85)
                {
                    var prev = result[^1];
                    if (prev.NonTankTargets + ev.NonTankTargets > 6)
                    {
                        prev.RawDamage += singleHitRaw;
                        prev.EffectiveRawDamage += singleEffRaw;
                        if (!prev.Label.Contains(ev.AbilityName, StringComparison.Ordinal))
                            prev.Label = $"{prev.Label} + {ev.AbilityName}";
                    }
                    else
                    {
                        prev.RawDamage = System.Math.Max(prev.RawDamage, singleHitRaw);
                        prev.EffectiveRawDamage = System.Math.Max(prev.EffectiveRawDamage, singleEffRaw);
                        if (!prev.Label.Contains(ev.AbilityName, StringComparison.Ordinal))
                            prev.Label = $"{prev.Label} / {ev.AbilityName}";
                    }
                    prev.NonTankTargets = System.Math.Max(prev.NonTankTargets, ev.NonTankTargets);
                    prev.HitSec = System.Math.Max(prev.HitSec, hit);
                    continue;
                }

                result.Add(new InternalCheckpoint
                {
                    Index = result.Count + 1,
                    Line = "Raid",
                    SnapshotSec = snap,
                    HitSec = hit,
                    Label = label,
                    DamageType = ev.DamageType,
                    Category = ev.Category,
                    NonTankTargets = ev.NonTankTargets,
                    RawDamage = singleHitRaw,
                    EffectiveRawDamage = singleEffRaw,
                    IsScripted = isScripted,
                    ScriptedNote = note,
                    RequiresTankLb3 = requiresLb3,
                    ObservedMultiplier = ev.ObservedMultiplier,
                });
            }
        }

        return result;
    }

    public static TankbusterStrategy ParseTankbusterStrategy(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return TankbusterStrategy.Auto;
        return Enum.TryParse<TankbusterStrategy>(raw.Trim(), ignoreCase: true, out var val)
            ? val
            : TankbusterStrategy.Auto;
    }

    public static bool DoesVulnApply(string? vulnType, string? damageType)
    {
        if (string.IsNullOrWhiteSpace(vulnType)
            || string.Equals(vulnType, "All", StringComparison.OrdinalIgnoreCase)
            || string.Equals(vulnType, "Unknown", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(damageType)
            || string.Equals(damageType, "Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return string.Equals(vulnType, damageType, StringComparison.OrdinalIgnoreCase);
    }

    private static (List<InternalCheckpoint> Checkpoints, List<TankbusterClusterSummary> Clusters) BuildTankCheckpoints(
        EncounterDamageTimeline timeline,
        int tankMaxHp,
        List<PartyMemberSlot> party,
        IReadOnlyList<TankbusterClusterOverride>? overrides)
    {
        var tanks = party.Where(p => p.Role == "Tank").ToList();
        var mtSlot = tanks.Count > 0 ? tanks[0] : null;
        var stSlot = tanks.Count > 1 ? tanks[1] : mtSlot;
        var mtIndex = mtSlot?.Index ?? -1;
        var stIndex = stSlot?.Index ?? mtIndex;

        var overrideMap = new Dictionary<int, TankbusterStrategy>();
        if (overrides != null)
        {
            foreach (var ov in overrides)
                overrideMap[ov.ClusterId] = ParseTankbusterStrategy(ov.Strategy);
        }

        var ordered = timeline.Events
            .Where(e => e.TankRawDamage > 0 && e.TankTargets > 0 &&
                (string.Equals(e.Category, nameof(BossDamageCategory.Tankbuster), StringComparison.OrdinalIgnoreCase)
                 || (e.NonTankTargets == 0 && e.TankRawDamage >= tankMaxHp * 0.45)))
            .OrderBy(e => e.SnapshotSec)
            .ToList();

        // 先按 8.5s 聚类成死刑集群
        var rawClusters = new List<List<BossDamageEvent>>();
        var clusterStartSnap = -100.0;
        foreach (var ev in ordered)
        {
            if (rawClusters.Count == 0 || ev.SnapshotSec - clusterStartSnap > 8.5)
            {
                rawClusters.Add(new List<BossDamageEvent> { ev });
                clusterStartSnap = ev.SnapshotSec;
            }
            else
            {
                rawClusters[^1].Add(ev);
            }
        }

        var result = new List<InternalCheckpoint>();
        var clusters = new List<TankbusterClusterSummary>(rawClusters.Count);

        for (var cIdx = 0; cIdx < rawClusters.Count; cIdx++)
        {
            var clusterId = cIdx + 1;
            var rawGroup = rawClusters[cIdx];
            var reqStrat = overrideMap.TryGetValue(clusterId, out var ov) ? ov : TankbusterStrategy.Auto;
            var isDualRaw = rawGroup.Any(e => e.TankTargets >= 2);

            // 展开多段连续命中，同时剔除原日志中无敌吃易伤后被放大 5~10x 的记录伪影
            var expandedHits = new List<(
                double Snap, double Hit, string Label, string DamageType, int Raw, int EffRaw,
                bool IsScripted, string Note, bool InflictsVuln, string VulnType, string VulnName, double VulnDurSec, int RawTankTargets)>();
            foreach (var ev in rawGroup)
            {
                var hitsPerTank = System.Math.Max(1, (int)System.Math.Round((double)ev.HitCount / System.Math.Max(1, ev.UniqueTargets)));
                var singleRaw = ev.TankRawDamage;
                var isScripted = singleRaw >= 5_000_000;
                var effRaw = isScripted ? 0 : singleRaw;
                var note = isScripted ? "9999999 机制特殊判定" : string.Empty;

                if (!isScripted && ev.ObservedActualDamage > 0 && ev.ObservedActualDamage < tankMaxHp
                    && ev.ObservedMultiplier >= 0.35
                    && (singleRaw * ev.ObservedMultiplier - ev.ObservedActualDamage) > tankMaxHp * 1.15)
                {
                    var calibrated = (int)System.Math.Round((ev.ObservedActualDamage + tankMaxHp * 0.20) / System.Math.Clamp(ev.ObservedMultiplier, 0.35, 1.0));
                    effRaw = System.Math.Min(singleRaw, System.Math.Max(ev.ObservedActualDamage, calibrated));
                    note = $"按实伤校准 (FFLogs原伤 {singleRaw:N0} 含机制衰减前数值)";
                }

                var expandCount = isScripted ? 1 : System.Math.Min(hitsPerTank, 6);
                for (var sub = 0; sub < expandCount; sub++)
                {
                    expandedHits.Add((
                        System.Math.Round(ev.SnapshotSec + sub * 0.90, 2),
                        System.Math.Round(ev.HitSec + sub * 0.90, 2),
                        expandCount > 1 ? $"{ev.AbilityName}#{sub + 1}" : ev.AbilityName,
                        ev.DamageType,
                        singleRaw,
                        effRaw,
                        isScripted,
                        note,
                        ev.InflictsTankVuln,
                        ev.TankVulnType,
                        ev.TankVulnName,
                        ev.TankVulnDurationSec,
                        ev.TankTargets));
                }
            }

            if (expandedHits.Count >= 2)
            {
                var h0 = expandedHits[0];
                var baseName = h0.Label.Split('#')[0];
                for (var i = 1; i < expandedHits.Count; i++)
                {
                    var hi = expandedHits[i];
                    var threshold = h0.InflictsVuln ? 1.65 : 1.85;
                    if (string.Equals(hi.Label.Split('#')[0], baseName, StringComparison.Ordinal)
                        && h0.Raw > 0 && hi.Raw > h0.Raw * threshold)
                    {
                        expandedHits[i] = (
                            hi.Snap, hi.Hit, hi.Label, hi.DamageType, hi.Raw, h0.EffRaw,
                            false, $"已剔除原日志易伤倍率 (原记录 {hi.Raw:N0})",
                            hi.InflictsVuln, hi.VulnType, hi.VulnName, hi.VulnDurSec, hi.RawTankTargets);
                    }
                }
            }

            var clusterNeedsSwapOrInvuln = false;
            if (expandedHits.Count >= 2)
            {
                for (var i = 0; i < expandedHits.Count && !clusterNeedsSwapOrInvuln; i++)
                {
                    var hi = expandedHits[i];
                    if (!hi.InflictsVuln || hi.VulnDurSec <= 0.2)
                        continue;
                    var expireSec = hi.Hit + hi.VulnDurSec;
                    for (var j = i + 1; j < expandedHits.Count; j++)
                    {
                        var hj = expandedHits[j];
                        if (expireSec - 0.05 > hj.Snap && DoesVulnApply(hi.VulnType, hj.DamageType))
                        {
                            clusterNeedsSwapOrInvuln = true;
                            break;
                        }
                    }
                }
            }

            var bestVulnHit = expandedHits
                .Where(x => x.InflictsVuln)
                .OrderByDescending(x => x.VulnDurSec)
                .FirstOrDefault();

            var appliedStrat = reqStrat;
            if (appliedStrat == TankbusterStrategy.Auto)
            {
                if (isDualRaw && stIndex != mtIndex)
                    appliedStrat = TankbusterStrategy.BothMit;
            }

            var allowInvuln = reqStrat switch
            {
                TankbusterStrategy.Auto => true,
                TankbusterStrategy.MtInvuln or TankbusterStrategy.StInvuln or TankbusterStrategy.BothInvuln => true,
                _ => false,
            };
            var forceInvuln = reqStrat is TankbusterStrategy.MtInvuln or TankbusterStrategy.StInvuln or TankbusterStrategy.BothInvuln;

            PartyMemberSlot? prevSwapTank = null;
            var swapLocalVulns = new List<(int TankIdx, string VulnType, double ExpireSec)>();
            var singleInDualIdx = 0;

            for (var hIdx = 0; hIdx < expandedHits.Count; hIdx++)
            {
                var h = expandedHits[hIdx];
                var assignees = new List<PartyMemberSlot?>();

                switch (appliedStrat)
                {
                    case TankbusterStrategy.Auto:
                        assignees.Add(null);
                        break;
                    case TankbusterStrategy.MtInvuln:
                    case TankbusterStrategy.MtMit:
                        assignees.Add(mtSlot);
                        break;
                    case TankbusterStrategy.StInvuln:
                    case TankbusterStrategy.StMit:
                        assignees.Add(stSlot);
                        break;
                    case TankbusterStrategy.SwapMtFirst:
                    case TankbusterStrategy.SwapStFirst:
                        if (hIdx == 0)
                        {
                            prevSwapTank = appliedStrat == TankbusterStrategy.SwapMtFirst ? mtSlot : stSlot;
                        }
                        else if (prevSwapTank != null && stSlot != null && stSlot.Index != mtIndex)
                        {
                            var prevIdx = prevSwapTank.Index;
                            var alt = prevIdx == mtIndex ? stSlot : mtSlot!;
                            var altIdx = alt.Index;
                            var prevBad = swapLocalVulns.Any(v => v.TankIdx == prevIdx && v.ExpireSec - 0.05 > h.Snap && DoesVulnApply(v.VulnType, h.DamageType));
                            var altBad = swapLocalVulns.Any(v => v.TankIdx == altIdx && v.ExpireSec - 0.05 > h.Snap && DoesVulnApply(v.VulnType, h.DamageType));
                            if (prevBad && !altBad)
                                prevSwapTank = alt;
                            else if (!prevBad && altBad)
                            {
                                // 保留当前干净坦克继续接后续无易伤连击（如 P5 死刑 15s 易伤后 3 连劈）
                            }
                            else
                            {
                                prevSwapTank = alt;
                            }
                        }
                        assignees.Add(prevSwapTank);
                        if (prevSwapTank != null && h.InflictsVuln && h.VulnDurSec > 0.2)
                            swapLocalVulns.Add((prevSwapTank.Index, h.VulnType, h.Hit + h.VulnDurSec));
                        break;
                    case TankbusterStrategy.BothMit:
                    case TankbusterStrategy.BothInvuln:
                        if (reqStrat == TankbusterStrategy.Auto && h.RawTankTargets == 1 && stSlot != null && stSlot.Index != mtIndex)
                        {
                            // 混合集群中的单坦点名（如 Chaotic Holy + Flare Diffusion）不复制到双坦，由 MT/ST 交替承接
                            assignees.Add((singleInDualIdx % 2 == 0) ? mtSlot : stSlot);
                            singleInDualIdx++;
                        }
                        else
                        {
                            assignees.Add(mtSlot);
                            if (stSlot != null && stSlot.Index != mtIndex)
                                assignees.Add(stSlot);
                        }
                        break;
                }

                foreach (var slot in assignees)
                {
                    result.Add(new InternalCheckpoint
                    {
                        Index = result.Count + 1,
                        Line = "Tank",
                        SnapshotSec = h.Snap,
                        HitSec = h.Hit,
                        Label = h.Label,
                        DamageType = h.DamageType,
                        Category = nameof(BossDamageCategory.Tankbuster),
                        RawDamage = h.Raw,
                        EffectiveRawDamage = h.EffRaw,
                        IsScripted = h.IsScripted,
                        ScriptedNote = h.Note,
                        OwnerTankIndex = slot?.Index ?? -1,
                        TankClusterId = clusterId,
                        TankAssignee = slot?.DisplayLabel ?? "Tank",
                        TankStrategy = reqStrat == TankbusterStrategy.Auto
                            ? nameof(TankbusterStrategy.Auto)
                            : appliedStrat.ToString(),
                        AllowInvuln = allowInvuln,
                        ForceInvuln = forceInvuln,
                        InflictsTankVuln = h.InflictsVuln,
                        TankVulnType = h.VulnType,
                        TankVulnName = h.VulnName,
                        TankVulnDurationSec = h.VulnDurSec,
                    });
                }
            }

            var labels = rawGroup.Select(e => e.AbilityName).Distinct(StringComparer.Ordinal).ToList();
            clusters.Add(new TankbusterClusterSummary
            {
                ClusterId = clusterId,
                StartSec = expandedHits.Count > 0 ? expandedHits[0].Snap : 0,
                EndSec = expandedHits.Count > 0 ? expandedHits[^1].Snap : 0,
                HitCount = expandedHits.Count,
                Label = string.Join(" / ", labels),
                MaxRawDamage = expandedHits.Count > 0 ? expandedHits.Max(x => x.Raw) : 0,
                IsDualTankHit = isDualRaw,
                RequestedStrategy = reqStrat.ToString(),
                AppliedStrategy = reqStrat == TankbusterStrategy.Auto
                    ? (isDualRaw && stIndex != mtIndex ? nameof(TankbusterStrategy.BothMit) : nameof(TankbusterStrategy.Auto))
                    : appliedStrat.ToString(),
                InflictsTankVuln = bestVulnHit.InflictsVuln,
                TankVulnType = bestVulnHit.VulnType ?? string.Empty,
                TankVulnName = bestVulnHit.VulnName ?? string.Empty,
                TankVulnDurationSec = bestVulnHit.VulnDurSec,
                RequiresSwapOrInvuln = clusterNeedsSwapOrInvuln,
            });
        }

        return (result, clusters);
    }

    private static void ComputeRaidDangerScores(List<InternalCheckpoint> raidCheckpoints)
    {
        for (var i = 0; i < raidCheckpoints.Count; i++)
        {
            var cp = raidCheckpoints[i];
            if (cp.IsScripted)
            {
                cp.DangerScore = 0;
                continue;
            }

            var nearbySum = 0.0;
            for (var j = 0; j < raidCheckpoints.Count; j++)
            {
                if (i == j || raidCheckpoints[j].IsScripted)
                    continue;
                var delta = System.Math.Abs(raidCheckpoints[j].SnapshotSec - cp.SnapshotSec);
                if (delta <= 12.0)
                    nearbySum += raidCheckpoints[j].EffectiveRawDamage * 0.35;
            }

            cp.DangerScore = cp.EffectiveRawDamage + nearbySum;
        }
    }
}
