using System.Net;
using System.Text;
using PromeSim.Core.Engine;

namespace PromeSim.Core.Reporting;

/// <summary>
/// 导出零外部依赖的独立交互式 HTML 时间轴报告（支持缩放、团辅高亮、卡 GCD 标红与技能构成表）。
/// </summary>
public static class HtmlTimelineExporter
{
    public static void Export(SimReport report, string outputPath)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
        sb.AppendLine($"<title>PromeSim Report - {WebUtility.HtmlEncode(report.DriverName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body{font-family:system-ui,-apple-system,'Segoe UI',sans-serif;background:#111318;color:#e5e7eb;margin:20px;}");
        sb.AppendLine(".cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:12px;margin:16px 0;}");
        sb.AppendLine(".card{background:#1b1f29;border:1px solid #2b3242;border-radius:8px;padding:12px;}");
        sb.AppendLine(".label{font-size:12px;color:#9ca3af;}.val{font-size:20px;font-weight:700;margin-top:4px;color:#f3f4f6;}");
        sb.AppendLine(".timeline{overflow-x:auto;background:#171a22;border:1px solid #2b3242;border-radius:8px;padding:14px;white-space:nowrap;}");
        sb.AppendLine(".chip{display:inline-block;margin:2px;padding:4px 7px;border-radius:5px;font-size:12px;vertical-align:top;}");
        sb.AppendLine(".gcd{background:#2563eb;color:#fff;}.ogcd{background:#7c3aed;color:#fff;font-size:11px;margin-top:6px;}.item{background:#d97706;color:#fff;}");
        sb.AppendLine(".raid{box-shadow:0 0 0 2px #facc15;}.clip{outline:2px solid #ef4444;}");
        sb.AppendLine("table{width:100%;border-collapse:collapse;margin-top:16px;font-size:13px;}");
        sb.AppendLine("th,td{border-bottom:1px solid #2b3242;padding:8px 10px;text-align:left;}th{color:#9ca3af;background:#1b1f29;}");
        sb.AppendLine("</style></head><body>");

        sb.AppendLine($"<h2>PromeSim 离线循环威力报告：{WebUtility.HtmlEncode(report.DriverName)}</h2>");
        sb.AppendLine($"<p style='color:#9ca3af'>副本：{WebUtility.HtmlEncode(report.EncounterName)} | Lv{report.Level} | 技速 {report.SkillSpeed} (GCD {report.GcdMs / 1000.0:F2}s) | 时长 {report.DurationMs / 1000.0:F1}s</p>");

        sb.AppendLine("<div class='cards'>");
        AppendCard(sb, "总期望威力 (EP)", $"{report.TotalEffectivePotency:N0}");
        AppendCard(sb, "每秒期望威力 (EP/s)", $"{report.EffectivePotencyPerSecond:F2}");
        AppendCard(sb, "原始威力总计", $"{report.TotalRawPotency:N0}");
        AppendCard(sb, "团辅内威力占比", $"{report.RaidBuffEffectivePotencyShare:F1}%");
        AppendCard(sb, "GCD 覆盖率", $"{report.GcdUptimePercent:F2}%");
        AppendCard(sb, "累计卡 GCD", $"{report.TotalClipMs} ms");
        AppendCard(sb, "兽魂/量谱溢出", $"{report.GaugeOvercapTotal}");
        AppendCard(sb, "GCD / 能力技数", $"{report.GcdCount} / {report.OgcdCount}");
        sb.AppendLine("</div>");

        sb.AppendLine("<h3>技能时间轴（黄框=团辅窗口，红边=发生卡 GCD）</h3><div class='timeline'>");
        foreach (var c in report.Timeline)
        {
            var cls = c.IsItem ? "chip item" : c.IsGcd ? "chip gcd" : "chip ogcd";
            if (c.InRaidBuff) cls += " raid";
            if (c.ClipMs > 0) cls += " clip";
            var title = $"{c.TimeMs / 1000.0:F2}s | {c.Name} ({c.ActionId}) | 裸威:{c.RawPotency:F0} 期望:{c.EffectivePotency:F1} | 量谱:{c.GaugeAfter} | Clip:{c.ClipMs}ms | Buff:{c.ActiveBuffSummary}";
            sb.Append($"<span class='{cls}' title='{WebUtility.HtmlEncode(title)}'>{c.TimeMs / 1000.0:F1}s<br>{WebUtility.HtmlEncode(c.Name)}</span>");
        }
        sb.AppendLine("</div>");

        sb.AppendLine("<h3>技能威力构成</h3><table><thead><tr><th>技能</th><th>ID</th><th>次数</th><th>原始威力</th><th>期望威力 (EP)</th><th>占比</th></tr></thead><tbody>");
        foreach (var row in report.Breakdown)
        {
            sb.AppendLine($"<tr><td>{WebUtility.HtmlEncode(row.Name)}</td><td>{row.ActionId}</td><td>{row.Count}</td><td>{row.TotalRawPotency:N0}</td><td>{row.TotalEffectivePotency:N1}</td><td>{row.SharePercent:F2}%</td></tr>");
        }
        sb.AppendLine("</tbody></table></body></html>");

        File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));
    }

    private static void AppendCard(StringBuilder sb, string label, string val)
    {
        sb.AppendLine($"<div class='card'><div class='label'>{WebUtility.HtmlEncode(label)}</div><div class='val'>{WebUtility.HtmlEncode(val)}</div></div>");
    }
}
