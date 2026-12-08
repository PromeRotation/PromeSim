using PromeSim.Core.Data;
using PromeSim.Core.Engine;

namespace PromeSim.Core.Diagnostics;

public sealed record RotationDiagnostic(
    string Code,
    string Severity,
    double EstimatedLossPotency,
    string Summary,
    string? SuggestedSourceHint,
    IReadOnlyList<double> TimestampsSec);

/// <summary>
/// 确定性循环扣分诊断器：把数百步时间轴压缩成高信噪比、机器与人类皆可读的缺陷清单，直指具体损失与源码线索。
/// </summary>
public static class RotationLossAnalyzer
{
    public static IReadOnlyList<RotationDiagnostic> Analyze(
        SimReport report,
        EncounterProfile encounter,
        JobRulePack rules)
        => Analyze(report, encounter, rules, sourceHints: null);

    public static IReadOnlyList<RotationDiagnostic> Analyze(
        SimReport report,
        EncounterProfile encounter,
        JobRulePack rules,
        IReadOnlyDictionary<string, string>? sourceHints)
    {
        var list = new List<RotationDiagnostic>();
        var tl = report.Timeline;

        // 1. 检测未连击裸打技能（如暴风斩/暴风碎/凶残裂裸打）
        var uncomboedTimes = new List<double>();
        var uncomboedNames = new HashSet<string>();
        double uncomboedLoss = 0;
        foreach (var c in tl)
        {
            var rule = rules.GetAction(c.ActionId);
            if (rule == null || rule.ComboFromId == 0 || rule.ComboPotencyByLevel == null)
                continue;

            var comboPot = rule.ResolvePotency(report.Level, comboMatched: true);
            if (c.RawPotency > 0 && c.RawPotency < comboPot - 1)
            {
                uncomboedTimes.Add(System.Math.Round(c.TimeMs / 1000.0, 2));
                uncomboedNames.Add(c.Name);
                uncomboedLoss += (comboPot - c.RawPotency);
            }
        }
        if (uncomboedTimes.Count > 0)
        {
            list.Add(new RotationDiagnostic(
                "UNCOMBOED_GCD",
                "High",
                System.Math.Round(uncomboedLoss, 1),
                $"发现 {uncomboedTimes.Count} 次未连击裸打（{string.Join("/", uncomboedNames)}），损失裸威约 {uncomboedLoss:F0}",
                ResolveHint("UNCOMBOED_GCD", "起手轴 / 基础连击 GCD 判定", sourceHints),
                uncomboedTimes.Take(8).ToList()));
        }

        // 2b. PLD 专属：检测安魂祈祷/绝对统治宝剑连完整性（Lv90+ 应打满悔罪->信念->真理->英勇，Lv100 加荣耀之剑）
        if (rules.JobId == 19 && report.Level >= 80)
        {
            var incompleteTimes = new List<double>();
            double incompleteLoss = 0;
            for (var i = 0; i < tl.Count; i++)
            {
                if (tl[i].ActionId is not (7383 or 36921)) continue;
                var reqStart = tl[i].TimeMs;
                if (reqStart + 25_000 > report.DurationMs) continue;

                bool hasConfiteor = false, hasFaith = false, hasTruth = false, hasValor = false, hasHonor = false;
                for (var j = i + 1; j < tl.Count && tl[j].TimeMs <= reqStart + 32_000; j++)
                {
                    var id = tl[j].ActionId;
                    if (id is 7383 or 36921) break;
                    if (id == 16459) hasConfiteor = true;
                    if (id == 25748) hasFaith = true;
                    if (id == 25749) hasTruth = true;
                    if (id == 25750) hasValor = true;
                    if (id == 36922) hasHonor = true;
                }

                double loss = 0;
                if (!hasConfiteor) loss += 1000;
                if (report.Level >= 90 && !hasFaith) loss += 760;
                if (report.Level >= 90 && !hasTruth) loss += 880;
                if (report.Level >= 90 && !hasValor) loss += 1000;
                if (report.Level >= 100 && !hasHonor) loss += 1000;
                if (loss > 0)
                {
                    incompleteTimes.Add(System.Math.Round(reqStart / 1000.0, 2));
                    incompleteLoss += loss;
                }
            }
            if (incompleteTimes.Count > 0)
            {
                list.Add(new RotationDiagnostic(
                    "PLD_BLADE_COMBO_INCOMPLETE",
                    "High",
                    System.Math.Round(incompleteLoss, 1),
                    $"共 {incompleteTimes.Count} 次安魂/绝对统治窗口未打满宝剑连（悔罪/信念/真理/英勇/荣耀之剑），预估损失裸威 {incompleteLoss:F0}",
                    ResolveHint("PLD_BLADE_COMBO_INCOMPLETE", "起手轴 / 安魂宝剑连 GCD 与荣耀之剑 oGCD", sourceHints),
                    incompleteTimes.Take(8).ToList()));
            }
        }

        // 2c. DRK 专属：检测暗黑 (+10%) 断档与红血乱 3 段连击完整性
        if (rules.JobId == 32 && report.Level >= 40)
        {
            var darksideDropped = new List<double>();
            double darksideLoss = 0;
            foreach (var c in tl)
            {
                if (c.TimeMs < 10_000 || c.RawPotency <= 0) continue;
                if (!c.ActiveBuffSummary.Contains("暗黑", StringComparison.Ordinal))
                {
                    darksideDropped.Add(System.Math.Round(c.TimeMs / 1000.0, 2));
                    darksideLoss += c.RawPotency * 0.10;
                }
            }
            if (darksideDropped.Count > 0)
            {
                list.Add(new RotationDiagnostic(
                    "DARKSIDE_DROPPED",
                    "High",
                    System.Math.Round(darksideLoss, 1),
                    $"开场 10s 后有 {darksideDropped.Count} 次攻击未覆盖「暗黑 (+10%)」，预估损失裸威 {darksideLoss:F0}",
                    ResolveHint("DARKSIDE_DROPPED", "暗黑维持 / 蓝量倾泻 oGCD 判定", sourceHints),
                    darksideDropped.Take(8).ToList()));
            }

            if (report.Level >= 96)
            {
                var delIncomplete = new List<double>();
                double delLoss = 0;
                for (var i = 0; i < tl.Count; i++)
                {
                    if (tl[i].ActionId != 7390) continue;
                    var start = tl[i].TimeMs;
                    if (start + 16_000 > report.DurationMs) continue;
                    bool hasScarlet = false, hasComeuppance = false, hasTorcleaver = false;
                    for (var j = i + 1; j < tl.Count && tl[j].TimeMs <= start + 16_000; j++)
                    {
                        var id = tl[j].ActionId;
                        if (id == 7390) break;
                        if (id is 36928 or 36931) hasScarlet = true;
                        if (id is 36929 or 36931) hasComeuppance = true;
                        if (id is 36930 or 36931) hasTorcleaver = true;
                    }
                    if (!hasScarlet || !hasComeuppance || !hasTorcleaver)
                    {
                        delIncomplete.Add(System.Math.Round(start / 1000.0, 2));
                        delLoss += 720;
                    }
                }
                if (delIncomplete.Count > 0)
                {
                    list.Add(new RotationDiagnostic(
                        "DRK_DELIRIUM_INCOMPLETE",
                        "High",
                        System.Math.Round(delLoss, 1),
                        $"共 {delIncomplete.Count} 次血乱窗口未打满 3 段红血乱连击（血红乱/报应/戮山），预估损失裸威 {delLoss:F0}",
                        ResolveHint("DRK_DELIRIUM_INCOMPLETE", "起手轴 / 血乱连击 GCD 判定", sourceHints),
                        delIncomplete.Take(8).ToList()));
                }
            }
        }

        // 2. 检测原初的解放窗口完整性（Lv96+ 应打满 3 层裂石/地毁 + 原初的怒震 + 蛮荒 + Lv100 尽毁）
        if (rules.JobId == 21 && report.Level >= 70)
        {
            var incompleteTimes = new List<double>();
            double incompleteLoss = 0;
            for (var i = 0; i < tl.Count; i++)
            {
                if (tl[i].ActionId != 7389) continue; // 原初的解放
                var irStart = tl[i].TimeMs;
                if (irStart + 25_000 > report.DurationMs) continue; // 战斗尾声不计入不完整

                var fcCount = 0;
                var hasWrath = false;
                var hasRend = false;
                var hasRuination = false;

                for (var j = i + 1; j < tl.Count && tl[j].TimeMs <= irStart + 32_000; j++)
                {
                    var act = tl[j];
                    if (act.ActionId == 7389) break;
                    if (act.ActionId is 3549 or 3550 && act.GuaranteedCritDh && act.TimeMs <= irStart + 15_500)
                        fcCount++;
                    if (act.ActionId == 36924) hasWrath = true;
                    if (act.ActionId == 25753) hasRend = true;
                    if (act.ActionId == 36925) hasRuination = true;
                }

                var missingParts = new List<string>();
                if (fcCount < 3)
                {
                    missingParts.Add($"解放仅消耗 {fcCount}/3 层");
                    incompleteLoss += (3 - fcCount) * 580;
                }
                if (report.Level >= 96 && !hasWrath)
                {
                    missingParts.Add("漏原初的怒震");
                    incompleteLoss += 700;
                }
                if (report.Level >= 90 && !hasRend)
                {
                    missingParts.Add("漏蛮荒崩裂");
                    incompleteLoss += 720;
                }
                if (report.Level >= 100 && !hasRuination)
                {
                    missingParts.Add("漏尽毁");
                    incompleteLoss += 800;
                }

                if (missingParts.Count > 0)
                {
                    incompleteTimes.Add(System.Math.Round(irStart / 1000.0, 2));
                }
            }

            if (incompleteTimes.Count > 0)
            {
                list.Add(new RotationDiagnostic(
                    "INNER_RELEASE_INCOMPLETE",
                    "High",
                    System.Math.Round(incompleteLoss, 1),
                    $"共 {incompleteTimes.Count} 次原初的解放窗口未打满 3 层或漏后续终结技（怒震/蛮荒/尽毁），预估损失裸威 {incompleteLoss:F0}",
                    ResolveHint("INNER_RELEASE_INCOMPLETE", "起手轴 / 解放爆发 GCD 与后续终结技判定", sourceHints),
                    incompleteTimes.Take(8).ToList()));
            }
        }

        // 3. 检测红斩（战场风暴）断档
        if (rules.JobId == 21 && report.Level >= 50)
        {
            var droppedTimes = new List<double>();
            double droppedLoss = 0;
            foreach (var c in tl)
            {
                if (c.TimeMs < 10_000 || c.RawPotency <= 0) continue;
                if (!c.ActiveBuffSummary.Contains("战场风暴", StringComparison.Ordinal))
                {
                    droppedTimes.Add(System.Math.Round(c.TimeMs / 1000.0, 2));
                    droppedLoss += c.RawPotency * 0.10;
                }
            }
            if (droppedTimes.Count > 0)
            {
                list.Add(new RotationDiagnostic(
                    "SURGING_TEMPEST_DROPPED",
                    "High",
                    System.Math.Round(droppedLoss, 1),
                    $"开场 10s 后有 {droppedTimes.Count} 次攻击未覆盖「战场风暴 (+10%)」，预估损失裸威 {droppedLoss:F0}",
                    ResolveHint("SURGING_TEMPEST_DROPPED", "常驻增伤续补判定", sourceHints),
                    droppedTimes.Take(8).ToList()));
            }
        }

        // 4. 检测团辅擦肩而过的高威力技能（团辅开启前 2.5s 内或刚结束 2.5s 内打出大招，汇总全部团辅窗口）
        if (encounter.PartyBuffs.Count > 0)
        {
            var windows = new List<(long Start, long End)>();
            foreach (var buff in encounter.PartyBuffs)
            {
                for (long t = buff.FirstApplyMs; t < encounter.DurationMs; t += buff.PeriodMs)
                    windows.Add((t, t + buff.DurationMs));
            }

            // 合并重叠团辅窗口，避免同一窗口重复判定
            windows.Sort((a, b) => a.Start.CompareTo(b.Start));
            var mergedWindows = new List<(long Start, long End)>();
            foreach (var w in windows)
            {
                if (mergedWindows.Count == 0 || w.Start > mergedWindows[^1].End)
                    mergedWindows.Add(w);
                else if (w.End > mergedWindows[^1].End)
                    mergedWindows[^1] = (mergedWindows[^1].Start, w.End);
            }

            var nearMissTimes = new List<double>();
            double nearMissLoss = 0;
            foreach (var c in tl)
            {
                if (c.InRaidBuff || c.RawPotency < 580) continue;
                foreach (var (s, e) in mergedWindows)
                {
                    if ((c.TimeMs >= s - 2500 && c.TimeMs < s) || (c.TimeMs >= e && c.TimeMs <= e + 2500))
                    {
                        nearMissTimes.Add(System.Math.Round(c.TimeMs / 1000.0, 2));
                        nearMissLoss += c.RawPotency * 0.25;
                        break;
                    }
                }
            }
            if (nearMissTimes.Count > 0)
            {
                list.Add(new RotationDiagnostic(
                    "RAID_BUFF_NEAR_MISS",
                    "Medium",
                    System.Math.Round(nearMissLoss, 1),
                    $"有 {nearMissTimes.Count} 发高威力技能（>=580 威）落在团辅边缘 ±2.5s 外错失团辅，预估潜在增益 {nearMissLoss:F0}",
                    ResolveHint("RAID_BUFF_NEAR_MISS", "起手轴 / 爆发对齐与高威力技能窗口判定", sourceHints),
                    nearMissTimes.Take(10).ToList()));
            }
        }

        // 5. 检测卡 GCD
        if (report.TotalClipMs > 0)
        {
            var clipTimes = tl.Where(c => c.ClipMs > 0).Select(c => System.Math.Round(c.TimeMs / 1000.0, 2)).Take(8).ToList();
            var estLoss = (report.TotalClipMs / System.Math.Max(1.0, report.GcdMs)) * 450.0;
            list.Add(new RotationDiagnostic(
                "GCD_CLIP",
                report.TotalClipMs >= 500 ? "Medium" : "Low",
                System.Math.Round(estLoss, 1),
                $"累计发生卡 GCD {report.TotalClipMs} ms（共 {tl.Count(c => c.ClipMs > 0)} 次），折合损失约 {estLoss:F0} 威力",
                ResolveHint("GCD_CLIP", "能力技（oGCD）插入窗口与双插时机判定", sourceHints),
                clipTimes));
        }

        // 6. 检测量谱溢出
        if (report.GaugeOvercapTotal > 0)
        {
            var gaugeLabel = rules.JobId == 21 ? "兽魂" : "量谱";
            var estLoss = (report.GaugeOvercapTotal / 50.0) * 580.0;
            list.Add(new RotationDiagnostic(
                "GAUGE_OVERCAP",
                "Medium",
                System.Math.Round(estLoss, 1),
                $"累计{gaugeLabel}溢出 {report.GaugeOvercapTotal} 点，折合损失约 {estLoss:F0} 威力",
                ResolveHint("GAUGE_OVERCAP", "量谱消耗 GCD / 产资源 oGCD 判定", sourceHints),
                Array.Empty<double>()));
        }

        return list.OrderByDescending(d => d.EstimatedLossPotency).ToList();
    }

    private static string ResolveHint(
        string code,
        string genericFallback,
        IReadOnlyDictionary<string, string>? sourceHints)
    {
        if (sourceHints != null)
        {
            if (sourceHints.TryGetValue(code, out var exact) && !string.IsNullOrWhiteSpace(exact))
                return exact;

            foreach (var kv in sourceHints)
            {
                if (string.Equals(kv.Key, code, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value))
                    return kv.Value;
            }
        }

        return genericFallback;
    }
}
