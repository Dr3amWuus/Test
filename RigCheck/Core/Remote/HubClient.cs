using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RigCheck.Core;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;

namespace RigCheck.Remote;

/// <summary>
/// Reports the live status of this PC to a "RigCheck Hub" on the home server every few seconds,
/// uploads finished PDF reports and receives commands (stop / start) from the phone web app.
/// </summary>
public sealed class HubClient : IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static string AppVersion => typeof(HubClient).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private readonly HttpClient _http;
    private readonly SensorHub _hub;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<(string run, int step), StepPeaks> _peakCache = new();
    private Task? _loop;
    private HubSystem? _system;

    public string BaseUrl { get; }
    public string PcId { get; }
    public string PcName { get; }
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(3);
    public Func<TestRun?> GetRun { get; init; } = () => null;
    public Func<string?> GetCustomer { get; init; } = () => null;
    public Func<HubCaps?> GetCaps { get; init; } = () => null;

    /// <summary>Raised on a background thread for each command from the hub.</summary>
    public event Action<HubCommand>? CommandReceived;

    public bool Connected { get; private set; }
    public DateTime? LastContact { get; private set; }
    public string? LastError { get; private set; }
    public string HubName { get; private set; } = "";

    public HubClient(string url, string token, string pcId, string pcName, SensorHub hub)
    {
        BaseUrl = NormalizeUrl(url);
        PcId = pcId;
        PcName = string.IsNullOrWhiteSpace(pcName) ? Environment.MachineName : pcName.Trim();
        _hub = hub;
        _http = CreateHttp(BaseUrl, token);
    }

    public static string NormalizeUrl(string url)
    {
        url = (url ?? "").Trim();
        if (url.Length == 0) return url;
        if (!url.Contains("://")) url = "http://" + url;
        return url.TrimEnd('/') + "/";
    }

    private static HttpClient CreateHttp(string baseUrl, string token)
    {
        var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.Add(HubProtocol.TokenHeader, token ?? "");
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RigCheck", AppVersion));
        return http;
    }

    /// <summary>Checks URL + token. Returns a German message for the UI.</summary>
    public static async Task<(bool ok, string message)> TestConnectionAsync(string url, string token)
    {
        try
        {
            using var http = CreateHttp(NormalizeUrl(url), token);
            using var resp = await http.GetAsync("api/ping");
            if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized) return (false, "Verbunden, aber der Token ist falsch.");
            if (!resp.IsSuccessStatusCode) return (false, $"Server antwortet mit Fehler {(int)resp.StatusCode}.");
            var reply = await resp.Content.ReadFromJsonAsync<HubReply>(Json);
            return (true, $"Verbindung OK – {reply?.HubName ?? "RigCheck Hub"}");
        }
        catch (Exception ex) { return (false, "Keine Verbindung: " + Short(ex)); }
    }

    public void Start() => _loop ??= Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            await SendStatusAsync();
            try { await Task.Delay(Interval, _cts.Token); } catch (TaskCanceledException) { }
        }
    }

    public async Task<bool> SendStatusAsync()
    {
        try
        {
            var status = BuildStatus();
            using var resp = await _http.PostAsJsonAsync("api/status", status, Json, _cts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                Fail(resp.StatusCode == System.Net.HttpStatusCode.Unauthorized ? "Token wird vom Server abgelehnt" : $"Server-Fehler {(int)resp.StatusCode}");
                return false;
            }
            var reply = await resp.Content.ReadFromJsonAsync<HubReply>(Json, _cts.Token);
            Connected = true; LastError = null; LastContact = DateTime.Now;
            if (!_synced && GetArchive != null) { _synced = true; _ = Task.Run(() => SyncArchiveAsync(GetArchive())); }
            if (reply != null)
            {
                HubName = reply.HubName;
                foreach (var c in reply.Commands)
                    try { CommandReceived?.Invoke(c); } catch { }
            }
            return true;
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { return false; }
        catch (Exception ex) { Fail(Short(ex)); return false; }
    }

    private void Fail(string msg) { Connected = false; LastError = msg; }

    private static string Short(Exception ex)
    {
        var e = ex;
        while (e.InnerException != null) e = e.InnerException;
        return e is TaskCanceledException ? "Zeitüberschreitung" : e.Message;
    }

    /// <summary>Uploads a finished PDF report to the hub (stored there, optionally forwarded to Paperless).</summary>
    public async Task<bool> UploadReportAsync(string pdfPath, string? runId)
    {
        try
        {
            await using var fs = File.OpenRead(pdfPath);
            using var content = new StreamContent(fs);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            string q = $"api/report?pcId={Uri.EscapeDataString(PcId)}&runId={Uri.EscapeDataString(runId ?? "")}&name={Uri.EscapeDataString(Path.GetFileName(pdfPath))}";
            using var resp = await _http.PostAsync(q, content, _cts.Token);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Sends a finished run to the workshop history of the hub.</summary>
    public async Task<bool> UploadRunAsync(HubRunRecord record)
    {
        try
        {
            using var resp = await _http.PostAsJsonAsync("api/run", record, Json, _cts.Token);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    private bool _synced;

    /// <summary>Uploads runs from the local "Verlauf" folder that the hub does not know yet (once per connection; also runs tested offline).</summary>
    public async Task<int> SyncArchiveAsync(IEnumerable<HubRunRecord> local)
    {
        try
        {
            var known = await _http.GetFromJsonAsync<List<string>>("api/run-ids", Json, _cts.Token) ?? new();
            var set = new HashSet<string>(known);
            int n = 0;
            foreach (var r in local.Where(r => !set.Contains(r.Id)))
                if (await UploadRunAsync(r)) n++;
            _synced = true;
            return n;
        }
        catch { _synced = false; return -1; }
    }

    /// <summary>Called by the app: source of the local archive for <see cref="SyncArchiveAsync"/>.</summary>
    public Func<IEnumerable<HubRunRecord>>? GetArchive { get; init; }

    // ------------------------------------------------------------------ status

    public HubStatus BuildStatus()
    {
        var run = GetRun();
        var snap = _hub.Latest;
        var status = new HubStatus
        {
            PcId = PcId,
            PcName = PcName,
            Customer = GetCustomer(),
            AppVersion = AppVersion,
            System = _system ??= DescribeSystem(),
            SensorHint = _hub.Hint,
            Ips = LocalIps(),
            Caps = SafeCaps(),
            Sensors = new HubSensors
            {
                CpuTemp = R(snap?.CpuTemp), CpuPower = R(snap?.CpuPower), CpuClock = R(snap?.CpuClock, 0), CpuLoad = R(snap?.CpuLoad),
                GpuTemp = R(snap?.GpuTemp), GpuHotspot = R(snap?.GpuHotspot), GpuPower = R(snap?.GpuPower), GpuLoad = R(snap?.GpuLoad),
                RamLoad = R(snap?.RamLoad),
            },
        };
        if (run != null)
        {
            status.Run = DescribeRun(run);
            var log = run.FullLog;
            status.Log = log.Skip(Math.Max(0, log.Count - 30)).ToList();
        }
        return status;
    }

    private HubCaps? SafeCaps() { try { return GetCaps(); } catch { return null; } }

    private List<string>? _ips;
    private DateTime _ipsTime;

    /// <summary>IPv4 addresses of active network adapters (cached for 30 s).</summary>
    public List<string> LocalIps()
    {
        if (_ips != null && DateTime.Now - _ipsTime < TimeSpan.FromSeconds(30)) return _ips;
        var list = new List<(int prio, string ip)>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                int prio = ni.NetworkInterfaceType switch
                {
                    System.Net.NetworkInformation.NetworkInterfaceType.Ethernet => 0,
                    System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211 => 1,
                    _ => 2,
                };
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                    var ip = a.Address.ToString();
                    if (ip.StartsWith("169.254.") || ip.StartsWith("127.")) continue;
                    list.Add((prio, ip));
                }
            }
        }
        catch { }
        _ipsTime = DateTime.Now;
        return _ips = list.OrderBy(x => x.prio).Select(x => x.ip).Distinct().Take(4).ToList();
    }

    /// <summary>Stores a benchmark result on the hub and returns the comparison with other PCs (null if the hub is unreachable).</summary>
    public BenchmarkComparison? CompareBenchmark(BenchmarkSample sample)
    {
        try
        {
            sample.PcId = PcId; sample.PcName = PcName;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            using var resp = _http.PostAsJsonAsync("api/benchmark", sample, Json, cts.Token).GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode) return null;
            return resp.Content.ReadFromJsonAsync<BenchmarkComparison>(Json, cts.Token).GetAwaiter().GetResult();
        }
        catch { return null; }
    }

    private static double? R(double? v, int digits = 1) => v.HasValue && double.IsFinite(v.Value) ? Math.Round(v.Value, digits) : null;

    private HubRun DescribeRun(TestRun run)
    {
        var r = new HubRun
        {
            Id = run.Id,
            Title = run.Title,
            IsCompleteCheck = run.IsCompleteCheck,
            // stays "running" until the assessment (traffic light) is ready, so the hub reports the final result
            Running = run.IsRunning || (run.EndTime != null && !run.Assessed),
            Result = run.Result switch
            {
                RunResult.Passed => "passed", RunResult.PassedWithNotes => "notes", RunResult.Failed => "failed",
                RunResult.Aborted => "aborted", _ => "running",
            },
            ResultText = run.ResultText,
            Progress = Math.Round(run.Progress, 4),
            ElapsedSec = Math.Round(run.Elapsed.TotalSeconds),
            RemainingSec = run.IsRunning ? Math.Round(run.Remaining.TotalSeconds) : 0,
            StepIndex = run.CurrentIndex,
            StepName = run.Current?.Name,
            InPause = run.InPause,
            Errors = run.ErrorCount,
            StartTime = run.StartTime,
            EndTime = run.EndTime,
        };

        for (int i = 0; i < run.Steps.Count; i++)
        {
            var s = run.Steps[i];
            var hs = new HubStep
            {
                Name = s.Name,
                PlannedSec = Math.Round(s.Planned.TotalSeconds),
                State = s.SkipReason != null ? "skipped" : s.Done ? "done" : s.Session != null ? "running" : "pending",
                Errors = s.Session?.ErrorCount ?? 0,
                Failed = s.Session?.Result == SessionResult.Failed,
            };
            if (s.Done || s.SkipReason != null) hs.Result = s.ResultLabel;
            if (s.Session != null && s.Session.StartTime != default)
            {
                StepPeaks p;
                if (s.Done && _peakCache.TryGetValue((run.Id, i), out var cached)) p = cached;
                else
                {
                    p = TestRun.Peaks(_hub, s.Session);
                    if (s.Done) _peakCache[(run.Id, i)] = p;
                }
                hs.CpuTempMax = R(p.CpuTemp); hs.GpuTempMax = R(p.GpuTemp);
                r.CpuTempMax = Max(r.CpuTempMax, hs.CpuTempMax);
                r.GpuTempMax = Max(r.GpuTempMax, hs.GpuTempMax);
            }
            r.Steps.Add(hs);
        }
        if (run.Assessed)
        {
            r.Verdict = Core.Checks.Ampel.Key(run.Verdict);
            r.VerdictText = run.VerdictText;
            r.Findings = run.Findings.Select(f => new HubFinding
            {
                Severity = f.Severity.ToString().ToLowerInvariant(), Category = f.Category, Title = f.Title, Detail = f.Detail,
            }).ToList();
        }
        return r;
    }

    private static double? Max(double? a, double? b) => a == null ? b : b == null ? a : Math.Max(a.Value, b.Value);

    public static HubSystem DescribeSystem()
    {
        var sys = new HubSystem();
        try { sys.Cpu = SystemInfo.CpuName; } catch { }
        try { sys.Ram = SystemInfo.FormatBytes(SystemInfo.Memory().total); } catch { }
        try { sys.Os = SystemInfo.OsName; } catch { }
        try { sys.Board = SystemInfo.Mainboard; } catch { }
        try { sys.Gpu = string.Join(", ", SystemInfo.Gpus.Select(g => g.Name)); } catch { }
        if (string.IsNullOrEmpty(sys.Gpu)) sys.Gpu = null;
        return sys;
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        _http.Dispose();
    }
}
