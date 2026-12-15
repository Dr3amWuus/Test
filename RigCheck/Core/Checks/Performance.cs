using System.Text.RegularExpressions;
using RigCheck.Core.Sensors;

namespace RigCheck.Core.Checks;

public enum Bottleneck { None, Gpu, Cpu, Unclear }

/// <summary>Live state for the "Drosselung & Engpass" card.</summary>
public sealed record PerfState(bool? CpuThrottle, string CpuText, bool? GpuThrottle, string GpuText, Bottleneck Bottleneck, string BottleneckText);

/// <summary>Throttling and bottleneck over a time range (a test or a whole run).</summary>
public sealed class PerfSummary
{
    public double CpuLoadedSeconds, CpuThrottleSeconds, CpuLimit;
    public double? CpuMaxTemp, CpuClockDrop;
    public double GpuLoadedSeconds, GpuThermalSeconds, GpuPowerSeconds;
    public double? GpuMaxTemp, GpuMaxHotspot;
    public bool GpuDriverFlags;
    public Dictionary<Bottleneck, double> BottleneckSeconds { get; } = new();

    public double CpuThrottleShare => CpuLoadedSeconds > 0 ? CpuThrottleSeconds / CpuLoadedSeconds : 0;
    public double GpuThermalShare => GpuLoadedSeconds > 0 ? GpuThermalSeconds / GpuLoadedSeconds : 0;
    public double GpuPowerShare => GpuLoadedSeconds > 0 ? GpuPowerSeconds / GpuLoadedSeconds : 0;

    /// <summary>The bottleneck that applied most of the time while the GPU had load, or null (no GPU load).</summary>
    public Bottleneck? MainBottleneck
    {
        get
        {
            var gpuTime = BottleneckSeconds.Where(k => k.Key != Bottleneck.None).ToList();
            if (gpuTime.Sum(k => k.Value) < 20) return null;
            return gpuTime.OrderByDescending(k => k.Value).First().Key;
        }
    }

    public string CpuText =>
        CpuLoadedSeconds < 20 ? "– (keine CPU-Volllast)"
        : CpuThrottleSeconds < 3 ? $"Nein (max. {CpuMaxTemp:0} °C, Grenze {CpuLimit:0} °C)"
        : $"JA – {Performance.Share(CpuThrottleShare)} der Lastzeit an der Temperaturgrenze {CpuLimit:0} °C" +
          (CpuClockDrop is double d && d >= 0.03 ? $", Takt −{d * 100:0} %" : "");

    public string GpuText
    {
        get
        {
            if (GpuLoadedSeconds < 20) return "– (keine GPU-Volllast)";
            var parts = new List<string>();
            if (GpuThermalSeconds >= 3) parts.Add($"JA – {Performance.Share(GpuThermalShare)} der Lastzeit wegen Temperatur");
            else parts.Add($"Nein (max. {GpuMaxTemp:0} °C{(GpuMaxHotspot is double h ? $", Hotspot {h:0} °C" : "")})");
            if (GpuPowerSeconds >= 3) parts.Add($"Power-Limit in {Performance.Share(GpuPowerShare)} der Lastzeit (normal unter Volllast)");
            return string.Join(" · ", parts);
        }
    }

    public string BottleneckText
    {
        get
        {
            var main = MainBottleneck;
            if (main == null) return "– (keine GPU-Last)";
            double total = BottleneckSeconds.Where(k => k.Key != Bottleneck.None).Sum(k => k.Value);
            string share = Performance.Share(BottleneckSeconds[main.Value] / total);
            return main switch
            {
                Bottleneck.Gpu => $"GPU-Limit ({share}) – Grafikkarte voll ausgelastet",
                Bottleneck.Cpu => $"CPU-Limit ({share}) – die CPU bremst die Grafikkarte aus",
                _ => $"Kein klarer Engpass ({share}) – GPU nicht voll ausgelastet, CPU auch nicht",
            };
        }
    }
}

/// <summary>
/// Detects thermal throttling (CPU / GPU) and whether the CPU or the graphics card limits the performance.
/// CPU: temperature at the throttle limit (Intel: "distance to TjMax", AMD: known limit of the model).
/// GPU: NVIDIA driver flags (nvidia-smi), otherwise hotspot / core temperature at the usual limit.
/// Bottleneck: GPU busy ≥ 90 % = GPU limit; GPU clearly below that while a CPU core is at its limit = CPU limit.
/// </summary>
public static class Performance
{
    public static string Share(double s) => s >= 0.995 ? "100 %" : $"{Math.Max(1, s * 100):0} %";

    /// <summary>Temperature at which the CPU lowers its clock (°C).</summary>
    public static double CpuThrottleTemp(string cpuName)
    {
        if (cpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return 100;
        var m = Regex.Match(cpuName, @"(?i)Ryzen\s*(?:\d|Threadripper)?\s*(?:PRO\s*)?(\d)(\d{3})(X3D|[A-Z]*)");
        if (!m.Success) return 95;
        int gen = m.Groups[1].Value[0] - '0';
        string suffix = m.Groups[3].Value.ToUpperInvariant();
        if (gen == 7 && suffix == "X3D") return 89;   // Ryzen 7000X3D
        if (gen == 5 && !suffix.StartsWith('H') && !suffix.StartsWith('U')) return 90; // Ryzen 5000 desktop
        return 95;
    }

    /// <summary>Ryzen 7000/9000 (not X3D 7000) boost until they reach 95 °C – that is by design.</summary>
    public static bool BoostsToLimit(string cpuName) =>
        Regex.IsMatch(cpuName, @"(?i)Ryzen\s*\d\s*(PRO\s*)?[79]\d{3}") && !Regex.IsMatch(cpuName, @"(?i)7\d{3}X3D");

    public static bool CpuLoaded(SensorSnapshot s) => s.CpuLoad >= 50 || s.CpuCoreLoadMax >= 90;

    public static bool CpuThrottling(SensorSnapshot s, double limit) =>
        CpuLoaded(s) && (s.CpuTempHeadroom is double h ? h <= 2 : s.CpuTemp >= limit - 1.5);

    public static bool GpuLoaded(SensorSnapshot s) => s.GpuLoad >= 50;

    public static bool GpuThermal(SensorSnapshot s) =>
        GpuLoaded(s) && (s.GpuThrottleThermal ?? (s.GpuHotspot >= 105 || (s.GpuHotspot == null && s.GpuTemp >= 90)));

    public static bool GpuPower(SensorSnapshot s) => GpuLoaded(s) && s.GpuThrottlePower == true;

    /// <summary>Bottleneck from the averages of a few seconds.</summary>
    public static (Bottleneck kind, double gpu, double cpu, double core) Classify(IReadOnlyCollection<SensorSnapshot> window)
    {
        var w = window.Where(s => s.GpuLoad != null).ToList();
        if (w.Count == 0) return (Bottleneck.None, 0, 0, 0);
        double gpu = w.Average(s => s.GpuLoad!.Value);
        double cpu = w.Average(s => s.CpuLoad ?? 0);
        double core = w.Average(s => s.CpuCoreLoadMax ?? s.CpuLoad ?? 0);
        var kind = gpu < 20 ? Bottleneck.None
            : gpu >= 90 ? Bottleneck.Gpu
            : gpu < 85 && (core >= 85 || cpu >= 90) ? Bottleneck.Cpu
            : Bottleneck.Unclear;
        return (kind, gpu, cpu, core);
    }

    /// <summary>Live state from the last ~10 s of samples.</summary>
    public static PerfState Live(IReadOnlyList<SensorSnapshot> recent, string cpuName)
    {
        if (recent.Count == 0) return new PerfState(null, "–", null, "–", Bottleneck.None, "–");
        var last5 = recent.Skip(Math.Max(0, recent.Count - 5)).ToList();
        var s = recent[^1];
        double limit = CpuThrottleTemp(cpuName);

        bool? cpuT = null; string cpuText = "–";
        if (s.CpuTemp is double ct)
        {
            if (!last5.Any(CpuLoaded)) cpuText = $"Nein – keine Volllast ({ct:0} °C)";
            else
            {
                cpuT = last5.Count(x => CpuThrottling(x, limit)) >= 2;
                cpuText = cpuT == true
                    ? $"JA – Temperaturgrenze erreicht ({ct:0} °C){(BoostsToLimit(cpuName) ? " · bei Ryzen 7000/9000 vorgesehen" : "")}"
                    : s.CpuTempHeadroom is double h ? $"Nein ({ct:0} °C, noch {h:0} °C Reserve)" : $"Nein ({ct:0} °C, Grenze {limit:0} °C)";
            }
        }

        bool? gpuT = null; string gpuText = "–";
        if (s.GpuTemp is double gt)
        {
            if (!last5.Any(GpuLoaded)) gpuText = $"Nein – keine Volllast ({gt:0} °C)";
            else
            {
                gpuT = last5.Count(GpuThermal) >= 2;
                bool power = last5.Count(GpuPower) >= 2;
                gpuText = gpuT == true ? $"JA – wegen Temperatur ({gt:0} °C{(s.GpuHotspot is double hs ? $", Hotspot {hs:0} °C" : "")})"
                    : power ? $"Power-Limit erreicht (normal unter Volllast) · {gt:0} °C"
                    : $"Nein ({gt:0} °C{(s.GpuHotspot is double hs2 ? $", Hotspot {hs2:0} °C" : "")})";
            }
        }

        var (kind, gpu, cpu, core) = Classify(recent);
        string bText = recent.All(x => x.GpuLoad == null) ? "– (GPU-Auslastung nicht lesbar)" : kind switch
        {
            Bottleneck.None => "– (keine GPU-Last – z. B. beim Spielen prüfen)",
            Bottleneck.Gpu => $"GPU-Limit – Grafikkarte voll ausgelastet ({gpu:0} %)",
            Bottleneck.Cpu => $"CPU-Limit – CPU bremst die GPU (GPU {gpu:0} %, CPU-Kern {core:0} %)",
            _ => $"Kein Engpass erkennbar (GPU {gpu:0} %, CPU {cpu:0} %) – evtl. FPS-Limit / V-Sync",
        };
        return new PerfState(cpuT, cpuText, gpuT, gpuText, kind, bText);
    }

    /// <summary>Summary over all samples of a range (1 sample ≈ 1 s).</summary>
    public static PerfSummary Summarize(IReadOnlyList<SensorSnapshot> h, string cpuName)
    {
        var r = new PerfSummary { CpuLimit = CpuThrottleTemp(cpuName) };
        if (h.Count == 0) return r;
        for (int i = 0; i < h.Count; i++)
        {
            var s = h[i];
            double dt = i + 1 < h.Count ? Math.Clamp((h[i + 1].Time - s.Time).TotalSeconds, 0, 3) : 1;
            if (CpuLoaded(s) && s.CpuTemp != null)
            {
                r.CpuLoadedSeconds += dt;
                if (CpuThrottling(s, r.CpuLimit)) r.CpuThrottleSeconds += dt;
            }
            if (GpuLoaded(s) && s.GpuTemp != null)
            {
                r.GpuLoadedSeconds += dt;
                if (GpuThermal(s)) r.GpuThermalSeconds += dt;
                if (GpuPower(s)) r.GpuPowerSeconds += dt;
            }
            if (s.GpuThrottleThermal != null) r.GpuDriverFlags = true;
        }
        r.CpuMaxTemp = h.Where(x => CpuLoaded(x)).Max(x => x.CpuTemp) ?? h.Max(x => x.CpuTemp);
        r.GpuMaxTemp = h.Max(x => x.GpuTemp);
        r.GpuMaxHotspot = h.Max(x => x.GpuHotspot);

        // clock while throttling compared with the clock under load before (CPU)
        var cool = h.Where(x => CpuLoaded(x) && !CpuThrottling(x, r.CpuLimit) && x.CpuClock != null).Select(x => x.CpuClock!.Value).ToList();
        var hot = h.Where(x => CpuThrottling(x, r.CpuLimit) && x.CpuClock != null).Select(x => x.CpuClock!.Value).ToList();
        if (cool.Count >= 5 && hot.Count >= 5) r.CpuClockDrop = Math.Max(0, 1 - hot.Average() / cool.Average());

        // bottleneck in blocks of 5 s
        for (int i = 0; i + 5 <= h.Count; i += 5)
        {
            var block = h.Skip(i).Take(5).ToList();
            var (kind, _, _, _) = Classify(block);
            double secs = Math.Clamp((block[^1].Time - block[0].Time).TotalSeconds + 1, 0, 15);
            r.BottleneckSeconds[kind] = r.BottleneckSeconds.GetValueOrDefault(kind) + secs;
        }
        return r;
    }

    /// <summary>Findings for the assessment (Ampel).</summary>
    public static IEnumerable<Finding> Findings(PerfSummary p, string cpuName)
    {
        if (p.CpuLoadedSeconds >= 60)
        {
            if (p.CpuThrottleSeconds >= 10 && p.CpuThrottleShare >= 0.05)
            {
                bool byDesign = BoostsToLimit(cpuName);
                yield return new Finding(byDesign ? Severity.Info : Severity.Warning, "Drosselung",
                    $"CPU drosselt wegen Temperatur (Thermal Throttling, {Share(p.CpuThrottleShare)} der Lastzeit)",
                    $"Temperaturgrenze {p.CpuLimit:0} °C erreicht (max. {p.CpuMaxTemp:0} °C)" +
                    (p.CpuClockDrop is double d && d >= 0.03 ? $", der Takt sinkt dabei um {d * 100:0} %" : "") + ". " +
                    (byDesign ? "Ryzen 7000/9000 takten bis zur Temperaturgrenze hoch – das ist vorgesehen; eine stärkere Kühlung bringt aber mehr Leistung."
                              : "Kühler-Montage, Wärmeleitpaste, Lüfterkurve und Gehäusebelüftung prüfen."));
            }
            else yield return new Finding(Severity.Ok, "Drosselung", $"Kein Thermal Throttling der CPU (max. {p.CpuMaxTemp:0} °C, Grenze {p.CpuLimit:0} °C)");
        }
        if (p.GpuLoadedSeconds >= 60)
        {
            if (p.GpuThermalSeconds >= 10 && p.GpuThermalShare >= 0.05)
                yield return new Finding(Severity.Warning, "Drosselung",
                    $"Grafikkarte drosselt wegen Temperatur (Thermal Throttling, {Share(p.GpuThermalShare)} der Lastzeit)",
                    $"max. {p.GpuMaxTemp:0} °C{(p.GpuMaxHotspot is double h ? $", Hotspot {h:0} °C" : "")}" +
                    (p.GpuDriverFlags ? " – laut NVIDIA-Treiber" : "") + ". Lüfter, Staub, Wärmeleitpaste/-pads und Gehäusebelüftung prüfen.");
            else
                yield return new Finding(Severity.Ok, "Drosselung", $"Kein Thermal Throttling der Grafikkarte (max. {p.GpuMaxTemp:0} °C)" +
                    (p.GpuPowerSeconds >= 3 ? " · Power-Limit erreicht (normal unter Volllast)" : ""));
        }
    }
}
