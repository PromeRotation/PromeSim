using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PromeSim.Core.Math;

namespace PromeSim.Data;

public sealed record LivePlayerSnapshot(
    bool Available,
    string Endpoint,
    string? Error,
    bool LoggedIn,
    int Level,
    int EffectiveLevel,
    int ClassJobId,
    string ClassJobName,
    int SkillSpeed,
    int SpellSpeed,
    int CriticalHit,
    int DirectHit,
    int Determination,
    int Tenacity,
    int WeaponDelayMs,
    int Haste)
{
    public PlayerStats ToPlayerStats(PlayerStats? fallback = null)
    {
        var baseStats = fallback ?? new PlayerStats();
        if (!Available || !LoggedIn)
            return baseStats;

        return new PlayerStats
        {
            Level = EffectiveLevel > 0 ? EffectiveLevel : (Level > 0 ? Level : baseStats.Level),
            JobId = ClassJobId > 0 ? (byte)ClassJobId : baseStats.JobId,
            SkillSpeed = SkillSpeed > 0 ? SkillSpeed : baseStats.SkillSpeed,
            CriticalHit = CriticalHit > 0 ? CriticalHit : baseStats.CriticalHit,
            DirectHit = DirectHit > 0 ? DirectHit : baseStats.DirectHit,
            Determination = Determination > 0 ? Determination : baseStats.Determination,
            Tenacity = Tenacity > 0 ? Tenacity : baseStats.Tenacity,
            WeaponDelayMs = WeaponDelayMs > 0 ? WeaponDelayMs : baseStats.WeaponDelayMs,
            NetworkLockTaxMs = baseStats.NetworkLockTaxMs,
            IncludeAutoAttacks = baseStats.IncludeAutoAttacks,
            AutoAttackPotency = baseStats.AutoAttackPotency,
        };
    }
}

public sealed record LiveActionSnapshot(
    bool Available,
    uint ActionId,
    string? Error,
    string RawJson);

/// <summary>
/// 可选的卫月 MCP (DalamudMCP) Streamable HTTP 客户端：
/// 自动发现本机端口（默认 http://127.0.0.1:18777/mcp），读取当前游戏内实时角色属性面板与技能参数。
/// </summary>
public sealed class DalamudMcpClient
{
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly string? _authToken;
    private string? _sessionId;
    private int _rpcId;

    public DalamudMcpClient(string? endpoint = null, string? authToken = null, TimeSpan? timeout = null)
    {
        var (detectedUrl, detectedToken) = DetectDefaultConfig();
        _endpoint = string.IsNullOrWhiteSpace(endpoint) ? detectedUrl : endpoint.Trim();
        _authToken = string.IsNullOrWhiteSpace(authToken) ? detectedToken : authToken.Trim();
        _http = new HttpClient { Timeout = timeout ?? TimeSpan.FromSeconds(3) };
    }

    public string Endpoint => _endpoint;

    public static (string Endpoint, string? AuthToken) DetectDefaultConfig()
    {
        var defaultUrl = Environment.GetEnvironmentVariable("DALAMUD_MCP_URL");
        if (!string.IsNullOrWhiteSpace(defaultUrl))
            return (defaultUrl.Trim(), Environment.GetEnvironmentVariable("DALAMUD_MCP_TOKEN"));

        try
        {
            var cfgPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "XIVLauncherCN", "pluginConfigs", "DalamudMCP.json");
            if (File.Exists(cfgPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(cfgPath));
                var root = doc.RootElement;
                var port = root.TryGetProperty("Port", out var p) && p.TryGetInt32(out var pv) && pv > 0 ? pv : 18777;
                var token = root.TryGetProperty("AuthToken", out var t) ? t.GetString() : null;
                return ($"http://127.0.0.1:{port}/mcp", string.IsNullOrWhiteSpace(token) ? null : token);
            }
        }
        catch
        {
            // 回退默认端口
        }

        return ("http://127.0.0.1:18777/mcp", null);
    }

    public async Task<LivePlayerSnapshot> ReadLivePlayerSnapshotAsync(CancellationToken ct = default)
    {
        try
        {
            await EnsureInitializedAsync(ct);

            var playerText = await CallToolAsync("get_local_player", new { }, ct);
            var attrText = await CallToolAsync("get_player_attributes", new { }, ct);

            using var pDoc = JsonDocument.Parse(playerText);
            using var aDoc = JsonDocument.Parse(attrText);

            var pRoot = pDoc.RootElement;
            var aRoot = aDoc.RootElement;

            var loggedIn = ReadBool(pRoot, "loggedIn");
            var available = ReadBool(aRoot, "available");
            if (!loggedIn || !available)
            {
                return new LivePlayerSnapshot(
                    false, _endpoint, "游戏客户端尚未登录角色或属性面板暂不可用",
                    loggedIn, 0, 0, 0, string.Empty, 0, 0, 0, 0, 0, 0, 0, 100);
            }

            var attrs = aRoot.TryGetProperty("attributes", out var sub) ? sub : aRoot;
            return new LivePlayerSnapshot(
                Available: true,
                Endpoint: _endpoint,
                Error: null,
                LoggedIn: true,
                Level: ReadInt(pRoot, "level"),
                EffectiveLevel: ReadInt(pRoot, "effectiveLevel", ReadInt(pRoot, "level")),
                ClassJobId: ReadInt(pRoot, "classJobId"),
                ClassJobName: ReadString(pRoot, "classJob"),
                SkillSpeed: ReadInt(attrs, "skillSpeed"),
                SpellSpeed: ReadInt(attrs, "spellSpeed"),
                CriticalHit: ReadInt(attrs, "criticalHit"),
                DirectHit: ReadInt(attrs, "directHitRate"),
                Determination: ReadInt(attrs, "determination"),
                Tenacity: ReadInt(attrs, "tenacity"),
                WeaponDelayMs: ReadInt(attrs, "delay", 3360),
                Haste: ReadInt(attrs, "haste", 100));
        }
        catch (Exception ex)
        {
            return new LivePlayerSnapshot(
                false, _endpoint, $"卫月 MCP 未连接或读取失败：{ex.Message}",
                false, 0, 0, 0, string.Empty, 0, 0, 0, 0, 0, 0, 0, 100);
        }
    }

    public async Task<LiveActionSnapshot> ReadLiveActionAsync(uint actionId, CancellationToken ct = default)
    {
        try
        {
            await EnsureInitializedAsync(ct);
            var text = await CallToolAsync("get_action", new { actionId }, ct);
            return new LiveActionSnapshot(true, actionId, null, text);
        }
        catch (Exception ex)
        {
            return new LiveActionSnapshot(false, actionId, ex.Message, string.Empty);
        }
    }

    private async Task EnsureInitializedAsync(CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(_sessionId))
            return;

        var payload = new
        {
            jsonrpc = "2.0",
            id = Interlocked.Increment(ref _rpcId),
            method = "initialize",
            params_ = new
            {
                protocolVersion = "2024-11-05",
                capabilities = new { },
                clientInfo = new { name = "PromeSim", version = "1.0" },
            },
        };

        var json = JsonSerializer.Serialize(payload).Replace("\"params_\"", "\"params\"");
        using var resp = await SendRpcAsync(json, ct);
        if (resp.Headers.TryGetValues("Mcp-Session-Id", out var vals))
        {
            _sessionId = vals.FirstOrDefault();
        }
    }

    private async Task<string> CallToolAsync(string toolName, object arguments, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref _rpcId);
        var json = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            method = "tools/call",
            @params = new { name = toolName, arguments },
        });

        using var resp = await SendRpcAsync(json, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);

        // 兼容 application/json 与 text/event-stream (data: {...}) 两种 MCP 响应
        var jsonPayload = ExtractJsonFromMaybeSse(raw);
        using var doc = JsonDocument.Parse(jsonPayload);
        if (doc.RootElement.TryGetProperty("error", out var err))
            throw new InvalidOperationException(err.ToString());

        if (doc.RootElement.TryGetProperty("result", out var result)
            && result.TryGetProperty("content", out var content)
            && content.ValueKind == JsonValueKind.Array
            && content.GetArrayLength() > 0
            && content[0].TryGetProperty("text", out var textProp))
        {
            return textProp.GetString() ?? "{}";
        }

        return jsonPayload;
    }

    private async Task<HttpResponseMessage> SendRpcAsync(string json, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, _endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (!string.IsNullOrEmpty(_sessionId))
            req.Headers.TryAddWithoutValidation("Mcp-Session-Id", _sessionId);
        if (!string.IsNullOrEmpty(_authToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _authToken);

        var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return resp;
    }

    private static string ExtractJsonFromMaybeSse(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith('{'))
            return trimmed;

        foreach (var line in trimmed.Split('\n'))
        {
            var l = line.Trim();
            if (l.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var candidate = l[5..].Trim();
                if (candidate.StartsWith('{'))
                    return candidate;
            }
        }

        return trimmed;
    }

    private static bool ReadBool(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;

    private static int ReadInt(JsonElement el, string prop, int fallback = 0)
        => el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var n) ? n : fallback;

    private static string ReadString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) ? (v.GetString() ?? string.Empty) : string.Empty;
}
