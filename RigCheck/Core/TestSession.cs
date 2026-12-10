using System.Collections.Concurrent;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck.Core;

public enum SessionResult { Running, Passed, PassedManualStop, Failed, Aborted, Crashed }

/// <summary>
/// Runs one or more stress tests together (e.g. CPU + GPU for the combined test), enforces the duration and
/// the temperature limits and collects errors and log lines. Starts immediately – no countdown.
/// </summary>
public sealed class TestSession : ITestHost
{
    public string Title { get; }
    public IReadOnlyList<StressTest> Tests { get; }
    public TimeSpan? Duration { get; init; }
    public bool StopOnError { get; init; } = true;
    public double CpuTempLimit { get; init; } = 95;
    public double GpuTempLimit { get; init; } = 90;
    /// <summary>Reset sensor min/max at start (false inside a complete check, which resets once).</summary>
    public bool ResetSensorStats { get; init; } = true;
    /// <summary>Receives every log line (used by <see cref="TestRun"/>).</summary>
    public Action<string>? LogSink { get; set; }
    /// <summary>Live status of every test, captured right when the session ended.</summary>
    public Dictionary<StressTest, string> FinalStatus { get; } = new();

    public DateTime StartTime { get; private set; }
    public DateTime? EndTime { get; private set; }
    public TimeSpan Elapsed => (EndTime ?? DateTime.Now) - StartTime;
    public SessionResult Result { get; private set; } = SessionResult.Running;
    public string ResultText { get; private set; } = "";
    public bool IsRunning => Result == SessionResult.Running;

    public long ErrorCount => Tests.Sum(t => t.ErrorCount) + Interlocked.Read(ref _externalErrors);
    private long _externalErrors;

    /// <summary>Error reported from outside the tests (e.g. a WHEA hardware error from the Windows event log).</summary>
    public void ExternalError(string source, string message)
    {
        Interlocked.Increment(ref _externalErrors);
        if (Result is SessionResult.Passed or SessionResult.PassedManualStop or SessionResult.Aborted)
        {
            Result = SessionResult.Failed;
            ResultText = $"FEHLGESCHLAGEN – {ErrorCount} Fehler erkannt.";
        }
        Error(source, message);
    }
    private readonly List<TestError> _errors = new();
    public const int MaxStoredErrors = 500;

    private readonly ConcurrentQueue<string> _pendingLog = new();
    private readonly List<string> _log = new();
    private readonly CancellationTokenSource _cts = new();
    private string? _stopReason;
    private SessionResult? _forcedResult;

    public TestSession(string title, params StressTest[] tests)
    {
        Title = title;
        Tests = tests;
        foreach (var t in tests) t.Attach(this);
    }

    public IReadOnlyList<TestError> Errors { get { lock (_errors) return _errors.ToList(); } }
    public IReadOnlyList<string> FullLog { get { lock (_log) return _log.ToList(); } }

    /// <summary>Log lines since the last call (for the UI).</summary>
    public List<string> DrainLog()
    {
        var l = new List<string>();
        while (_pendingLog.TryDequeue(out var s)) l.Add(s);
        return l;
    }

    public void Log(string message)
    {
        string line = $"{DateTime.Now:HH:mm:ss}  {message}";
        lock (_log) _log.Add(line);
        _pendingLog.Enqueue(line);
        LogSink?.Invoke(line);
    }

    public void Error(string source, string message)
    {
        bool store;
        lock (_errors)
        {
            store = _errors.Count < MaxStoredErrors;
            if (store) _errors.Add(new TestError(DateTime.Now, source, message));
        }
        if (store) Log($"FEHLER [{source}] {message}");
        else if (_errors.Count == MaxStoredErrors) Log("… weitere Fehler werden nur noch gezählt.");
        if (StopOnError) Stop("Fehler erkannt – Test gestoppt („Bei Fehler stoppen“ ist aktiv).", SessionResult.Failed);
    }

    public void Stop(string? reason = null, SessionResult? result = null)
    {
        if (_cts.IsCancellationRequested) return;
        _stopReason = reason;
        _forcedResult = result;
        _cts.Cancel();
    }

    public async Task RunAsync(SensorHub? hub)
    {
        StartTime = DateTime.Now;
        Log($"=== {Title} gestartet ===");
        foreach (var t in Tests) Log($"{t.Name}: {t.Settings}");
        Log(Duration is TimeSpan d ? $"Dauer: {Format(d)}" : "Dauer: unbegrenzt (manuell beenden)");

        void OnSample(SensorSnapshot s)
        {
            if (s.CpuTemp is double ct && ct >= CpuTempLimit)
                Stop($"CPU-Temperatur {ct:0} °C hat das Limit von {CpuTempLimit:0} °C erreicht – Test zum Schutz gestoppt.", SessionResult.Failed);
            if (s.GpuTemp is double gt && gt >= GpuTempLimit)
                Stop($"GPU-Temperatur {gt:0} °C hat das Limit von {GpuTempLimit:0} °C erreicht – Test zum Schutz gestoppt.", SessionResult.Failed);
        }
        if (hub != null) { if (ResetSensorStats) hub.ResetStats(); hub.Sampled += OnSample; }

        var token = _cts.Token;
        var testTasks = Tests.Select(t => Task.Run(() => t.RunAsync(token))).ToArray();
        var all = Task.WhenAll(testTasks);
        var timer = Duration is TimeSpan dur ? Task.Delay(dur, token) : Task.Delay(Timeout.Infinite, token);

        Exception? crash = null;
        try
        {
            var first = await Task.WhenAny(all, timer);
            if (first == timer && !token.IsCancellationRequested) Stop(null, SessionResult.Passed);
            else if (first == all && !token.IsCancellationRequested)
            {
                // A test ended on its own (e.g. benchmark finished) – stop the others too.
                Stop(null, SessionResult.Passed);
            }
            try { await all; } catch (Exception ex) { crash = ex; }
        }
        finally
        {
            if (hub != null) hub.Sampled -= OnSample;
            EndTime = DateTime.Now;
            foreach (var t in Tests) FinalStatus[t] = t.LiveStatus;
        }

        if (crash != null && _forcedResult is not SessionResult.Failed)
        {
            var inner = crash is AggregateException ae ? ae.Flatten().InnerExceptions.First() : crash;
            while (inner is AggregateException a2) inner = a2.InnerExceptions.First();
            Log($"Test konnte nicht ausgeführt werden: {inner.Message}");
            Result = SessionResult.Crashed;
            ResultText = $"Test konnte nicht ausgeführt werden: {inner.Message}";
        }
        else if (ErrorCount > 0)
        {
            Result = SessionResult.Failed;
            ResultText = $"FEHLGESCHLAGEN – {ErrorCount} Fehler erkannt.";
        }
        else if (_forcedResult == SessionResult.Failed)
        {
            Result = SessionResult.Failed;
            ResultText = $"FEHLGESCHLAGEN – {_stopReason}";
        }
        else if (_forcedResult == SessionResult.Passed)
        {
            Result = SessionResult.Passed;
            ResultText = $"BESTANDEN – {Format(Elapsed)} ohne Fehler.";
        }
        else if (Duration == null)
        {
            Result = SessionResult.PassedManualStop;
            ResultText = $"OHNE FEHLER – manuell beendet nach {Format(Elapsed)}.";
        }
        else
        {
            Result = SessionResult.Aborted;
            ResultText = $"ABGEBROCHEN nach {Format(Elapsed)} (bis dahin ohne Fehler).";
        }
        if (_stopReason != null && Result != SessionResult.Failed) Log(_stopReason);
        if (_stopReason != null && Result == SessionResult.Failed && ErrorCount > 0) Log(_stopReason);
        foreach (var t in Tests)
            foreach (var l in t.ReportLines()) Log($"[{t.Name}] {l}");
        Log($"=== Ergebnis: {ResultText} ===");
    }

    public static string Format(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00} h" : $"{t.Minutes:00}:{t.Seconds:00} min";
}
