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

    // ---- assessment (system check, WHEA, PCIe, benchmarks, traffic light) ----
    /// <summary>Run the configuration check (RAM, PCIe, drivers, drives …) alongside the tests.</summary>
    public bool RunSystemCheck { get; init; } = true;
    /// <summary>Source of the system check (default: the real check of this PC; tests inject fixed cases).</summary>
    public Func<Sensors.SensorSnapshot?, Checks.SystemCheckResult?>? SystemCheckSource { get; init; }
    public Checks.SystemCheckResult? Check { get; private set; }
    /// <summary>Compares a benchmark result with earlier ones (hub or local history). Null = local history only.</summary>
    public Func<Remote.BenchmarkSample, Remote.BenchmarkComparison?>? CompareBenchmark { get; set; }
    public string? Customer { get; set; }
    public List<(Remote.BenchmarkSample sample, Remote.BenchmarkComparison? cmp)> Benchmarks { get; } = new();
    private readonly List<Checks.WheaEvent> _whea = new();
    public IReadOnlyList<Checks.WheaEvent> WheaDuringRun { get { lock (_whea) return _whea.ToList(); } }
    private readonly List<Checks.PcieInfo> _pcie = new();
    public List<Checks.Finding> Findings { get; private set; } = new();
    public Checks.Verdict Verdict { get; private set; } = Checks.Verdict.Grey;
    public string VerdictText { get; private set; } = "";
    /// <summary>True once findings and verdict are available (shortly after the last step).</summary>
    public bool Assessed { get; private set; }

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
        var checkTask = RunSystemCheck ? Task.Run(() => { try { return SystemCheckSource != null ? SystemCheckSource(hub?.Latest) : Checks.SystemCheck.Run(hub?.Latest); } catch { return null; } }) : null;
        using var monitorStop = new CancellationTokenSource();
        var monitor = Task.Run(() => MonitorAsync(monitorStop.Token));
        try { await RunStepsAsync(hub); }
        finally
        {
            monitorStop.Cancel();
            try { await monitor; } catch { }
        }
        var before = Result;
        PollWhea(final: true);
        Evaluate();
        if (Result != before) Log($"##### Gesamtergebnis (nach Hardwarefehler-Prüfung): {ResultText} #####");

        // ---- assessment ----
        try
        {
            if (checkTask != null && await checkTask is { } chk)
            {
                Checks.Pcie.Merge(_pcie, chk.Pcie, underLoad: false);
                chk.Pcie.Clear();
                chk.Pcie.AddRange(_pcie);
                // drive temperatures: the highest value actually measured during the test
                if (hub != null) Checks.DriveHealth.ApplyHistory(chk.Drives, hub.HistorySince(StartTime));
                Check = chk;
            }
            CollectBenchmarks();
            Findings = Checks.Assessment.Evaluate(this, hub);
            (Verdict, VerdictText) = Checks.Assessment.Verdict(this, Findings);
            int warn = Findings.Count(f => f.Severity == Checks.Severity.Warning), crit = Findings.Count(f => f.Severity == Checks.Severity.Critical);
            Log($"Bewertung: {VerdictText}" + (warn + crit > 0 ? $" ({crit} kritisch, {warn} Hinweise)" : ""));
            foreach (var f in Findings.Where(f => f.Severity >= Checks.Severity.Warning)) Log($"  {(f.Severity == Checks.Severity.Critical ? "✖" : "⚠")} {f.Title}{(f.Detail != null ? " – " + f.Detail : "")}");
        }
        catch (Exception ex)
        {
            Log("Auswertung fehlgeschlagen: " + ex.Message);
            (Verdict, VerdictText) = (Result == RunResult.Failed ? Checks.Verdict.Red : Checks.Verdict.Grey, ResultText);
        }
        Assessed = true;
    }

    private DateTime _wheaPolled;
    private bool _wheaInjected;

    /// <summary>Every 10 s: new WHEA hardware errors (→ error of the current step) and PCIe link speed under GPU load.</summary>
    private async Task MonitorAsync(CancellationToken ct)
    {
        _wheaPolled = StartTime.AddSeconds(-2);
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(10_000, ct); } catch (TaskCanceledException) { break; }
            try
            {
                PollWhea(final: false);
                var s = Current?.Session;
                if (s != null && s.IsRunning && s.Elapsed.TotalSeconds > 6 && s.Tests.Any(t => t is Tests.GpuStressTest or Tests.Gpu3dTest))
                    Checks.Pcie.Merge(_pcie, Checks.Pcie.Read(), underLoad: true);
            }
            catch { }
        }
    }

    private void PollWhea(bool final)
    {
        var now = DateTime.Now;
        var fresh = Checks.EventLogs.Whea(_wheaPolled);
        var s = Current?.Session;
        if (Checks.EventLogs.InjectWhea && !_wheaInjected && s != null && s.IsRunning && s.Elapsed.TotalSeconds > 15 && s.Tests.Any(t => t is Tests.CpuStressTest or Tests.GpuStressTest))
        {
            _wheaInjected = true;
            fresh.Add(new Checks.WheaEvent(now, 19, Checks.WheaKind.Cpu, "Processor Core (simuliert)", "A corrected hardware error has occurred (simulated)."));
        }
        _wheaPolled = now.AddSeconds(-1);
        foreach (var w in fresh.OrderBy(w => w.Time))
        {
            lock (_whea)
            {
                if (_whea.Any(x => x.Time == w.Time && x.Id == w.Id)) continue;
                _whea.Add(w);
            }
            var target = Steps.Select(st => st.Session).LastOrDefault(ss => ss != null && ss.StartTime <= w.Time) ?? s;
            if (target == null) continue;
            if (w.IsInstability) target.ExternalError("WHEA", $"Hardwarefehler von Windows gemeldet: {w.KindText} – {w.Component}");
            else target.Log($"[WHEA] Korrigierter Hardwarefehler: {w.KindText} – {w.Component}");
        }
    }

    private void CollectBenchmarks()
    {
        var samples = new List<Remote.BenchmarkSample>();
        if (AllTests.OfType<Tests.CpuBenchmark>().FirstOrDefault(b => b.Score > 0) is { } cb)
            samples.Add(new Remote.BenchmarkSample { Kind = "cpu", Model = Hardware.SystemInfo.CpuName, Score = Math.Round(cb.Score), RunId = Id, PcId = MachineId.Value, PcName = Environment.MachineName, Customer = Customer });
        if (AllTests.OfType<Tests.GpuStressTest>().FirstOrDefault(g => g.StopAfterSeconds > 0 && g.AverageGflops > 0) is { } gb)
            samples.Add(new Remote.BenchmarkSample { Kind = "gpu", Model = gb.AdapterName, Score = Math.Round(gb.AverageGflops), RunId = Id, PcId = MachineId.Value, PcName = Environment.MachineName, Customer = Customer });
        if (AllTests.OfType<Tests.CinebenchTest>().FirstOrDefault(c => c.MultiScore > 0) is { } cbt)
            samples.Add(new Remote.BenchmarkSample { Kind = "cinebench-" + cbt.Version.ToLowerInvariant(), Model = Hardware.SystemInfo.CpuName, Score = Math.Round(cbt.MultiScore), RunId = Id, PcId = MachineId.Value, PcName = Environment.MachineName, Customer = Customer });
        foreach (var smp in samples)
        {
            Remote.BenchmarkComparison? cmp = null;
            var local = Checks.BenchmarkDb.AddAndCompare(smp);
            try { cmp = CompareBenchmark?.Invoke(smp); } catch { }
            if (cmp == null || cmp.Count < local.Count) cmp = local;
            Benchmarks.Add((smp, cmp));
        }
    }

    private async Task RunStepsAsync(SensorHub? hub)
    {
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
