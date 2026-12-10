namespace RigCheck.Core.Sensors;

public sealed class SensorStats
{
    public SensorReading Last;
    public double Min = double.MaxValue, Max = double.MinValue, Sum;
    public long Count;
    public double Avg => Count == 0 ? 0 : Sum / Count;

    public void Add(SensorReading r)
    {
        Last = r;
        if (r.Value < Min) Min = r.Value;
        if (r.Value > Max) Max = r.Value;
        Sum += r.Value; Count++;
    }
}

/// <summary>
/// Polls the sensor provider once per second on a background thread, keeps a history for the charts
/// and min/avg/max statistics (reset at the start of every test).
/// </summary>
public sealed class SensorHub : IDisposable
{
    private readonly ISensorProvider _provider;
    private readonly List<SensorSnapshot> _history = new();
    private readonly Dictionary<string, SensorStats> _stats = new();
    private readonly object _lock = new();
    private readonly Thread _thread;
    private volatile bool _running = true;

    public static readonly TimeSpan MaxHistory = TimeSpan.FromHours(12);

    public string ProviderName => _provider.Name;
    public string? Hint => _provider.Hint;
    public SensorSnapshot? Latest { get; private set; }
    public DateTime StatsSince { get; private set; } = DateTime.Now;

    /// <summary>Raised on the sensor thread after every sample.</summary>
    public event Action<SensorSnapshot>? Sampled;

    public SensorHub(ISensorProvider provider, bool startThread = true)
    {
        _provider = provider;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Sensors", Priority = ThreadPriority.AboveNormal };
        if (startThread) _thread.Start();
    }

    public static ISensorProvider CreateDefaultProvider()
    {
        if (OperatingSystem.IsWindows())
        {
            try { return CreateLhm(); }
            catch { /* fall back below */ }
        }
        return new LinuxSensorProvider();
    }

    // Separate method so the LibreHardwareMonitor assembly is only loaded on Windows.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static ISensorProvider CreateLhm() => new LhmSensorProvider();

    private void Loop()
    {
        while (_running)
        {
            var started = DateTime.Now;
            SampleOnce();
            var wait = TimeSpan.FromSeconds(1) - (DateTime.Now - started);
            if (wait > TimeSpan.Zero) Thread.Sleep(wait);
        }
    }

    /// <summary>Takes one sample (normally called by the background thread).</summary>
    public void SampleOnce()
    {
        SensorSnapshot snap;
        try { snap = _provider.Read(); }
        catch { return; }
        lock (_lock)
        {
            _history.Add(snap);
            var cutoff = snap.Time - MaxHistory;
            int drop = 0;
            while (drop < _history.Count && _history[drop].Time < cutoff) drop++;
            if (drop > 0) _history.RemoveRange(0, drop);
            foreach (var r in snap.All)
            {
                if (!_stats.TryGetValue(r.Key, out var st)) _stats[r.Key] = st = new SensorStats();
                st.Add(r);
            }
            Latest = snap;
        }
        try { Sampled?.Invoke(snap); } catch { }
    }

    public SensorSnapshot[] History(TimeSpan window)
    {
        lock (_lock)
        {
            if (_history.Count == 0) return Array.Empty<SensorSnapshot>();
            var cutoff = _history[^1].Time - window;
            int i = _history.FindIndex(s => s.Time >= cutoff);
            return i < 0 ? Array.Empty<SensorSnapshot>() : _history.GetRange(i, _history.Count - i).ToArray();
        }
    }

    public SensorSnapshot[] HistorySince(DateTime since)
    {
        lock (_lock) return _history.Where(s => s.Time >= since).ToArray();
    }

    public List<SensorStats> Stats()
    {
        lock (_lock) return _stats.Values.Select(s => new SensorStats { Last = s.Last, Min = s.Min, Max = s.Max, Sum = s.Sum, Count = s.Count }).ToList();
    }

    public void ResetStats()
    {
        lock (_lock) { _stats.Clear(); StatsSince = DateTime.Now; }
    }

    public void Dispose()
    {
        _running = false;
        try { _thread.Join(2000); } catch { }
        _provider.Dispose();
    }
}
