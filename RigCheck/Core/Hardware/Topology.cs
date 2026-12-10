using System.Runtime.InteropServices;

namespace RigCheck.Core.Hardware;

/// <summary>A physical CPU core and the logical processors (SMT threads) that belong to it.</summary>
public sealed record PhysicalCore(int Index, int[] LogicalProcessors);

/// <summary>CPU topology (physical cores -> logical processors) and thread pinning.</summary>
public static class Topology
{
    private static PhysicalCore[]? _cores;

    public static int LogicalCount => Environment.ProcessorCount;

    public static IReadOnlyList<PhysicalCore> Cores => _cores ??= Detect();

    public static int PhysicalCount => Cores.Count;

    /// <summary>Physical core index for a logical processor, or -1 if unknown.</summary>
    public static int CoreOfLogical(int lp)
    {
        foreach (var c in Cores)
            if (Array.IndexOf(c.LogicalProcessors, lp) >= 0) return c.Index;
        return -1;
    }

    private static PhysicalCore[] Detect()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return DetectWindows();
            if (OperatingSystem.IsLinux()) return DetectLinux();
        }
        catch { /* fall through */ }
        return Enumerable.Range(0, LogicalCount).Select(i => new PhysicalCore(i, new[] { i })).ToArray();
    }

    // ---------------- Windows ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_LOGICAL_PROCESSOR_INFORMATION
    {
        public UIntPtr ProcessorMask;
        public int Relationship;
        public ulong Reserved0;
        public ulong Reserved1;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint returnLength);

    private static PhysicalCore[] DetectWindows()
    {
        uint len = 0;
        GetLogicalProcessorInformation(IntPtr.Zero, ref len);
        if (len == 0) throw new InvalidOperationException();
        IntPtr buf = Marshal.AllocHGlobal((int)len);
        try
        {
            if (!GetLogicalProcessorInformation(buf, ref len)) throw new InvalidOperationException();
            int size = Marshal.SizeOf<SYSTEM_LOGICAL_PROCESSOR_INFORMATION>();
            var list = new List<int[]>();
            for (int off = 0; off + size <= len; off += size)
            {
                var info = Marshal.PtrToStructure<SYSTEM_LOGICAL_PROCESSOR_INFORMATION>(buf + off);
                if (info.Relationship != 0) continue; // RelationProcessorCore
                ulong mask = info.ProcessorMask.ToUInt64();
                var lps = new List<int>();
                for (int b = 0; b < 64; b++) if ((mask & (1UL << b)) != 0) lps.Add(b);
                if (lps.Count > 0) list.Add(lps.ToArray());
            }
            if (list.Count == 0) throw new InvalidOperationException();
            return list.OrderBy(l => l[0]).Select((l, i) => new PhysicalCore(i, l)).ToArray();
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // ---------------- Linux ----------------

    private static PhysicalCore[] DetectLinux()
    {
        var groups = new SortedDictionary<(int pkg, int core), List<int>>();
        for (int i = 0; i < LogicalCount; i++)
        {
            string dir = $"/sys/devices/system/cpu/cpu{i}/topology";
            int core = int.Parse(File.ReadAllText(Path.Combine(dir, "core_id")).Trim());
            int pkg = int.Parse(File.ReadAllText(Path.Combine(dir, "physical_package_id")).Trim());
            if (!groups.TryGetValue((pkg, core), out var l)) groups[(pkg, core)] = l = new List<int>();
            l.Add(i);
        }
        return groups.Values.OrderBy(l => l.Min()).Select((l, i) => new PhysicalCore(i, l.OrderBy(x => x).ToArray())).ToArray();
    }

    // ---------------- Pinning ----------------

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern UIntPtr SetThreadAffinityMask(IntPtr hThread, UIntPtr mask);
    [DllImport("libc", SetLastError = true)] private static extern int sched_setaffinity(int pid, IntPtr cpusetsize, ulong[] mask);

    /// <summary>Pins the calling thread to one logical processor. Returns false if not possible.</summary>
    public static bool PinCurrentThread(int logicalProcessor)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (logicalProcessor >= 64) return false; // processor groups not handled
                return SetThreadAffinityMask(GetCurrentThread(), new UIntPtr(1UL << logicalProcessor)) != UIntPtr.Zero;
            }
            if (OperatingSystem.IsLinux())
            {
                var mask = new ulong[16];
                mask[logicalProcessor / 64] = 1UL << (logicalProcessor % 64);
                return sched_setaffinity(0, (IntPtr)(mask.Length * 8), mask) == 0;
            }
        }
        catch { }
        return false;
    }

    /// <summary>Removes any pinning from the calling thread.</summary>
    public static void UnpinCurrentThread()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                ulong all = LogicalCount >= 64 ? ulong.MaxValue : (1UL << LogicalCount) - 1;
                SetThreadAffinityMask(GetCurrentThread(), new UIntPtr(all));
            }
            else if (OperatingSystem.IsLinux())
            {
                var mask = new ulong[16];
                for (int i = 0; i < LogicalCount; i++) mask[i / 64] |= 1UL << (i % 64);
                sched_setaffinity(0, (IntPtr)(mask.Length * 8), mask);
            }
        }
        catch { }
    }
}
