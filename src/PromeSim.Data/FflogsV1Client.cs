using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using PromeSim.Core.Replay;

namespace PromeSim.Data;

/// <summary>
/// 通用 FFLogs v1 只读拉取客户端：供将任意职业的实机战斗日志抓取并脱敏导出为 FflogsReplayDataset JSON。
/// 安全约束：绝不在源码或配置中硬编码任何 API Key；密钥仅在运行期从参数、环境变量或本机只读配置动态解析且不写入日志/产物。
/// </summary>
public sealed class FflogsV1Client : IDisposable
{
    public const string DefaultBaseUrl = "https://cn.fflogs.com/v1";

    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string _apiKey;

    private static readonly Regex CodePattern = new(@"^[A-Za-z0-9]{6,32}$", RegexOptions.Compiled);

    public FflogsV1Client(string? apiKey = null, string? baseUrl = null, TimeSpan? timeout = null)
    {
        _apiKey = ResolveApiKey(apiKey);
        _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.TrimEnd('/');
        _http = new HttpClient
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PromeSim-FflogsClient/1.0");
    }

    public static string ResolveApiKey(string? explicitApiKey = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitApiKey))
            return explicitApiKey.Trim();

        var envKey = Environment.GetEnvironmentVariable("FFLOGS_API_KEY")
            ?? Environment.GetEnvironmentVariable("PROMESIM_FFLOGS_API_KEY");
        if (!string.IsNullOrWhiteSpace(envKey))
            return envKey.Trim();

        var keyFile = Environment.GetEnvironmentVariable("PROMESIM_FFLOGS_KEY_FILE");
        if (!string.IsNullOrWhiteSpace(keyFile) && File.Exists(keyFile))
        {
            var raw = File.ReadAllText(keyFile).Trim();
            if (!string.IsNullOrWhiteSpace(raw))
                return raw;
        }

        throw new InvalidOperationException("未检测到 FFLogs API Key。请设置环境变量 FFLOGS_API_KEY / PROMESIM_FFLOGS_API_KEY、指定 PROMESIM_FFLOGS_KEY_FILE，或通过参数显式传入。");
    }

    public async Task<JsonDocument> FetchReportFightsAsync(string reportCode, CancellationToken ct = default)
    {
        ValidateReportCode(reportCode);
        var url = $"{_baseUrl}/report/fights/{reportCode}?translate=true&api_key={Uri.EscapeDataString(_apiKey)}";
        return await GetJsonAsync(url, ct);
    }

    public async Task<List<JsonElement>> FetchEventsAsync(
        string reportCode,
        string view,
        long startMs,
        long endMs,
        int? sourceId = null,
        int hostility = 0,
        string? filter = null,
        CancellationToken ct = default)
    {
        ValidateReportCode(reportCode);
        var all = new List<JsonElement>();
        long pageStart = startMs;

        while (true)
        {
            var qs = $"start={pageStart}&end={endMs}&hostility={hostility}&translate=true&api_key={Uri.EscapeDataString(_apiKey)}";
            if (sourceId.HasValue)
                qs += $"&sourceid={sourceId.Value}";
            if (!string.IsNullOrWhiteSpace(filter))
                qs += $"&filter={Uri.EscapeDataString(filter)}";

            var url = $"{_baseUrl}/report/events/{view}/{reportCode}?{qs}";
            using var doc = await GetJsonAsync(url, ct);
            var root = doc.RootElement;

            if (root.TryGetProperty("events", out var evArr) && evArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var ev in evArr.EnumerateArray())
                    all.Add(ev.Clone());
            }

            if (root.TryGetProperty("nextPageTimestamp", out var nextEl)
                && nextEl.ValueKind == JsonValueKind.Number
                && nextEl.TryGetInt64(out var nextTs)
                && nextTs > pageStart)
            {
                pageStart = nextTs;
            }
            else
            {
                break;
            }
        }

        return all;
    }

    public static void SaveSanitizedDataset(FflogsReplayDataset dataset, string outputPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var json = JsonSerializer.Serialize(dataset, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        File.WriteAllText(outputPath, json);
    }

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(url, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"FFLogs v1 请求失败: HTTP {(int)resp.StatusCode}");
        return JsonDocument.Parse(body);
    }

    private static void ValidateReportCode(string reportCode)
    {
        if (string.IsNullOrWhiteSpace(reportCode) || !CodePattern.IsMatch(reportCode))
            throw new ArgumentException($"无效的 FFLogs 报告代码：{reportCode}", nameof(reportCode));
    }

    public void Dispose() => _http.Dispose();
}
