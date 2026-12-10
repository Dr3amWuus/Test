namespace RigCheck.Core.Tests;

public sealed record TestError(DateTime Time, string Source, string Message);

/// <summary>Receives errors and log lines from running tests (implemented by <see cref="TestSession"/>).</summary>
public interface ITestHost
{
    void Error(string source, string message);
    void Log(string message);
}

/// <summary>Base class of all stress tests. A test runs until its CancellationToken is cancelled.</summary>
public abstract class StressTest
{
    private long _errors;
    private ITestHost? _host;

    public abstract string Name { get; }

    /// <summary>Developer switch (env RIGCHECK_INJECT_FAULTS=1): simulates rare hardware errors to verify detection.</summary>
    public static readonly bool InjectFaults = Environment.GetEnvironmentVariable("RIGCHECK_INJECT_FAULTS") == "1";

    /// <summary>Settings as human readable text (for log and report).</summary>
    public abstract string Settings { get; }

    public long ErrorCount => Interlocked.Read(ref _errors);

    /// <summary>Live performance figure, e.g. "412 GFLOPS" – shown in the UI and report.</summary>
    public virtual string LiveStatus => "";

    /// <summary>Extra lines for the report (e.g. per-core error table, benchmark scores).</summary>
    public virtual IEnumerable<string> ReportLines() => Array.Empty<string>();

    public void Attach(ITestHost host) => _host = host;

    private readonly System.Diagnostics.Stopwatch _runClock = new();
    /// <summary>Seconds since the test started its actual load (after setup), for averages.</summary>
    protected double RunSeconds => _runClock.Elapsed.TotalSeconds;
    protected void MarkLoadStarted() => _runClock.Restart();
    protected void MarkLoadStopped() => _runClock.Stop();

    protected void Log(string message) => _host?.Log($"[{Name}] {message}");

    protected void ReportError(string message)
    {
        Interlocked.Increment(ref _errors);
        _host?.Error(Name, message);
    }

    /// <summary>Runs the test until <paramref name="ct"/> is cancelled. Throws if the test cannot run at all.</summary>
    public abstract Task RunAsync(CancellationToken ct);

    /// <summary>Starts <paramref name="count"/> dedicated worker threads and waits for all of them.</summary>
    protected static Task RunThreads(int count, Action<int> body, ThreadPriority priority = ThreadPriority.BelowNormal)
    {
        var threads = new Thread[count];
        var exceptions = new List<Exception>();
        for (int i = 0; i < count; i++)
        {
            int idx = i;
            threads[i] = new Thread(() =>
            {
                try { body(idx); }
                catch (Exception ex) { lock (exceptions) exceptions.Add(ex); }
            }, 16 * 1024 * 1024) { IsBackground = true, Priority = priority, Name = $"Worker {idx}" };
        }
        foreach (var t in threads) t.Start();
        return Task.Factory.StartNew(() =>
        {
            foreach (var t in threads) t.Join();
            if (exceptions.Count > 0) throw new AggregateException(exceptions);
        }, TaskCreationOptions.LongRunning);
    }
}

/// <summary>Does nothing – used to record idle temperatures before the load tests.</summary>
public sealed class IdleTest : StressTest
{
    public override string Name => "Leerlauf";
    public override string Settings => "keine Last – Messung der Leerlauf-Temperaturen";
    public override string LiveStatus => "Messung läuft";
    public override Task RunAsync(CancellationToken ct) => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { });
}

/// <summary>Moving-window rate meter (e.g. FLOP/s, bytes/s).</summary>
public sealed class RateMeter
{
    private long _total;
    private readonly object _lock = new();
    private readonly Queue<(DateTime t, long v)> _samples = new();

    public long Total => Interlocked.Read(ref _total);

    public void Add(long amount) => Interlocked.Add(ref _total, amount);

    /// <summary>Rate per second over the last few seconds.</summary>
    public double Rate
    {
        get
        {
            lock (_lock)
            {
                var now = DateTime.UtcNow;
                long v = Total;
                _samples.Enqueue((now, v));
                while (_samples.Count > 2 && (now - _samples.Peek().t).TotalSeconds > 5) _samples.Dequeue();
                var (t0, v0) = _samples.Peek();
                double dt = (now - t0).TotalSeconds;
                return dt < 0.2 ? 0 : (v - v0) / dt;
            }
        }
    }
}
