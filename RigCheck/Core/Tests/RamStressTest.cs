using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using RigCheck.Core.Hardware;

namespace RigCheck.Core.Tests;

/// <summary>
/// Memory test: fills a large part of the free RAM with patterns (random, inverted, address, walking bits,
/// checkerboard) using all threads and verifies every word. Any mismatch = RAM/IMC/XMP-EXPO instability.
/// </summary>
public sealed unsafe class RamStressTest : StressTest
{
    public int PercentOfFree { get; set; } = 80;
    public int Threads { get; set; } = Topology.LogicalCount;

    private readonly RateMeter _bytes = new();
    private long _testedBytes;
    private long _passes;
    private volatile string _pattern = "";
    private int _loggedErrors;
    private readonly long[] _bitErrors = new long[64];

    public override string Name => "RAM";
    public override string Settings => $"{PercentOfFree} % des freien Speichers, {Threads} Threads";
    public override string LiveStatus => $"{_bytes.Rate / 1e9:0.0} GB/s · {SystemInfo.FormatBytes(_testedBytes)} · Durchlauf {Interlocked.Read(ref _passes) / Math.Max(1, Threads) + 1} · {_pattern}";

    public override IEnumerable<string> ReportLines()
    {
        yield return $"Getesteter Speicher: {SystemInfo.FormatBytes(_testedBytes)}";
        if (RunSeconds > 1) yield return $"Ø Speicherdurchsatz: {_bytes.Total / RunSeconds / 1e9:0.0} GB/s";
        yield return $"Abgeschlossene Durchläufe (alle Muster): {Interlocked.Read(ref _passes) / Math.Max(1, Threads)}";
        var bits = Enumerable.Range(0, 64).Where(b => _bitErrors[b] > 0).ToList();
        if (bits.Count > 0)
            yield return "Betroffene Bits: " + string.Join(", ", bits.Select(b => $"Bit {b} ({_bitErrors[b]}x)"));
    }

    public override Task RunAsync(CancellationToken ct) => Task.Factory.StartNew(() => Run(ct), TaskCreationOptions.LongRunning);

    private void Run(CancellationToken ct)
    {
        var (_, avail) = SystemInfo.Memory();
        long target = (long)(avail * (ulong)Math.Clamp(PercentOfFree, 5, 95) / 100);
        int threads = Math.Clamp(Threads, 1, 256);
        long perThread = Math.Max(16L << 20, target / threads) & ~4095L;

        // Allocate in up to 1 GB blocks per thread.
        var blocks = new List<(IntPtr ptr, long size)>[threads];
        long allocated = 0;
        try
        {
            for (int t = 0; t < threads; t++)
            {
                blocks[t] = new();
                long remaining = perThread;
                while (remaining > 0 && !ct.IsCancellationRequested)
                {
                    long sz = Math.Min(remaining, 1L << 30);
                    void* p;
                    try { p = NativeMemory.AlignedAlloc((nuint)sz, 4096); }
                    catch (OutOfMemoryException) { remaining = 0; break; }
                    blocks[t].Add(((IntPtr)p, sz));
                    remaining -= sz;
                    allocated += sz;
                }
            }
            _testedBytes = allocated;
            if (allocated == 0) throw new OutOfMemoryException("Konnte keinen Speicher reservieren.");
            Log($"Gestartet: {SystemInfo.FormatBytes(allocated)} reserviert ({Settings})");

            MarkLoadStarted();
            RunThreads(threads, t => Worker(t, blocks[t], ct)).GetAwaiter().GetResult();
            MarkLoadStopped();
        }
        finally
        {
            foreach (var l in blocks)
                if (l != null) foreach (var (p, _) in l) NativeMemory.AlignedFree((void*)p);
            _testedBytes = allocated;
        }
    }

    // ------------------------------------------------------------ pattern generators

    private interface IGen { Vector256<ulong> Next(); }

    /// <summary>4 parallel xorshift64* streams.</summary>
    private struct RandomGen : IGen
    {
        private Vector256<ulong> _s;
        private readonly bool _invert;
        public RandomGen(ulong seed, bool invert)
        {
            ulong a = seed | 1, b = seed * 0x9E3779B97F4A7C15UL | 1, c = (seed ^ 0xD1B54A32D192ED03UL) | 1, d = (seed + 0x94D049BB133111EBUL) | 1;
            _s = Vector256.Create(a, b, c, d);
            _invert = invert;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<ulong> Next()
        {
            var x = _s;
            x ^= Vector256.ShiftRightLogical(x, 12);
            x ^= Vector256.ShiftLeft(x, 25);
            x ^= Vector256.ShiftRightLogical(x, 27);
            _s = x;
            return _invert ? ~x : x;
        }
    }

    /// <summary>Each word contains its own address (detects address line faults).</summary>
    private struct AddressGen : IGen
    {
        private Vector256<ulong> _a;
        private readonly Vector256<ulong> _step, _xor;
        public AddressGen(ulong start, ulong xor)
        {
            _a = Vector256.Create(start, start + 8, start + 16, start + 24);
            _step = Vector256.Create(32UL);
            _xor = Vector256.Create(xor);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<ulong> Next() { var v = _a ^ _xor; _a += _step; return v; }
    }

    /// <summary>Walking ones / zeros: a single bit wanders through the word.</summary>
    private struct WalkGen : IGen
    {
        private int _i;
        private readonly bool _zeros;
        public WalkGen(int start, bool zeros) { _i = start; _zeros = zeros; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<ulong> Next()
        {
            int i = _i; _i += 4;
            var v = Vector256.Create(1UL << (i & 63), 1UL << ((i + 1) & 63), 1UL << ((i + 2) & 63), 1UL << ((i + 3) & 63));
            return _zeros ? ~v : v;
        }
    }

    /// <summary>Alternating 0101…/1010… (neighbouring cells get opposite charge).</summary>
    private struct CheckerGen : IGen
    {
        private readonly Vector256<ulong> _v;
        public CheckerGen(bool invert)
        {
            ulong a = invert ? 0xAAAAAAAAAAAAAAAAUL : 0x5555555555555555UL;
            _v = Vector256.Create(a, ~a, a, ~a);
        }
        public Vector256<ulong> Next() => _v;
    }

    // ------------------------------------------------------------ worker

    private void Worker(int t, List<(IntPtr ptr, long size)> blocks, CancellationToken ct)
    {
        Topology.PinCurrentThread(t % Topology.LogicalCount);
        ulong pass = 0;
        while (!ct.IsCancellationRequested)
        {
            ulong seed = 0xA5A5_0000UL + pass * 7919 + (ulong)t * 104729;
            int walk = (int)(pass % 64);
            switch (pass % 6)
            {
                case 0: Run("Zufallsmuster", blocks, () => new RandomGen(seed, false), () => new RandomGen(seed, true), t, ct); break;
                case 1: Run("Adresstest", blocks, b => new AddressGen((ulong)b, 0), b => new AddressGen((ulong)b, ulong.MaxValue), t, ct); break;
                case 2: Run("Walking Ones", blocks, () => new WalkGen(walk, false), () => new WalkGen(walk, true), t, ct); break;
                case 3: Run("Schachbrett", blocks, () => new CheckerGen(false), () => new CheckerGen(true), t, ct); break;
                case 4: Run("Zufallsmuster", blocks, () => new RandomGen(seed ^ 0xFFFF, false), () => new RandomGen(seed ^ 0xFFFF, true), t, ct); break;
                default: Run("Walking Zeros", blocks, () => new WalkGen(walk + 13, true), () => new WalkGen(walk + 13, false), t, ct); break;
            }
            pass++;
            if (pass % 6 == 0) Interlocked.Increment(ref _passes);
        }
    }

    private void Run<TG>(string name, List<(IntPtr ptr, long size)> blocks, Func<TG> a, Func<TG> b, int t, CancellationToken ct) where TG : struct, IGen
        => Run(name, blocks, _ => a(), _ => b(), t, ct);

    /// <summary>Moving inversions: write A, verify A while writing B (= ~A), verify B.</summary>
    private void Run<TG>(string name, List<(IntPtr ptr, long size)> blocks, Func<IntPtr, TG> makeA, Func<IntPtr, TG> makeB, int t, CancellationToken ct) where TG : struct, IGen
    {
        if (t == 0) _pattern = name;
        foreach (var (p, size) in blocks) { if (ct.IsCancellationRequested) return; Write(p, size, makeA(p)); }
        foreach (var (p, size) in blocks) { if (ct.IsCancellationRequested) return; VerifyAndWrite(p, size, makeA(p), makeB(p), name, t); }
        foreach (var (p, size) in blocks) { if (ct.IsCancellationRequested) return; Verify(p, size, makeB(p), name, t); }
    }

    private const long Chunk = 4 << 20; // report progress every 4 MB

    private void Write<TG>(IntPtr basePtr, long size, TG gen) where TG : struct, IGen
    {
        var p = (Vector256<ulong>*)basePtr;
        long n = size / 32;
        for (long i = 0; i < n; i++)
        {
            p[i] = gen.Next();
            if ((i & (Chunk / 32 - 1)) == Chunk / 32 - 1) _bytes.Add(Chunk);
        }
    }

    private void VerifyAndWrite<TG>(IntPtr basePtr, long size, TG expected, TG next, string name, int t) where TG : struct, IGen
    {
        var p = (Vector256<ulong>*)basePtr;
        long n = size / 32;
        for (long i = 0; i < n; i++)
        {
            var e = expected.Next();
            var v = p[i];
            if (v != e) Mismatch(basePtr, i, v, e, name, t);
            p[i] = next.Next();
            if ((i & (Chunk / 32 - 1)) == Chunk / 32 - 1) _bytes.Add(2 * Chunk);
        }
    }

    private void Verify<TG>(IntPtr basePtr, long size, TG expected, string name, int t) where TG : struct, IGen
    {
        var p = (Vector256<ulong>*)basePtr;
        long n = size / 32;
        if (InjectFaults && Random.Shared.Next(3) == 0) ((ulong*)p)[Random.Shared.NextInt64(n * 4)] ^= 1UL << Random.Shared.Next(64);
        for (long i = 0; i < n; i++)
        {
            var e = expected.Next();
            var v = p[i];
            if (v != e) Mismatch(basePtr, i, v, e, name, t);
            if ((i & (Chunk / 32 - 1)) == Chunk / 32 - 1) _bytes.Add(Chunk);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Mismatch(IntPtr basePtr, long i, Vector256<ulong> got, Vector256<ulong> exp, string pattern, int t)
    {
        for (int lane = 0; lane < 4; lane++)
        {
            ulong g = got.GetElement(lane), e = exp.GetElement(lane);
            if (g == e) continue;
            ulong diff = g ^ e;
            for (int b = 0; b < 64; b++) if ((diff & (1UL << b)) != 0) Interlocked.Increment(ref _bitErrors[b]);
            ulong addr = (ulong)basePtr + (ulong)i * 32 + (ulong)lane * 8;
            int logged = Interlocked.Increment(ref _loggedErrors);
            string msg = $"Speicherfehler ({pattern}) bei 0x{addr:X12}: gelesen {g:X16}, erwartet {e:X16} ({BitOperations.PopCount(diff)} Bit(s) gekippt, Thread {t})";
            ReportError(msg);
        }
    }
}
