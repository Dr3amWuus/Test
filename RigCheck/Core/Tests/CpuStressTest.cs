using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using RigCheck.Core.Hardware;

namespace RigCheck.Core.Tests;

public enum CpuDataset { Small, Medium, Large }
public enum CpuLoadPattern { Steady, Variable, CoreCycling }

/// <summary>
/// CPU stability test. Each worker repeatedly runs a deterministic kernel and compares the result with a
/// reference computed at start – any mismatch means the CPU calculated wrong (unstable OC/UV, too little
/// voltage, overheating, defective core).
/// </summary>
public sealed unsafe class CpuStressTest : StressTest
{
    public CpuKernel Kernel { get; set; } = CpuKernel.Auto;
    public CpuDataset Dataset { get; set; } = CpuDataset.Small;
    public CpuLoadPattern Pattern { get; set; } = CpuLoadPattern.Steady;
    public int Threads { get; set; } = Topology.LogicalCount;
    public bool PinThreads { get; set; } = true;
    public int SecondsPerCore { get; set; } = 20;
    /// <summary>Core cycling: also load the SMT sibling thread of the tested core.</summary>
    public bool CycleUseSmt { get; set; } = false;

    private readonly RateMeter _ops = new();
    private readonly ConcurrentDictionary<int, long> _errorsPerCore = new();
    private volatile bool _paused;
    private volatile int _cycleCore = -1;
    private CpuKernel _kernel;
    private long _steps;
    private int _len, _passes, _arraySteps;
    private ulong[] _seeds = Array.Empty<ulong>();
    private ulong[] _refs = Array.Empty<ulong>();
    private long _opsPerUnit;

    public override string Name => "CPU";

    public override string Settings
    {
        get
        {
            string pat = Pattern switch
            {
                CpuLoadPattern.Variable => "variable Last",
                CpuLoadPattern.CoreCycling => $"Kern-Zyklus ({SecondsPerCore} s/Kern{(CycleUseSmt ? ", mit SMT" : "")})",
                _ => "konstante Last",
            };
            string ds = Dataset switch { CpuDataset.Medium => "mittel (Cache)", CpuDataset.Large => "groß (RAM)", _ => "klein (Register)" };
            string threads = Pattern == CpuLoadPattern.CoreCycling ? "" : $", {Threads} Threads";
            return $"{CpuKernels.DisplayName(Kernel)}, Datensatz {ds}, {pat}{threads}";
        }
    }

    public override string LiveStatus
    {
        get
        {
            double r = _ops.Rate / 1e9;
            string unit = _kernel == CpuKernel.Integer ? "GIOPS" : "GFLOPS";
            string s = $"{r:0.0} {unit}";
            if (Pattern == CpuLoadPattern.CoreCycling && _cycleCore >= 0) s += $" · Kern {_cycleCore}";
            if (_paused) s += " · Lastpause";
            return s;
        }
    }

    public override IEnumerable<string> ReportLines()
    {
        if (RunSeconds > 1)
            yield return $"Ø Rechenleistung: {_ops.Total / RunSeconds / 1e9:0.0} {(_kernel == CpuKernel.Integer ? "GIOPS" : "GFLOPS")} ({CpuKernels.DisplayName(_kernel)})";
        if (_errorsPerCore.IsEmpty) yield break;
        yield return "Fehler pro Kern:";
        foreach (var kv in _errorsPerCore.OrderBy(k => k.Key))
            yield return $"  Kern {kv.Key}: {kv.Value} Fehler";
    }

    public override Task RunAsync(CancellationToken ct) => Task.Factory.StartNew(() => Run(ct), TaskCreationOptions.LongRunning);

    private void Run(CancellationToken ct)
    {
        _kernel = CpuKernels.Resolve(Kernel);
        if (!CpuKernels.IsSupported(_kernel)) throw new NotSupportedException($"Diese CPU unterstützt {_kernel} nicht.");
        bool array = Dataset != CpuDataset.Small;
        if (array && _kernel == CpuKernel.Integer) array = false;

        // ---- calibrate unit size (~15 ms) and compute references ----
        Vector256<double>* refBuf = null;
        if (array)
        {
            _len = Dataset == CpuDataset.Medium ? 8192 : 512 * 1024;           // 256 KB / 16 MB per thread
            _arraySteps = Dataset == CpuDataset.Medium ? 16 : 4;
            _passes = 1;
            refBuf = AllocBuf(_len);
            var sw = Stopwatch.StartNew();
            CpuKernels.RunArray(refBuf, _len, 1, 1, _arraySteps);
            double ms = Math.Max(0.01, sw.Elapsed.TotalMilliseconds);
            _passes = Math.Clamp((int)(15 / ms), 1, 4000);
            _opsPerUnit = (long)_len * _arraySteps * 4 * 3 * _passes; // vectors * steps * 4 lanes * 3 ops
        }
        else
        {
            long probe = 1 << 16;
            var sw = Stopwatch.StartNew();
            CpuKernels.RunRegisters(_kernel, 1, probe);
            sw.Restart();
            CpuKernels.RunRegisters(_kernel, 1, probe);
            double ms = Math.Max(0.001, sw.Elapsed.TotalMilliseconds);
            _steps = Math.Clamp((long)(probe * 15 / ms), 1 << 12, 1L << 30);
            _opsPerUnit = _steps * CpuKernels.OpsPerStep(_kernel);
        }

        int nSeeds = array ? 4 : 16;
        _seeds = Enumerable.Range(0, nSeeds).Select(i => 0x5EED0000UL + (ulong)i * 0x9E3779B97F4A7C15UL).ToArray();
        _refs = new ulong[nSeeds];
        for (int i = 0; i < nSeeds && !ct.IsCancellationRequested; i++)
            _refs[i] = array ? CpuKernels.RunArray(refBuf, _len, _seeds[i], _passes, _arraySteps) : CpuKernels.RunRegisters(_kernel, _seeds[i], _steps);
        if (refBuf != null) NativeMemory.AlignedFree(refBuf);

        Log($"Gestartet: {Settings}");

        // ---- controller for variable load / core cycling ----
        var controller = Task.Factory.StartNew(() => Controller(ct), TaskCreationOptions.LongRunning);

        MarkLoadStarted();
        int workers = Pattern == CpuLoadPattern.CoreCycling
            ? (CycleUseSmt ? Topology.Cores.Max(c => c.LogicalProcessors.Length) : 1)
            : Math.Clamp(Threads, 1, Topology.LogicalCount * 4);

        RunThreads(workers, idx => Worker(idx, array, ct)).GetAwaiter().GetResult();
        controller.GetAwaiter().GetResult();
        MarkLoadStopped();
    }

    private static Vector256<double>* AllocBuf(int len) => (Vector256<double>*)NativeMemory.AlignedAlloc((nuint)(len * 32), 64);

    private void Controller(CancellationToken ct)
    {
        var rnd = new Random();
        if (Pattern == CpuLoadPattern.Variable)
        {
            while (!ct.IsCancellationRequested)
            {
                _paused = false;
                ct.WaitHandle.WaitOne(rnd.Next(1500, 6000));
                if (ct.IsCancellationRequested) break;
                _paused = true;
                ct.WaitHandle.WaitOne(rnd.Next(300, 1500));
            }
            _paused = false;
        }
        else if (Pattern == CpuLoadPattern.CoreCycling)
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var core in Topology.Cores)
                {
                    if (ct.IsCancellationRequested) break;
                    _cycleCore = core.Index;
                    Log($"Teste Kern {core.Index} (logische CPU {string.Join("/", core.LogicalProcessors)})");
                    ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Max(1, SecondsPerCore)));
                }
            }
        }
    }

    private void Worker(int idx, bool array, CancellationToken ct)
    {
        Vector256<double>* buf = array ? AllocBuf(_len) : null;
        try
        {
            int lp = -1, pinnedCore = -2;
            if (Pattern != CpuLoadPattern.CoreCycling && PinThreads)
            {
                lp = idx % Topology.LogicalCount;
                if (!Topology.PinCurrentThread(lp)) lp = -1;
            }
            long iter = idx;
            while (!ct.IsCancellationRequested)
            {
                if (Pattern == CpuLoadPattern.CoreCycling)
                {
                    int c = _cycleCore;
                    if (c < 0) { Thread.Sleep(5); continue; }
                    if (c != pinnedCore)
                    {
                        pinnedCore = c;
                        var lps = Topology.Cores[c].LogicalProcessors;
                        lp = idx < lps.Length ? lps[idx] : -1;
                        if (lp >= 0) Topology.PinCurrentThread(lp);
                    }
                    if (lp < 0) { Thread.Sleep(20); continue; } // this core has no SMT sibling
                }
                if (_paused) { Thread.Sleep(2); continue; }

                int si = (int)(iter++ % _seeds.Length);
                ulong h = array
                    ? CpuKernels.RunArray(buf, _len, _seeds[si], _passes, _arraySteps)
                    : CpuKernels.RunRegisters(_kernel, _seeds[si], _steps);
                _ops.Add(_opsPerUnit);
                if (InjectFaults && Random.Shared.Next(400) == 0) h ^= 1UL << Random.Shared.Next(64);

                if (h != _refs[si])
                {
                    int core = lp >= 0 ? Topology.CoreOfLogical(lp) : -1;
                    _errorsPerCore.AddOrUpdate(core, 1, (_, v) => v + 1);
                    string where = lp >= 0 ? $"Kern {core} (logische CPU {lp})" : $"Thread {idx}";
                    ReportError($"Rechenfehler auf {where}: Ergebnis {h:X16}, erwartet {_refs[si]:X16}");
                }
            }
        }
        finally
        {
            if (buf != null) NativeMemory.AlignedFree(buf);
        }
    }
}

/// <summary>Short fixed-length benchmark: single-/multi-thread FP and integer throughput.</summary>
public sealed class CpuBenchmark : StressTest
{
    public int SecondsPerPhase { get; set; } = 8;
    private readonly List<(string name, double value, string unit)> _results = new();
    private volatile string _phase = "";
    private RateMeter _meter = new();

    public override string Name => "Benchmark";
    public override string Settings => $"{CpuKernels.DisplayName(CpuKernel.Auto)}, {SecondsPerPhase} s pro Phase";
    public override string LiveStatus => $"{_phase} {_meter.Rate / 1e9:0.0} G/s";

    public IReadOnlyList<(string name, double value, string unit)> Results => _results;

    public override IEnumerable<string> ReportLines()
    {
        foreach (var (n, v, u) in _results) yield return $"{n}: {v:0.0} {u}";
        var fp1 = _results.FirstOrDefault(r => r.name.StartsWith("FP Single")).value;
        var fpN = _results.FirstOrDefault(r => r.name.StartsWith("FP Multi")).value;
        if (fp1 > 0) yield return $"Multi-Core-Faktor: {fpN / fp1:0.0}x";
        if (fpN > 0) yield return $"RigCheck-Punkte: {Score:0}";
    }

    /// <summary>Combined score: 10 points per multi-thread FP-GFLOP + 25 per single-thread GFLOP.</summary>
    public double Score
    {
        get
        {
            double fp1 = _results.FirstOrDefault(r => r.name.StartsWith("FP Single")).value;
            double fpN = _results.FirstOrDefault(r => r.name.StartsWith("FP Multi")).value;
            double i1 = _results.FirstOrDefault(r => r.name.StartsWith("Integer Single")).value;
            double iN = _results.FirstOrDefault(r => r.name.StartsWith("Integer Multi")).value;
            return fpN * 10 + fp1 * 25 + iN * 10 + i1 * 25;
        }
    }

    public override async Task RunAsync(CancellationToken ct)
    {
        _results.Clear();
        var fp = CpuKernels.Best == CpuKernel.Integer ? CpuKernel.Integer : CpuKernels.Best;
        await Phase("FP Single-Thread", fp, 1, ct);
        await Phase("FP Multi-Thread", fp, Topology.LogicalCount, ct);
        await Phase("Integer Single-Thread", CpuKernel.Integer, 1, ct);
        await Phase("Integer Multi-Thread", CpuKernel.Integer, Topology.LogicalCount, ct);
        _phase = "Fertig";
        if (!ct.IsCancellationRequested) Log($"Ergebnis: {Score:0} Punkte – " + string.Join(", ", _results.Select(r => $"{r.name} {r.value:0.0} {r.unit}")));
    }

    private async Task Phase(string name, CpuKernel k, int threads, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return;
        _phase = name;
        _meter = new RateMeter();
        var meter = _meter;
        long steps = 1 << 18;
        var sw = Stopwatch.StartNew();
        CpuKernels.RunRegisters(k, 7, steps);
        sw.Restart();
        CpuKernels.RunRegisters(k, 7, steps);
        steps = Math.Max(1 << 12, (long)(steps * 10 / Math.Max(0.001, sw.Elapsed.TotalMilliseconds)));
        ulong reference = CpuKernels.RunRegisters(k, 7, steps);
        long opsPerUnit = steps * CpuKernels.OpsPerStep(k);

        using var phaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        long started = Stopwatch.GetTimestamp();
        var deadline = TimeSpan.FromSeconds(SecondsPerPhase);
        long units = 0;
        await RunThreads(threads, idx =>
        {
            // short warm-up so that clocks settle, then measure
            while (!phaseCts.IsCancellationRequested)
            {
                if (CpuKernels.RunRegisters(k, 7, steps) != reference)
                    ReportError($"Rechenfehler im Benchmark ({name}, Thread {idx})");
                Interlocked.Increment(ref units);
                meter.Add(opsPerUnit);
                if (Stopwatch.GetElapsedTime(started) > deadline) phaseCts.Cancel();
            }
        }, ThreadPriority.Normal);
        double secs = Stopwatch.GetElapsedTime(started).TotalSeconds;
        if (!ct.IsCancellationRequested)
        {
            _results.Add((name, units * (double)opsPerUnit / secs / 1e9, k == CpuKernel.Integer ? "GIOPS" : "GFLOPS"));
            Log($"{name}: {_results[^1].value:0.0} {_results[^1].unit}");
        }
    }
}
