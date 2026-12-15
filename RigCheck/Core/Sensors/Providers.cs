using LibreHardwareMonitor.Hardware;
using RigCheck.Core.Hardware;

namespace RigCheck.Core.Sensors;

public static class GpuNames
{
    /// <summary>"AMD Radeon(TM) Graphics", "AMD Radeon 780M Graphics", "Radeon Vega 8 Graphics" = integrated.</summary>
    public static bool IsIntegrated(string name) =>
        name.Contains("Graphics", StringComparison.OrdinalIgnoreCase) && !System.Text.RegularExpressions.Regex.IsMatch(name, @"(?i)\b(RX|Pro W|R9|R7)\s*\d");
}

/// <summary>Windows: reads all sensors through LibreHardwareMonitor (needs admin + PawnIO for CPU temps).</summary>
public sealed class LhmSensorProvider : ISensorProvider
{
    private readonly Computer _pc;
    public string Name => "LibreHardwareMonitor";
    public string? Hint { get; }

    public LhmSensorProvider()
    {
        _pc = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsStorageEnabled = true,
        };
        _pc.Open();

        if (!SystemInfo.IsAdministrator)
            Hint = "RigCheck läuft ohne Administratorrechte – CPU-Temperaturen und Spannungen fehlen eventuell.";
        else if (!SystemInfo.PawnIoInstalled)
            Hint = "Für CPU-Temperatur/Leistung den kostenlosen Treiber „PawnIO“ installieren (pawnio.eu) und RigCheck neu starten. " +
                   "Tipp: Liegt die PawnIO-Setupdatei neben RigCheck.exe (z. B. auf dem USB-Stick), bietet RigCheck die Installation beim Start an.";
    }

    /// <summary>
    /// Order of the hardware: the dedicated graphics card must come first, otherwise the integrated graphics of
    /// e.g. a Ryzen 7000/9000 (also "AMD") becomes the headline GPU and the charts show its 0 % load.
    /// </summary>
    private static int GpuRank(IHardware h) => h.HardwareType switch
    {
        HardwareType.GpuNvidia => 0,
        HardwareType.GpuAmd => GpuNames.IsIntegrated(h.Name) ? 2 : 1,
        HardwareType.GpuIntel => System.Text.RegularExpressions.Regex.IsMatch(h.Name, @"(?i)Arc\W*(\(TM\))?\s*[AB]\d{3}") ? 1 : 3,
        _ => -1,
    };

    private static HwKind KindOf(HardwareType t) => t switch
    {
        HardwareType.Cpu => HwKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => HwKind.Gpu,
        HardwareType.Memory => HwKind.Memory,
        HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.EmbeddedController => HwKind.Mainboard,
        HardwareType.Storage => HwKind.Storage,
        _ => HwKind.Other,
    };

    private static string UnitOf(SensorType t) => t switch
    {
        SensorType.Temperature => "°C",
        SensorType.Power => "W",
        SensorType.Clock => "MHz",
        SensorType.Load or SensorType.Control or SensorType.Level => "%",
        SensorType.Voltage => "V",
        SensorType.Current => "A",
        SensorType.Fan => "U/min",
        SensorType.Data => "GB",
        SensorType.SmallData => "MB",
        SensorType.Throughput => "B/s",
        SensorType.Frequency => "Hz",
        SensorType.Energy => "mWh",
        _ => "",
    };

    public SensorSnapshot Read()
    {
        var snap = new SensorSnapshot();
        // Discrete GPUs first so that the headline GPU is the "real" one.
        var hardware = _pc.Hardware.OrderBy(h => GpuRank(h)).ToList();
        foreach (var hw in hardware)
        {
            try { hw.Update(); } catch { continue; }
            Collect(hw, KindOf(hw.HardwareType), snap);
            foreach (var sub in hw.SubHardware)
            {
                try { sub.Update(); } catch { continue; }
                Collect(sub, KindOf(hw.HardwareType), snap);
            }
        }
        snap.FillHeadlines();
        // NVIDIA: the driver says whether the card lowers its clock because of temperature or the power limit
        if (hardware.Any(h => h.HardwareType == HardwareType.GpuNvidia))
        {
            NvidiaThrottle.Want(snap.GpuLoad >= 30);
            if (NvidiaThrottle.Current is { } t) { snap.GpuThrottleThermal = t.thermal; snap.GpuThrottlePower = t.power; }
        }
        return snap;
    }

    private static void Collect(IHardware hw, HwKind kind, SensorSnapshot snap)
    {
        foreach (var s in hw.Sensors)
        {
            if (s.Value is not float v || float.IsNaN(v) || float.IsInfinity(v)) continue;
            snap.All.Add(new SensorReading(kind, hw.Name, s.SensorType.ToString(), s.Name, v, UnitOf(s.SensorType)));
        }
    }

    public void Dispose()
    {
        try { _pc.Close(); } catch { }
    }
}

/// <summary>Linux (development / testing): /proc and /sys based basic sensors.</summary>
public sealed class LinuxSensorProvider : ISensorProvider
{
    public string Name => "Linux /proc + /sys";
    public string? Hint => null;
    private long _prevIdle, _prevTotal;

    public SensorSnapshot Read()
    {
        var s = new SensorSnapshot();
        try
        {
            var parts = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(long.Parse).ToArray();
            long idle = parts[3] + (parts.Length > 4 ? parts[4] : 0), total = parts.Sum();
            if (_prevTotal > 0 && total > _prevTotal)
                s.CpuLoad = 100.0 * (1 - (double)(idle - _prevIdle) / (total - _prevTotal));
            _prevIdle = idle; _prevTotal = total;
            if (s.CpuLoad is double l) s.All.Add(new SensorReading(HwKind.Cpu, SystemInfo.CpuName, "Load", "CPU Total", l, "%"));
        }
        catch { }
        try
        {
            var mhz = File.ReadLines("/proc/cpuinfo").Where(l => l.StartsWith("cpu MHz"))
                .Select(l => double.Parse(l[(l.IndexOf(':') + 1)..].Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToList();
            if (mhz.Count > 0) { s.CpuClock = mhz.Average(); s.CpuClockMax = mhz.Max(); }
            for (int i = 0; i < mhz.Count; i++) s.All.Add(new SensorReading(HwKind.Cpu, SystemInfo.CpuName, "Clock", $"Core #{i + 1}", mhz[i], "MHz"));
        }
        catch { }
        try
        {
            foreach (var dir in Directory.Exists("/sys/class/hwmon") ? Directory.GetDirectories("/sys/class/hwmon") : Array.Empty<string>())
            {
                string name = File.Exists(Path.Combine(dir, "name")) ? File.ReadAllText(Path.Combine(dir, "name")).Trim() : "hwmon";
                foreach (var f in Directory.GetFiles(dir, "temp*_input"))
                {
                    double t = double.Parse(File.ReadAllText(f).Trim()) / 1000.0;
                    string lbl = f.Replace("_input", "_label");
                    string sensor = File.Exists(lbl) ? File.ReadAllText(lbl).Trim() : Path.GetFileName(f);
                    var kind = name is "k10temp" or "coretemp" or "zenpower" ? HwKind.Cpu : name.Contains("amdgpu") || name.Contains("nouveau") ? HwKind.Gpu : HwKind.Other;
                    s.All.Add(new SensorReading(kind, name, "Temperature", sensor, t, "°C"));
                    if (kind == HwKind.Cpu) s.CpuTemp = Math.Max(s.CpuTemp ?? 0, t);
                    if (kind == HwKind.Gpu) s.GpuTemp = Math.Max(s.GpuTemp ?? 0, t);
                }
            }
        }
        catch { }
        var (memTotal, memAvail) = SystemInfo.Memory();
        s.RamLoad = 100.0 * (memTotal - memAvail) / memTotal;
        s.RamUsedGb = (memTotal - memAvail) / 1073741824.0;
        s.All.Add(new SensorReading(HwKind.Memory, "Arbeitsspeicher", "Load", "Memory", s.RamLoad.Value, "%"));
        s.All.Add(new SensorReading(HwKind.Memory, "Arbeitsspeicher", "Data", "Memory Used", s.RamUsedGb.Value, "GB"));
        return s;
    }

    public void Dispose() { }
}

/// <summary>Plausible fake values, used for screenshots / UI development (--demo).</summary>
public sealed class DemoSensorProvider : ISensorProvider
{
    public string Name => "Demo";
    public string? Hint => null;
    private readonly Random _r = new(1);
    private double _t;
    public Func<bool> Loaded { get; set; } = () => true;
    /// <summary>Timestamps advance by one second per sample, starting here (allows pre-filling history).</summary>
    public DateTime Start { get; set; } = DateTime.Now;

    public SensorSnapshot Read()
    {
        _t += 1;
        bool load = Loaded();
        double n() => _r.NextDouble() - 0.5;
        var s = new SensorSnapshot
        {
            Time = Start.AddSeconds(_t),
            CpuTemp = (load ? 78 : 42) + 3 * Math.Sin(_t / 9) + n() * 2,
            CpuPower = (load ? 142 : 28) + n() * 6,
            CpuClock = (load ? 4650 : 3600) + n() * 60,
            CpuClockMax = load ? 4800 : 4200,
            CpuLoad = load ? 100 : 4 + n() * 4,
            CpuVcore = load ? 1.21 + n() * 0.01 : 1.05,
            GpuTemp = (load ? 71 : 38) + 2 * Math.Sin(_t / 13) + n(),
            GpuHotspot = (load ? 84 : 45) + n(),
            GpuPower = (load ? 285 : 22) + n() * 8,
            GpuLoad = load ? 99 : 2,
            GpuClock = load ? 2610 + n() * 30 : 210,
            RamLoad = load ? 62 : 31,
            RamUsedGb = load ? 19.8 : 9.9,
        };
        void Add(HwKind k, string hw, string type, string name, double? v, string u) { if (v is double d) s.All.Add(new SensorReading(k, hw, type, name, d, u)); }
        Add(HwKind.Cpu, "AMD Ryzen 7 7800X3D", "Temperature", "Core (Tctl/Tdie)", s.CpuTemp, "°C");
        Add(HwKind.Cpu, "AMD Ryzen 7 7800X3D", "Power", "Package", s.CpuPower, "W");
        Add(HwKind.Cpu, "AMD Ryzen 7 7800X3D", "Voltage", "Core (SVI3 TFN)", s.CpuVcore, "V");
        for (int i = 1; i <= 8; i++) Add(HwKind.Cpu, "AMD Ryzen 7 7800X3D", "Clock", $"Core #{i}", s.CpuClock + n() * 40, "MHz");
        Add(HwKind.Cpu, "AMD Ryzen 7 7800X3D", "Load", "CPU Total", s.CpuLoad, "%");
        Add(HwKind.Gpu, "NVIDIA GeForce RTX 4080", "Temperature", "GPU Core", s.GpuTemp, "°C");
        Add(HwKind.Gpu, "NVIDIA GeForce RTX 4080", "Temperature", "GPU Hot Spot", s.GpuHotspot, "°C");
        Add(HwKind.Gpu, "NVIDIA GeForce RTX 4080", "Power", "GPU Package", s.GpuPower, "W");
        Add(HwKind.Gpu, "NVIDIA GeForce RTX 4080", "Load", "GPU Core", s.GpuLoad, "%");
        Add(HwKind.Gpu, "NVIDIA GeForce RTX 4080", "Clock", "GPU Core", s.GpuClock, "MHz");
        Add(HwKind.Mainboard, "Nuvoton NCT6799D", "Fan", "Fan #1", load ? 1480 : 720, "U/min");
        Add(HwKind.Memory, "Generic Memory", "Load", "Memory", s.RamLoad, "%");
        return s;
    }

    public void Dispose() { }
}
