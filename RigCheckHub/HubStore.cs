using System.Text.Json;
using System.Text.RegularExpressions;
using RigCheck.Remote;

namespace RigCheckHub;

public sealed record HubEvent(string Title, string Message, string Priority = "default", string Tags = "computer", string? PcId = null);

public sealed record Sample(long T, double? Ct, double? Gt, double? Cp, double? Gp, double? Cl, double? Gl);

public sealed class ReportInfo
{
    public string File { get; set; } = "";
    public string PcId { get; set; } = "";
    public string PcName { get; set; } = "";
    public string? Customer { get; set; }
    public string? RunId { get; set; }
    public string? Result { get; set; }
    public DateTime Time { get; set; }
    public long Size { get; set; }
    public string? Paperless { get; set; }
}

public sealed class PcState
{
    public string Id { get; set; } = "";
    public HubStatus Status { get; set; } = new();
    public DateTime LastSeen { get; set; }
    public string? RemoteIp { get; set; }
    // notification bookkeeping (persisted so a hub restart does not repeat messages)
    public string? StartNotifiedRun { get; set; }
    public string? ErrorNotifiedRun { get; set; }
    public string? EndNotifiedRun { get; set; }
    public bool OfflineNotified { get; set; }

    internal readonly List<Sample> History = new();
    internal readonly List<HubCommand> Pending = new();
}

/// <summary>In-memory state of all PCs, persisted to state.json; reports are stored as PDF files.</summary>
public sealed class HubStore
{
    private const int MaxHistory = 6 * 3600 / 2;
    private readonly object _lock = new();
    private readonly Dictionary<string, PcState> _pcs = new();
    private readonly List<ReportInfo> _reports = new();
    private readonly List<BenchmarkSample> _bench = new();
    private readonly string _benchFile;
    private readonly List<HubRunRecord> _runs = new();
    private readonly string _runsFile;
    private readonly HubConfig _cfg;
    private readonly string _stateFile, _reportDir;
    private DateTime _lastSave;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private sealed class Persisted
    {
        public List<PcState> Pcs { get; set; } = new();
        public List<ReportInfo> Reports { get; set; } = new();
    }

    public HubStore(HubConfig cfg)
    {
        _cfg = cfg;
        _stateFile = Path.Combine(cfg.DataDir, "state.json");
        _reportDir = Path.Combine(cfg.DataDir, "reports");
        _benchFile = Path.Combine(cfg.DataDir, "benchmarks.json");
        _runsFile = Path.Combine(cfg.DataDir, "werkstatt.json");
        try { if (File.Exists(_runsFile)) _runs.AddRange(JsonSerializer.Deserialize<List<HubRunRecord>>(File.ReadAllText(_runsFile), Json) ?? new()); } catch { }
        try { if (File.Exists(_benchFile)) _bench.AddRange(JsonSerializer.Deserialize<List<BenchmarkSample>>(File.ReadAllText(_benchFile), Json) ?? new()); } catch { }
        Directory.CreateDirectory(_reportDir);
        try
        {
            if (File.Exists(_stateFile) && JsonSerializer.Deserialize<Persisted>(File.ReadAllText(_stateFile), Json) is { } p)
            {
                foreach (var pc in p.Pcs) _pcs[pc.Id] = pc;
                _reports.AddRange(p.Reports.Where(r => File.Exists(Path.Combine(_reportDir, r.File))));
            }
        }
        catch { }
    }

    public void Save(bool force = false)
    {
        lock (_lock)
        {
            if (!force && DateTime.Now - _lastSave < TimeSpan.FromSeconds(20)) return;
            _lastSave = DateTime.Now;
            try
            {
                var tmp = _stateFile + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(new Persisted { Pcs = _pcs.Values.ToList(), Reports = _reports }, Json));
                File.Move(tmp, _stateFile, true);
            }
            catch { }
        }
    }

    /// <summary>Stores a status report; returns pending commands and events to notify about.</summary>
    public (List<HubCommand> commands, List<HubEvent> events) Update(HubStatus s, string? ip = null)
    {
        var events = new List<HubEvent>();
        List<HubCommand> commands;
        lock (_lock)
        {
            if (!_pcs.TryGetValue(s.PcId, out var pc)) _pcs[s.PcId] = pc = new PcState { Id = s.PcId };
            string name = string.IsNullOrWhiteSpace(s.PcName) ? s.PcId : s.PcName;
            var prev = pc.Status;
            bool wasOffline = pc.OfflineNotified;
            pc.Status = s;
            pc.LastSeen = DateTime.Now;
            pc.RemoteIp = ip;
            pc.OfflineNotified = false;
            if (wasOffline) events.Add(new HubEvent($"🔌 {name} wieder online", RunLine(s.Run) ?? "Meldet sich wieder.", "default", "electric_plug", s.PcId));

            var x = s.Sensors;
            pc.History.Add(new Sample(DateTimeOffset.Now.ToUnixTimeMilliseconds(), x.CpuTemp, x.GpuTemp, x.CpuPower, x.GpuPower, x.CpuLoad, x.GpuLoad));
            if (pc.History.Count > MaxHistory) pc.History.RemoveRange(0, pc.History.Count - MaxHistory);

            if (s.Run is { } run)
            {
                string who = name + (string.IsNullOrWhiteSpace(s.Customer) ? "" : $" ({s.Customer})");
                if (run.Running && pc.StartNotifiedRun != run.Id)
                {
                    pc.StartNotifiedRun = run.Id;
                    if (_cfg.NotifyStart) events.Add(new HubEvent($"▶️ {run.Title} gestartet", $"{who} · geplant ca. {Fmt(run.RemainingSec)}", "low", "arrow_forward", s.PcId));
                }
                if (run.Errors > 0 && pc.ErrorNotifiedRun != run.Id)
                {
                    pc.ErrorNotifiedRun = run.Id;
                    events.Add(new HubEvent($"⚠️ {name}: Fehler erkannt", $"{who}\n{run.Errors} Fehler bei „{run.StepName}“.", "high", "warning", s.PcId));
                }
                if (!run.Running && run.Result != "running" && pc.EndNotifiedRun != run.Id)
                {
                    pc.EndNotifiedRun = run.Id;
                    pc.StartNotifiedRun = run.Id;
                    // Only notify about runs that this hub saw running (not old results after a restart).
                    if (prev.Run?.Id == run.Id && prev.Run.Running)
                    {
                        var (icon, prio, tag) = (run.Verdict ?? run.Result) switch
                        {
                            "green" or "passed" or "notes" => ("✅", "default", "white_check_mark"),
                            "yellow" => ("⚠️", "default", "warning"),
                            "red" or "failed" => ("❌", "high", "x"),
                            _ => ("⏹️", "default", "stop_button"),
                        };
                        var issues = run.Findings.Where(x => x.Severity is "critical" or "warning")
                            .OrderBy(x => x.Severity == "critical" ? 0 : 1).Take(4).Select(x => "• " + x.Title).ToList();
                        string peaks = string.Join(" · ", new[]
                        {
                            run.CpuTempMax is double c ? $"CPU max {c:0} °C" : null,
                            run.GpuTempMax is double g ? $"GPU max {g:0} °C" : null,
                        }.Where(v => v != null));
                        events.Add(new HubEvent($"{icon} {name}: {run.Title} fertig",
                            $"{who}\n{run.VerdictText ?? run.ResultText}" + (issues.Count > 0 ? "\n" + string.Join("\n", issues) : "") + (peaks.Length > 0 ? "\n" + peaks : ""), prio, tag, s.PcId));
                    }
                }
            }

            commands = pc.Pending.ToList();
            pc.Pending.Clear();
        }
        Save();
        return (commands, events);
    }

    /// <summary>PCs that stopped reporting during a running test (crash, reboot, power loss).</summary>
    public List<HubEvent> CheckOffline()
    {
        var events = new List<HubEvent>();
        lock (_lock)
        {
            foreach (var pc in _pcs.Values)
            {
                if (pc.OfflineNotified || pc.Status.Run?.Running != true) continue;
                var silent = DateTime.Now - pc.LastSeen;
                if (silent.TotalSeconds < _cfg.OfflineSeconds) continue;
                pc.OfflineNotified = true;
                var s = pc.Status;
                events.Add(new HubEvent($"⚡ {s.PcName} antwortet nicht mehr",
                    $"Seit {silent.TotalSeconds:0} s keine Meldung während „{s.Run!.StepName}“ – Absturz, Neustart oder Netzwerk?\n" +
                    $"Letzte Werte: CPU {s.Sensors.CpuTemp:0} °C, GPU {s.Sensors.GpuTemp:0} °C", "urgent", "rotating_light", pc.Id));
            }
        }
        if (events.Count > 0) Save(force: true);
        return events;
    }

    private static string? RunLine(HubRun? r) => r == null ? null : r.Running ? $"{r.Title}: {r.StepName}" : $"{r.Title}: {r.ResultText}";

    public static string Fmt(double sec)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, sec));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:00} min" : $"{t.Minutes} min";
    }

    public bool Enqueue(string id, HubCommand cmd)
    {
        lock (_lock)
        {
            if (!_pcs.TryGetValue(id, out var pc)) return false;
            pc.Pending.RemoveAll(c => c.Type is "stop" or "start");
            cmd.Id = Guid.NewGuid().ToString("N")[..8];
            pc.Pending.Add(cmd);
            return true;
        }
    }

    // ------------------------------------------------------------ benchmarks

    public BenchmarkComparison AddBenchmark(BenchmarkSample s)
    {
        BenchmarkComparison cmp;
        lock (_lock)
        {
            cmp = BenchmarkMath.Compare(_bench, s);
            _bench.RemoveAll(x => x.RunId == s.RunId && x.Kind == s.Kind);
            s.Time = DateTime.Now;
            _bench.Add(s);
            if (_bench.Count > 20000) _bench.RemoveRange(0, _bench.Count - 20000);
            try { File.WriteAllText(_benchFile, JsonSerializer.Serialize(_bench, Json)); } catch { }
        }
        return cmp;
    }

    public object BenchmarkSummary()
    {
        lock (_lock)
        {
            return _bench.GroupBy(b => (b.Kind, Model: BenchmarkMath.NormalizeModel(b.Model)))
                .Select(g =>
                {
                    var sc = g.Select(x => x.Score).OrderBy(x => x).ToList();
                    double median = sc.Count % 2 == 1 ? sc[sc.Count / 2] : (sc[sc.Count / 2 - 1] + sc[sc.Count / 2]) / 2;
                    return new { kind = g.Key.Kind, model = g.Key.Model, count = sc.Count, median = Math.Round(median), best = sc[^1], last = g.Max(x => x.Time) };
                })
                .OrderBy(x => x.kind).ThenByDescending(x => x.count).ToList();
        }
    }

    public bool Remove(string id)
    {
        bool ok;
        lock (_lock) ok = _pcs.Remove(id);
        if (ok) Save(force: true);
        return ok;
    }

    public object Overview()
    {
        lock (_lock)
        {
            long cutoff = DateTimeOffset.Now.AddMinutes(-15).ToUnixTimeMilliseconds();
            return _pcs.Values
                .OrderByDescending(p => p.Status.Run?.Running == true).ThenByDescending(p => p.LastSeen)
                .Select(p => new
                {
                    id = p.Id,
                    lastSeen = p.LastSeen,
                    secondsAgo = Math.Round((DateTime.Now - p.LastSeen).TotalSeconds),
                    pendingCommand = p.Pending.LastOrDefault()?.Type,
                    status = Slim(p.Status),
                    spark = Downsample(p.History.Where(h => h.T >= cutoff).ToList(), 90),
                    reports = _reports.Count(r => r.PcId == p.Id),
                }).ToList();
        }
    }

    public object? Detail(string id)
    {
        lock (_lock)
        {
            if (!_pcs.TryGetValue(id, out var pc)) return null;
            long since = pc.Status.Run is { } r ? new DateTimeOffset(r.StartTime).ToUnixTimeMilliseconds() - 120_000 : 0;
            var hist = pc.History.Where(h => h.T >= since).ToList();
            if (hist.Count < 20) hist = pc.History.TakeLast(600).ToList();
            return new
            {
                id = pc.Id,
                lastSeen = pc.LastSeen,
                secondsAgo = Math.Round((DateTime.Now - pc.LastSeen).TotalSeconds),
                remoteIp = pc.RemoteIp,
                pendingCommand = pc.Pending.LastOrDefault()?.Type,
                status = pc.Status,
                history = Downsample(hist, 300),
                reports = _reports.Where(x => x.PcId == pc.Id).OrderByDescending(x => x.Time).Take(20).ToList(),
            };
        }
    }

    private static HubStatus Slim(HubStatus s) => new()
    {
        PcId = s.PcId, PcName = s.PcName, Customer = s.Customer, AppVersion = s.AppVersion, System = s.System, Sensors = s.Sensors, SensorHint = s.SensorHint, Ips = s.Ips,
        Run = s.Run == null ? null : new HubRun
        {
            Id = s.Run.Id, Title = s.Run.Title, IsCompleteCheck = s.Run.IsCompleteCheck, Running = s.Run.Running, Result = s.Run.Result,
            ResultText = s.Run.ResultText, Progress = s.Run.Progress, ElapsedSec = s.Run.ElapsedSec, RemainingSec = s.Run.RemainingSec,
            StepIndex = s.Run.StepIndex, StepName = s.Run.StepName, InPause = s.Run.InPause, Errors = s.Run.Errors,
            StartTime = s.Run.StartTime, EndTime = s.Run.EndTime, CpuTempMax = s.Run.CpuTempMax, GpuTempMax = s.Run.GpuTempMax,
            Verdict = s.Run.Verdict, VerdictText = s.Run.VerdictText,
            Findings = s.Run.Findings.Where(f => f.Severity is "warning" or "critical").Take(3).ToList(),
            Steps = s.Run.Steps.Select(x => new HubStep { Name = x.Name, State = x.State, Failed = x.Failed }).ToList(),
        },
    };

    private static List<Sample> Downsample(List<Sample> list, int max)
    {
        if (list.Count <= max) return list;
        var result = new List<Sample>(max);
        double step = (double)list.Count / max;
        for (int i = 0; i < max; i++)
        {
            int a = (int)(i * step), b = Math.Max(a + 1, (int)((i + 1) * step));
            var chunk = list.GetRange(a, Math.Min(b, list.Count) - a);
            static double? Mx(IEnumerable<double?> v) { double? m = null; foreach (var x in v) if (x.HasValue && (m == null || x > m)) m = x; return m; }
            result.Add(new Sample(chunk[^1].T, Mx(chunk.Select(c => c.Ct)), Mx(chunk.Select(c => c.Gt)), Mx(chunk.Select(c => c.Cp)),
                Mx(chunk.Select(c => c.Gp)), Mx(chunk.Select(c => c.Cl)), Mx(chunk.Select(c => c.Gl))));
        }
        return result;
    }

    // ------------------------------------------------------------ workshop history ("Werkstatt")

    /// <summary>Stores (or replaces) a finished run.</summary>
    public void AddRun(HubRunRecord r)
    {
        lock (_lock)
        {
            _runs.RemoveAll(x => x.Id == r.Id);
            if (r.Customer?.Length > 120) r.Customer = r.Customer[..120];
            r.Parts = r.Parts.Take(60).ToList();
            r.Findings = r.Findings.Take(20).ToList();
            r.Steps = r.Steps.Take(40).ToList();
            _runs.Add(r);
            SaveRuns();
        }
    }

    private void SaveRuns()
    {
        try
        {
            var tmp = _runsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_runs, Json));
            File.Move(tmp, _runsFile, true);
        }
        catch { }
    }

    public List<string> RunIds()
    {
        lock (_lock) return _runs.Select(r => r.Id).ToList();
    }

    private static readonly string[] HeadlineMetrics = { "cpu.temp.max", "gpu.temp.max", "bench.cb.multi", "bench.cpu", "bench.gpu" };

    private object Brief(HubRunRecord r) => new
    {
        id = r.Id, title = r.Title, completeCheck = r.CompleteCheck, start = r.Start, end = r.End, customer = r.Customer,
        verdict = r.Verdict, verdictText = r.VerdictText,
        metrics = r.Metrics.Where(m => HeadlineMetrics.Contains(m.Key)).ToDictionary(m => m.Key, m => m.Value),
        errors = r.Metrics.GetValueOrDefault("errors"),
        reports = _reports.Where(x => x.RunId == r.Id).Select(x => x.File).ToList(),
    };

    /// <summary>All tested PCs with the latest state – the web app filters them (customer, PC, model, serial number).</summary>
    public object Workshop()
    {
        lock (_lock)
        {
            return _runs.GroupBy(r => r.PcId).OrderByDescending(g => g.Max(r => r.Start)).Select(g =>
            {
                var runs = g.OrderByDescending(r => r.Start).ToList();
                var last = runs[0];
                var withParts = runs.FirstOrDefault(r => r.Parts.Count > 0);
                return new
                {
                    pcId = g.Key, pcName = last.PcName,
                    customer = runs.Select(r => r.Customer).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)) ?? "",
                    customers = runs.Select(r => r.Customer).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList(),
                    system = runs.Select(r => r.System).FirstOrDefault(s => s != null),
                    runCount = runs.Count, last = Brief(last), first = runs[^1].Start,
                    // search text: everything the workshop might type in
                    search = string.Join(" ", runs.Select(r => r.Customer).Append(last.PcName).Append(g.Key)
                        .Concat(new[] { last.System?.Cpu, last.System?.Gpu, last.System?.Board })
                        .Concat(withParts?.Parts.SelectMany(p => new[] { p.Model, p.Serial }) ?? Enumerable.Empty<string?>())
                        .Where(x => !string.IsNullOrWhiteSpace(x))).ToLowerInvariant(),
                };
            }).ToList();
        }
    }

    public object? WorkshopPc(string pcId)
    {
        lock (_lock)
        {
            var runs = _runs.Where(r => r.PcId == pcId).OrderByDescending(r => r.Start).ToList();
            if (runs.Count == 0) return null;
            var parts = runs.FirstOrDefault(r => r.Parts.Count > 0);
            var ids = runs.Select(r => r.Id).ToHashSet();
            return new
            {
                pcId, pcName = runs[0].PcName,
                customers = runs.Select(r => r.Customer).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList(),
                system = runs.Select(r => r.System).FirstOrDefault(s => s != null),
                parts = parts?.Parts ?? new(), partsDate = parts?.Start,
                runs = runs.Select(r => new
                {
                    id = r.Id, title = r.Title, completeCheck = r.CompleteCheck, start = r.Start, end = r.End, customer = r.Customer,
                    verdict = r.Verdict, verdictText = r.VerdictText, metrics = r.Metrics, steps = r.Steps, findings = r.Findings, appVersion = r.AppVersion,
                    reports = _reports.Where(x => x.RunId == r.Id).OrderByDescending(x => x.Time).Select(x => x.File).ToList(),
                }).ToList(),
            };
        }
    }

    public bool RemoveWorkshopPc(string pcId)
    {
        lock (_lock)
        {
            int n = _runs.RemoveAll(r => r.PcId == pcId);
            if (n > 0) SaveRuns();
            return n > 0;
        }
    }

    // ------------------------------------------------------------ reports

    public ReportInfo SaveReport(string pcId, string? runId, string? name, byte[] pdf)
    {
        string file = Regex.Replace(Path.GetFileName(name ?? ""), @"[^\w\-. äöüÄÖÜß()+%]", "_").Trim();
        if (file.Length == 0 || !file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) file = $"RigCheck {DateTime.Now:yyyy-MM-dd HH-mm}.pdf";
        string path = Path.Combine(_reportDir, file);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(_reportDir, $"{Path.GetFileNameWithoutExtension(file)} ({i}).pdf");
        File.WriteAllBytes(path, pdf);
        ReportInfo info;
        lock (_lock)
        {
            _pcs.TryGetValue(pcId, out var pc);
            info = new ReportInfo
            {
                File = Path.GetFileName(path), PcId = pcId, PcName = pc?.Status.PcName ?? pcId, Customer = pc?.Status.Customer,
                RunId = runId, Result = pc?.Status.Run?.Id == runId ? (pc?.Status.Run?.Verdict ?? pc?.Status.Run?.Result) : null, Time = DateTime.Now, Size = pdf.Length,
            };
            _reports.Add(info);
        }
        Save(force: true);
        return info;
    }

    public void SetPaperless(ReportInfo info, string state)
    {
        lock (_lock) info.Paperless = state;
        Save(force: true);
    }

    public List<ReportInfo> Reports()
    {
        lock (_lock) return _reports.OrderByDescending(r => r.Time).Take(200).ToList();
    }

    public string? ReportPath(string file)
    {
        file = Path.GetFileName(file);
        lock (_lock) if (!_reports.Any(r => r.File == file)) return null;
        var p = Path.Combine(_reportDir, file);
        return File.Exists(p) ? p : null;
    }
}
