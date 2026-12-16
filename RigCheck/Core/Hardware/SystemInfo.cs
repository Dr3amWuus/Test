using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Text;

namespace RigCheck.Core.Hardware;

public sealed record GpuAdapterInfo(int Index, string Name, ulong DedicatedVideoMemory, uint VendorId);

/// <summary>Static information about the machine, used for the UI and the report.</summary>
public static class SystemInfo
{
    // ---------------- Memory ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    public static (ulong total, ulong available) Memory()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref m)) return (m.ullTotalPhys, m.ullAvailPhys);
            }
            else if (File.Exists("/proc/meminfo"))
            {
                ulong total = 0, avail = 0;
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:")) total = ParseKb(line);
                    else if (line.StartsWith("MemAvailable:")) avail = ParseKb(line);
                }
                if (total > 0) return (total, avail);
            }
        }
        catch { }
        var gc = GC.GetGCMemoryInfo();
        return ((ulong)gc.TotalAvailableMemoryBytes, (ulong)(gc.TotalAvailableMemoryBytes - gc.MemoryLoadBytes));

        static ulong ParseKb(string l) => ulong.Parse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) * 1024;
    }

    // ---------------- CPU ----------------

    private static string? _cpuName;
    public static string CpuName => _cpuName ??= DetectCpuName();

    private static string DetectCpuName()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                if (k?.GetValue("ProcessorNameString") is string s) return s.Trim();
            }
            else if (File.Exists("/proc/cpuinfo"))
            {
                var l = File.ReadLines("/proc/cpuinfo").FirstOrDefault(x => x.StartsWith("model name"));
                if (l != null) return l[(l.IndexOf(':') + 1)..].Trim();
            }
        }
        catch { }
        return "Unbekannte CPU";
    }

    public static string InstructionSets
    {
        get
        {
            var l = new List<string>();
            if (Sse2.IsSupported) l.Add("SSE2");
            if (Sse42.IsSupported) l.Add("SSE4.2");
            if (Avx.IsSupported) l.Add("AVX");
            if (Avx2.IsSupported) l.Add("AVX2");
            if (Fma.IsSupported) l.Add("FMA3");
            if (Avx512F.IsSupported) l.Add("AVX-512");
            return l.Count == 0 ? "–" : string.Join(", ", l);
        }
    }

    // ---------------- OS / Board ----------------

    public static string OsName
    {
        get
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                    string product = k?.GetValue("ProductName") as string ?? "Windows";
                    string ver = k?.GetValue("DisplayVersion") as string ?? "";
                    int build = Environment.OSVersion.Version.Build;
                    if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");
                    return $"{product} {ver} (Build {build})".Replace("  ", " ");
                }
            }
            catch { }
            return RuntimeInformation.OSDescription;
        }
    }

    /// <summary>Mainboard and BIOS separately (BIOS version, date, BIOS maker), null where unknown.</summary>
    public sealed record BiosData(string Board, string? BoardVendor, string? Version, DateTime? Date, string? BiosVendor)
    {
        public string AgeText => Date is DateTime d
            ? (DateTime.Now - d).TotalDays < 45 ? "aktuell (unter 6 Wochen alt)"
              : (DateTime.Now - d).TotalDays < 365 ? $"{(int)((DateTime.Now - d).TotalDays / 30.4)} Monate alt"
              : $"{(DateTime.Now - d).TotalDays / 365.25:0.0} Jahre alt".Replace('.', ',')
            : "";

        /// <summary>Web search for the BIOS downloads of this board on the maker's website.</summary>
        public string SearchUrl
        {
            get
            {
                string v = (BoardVendor ?? "").ToLowerInvariant();
                string site = v.Contains("gigabyte") ? "gigabyte.com" : v.Contains("asus") ? "asus.com" : v.Contains("micro-star") || v.Contains("msi") ? "msi.com"
                    : v.Contains("asrock") ? "asrock.com" : v.Contains("biostar") ? "biostar.com.tw" : v.Contains("dell") ? "dell.com" : v.Contains("lenovo") ? "lenovo.com"
                    : v.Contains("hp") || v.Contains("hewlett") ? "hp.com" : v.Contains("acer") ? "acer.com" : v.Contains("nzxt") ? "nzxt.com" : "";
                string q = $"{Board} BIOS download" + (site.Length > 0 ? " site:" + site : "");
                return "https://www.google.com/search?q=" + Uri.EscapeDataString(q);
            }
        }
    }

    private static BiosData? _bios;
    public static BiosData Bios => _bios ??= ReadBios();

    private static BiosData ReadBios()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
                if (k != null)
                {
                    string? V(string n) => Inventory.Clean(k.GetValue(n)?.ToString());
                    DateTime? date = DateTime.TryParseExact(V("BIOSReleaseDate"), "MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var d) ? d : null;
                    return new BiosData($"{V("BaseBoardManufacturer")} {V("BaseBoardProduct")}".Trim(), V("BaseBoardManufacturer"), V("BIOSVersion"), date, V("BIOSVendor"));
                }
            }
            else if (File.Exists("/sys/class/dmi/id/board_name"))
            {
                string? R(string f) { try { return Inventory.Clean(File.ReadAllText("/sys/class/dmi/id/" + f)); } catch { return null; } }
                DateTime? date = DateTime.TryParseExact(R("bios_date"), "MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
                return new BiosData($"{R("board_vendor")} {R("board_name")}".Trim(), R("board_vendor"), R("bios_version"), date, R("bios_vendor"));
            }
        }
        catch { }
        return new BiosData("Unbekannt", null, null, null, null);
    }

    public static string Mainboard
    {
        get
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
                    if (k != null)
                    {
                        string m = $"{k.GetValue("BaseBoardManufacturer")} {k.GetValue("BaseBoardProduct")}".Trim();
                        string bios = $"{k.GetValue("BIOSVersion")} ({k.GetValue("BIOSReleaseDate")})";
                        return string.IsNullOrWhiteSpace(m) ? "Unbekannt" : $"{m} – BIOS {bios}";
                    }
                }
                else if (File.Exists("/sys/class/dmi/id/board_name"))
                {
                    string Read(string f) => File.Exists(f) ? File.ReadAllText(f).Trim() : "";
                    return $"{Read("/sys/class/dmi/id/board_vendor")} {Read("/sys/class/dmi/id/board_name")} – BIOS {Read("/sys/class/dmi/id/bios_version")}".Trim();
                }
            }
            catch { }
            return "Unbekannt";
        }
    }

    /// <summary>Installed RAM modules (Windows only, via WMI).</summary>
    public static List<string> MemoryModules()
    {
        var list = new List<string>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT BankLabel, DeviceLocator, Capacity, Manufacturer, PartNumber, Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory");
            foreach (var o in searcher.Get())
            {
                double gb = Convert.ToUInt64(o["Capacity"] ?? 0UL) / 1073741824.0;
                string slot = (o["DeviceLocator"] as string ?? o["BankLabel"] as string ?? "?").Trim();
                string part = (o["PartNumber"] as string ?? "").Trim();
                string manu = (o["Manufacturer"] as string ?? "").Trim();
                var speed = o["ConfiguredClockSpeed"] ?? o["Speed"];
                list.Add($"{slot}: {gb:0} GB {manu} {part} @ {speed} MT/s".Replace("  ", " "));
            }
        }
        catch { }
        return list;
    }

    // ---------------- GPU ----------------

    private static List<GpuAdapterInfo>? _gpus;
    public static IReadOnlyList<GpuAdapterInfo> Gpus => _gpus ??= DetectGpus();

    private static List<GpuAdapterInfo> DetectGpus()
    {
        if (!OperatingSystem.IsWindows()) return new List<GpuAdapterInfo>();
        try { return Tests.GpuDevice.EnumerateAdapters(); }
        catch { return new List<GpuAdapterInfo>(); }
    }

    // ---------------- Rights / drivers ----------------

    public static bool IsAdministrator
    {
        get
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
                    return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                return Environment.UserName == "root";
            }
            catch { return false; }
        }
    }

    /// <summary>LibreHardwareMonitor needs the (free, signed) PawnIO driver for CPU temperatures.</summary>
    public static bool PawnIoInstalled
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return true;
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                return k != null;
            }
            catch { return false; }
        }
    }

    public static string FormatBytes(double b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        while (b >= 1024 && i < u.Length - 1) { b /= 1024; i++; }
        return $"{b:0.#} {u[i]}";
    }

    public static string Describe()
    {
        var (total, _) = Memory();
        var sb = new StringBuilder();
        sb.AppendLine($"CPU:          {CpuName}");
        sb.AppendLine($"Kerne:        {Topology.PhysicalCount} Kerne / {Topology.LogicalCount} Threads");
        sb.AppendLine($"Befehlssätze: {InstructionSets}");
        sb.AppendLine($"RAM:          {FormatBytes(total)}");
        foreach (var m in MemoryModules()) sb.AppendLine($"              {m}");
        foreach (var g in Gpus) sb.AppendLine($"GPU {g.Index}:        {g.Name} ({FormatBytes(g.DedicatedVideoMemory)} VRAM)");
        sb.AppendLine($"Mainboard:    {Mainboard}");
        sb.AppendLine($"System:       {OsName}");
        return sb.ToString();
    }
}
