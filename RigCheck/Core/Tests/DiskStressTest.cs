using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Microsoft.Win32.SafeHandles;
using RigCheck.Core.Hardware;

namespace RigCheck.Core.Tests;

/// <summary>
/// Storage test: writes a test file with verifiable pseudo random data (bypassing the Windows cache),
/// reads it back and verifies every block. Measures sequential write/read speed. The file is deleted afterwards.
/// </summary>
public sealed unsafe class DiskStressTest : StressTest
{
    public string Drive { get; set; } = OperatingSystem.IsWindows() ? "C:\\" : "/tmp";
    public int SizeGb { get; set; } = 4;
    /// <summary>0 = run until stopped, otherwise end after this many passes (quick test).</summary>
    public int MaxPasses { get; set; }

    private const int BlockSize = 8 << 20; // 8 MB
    private readonly RateMeter _rate = new();
    private volatile string _phase = "";
    private double _lastWrite, _lastRead, _bestWrite, _bestRead;
    private int _pass;

    public override string Name => "Datenträger";
    public override string Settings => $"Laufwerk {Drive}, {SizeGb} GB Testdatei" + (MaxPasses == 1 ? ", 1 Durchlauf" : MaxPasses > 1 ? $", {MaxPasses} Durchläufe" : "");
    public double BestWrite => _bestWrite;
    public double BestRead => _bestRead;
    public override string LiveStatus => $"{_phase} {_rate.Rate / 1e6:0} MB/s · Durchlauf {_pass + 1}" +
                                         (_lastWrite > 0 ? $" · zuletzt Schreiben {_lastWrite:0} / Lesen {_lastRead:0} MB/s" : "");

    public override IEnumerable<string> ReportLines()
    {
        if (_bestWrite > 0) yield return $"Sequenziell Schreiben (best): {_bestWrite:0} MB/s";
        if (_bestRead > 0) yield return $"Sequenziell Lesen (best): {_bestRead:0} MB/s";
        yield return $"Abgeschlossene Durchläufe: {_pass}";
    }

    public override Task RunAsync(CancellationToken ct) => Task.Factory.StartNew(() => Run(ct), TaskCreationOptions.LongRunning);

    private void Run(CancellationToken ct)
    {
        string dir = Path.Combine(Drive, "RigCheck_Temp");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, $"rigcheck_{Environment.ProcessId}.tmp");
        long blocks = Math.Max(1, (long)SizeGb * 1024 * 1024 * 1024 / BlockSize);

        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!);
        if (drive.AvailableFreeSpace < blocks * BlockSize + (1L << 30))
            throw new IOException($"Nicht genug freier Speicher auf {drive.Name} (benötigt {SizeGb + 1} GB).");

        // FILE_FLAG_NO_BUFFERING on Windows so that we really test the drive, not the RAM cache.
        var options = FileOptions.WriteThrough | (OperatingSystem.IsWindows() ? (FileOptions)0x20000000 : FileOptions.None);
        byte* buf = (byte*)NativeMemory.AlignedAlloc(BlockSize, 4096);
        byte* expected = (byte*)NativeMemory.AlignedAlloc(BlockSize, 4096);
        Log($"Gestartet: {Settings}");
        try
        {
            while (!ct.IsCancellationRequested && (MaxPasses == 0 || _pass < MaxPasses))
            {
                ulong seed = 0xD15C0000UL + (ulong)_pass * 1000003UL;

                // ---- write ----
                _phase = "Schreiben";
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using (var h = File.OpenHandle(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None, options, blocks * BlockSize))
                {
                    for (long b = 0; b < blocks && !ct.IsCancellationRequested; b++)
                    {
                        Fill(buf, seed + (ulong)b);
                        RandomAccess.Write(h, new ReadOnlySpan<byte>(buf, BlockSize), b * BlockSize);
                        _rate.Add(BlockSize);
                    }
                    RandomAccess.FlushToDisk(h);
                }
                if (ct.IsCancellationRequested) break;
                _lastWrite = blocks * (double)BlockSize / 1e6 / sw.Elapsed.TotalSeconds;
                _bestWrite = Math.Max(_bestWrite, _lastWrite);

                // ---- read + verify ----
                _phase = "Lesen";
                sw.Restart();
                long badBlocks = 0;
                using (var h = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.None, options))
                {
                    for (long b = 0; b < blocks && !ct.IsCancellationRequested; b++)
                    {
                        int read = 0;
                        while (read < BlockSize)
                        {
                            int n = RandomAccess.Read(h, new Span<byte>(buf + read, BlockSize - read), b * BlockSize + read);
                            if (n <= 0) break;
                            read += n;
                        }
                        Fill(expected, seed + (ulong)b);
                        if (read != BlockSize || !new ReadOnlySpan<byte>(buf, BlockSize).SequenceEqual(new ReadOnlySpan<byte>(expected, BlockSize)))
                        {
                            badBlocks++;
                            if (badBlocks <= 20) ReportError($"Datenfehler beim Zurücklesen von Block {b} (Offset {SystemInfo.FormatBytes(b * (double)BlockSize)})");
                        }
                        _rate.Add(BlockSize);
                    }
                }
                if (ct.IsCancellationRequested) break;
                if (badBlocks > 20) ReportError($"… insgesamt {badBlocks} fehlerhafte Blöcke in Durchlauf {_pass + 1}");
                _lastRead = blocks * (double)BlockSize / 1e6 / sw.Elapsed.TotalSeconds;
                _bestRead = Math.Max(_bestRead, _lastRead);
                _pass++;
                Log($"Durchlauf {_pass}: Schreiben {_lastWrite:0} MB/s, Lesen {_lastRead:0} MB/s");
            }
        }
        finally
        {
            NativeMemory.AlignedFree(buf);
            NativeMemory.AlignedFree(expected);
            try { File.Delete(file); } catch { }
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
        }
    }

    private static void Fill(byte* p, ulong seed)
    {
        var v = (Vector256<ulong>*)p;
        var s = Vector256.Create(seed | 1, seed * 0x9E3779B97F4A7C15UL | 1, seed ^ 0xD1B54A32D192ED03UL | 1, seed + 0x94D049BB133111EBUL | 1);
        for (int i = 0; i < BlockSize / 32; i++)
        {
            s ^= Vector256.ShiftRightLogical(s, 12);
            s ^= Vector256.ShiftLeft(s, 25);
            s ^= Vector256.ShiftRightLogical(s, 27);
            v[i] = s;
        }
    }
}
