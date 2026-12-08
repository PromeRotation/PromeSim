using System.Text.Encodings.Web;
using System.Text.Json;
using PromeSim.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});

builder.Services.AddSingleton<SimApiService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/meta", (string? job, string? adapterId, SimApiService svc) => Results.Ok(svc.GetMeta(job, adapterId)));

app.MapGet("/api/adapters", (SimApiService svc) => Results.Ok(svc.ListAdapters()));

app.MapPost("/api/adapters/reload", (string? job, string? adapterId, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.ReloadAdapters(job, adapterId));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/gcd-preview", (StatsDto stats, SimApiService svc) => Results.Ok(svc.ComputeStatPreview(stats)));

app.MapPost("/api/simulate", (SimulateRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.Simulate(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/sweep", (SweepRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.Sweep(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/optimize", (OptimizeRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.Optimize(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/extract", (ExtractRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.ExtractFromSqpack(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/timelines", (SimApiService svc) => Results.Ok(svc.ListTimelines()));

app.MapGet("/api/timelines/{id}", (string id, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.GetTimeline(id));
    }
    catch (FileNotFoundException ex)
    {
        return Results.NotFound(new { error = ex.Message });
    }
});

app.MapPost("/api/timelines/import", async (TimelineImportRequest req, SimApiService svc, CancellationToken ct) =>
{
    try
    {
        return Results.Ok(await svc.ImportTimelineAsync(req, ct));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/timelines/save", (TimelineSaveRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.SaveTimeline(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapDelete("/api/timelines/{id}", (string id, SimApiService svc) =>
{
    return svc.DeleteTimeline(id)
        ? Results.Ok(new { deleted = true, id })
        : Results.NotFound(new { error = $"未找到时间轴：{id}" });
});

app.MapPost("/api/simulate/batch", (BatchSimulateRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.BatchSimulate(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/dalamud/player", async (string? endpoint, SimApiService svc, CancellationToken ct) =>
{
    return Results.Ok(await svc.ReadDalamudLivePlayerAsync(endpoint, ct));
});

app.MapPost("/api/suite/run", (SuiteRunRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.RunSuite(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/experiments", (SimApiService svc) => Results.Ok(svc.ListExperiments()));

app.MapGet("/api/experiments/feedback", (SimApiService svc) => Results.Ok(svc.GetHumanFeedback()));

app.MapGet("/api/experiments/brief", (string? experimentId, SimApiService svc) =>
    Results.Ok(new { brief = svc.BuildAiBrief(experimentId) }));

app.MapPost("/api/experiments/{id}/approve", (string id, ReviewDecisionRequest? req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.ApproveExperiment(id, req?.Note));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/experiments/{id}/reject", (string id, ReviewDecisionRequest? req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.RejectExperiment(id, req?.Note ?? "人工驳回"));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/mitigation/timelines", (SimApiService svc) => Results.Ok(svc.ListDamageTimelines()));

app.MapGet("/api/mitigation/skills", (SimApiService svc) => Results.Ok(svc.GetMitigationSkills()));

app.MapGet("/api/mitigation/catalog", (SimApiService svc) => Results.Ok(svc.GetUltimateBossSkillCatalog()));

app.MapPost("/api/mitigation/solve", (MitigationSolveRequest req, SimApiService svc) =>
{
    try
    {
        return Results.Ok(svc.SolveMitigation(req));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/mitigation/extract-fflogs", async (FflogsDamageExtractRequest req, SimApiService svc, CancellationToken ct) =>
{
    try
    {
        return Results.Ok(await svc.ExtractFflogsDamageAsync(req, ct));
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

var listenUrl = Environment.GetEnvironmentVariable("PROMESIM_URL") ?? "http://127.0.0.1:5188";
if (args.Length == 0 && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    app.Urls.Add(listenUrl);
}

app.Run();
