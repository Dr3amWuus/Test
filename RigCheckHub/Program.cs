using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using RigCheck.Remote;
using RigCheckHub;

if (args.Contains("--healthcheck"))
{
    // Used by the Docker HEALTHCHECK (the aspnet image has no curl).
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        var hcPort = Environment.GetEnvironmentVariable("LISTEN_PORT") ?? Environment.GetEnvironmentVariable("HUB_PORT") ?? "8088";
        return (await http.GetAsync($"http://127.0.0.1:{hcPort}/healthz")).IsSuccessStatusCode ? 0 : 1;
    }
    catch { return 1; }
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; });
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 64 << 20);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 64 << 20);
// LISTEN_PORT = port inside the container (fixed 8080); HUB_PORT = port when run directly without Docker.
if (Environment.GetEnvironmentVariable("ASPNETCORE_URLS") == null)
    builder.WebHost.UseUrls($"http://0.0.0.0:{Environment.GetEnvironmentVariable("LISTEN_PORT") ?? Environment.GetEnvironmentVariable("HUB_PORT") ?? "8088"}");

var cfg = HubConfig.FromEnvironment();
builder.Services.AddSingleton(cfg);
builder.Services.AddSingleton<HubStore>();
builder.Services.AddSingleton<Notifier>();
builder.Services.AddHttpClient();
builder.Services.AddHostedService<Watchdog>();

var app = builder.Build();
var log = app.Logger;
var store = app.Services.GetRequiredService<HubStore>();
var notifier = app.Services.GetRequiredService<Notifier>();

log.LogInformation("RigCheck Hub '{Name}' – Daten: {Dir}", cfg.HubName, cfg.DataDir);
log.LogInformation("Client-Token: {Token}", cfg.TokenGenerated ? cfg.Token + "  (automatisch erzeugt, gespeichert in token.txt)" : "aus HUB_TOKEN");
log.LogInformation("Web-App-Passwort: {Pw}", cfg.Password.Length > 0 ? "gesetzt" : "KEINS (jeder im Netzwerk kann die Web-App öffnen)");
log.LogInformation("Benachrichtigungen: {N}", notifier.Describe());
log.LogInformation("Paperless: {P}", cfg.PaperlessUrl.Length > 0 ? cfg.PaperlessUrl : "aus");

// ---------------------------------------------------------------- auth helpers
bool ClientOk(HttpContext ctx) =>
    ctx.Request.Headers.TryGetValue(HubProtocol.TokenHeader, out var t) && HubConfig.SecureEquals(t.ToString(), cfg.Token);

bool WebOk(HttpContext ctx) =>
    cfg.Password.Length == 0 || (ctx.Request.Cookies.TryGetValue("rc_auth", out var c) && HubConfig.SecureEquals(c, cfg.CookieValue));

app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path.Value ?? "";
    bool isClientApi = path is "/api/ping" or "/api/status" or "/api/report" or "/api/benchmark" or "/api/run" or "/api/run-ids";
    bool isPublic = path is "/api/login" or "/healthz" || !path.StartsWith("/api/") && !path.StartsWith("/reports/");
    if (isClientApi && !ClientOk(ctx)) { ctx.Response.StatusCode = 401; return; }
    if (!isClientApi && !isPublic && !WebOk(ctx)) { ctx.Response.StatusCode = 401; return; }
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers["Cache-Control"] = "no-cache",
});

// ---------------------------------------------------------------- RigCheck PCs → hub
app.MapGet("/healthz", () => Results.Ok(new { ok = true }));

app.MapGet("/api/ping", () => Results.Json(new HubReply { HubName = cfg.HubName }));

app.MapPost("/api/status", (HubStatus status, HttpContext ctx) =>
{
    if (string.IsNullOrWhiteSpace(status.PcId)) return Results.BadRequest();
    var (commands, events) = store.Update(status, ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString());
    foreach (var e in events) notifier.Send(e);
    return Results.Json(new HubReply { HubName = cfg.HubName, Commands = commands });
});

app.MapPost("/api/report", async (HttpContext ctx, string pcId, string? runId, string? name) =>
{
    using var ms = new MemoryStream();
    await ctx.Request.Body.CopyToAsync(ms);
    var bytes = ms.ToArray();
    if (bytes.Length < 5 || Encoding.ASCII.GetString(bytes, 0, 5) != "%PDF-") return Results.BadRequest("kein PDF");
    var info = store.SaveReport(pcId, runId, name, bytes);
    log.LogInformation("Bericht empfangen: {File} ({Kb} KB)", info.File, bytes.Length / 1024);
    if (cfg.PaperlessUrl.Length > 0) _ = notifier.SendToPaperlessAsync(info, bytes);
    return Results.Ok(new { saved = info.File });
});

app.MapPost("/api/run", (HubRunRecord r) =>
{
    if (string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.PcId) || r.Id.Length > 64 || r.PcId.Length > 128) return Results.BadRequest();
    store.AddRun(r);
    log.LogInformation("Werkstatt: Test {Title} von {Pc} ({Customer}) gespeichert", r.Title, r.PcName, r.Customer);
    return Results.Ok();
});

app.MapGet("/api/run-ids", () => Results.Json(store.RunIds()));

// ---------------------------------------------------------------- web app
app.MapPost("/api/login", (LoginRequest req, HttpContext ctx) =>
{
    if (cfg.Password.Length > 0 && !HubConfig.SecureEquals(req.Password ?? "", cfg.Password))
    {
        Thread.Sleep(800);
        return Results.Unauthorized();
    }
    ctx.Response.Cookies.Append("rc_auth", cfg.CookieValue, new CookieOptions
    {
        HttpOnly = true, SameSite = SameSiteMode.Strict, Expires = DateTimeOffset.Now.AddDays(180), Secure = ctx.Request.IsHttps,
    });
    return Results.Ok();
});

app.MapGet("/api/overview", () => Results.Json(new
{
    hubName = cfg.HubName,
    now = DateTime.Now,
    offlineSeconds = cfg.OfflineSeconds,
    pcs = store.Overview(),
}));

app.MapGet("/api/pcs/{id}", (string id) => store.Detail(id) is { } d ? Results.Json(d) : Results.NotFound());

app.MapPost("/api/pcs/{id}/command", (string id, HubCommand cmd) =>
{
    if (cmd.Type is not ("stop" or "start")) return Results.BadRequest();
    if (cmd.Preset is not (null or "quick" or "standard" or "thorough" or "custom")) return Results.BadRequest();
    if (cmd.Minutes is < 1 or > 1440) return Results.BadRequest();
    cmd.Customer = cmd.Customer?.Trim() is { Length: > 0 } c ? (c.Length > 120 ? c[..120] : c) : null;
    cmd.Notes = cmd.Notes?.Trim() is { Length: > 0 } n ? (n.Length > 1000 ? n[..1000] : n) : null;
    return store.Enqueue(id, cmd) ? Results.Ok() : Results.NotFound();
});

app.MapPost("/api/benchmark", (BenchmarkSample s) =>
    string.IsNullOrWhiteSpace(s.Model) || s.Score <= 0 || !BenchmarkMath.ValidKind(s.Kind) ? Results.BadRequest() : Results.Json(store.AddBenchmark(s)));

app.MapGet("/api/benchmarks", () => Results.Json(store.BenchmarkSummary()));

app.MapDelete("/api/pcs/{id}", (string id) => store.Remove(id) ? Results.Ok() : Results.NotFound());

app.MapGet("/api/reports", () => Results.Json(store.Reports()));

app.MapGet("/api/workshop", () => Results.Json(store.Workshop()));

app.MapGet("/api/workshop/{pcId}", (string pcId) => store.WorkshopPc(pcId) is { } d ? Results.Json(d) : Results.NotFound());

app.MapDelete("/api/workshop/{pcId}", (string pcId) => store.RemoveWorkshopPc(pcId) ? Results.Ok() : Results.NotFound());

app.MapGet("/reports/{file}", (string file) =>
{
    var path = store.ReportPath(file);
    return path == null ? Results.NotFound() : Results.File(path, "application/pdf", enableRangeProcessing: true);
});

app.MapPost("/api/test-notification", async () =>
{
    var result = await notifier.SendAsync(new HubEvent("🔔 RigCheck Hub", "Testnachricht – Benachrichtigungen funktionieren.", "default", "bell"));
    return Results.Json(new { result });
});

await app.RunAsync();
return 0;

record LoginRequest(string? Password);
