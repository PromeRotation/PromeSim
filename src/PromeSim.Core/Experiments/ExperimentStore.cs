using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PromeSim.Core.Benchmark;
using PromeSim.Core.Diagnostics;
using PromeSim.Core.Math;

namespace PromeSim.Core.Experiments;

public sealed class ExperimentRecord
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Author { get; set; } = "Human"; // "Human" | "AI"
    public string Status { get; set; } = "PendingReview"; // "Baseline" | "PendingReview" | "Approved" | "Rejected"
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAtUtc { get; set; }
    public string SuiteId { get; set; } = "war_default";
    public string SuiteName { get; set; } = string.Empty;
    public string StatsSource { get; set; } = "Default"; // "Default" | "DalamudMCP" | "Custom"
    public PlayerStats Stats { get; set; } = new();
    public string AcrLabel { get; set; } = "Sample-WAR";
    public string AcrConfigSummary { get; set; } = string.Empty;
    public string TargetGitCommit { get; set; } = "unknown";
    public List<string> TargetModifiedFiles { get; set; } = new();
    public double CompositeEpPerSecond { get; set; }
    public List<ScenarioScoreRecord> Scenarios { get; set; } = new();
    public List<RotationDiagnostic> TopDiagnostics { get; set; } = new();
    public GateVerdict? Gate { get; set; }
    public string AuthorNote { get; set; } = string.Empty;
    public string HumanReviewNote { get; set; } = string.Empty;
}

public sealed record HumanFeedbackDigest(
    ExperimentRecord? ActiveBaseline,
    IReadOnlyList<ExperimentRecord> RecentRejected,
    IReadOnlyList<ExperimentRecord> PendingReview);

/// <summary>
/// 人机共享的文件型实验账本（data/experiments/）：AI 通过 CLI/MCP 写入候选，人类在 Web 总控台审批晋升基线或写驳回批注。
/// </summary>
public sealed class ExperimentStore
{
    private readonly string _dir;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public ExperimentStore(string experimentsDir)
    {
        _dir = experimentsDir;
        Directory.CreateDirectory(_dir);
    }

    public string ExperimentsDirectory => _dir;

    public ExperimentRecord SaveNew(ExperimentRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.Id))
        {
            record.Id = $"exp_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..6]}";
        }
        WriteFile(record);
        return record;
    }

    public IReadOnlyList<ExperimentRecord> ListAll()
    {
        if (!Directory.Exists(_dir))
            return Array.Empty<ExperimentRecord>();

        var list = new List<ExperimentRecord>();
        foreach (var file in Directory.GetFiles(_dir, "exp_*.json"))
        {
            try
            {
                var rec = JsonSerializer.Deserialize<ExperimentRecord>(File.ReadAllText(file), JsonOptions);
                if (rec != null) list.Add(rec);
            }
            catch
            {
                // 跳过损坏文件，不阻塞其他实验读取
            }
        }

        return list.OrderByDescending(e => e.CreatedAtUtc).ToList();
    }

    public ExperimentRecord? GetById(string id)
    {
        var path = Path.Combine(_dir, $"{id}.json");
        if (!File.Exists(path))
            return null;

        return JsonSerializer.Deserialize<ExperimentRecord>(File.ReadAllText(path), JsonOptions);
    }

    public ExperimentRecord? GetActiveBaseline(string? suiteId = null)
    {
        return ListAll().FirstOrDefault(e =>
            string.Equals(e.Status, "Baseline", StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrWhiteSpace(suiteId) || string.Equals(e.SuiteId, suiteId, StringComparison.OrdinalIgnoreCase)));
    }

    public ExperimentRecord ApproveAndPromoteBaseline(string id, string? reviewNote = null)
    {
        var target = GetById(id) ?? throw new KeyNotFoundException($"找不到实验记录：{id}");

        foreach (var existing in ListAll())
        {
            if (string.Equals(existing.Status, "Baseline", StringComparison.OrdinalIgnoreCase)
                && string.Equals(existing.SuiteId, target.SuiteId, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(existing.Id, target.Id, StringComparison.OrdinalIgnoreCase))
            {
                existing.Status = "Approved";
                WriteFile(existing);
            }
        }

        target.Status = "Baseline";
        target.ReviewedAtUtc = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(reviewNote))
            target.HumanReviewNote = reviewNote.Trim();
        WriteFile(target);
        return target;
    }

    public ExperimentRecord Reject(string id, string reviewNote)
    {
        var target = GetById(id) ?? throw new KeyNotFoundException($"找不到实验记录：{id}");
        target.Status = "Rejected";
        target.ReviewedAtUtc = DateTimeOffset.UtcNow;
        target.HumanReviewNote = string.IsNullOrWhiteSpace(reviewNote) ? "人工驳回（未填原因）" : reviewNote.Trim();
        WriteFile(target);
        return target;
    }

    public HumanFeedbackDigest GetHumanFeedback(string? suiteId = null)
    {
        var all = ListAll()
            .Where(e => string.IsNullOrWhiteSpace(suiteId) || string.Equals(e.SuiteId, suiteId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var baseline = all.FirstOrDefault(e => string.Equals(e.Status, "Baseline", StringComparison.OrdinalIgnoreCase));
        var rejected = all.Where(e => string.Equals(e.Status, "Rejected", StringComparison.OrdinalIgnoreCase)).Take(5).ToList();
        var pending = all.Where(e => string.Equals(e.Status, "PendingReview", StringComparison.OrdinalIgnoreCase)).Take(10).ToList();
        return new HumanFeedbackDigest(baseline, rejected, pending);
    }

    public string BuildAiOptimizationBrief(string? focusExperimentId = null)
    {
        var feedback = GetHumanFeedback();
        var focus = !string.IsNullOrWhiteSpace(focusExperimentId)
            ? GetById(focusExperimentId)
            : feedback.ActiveBaseline ?? ListAll().FirstOrDefault();

        var sb = new StringBuilder();
        sb.AppendLine("# PromeSim AI ACR 优化任务简报");
        sb.AppendLine();
        if (focus != null)
        {
            sb.AppendLine($"- 目标基准实验：`{focus.Id}` ({focus.Name})，状态：`{focus.Status}`");
            sb.AppendLine($"- 套件：`{focus.SuiteId}` ({focus.SuiteName})");
            sb.AppendLine($"- 加权综合 EP/s：`{focus.CompositeEpPerSecond:F2}` | 属性来源：`{focus.StatsSource}` (Lv{focus.Stats.Level}, SkS={focus.Stats.SkillSpeed}, Crit={focus.Stats.CriticalHit}, DH={focus.Stats.DirectHit})");
            sb.AppendLine();
            sb.AppendLine("## 各场景基线成绩");
            foreach (var s in focus.Scenarios)
            {
                sb.AppendLine($"- `{s.ScenarioId}` ({s.ScenarioName}): EP/s={s.EffectivePotencyPerSecond:F2}, 团辅占比={s.RaidBuffSharePct:F1}%, GCD覆盖={s.GcdUptimePct:F2}%, Clip={s.TotalClipMs}ms, 溢出={s.GaugeOvercapTotal}");
            }
            sb.AppendLine();
            sb.AppendLine("## 当前 Top 扣分诊断（优先攻克）");
            if (focus.TopDiagnostics.Count == 0)
            {
                sb.AppendLine("- 无显著结构性扣分项，可结合 Beam Search 探索团辅对齐微调。");
            }
            else
            {
                foreach (var d in focus.TopDiagnostics.Take(6))
                {
                    sb.AppendLine($"- [{d.Severity}] `{d.Code}` (预估损失 {d.EstimatedLossPotency:F0} 威): {d.Summary} → 建议检查 `{d.SuggestedSourceHint}`");
                }
            }
        }
        else
        {
            sb.AppendLine("- 尚未建立基线，请先运行 `sim_run_suite`（或 `PromeSim.Cli suite --save-exp baseline`）建立当前 ACR 基线。");
        }

        if (feedback.RecentRejected.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## 人类开发者历史驳回约束（必须遵守，禁止重复踩坑）");
            foreach (var rej in feedback.RecentRejected)
            {
                sb.AppendLine($"- `{rej.Id}` ({rej.Name}): {rej.HumanReviewNote}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("## 标准执行闭环");
        sb.AppendLine("1. 调用 `sim_get_human_feedback` / `sim_diagnose` 确认当前基线与人类约束。");
        sb.AppendLine("2. 如需参考理论上限，调用 `sim_optimize` 对比 2GCD/3GCD 团辅窗口差异。");
        sb.AppendLine("3. 仅在必要处修改目标 ACR 对应 Resolver/Opener 代码，重新编译插件并跑 `sim_run_suite(saveAsExperiment=true, compareBaseline=true)`。");
        sb.AppendLine("4. 必须全部门禁 `Gate.Passed == true` 才提交给人类开发者在 `PromeSim.Web`（http://127.0.0.1:5188）中审阅并晋升基线。");
        return sb.ToString();
    }

    private void WriteFile(ExperimentRecord record)
    {
        var path = Path.Combine(_dir, $"{record.Id}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(record, JsonOptions), new UTF8Encoding(false));
    }
}
