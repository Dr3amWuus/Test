namespace RigCheck.Core.Sensors;

public enum HwKind { Cpu, Gpu, Memory, Mainboard, Storage, Other }

public readonly record struct SensorReading(HwKind Kind, string Hardware, string Type, string Name, double Value, string Unit)
{
    public string Key => $"{Hardware}|{Type}|{Name}";
}

/// <summary>One sample of all sensors, plus the "headline" values used for charts and limits.</summary>
public sealed class SensorSnapshot
{
    public DateTime Time { get; init; } = DateTime.Now;

    public double? CpuTemp, CpuPower, CpuClock, CpuClockMax, CpuLoad, CpuVcore;
    public double? GpuTemp, GpuHotspot, GpuPower, GpuLoad, GpuClock, GpuVramUsed;
    public double? RamLoad, RamUsedGb;

    public List<SensorReading> All { get; } = new();

    /// <summary>Derives the headline values from the raw readings (used by the hardware-monitor provider).</summary>
    public void FillHeadlines()
    {
        IEnumerable<SensorReading> Of(HwKind k, string type) => All.Where(r => r.Kind == k && r.Type == type);
        SensorReading? Named(IEnumerable<SensorReading> src, params string[] names)
        {
            foreach (var n in names)
                foreach (var r in src)
                    if (r.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) return r;
            return null;
        }
        double? Max(IEnumerable<SensorReading> src) => src.Any() ? src.Max(r => r.Value) : null;

        // ---- CPU ----
        var temps = Of(HwKind.Cpu, "Temperature").ToList();
        CpuTemp = Named(temps, "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Tdie", "Tctl", "Package")?.Value
                  ?? Max(temps.Where(t => t.Name.StartsWith("Core") || t.Name.StartsWith("CCD")))
                  ?? Max(temps);

        var power = Of(HwKind.Cpu, "Power").ToList();
        CpuPower = Named(power, "CPU Package", "Package")?.Value ?? Max(power);

        var clocks = Of(HwKind.Cpu, "Clock").Where(c => c.Name.StartsWith("Core #") && !c.Name.Contains("Effective") && c.Value > 0).ToList();
        if (clocks.Count > 0) { CpuClock = clocks.Average(c => c.Value); CpuClockMax = clocks.Max(c => c.Value); }

        CpuLoad = Named(Of(HwKind.Cpu, "Load"), "CPU Total")?.Value;

        CpuVcore = Named(Of(HwKind.Cpu, "Voltage"), "Core (SVI3 TFN)", "Core (SVI2 TFN)", "CPU Core", "Core", "Vcore")?.Value
                   ?? Named(Of(HwKind.Mainboard, "Voltage"), "Vcore", "CPU Core", "CPU VCORE")?.Value;

        // ---- GPU (first GPU that reports a temperature, discrete GPUs are listed first) ----
        var gpuName = All.Where(r => r.Kind == HwKind.Gpu && r.Type == "Temperature").Select(r => r.Hardware).FirstOrDefault()
                      ?? All.Where(r => r.Kind == HwKind.Gpu).Select(r => r.Hardware).FirstOrDefault();
        if (gpuName != null)
        {
            var g = All.Where(r => r.Kind == HwKind.Gpu && r.Hardware == gpuName).ToList();
            GpuTemp = Named(g.Where(r => r.Type == "Temperature"), "GPU Core")?.Value ?? Max(g.Where(r => r.Type == "Temperature"));
            GpuHotspot = Named(g.Where(r => r.Type == "Temperature"), "GPU Hot Spot", "GPU Hotspot")?.Value;
            GpuPower = Named(g.Where(r => r.Type == "Power"), "GPU Package", "GPU Power", "GPU Board Power", "GPU Core")?.Value ?? Max(g.Where(r => r.Type == "Power"));
            GpuLoad = Named(g.Where(r => r.Type == "Load"), "GPU Core", "D3D 3D")?.Value;
            GpuClock = Named(g.Where(r => r.Type == "Clock"), "GPU Core")?.Value;
            GpuVramUsed = Named(g.Where(r => r.Type == "SmallData"), "GPU Memory Used", "D3D Dedicated Memory Used")?.Value;
        }

        // ---- RAM ----
        RamLoad ??= Named(Of(HwKind.Memory, "Load"), "Memory")?.Value;
        RamUsedGb ??= Named(Of(HwKind.Memory, "Data"), "Memory Used")?.Value;
    }
}

public interface ISensorProvider : IDisposable
{
    string Name { get; }
    /// <summary>Hint for the user if sensors are limited (e.g. missing driver), else null.</summary>
    string? Hint { get; }
    SensorSnapshot Read();
}
