using System.Collections.Concurrent;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck.Core;

/// <summary>One step of a run: a set of tests that run together for a given time.</summary>
public sealed class RunStep
{
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>Creates the tests. Returns null if the step is not possible on this PC (e.g. no GPU).</summary>
    public required Func<StressTest[]?> Factory { get; init; }
    /// <summary>null = step ends by itself (benchmarks, quick disk test).</summary>
    public TimeSpan? Duration { get; init; }
    /// <summary>Rough duration for self-ending steps (progress display only).</summary>
    public TimeSpan Estimate { get; init; } = TimeSpan.FromMinutes(1);

    public TestSession? Session { get; internal set; }
    public string? SkipReason { get; internal set; }
    public bool Done { get; internal set; }

    public TimeSpan Planned => Duration ?? Estimate;

    public string ResultLabel => SkipReason != null ? "übersprungen" : Session?.Result switch
    {
        null => "ausstehend",
        SessionResult.Running => "läuft",
        SessionResult.Passed or SessionResult.PassedManualStop => "bestanden",
        SessionResult.Failed => "FEHLER",
        SessionResult.Crashed => "nicht ausführbar",
        _ => "abgebrochen",
    };
}

public enum RunResult { Running, Passed, PassedWithNotes, Failed, Aborted }

/// <summary>
/// A test run: a single test (one step) or the complete check (many steps one after the other).
/// Collects the log of all steps and decides the overall result.
/// </summary>
public sealed class TestRun
{
    public string Title { get; }
    /// <summary>Unique id (used by the remote hub to tell runs apart).</summary>
    public string Id { get; } = Guid.NewGuid().ToString("N")[..12];
    public bool IsCompleteCheck { get; }
    public IReadOnlyList<RunStep> Steps { get; }
    public bool StopOnError { get; init; } = true;
    /// <summary>Complete check: after a failed step continue with the next one (so the report shows everything).</summary>
    public bool ContinueAfterError { get; init; } = true;
    public double CpuTempLimit { get; init; } = 95;
    public double GpuTempLimit { get; init; } = 90;
    /// <summary>Pause between steps so that the next step starts from a cooler system.</summary>
    public TimeSpan PauseBetweenSteps { get; init; } = TimeSpan.FromSeconds(20);

    public DateTime StartTime { get; private set; } = DateTime.Now;
    public DateTime? EndTime { get; private set; }
    public TimeSpan Elapsed => (EndTime ?? DateTime.Now) - StartTime;
    public RunResult Result { get; private set; } = RunResult.Running;
    public string ResultText { get; private set; } = "";
    /// <summary>True from creation until the run has finished (the UI creates a run right before starting it).</summary>
    public bool IsRunning => Result == RunResult.Running && EndTime == null;
    public int CurrentIndex { get; private set; } = -1;
    public RunStep? Current => CurrentIndex >= 0 && CurrentIndex < Steps.Count ? Steps[CurrentIndex] : null;
    public bool InPause { get; private set; }

    public long ErrorCount => Steps.Sum(s => s.Session?.ErrorCount ?? 0);
    public IEnumerable<TestSession> Sessions => Steps.Where(s => s.Session != null).Select(s => s.Session!);
    public IEnumerable<StressTest> AllTests => Sessions.SelectMany(s => s.Tests);

    private readonly ConcurrentQueue<string> _pending = new();
    private readonly List<string> _log = new();
    private readonly CancellationTokenSource _cts = new();
    private bool _userStopped;

    public TestRun(string title, bool completeCheck, IEnumerable<RunStep> steps)
    {
        Title = title;
        IsCompleteCheck = completeCheck;
        Steps = steps.ToList();
    }

    public IReadOnlyList<string> FullLog { get { lock (_log) return _log.ToList(); } }

    public List<string> DrainLog()
    {
        var l = new List<string>();
        while (_pending.TryDequeue(out var s)) l.Add(s);
        return l;
    }

    private void AddLine(string line)
    {
        lock (_log) _log.Add(line);
        _pending.Enqueue(line);
    }

    public void Log(string message) => AddLine($"{DateTime.Now:HH:mm:ss}  {message}");

    public TimeSpan PlannedTotal => Steps.Aggregate(TimeSpan.Zero, (a, s) => a + s.Planned) + PauseBetweenSteps * Math.Max(0, Steps.Count - 1);

    /// <summary>Estimated remaining time of the whole run.</summary>
    public TimeSpan Remaining
    {
        get
        {
            var rem = TimeSpan.Zero;
            for (int i = Math.Max(0, CurrentIndex); i < Steps.Count; i++)
            {
                var s = Steps[i];
                if (s.Done) continue;
                if (i == CurrentIndex && s.Session != null)
                {
                    var left = s.Planned - s.Session.Elapsed;
                    rem += left > TimeSpan.Zero ? left : TimeSpan.Zero;
                }
                else rem += s.Planned + (IsCompleteCheck ? PauseBetweenSteps : TimeSpan.Zero);
            }
            return rem;
        }
    }

    public double Progress
    {
        get
        {
            if (!IsRunning) return Result == RunResult.Running ? 0 : 1;
            double total = Elapsed.TotalSeconds + Remaining.TotalSeconds;
            return total <= 0 ? 0 : Math.Clamp(Elapsed.TotalSeconds / total, 0, 1);
        }
    }

    public void Stop()
    {
        _userStopped = true;
        _cts.Cancel();
        Current?.Session?.Stop("Test manuell gestoppt.");
    }

    public async Task RunAsync(SensorHub? hub)
    {
        StartTime = DateTime.Now;
        hub?.ResetStats();
        if (IsCompleteCheck)
        {
            Log($"##### {Title} gestartet – {Steps.Count} Schritte, geplant ca. {TestSession.Format(PlannedTotal)} #####");
            for (int i = 0; i < Steps.Count; i++) Log($"  {i + 1}. {Steps[i].Name} ({(Steps[i].Duration is TimeSpan d ? TestSession.Format(d) : "automatisch")})");
        }

        bool abortRest = false;
        for (int i = 0; i < Steps.Count; i++)
        {
            var step = Steps[i];
            CurrentIndex = i;
            if (_cts.IsCancellationRequested || abortRest)
            {
                step.SkipReason = _userStopped ? "Abgebrochen" : "Nach Fehler abgebrochen";
                step.Done = true;
                continue;
            }

            StressTest[]? tests = null;
            try { tests = step.Factory(); }
            catch (Exception ex) { step.SkipReason = ex.Message; }
            if (tests == null || tests.Length == 0)
            {
                step.SkipReason ??= "Auf diesem PC nicht verfügbar";
                Log($"--- Schritt {i + 1}/{Steps.Count}: {step.Name} übersprungen ({step.SkipReason}) ---");
                step.Done = true;
                continue;
            }

            var session = new TestSession(step.Name, tests)
            {
                Duration = step.Duration,
                StopOnError = StopOnError,
                CpuTempLimit = CpuTempLimit,
                GpuTempLimit = GpuTempLimit,
                ResetSensorStats = !IsCompleteCheck,
                LogSink = AddLine,
            };
            step.Session = session;
            if (IsCompleteCheck) Log($"--- Schritt {i + 1}/{Steps.Count}: {step.Name} ---");
            await session.RunAsync(hub);
            step.Done = true;

            if (session.Result == SessionResult.Failed && !ContinueAfterError) abortRest = true;
            if (IsCompleteCheck && i < Steps.Count - 1 && !_cts.IsCancellationRequested && !abortRest && PauseBetweenSteps > TimeSpan.Zero)
            {
                InPause = true;
                Log($"Kurze Pause ({PauseBetweenSteps.TotalSeconds:0} s) – System kühlt ab …");
                try { await Task.Delay(PauseBetweenSteps, _cts.Token); } catch (TaskCanceledException) { }
                InPause = false;
            }
        }
        CurrentIndex = Steps.Count;
        EndTime = DateTime.Now;
        Evaluate();
        Log($"##### Gesamtergebnis: {ResultText} #####");
    }

    private void Evaluate()
    {
        var ran = Steps.Where(s => s.Session != null).ToList();
        long errors = ErrorCount;
        bool anyFailed = ran.Any(s => s.Session!.Result == SessionResult.Failed);
        bool anyCrashed = ran.Any(s => s.Session!.Result == SessionResult.Crashed);
        bool anySkipped = Steps.Any(s => s.SkipReason != null);

        if (!IsCompleteCheck && ran.Count == 1)
        {
            var s = ran[0].Session!;
            Result = s.Result switch
            {
                SessionResult.Passed or SessionResult.PassedManualStop => RunResult.Passed,
                SessionResult.Failed => RunResult.Failed,
                SessionResult.Crashed => RunResult.PassedWithNotes,
                _ => RunResult.Aborted,
            };
            ResultText = s.ResultText;
            return;
        }

        if (anyFailed)
        {
            Result = RunResult.Failed;
            var failed = ran.Where(s => s.Session!.Result == SessionResult.Failed).Select(s => s.Name);
            ResultText = $"NICHT STABIL – Probleme bei: {string.Join(", ", failed)}" + (errors > 0 ? $" ({errors} Fehler)" : "");
        }
        else if (_userStopped)
        {
            Result = RunResult.Aborted;
            ResultText = $"ABGEBROCHEN nach {TestSession.Format(Elapsed)} – bis dahin ohne Fehler.";
        }
        else if (anyCrashed || anySkipped)
        {
            Result = RunResult.PassedWithNotes;
            ResultText = "STABIL – alle ausgeführten Tests ohne Fehler (einzelne Tests nicht verfügbar).";
        }
        else
        {
            Result = RunResult.Passed;
            ResultText = $"STABIL – alle {ran.Count} Tests ohne Fehler bestanden ({TestSession.Format(Elapsed)}).";
        }
    }

    /// <summary>Peak values of the headline sensors during one step (from the sensor history).</summary>
    public static StepPeaks Peaks(SensorHub hub, TestSession s)
    {
        var h = hub.HistorySince(s.StartTime).Where(x => x.Time <= (s.EndTime ?? DateTime.Now)).ToArray();
        static double? Max(IEnumerable<double?> v) { var l = v.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Max(); }
        static double? Avg(IEnumerable<double?> v) { var l = v.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Average(); }
        return new StepPeaks(
            Max(h.Select(x => x.CpuTemp)), Max(h.Select(x => x.CpuPower)), Avg(h.Select(x => x.CpuClock)),
            Max(h.Select(x => x.GpuTemp)), Max(h.Select(x => x.GpuHotspot)), Max(h.Select(x => x.GpuPower)), Max(h.Select(x => x.CpuVcore)));
    }
}

public readonly record struct StepPeaks(double? CpuTemp, double? CpuPower, double? CpuClockAvg, double? GpuTemp, double? GpuHotspot, double? GpuPower, double? Vcore);
