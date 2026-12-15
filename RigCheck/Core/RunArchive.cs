using System.Text.Json;
using RigCheck.Core.Checks;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck.Core;

/// <summary>Key figures of a finished test run – stored so that a later run can be compared with it (before / after).</summary>
public sealed class RunSummary
{
    public string Id { get; set; } = "";
    public string PcId { get; set; } = "";
    public string PcName { get; set; } = "";
    public string Title { get; set; } = "";
    public bool CompleteCheck { get; set; }
    public string Customer { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public string Verdict { get; set; } = "";
    public string VerdictText { get; set; } = "";
    public Dictionary<string, double> Metrics { get; set; } = new();
    public List<StepSummary> Steps { get; set; } = new();

    public string Label => $"{Start:dd.MM.yyyy HH:mm} · {(CompleteCheck ? "Komplettcheck" : Title)}{(Customer.Length > 0 ? " · " + Customer : "")} · {VerdictShort}";
    public string VerdictShort => Verdict switch { "green" => "in Ordnung", "yellow" => "mit Hinweisen", "red" => "Fehler", _ => "abgebrochen" };

    /// <summary>Figures shown in the comparison: key, label, unit, format, true = higher is better, false = lower is better, null = neutral.</summary>
    public static readonly (string Key, string Label, string Unit, string Fmt, bool? HigherBetter)[] Definitions =
    {
        ("cpu.temp.max", "CPU-Temperatur max.", "°C", "0", false),
        ("cpu.temp.avg", "CPU-Temperatur Ø unter Last", "°C", "0", false),
        ("cpu.temp.idle", "CPU-Temperatur Leerlauf", "°C", "0", false),
        ("cpu.clock.avg", "CPU-Takt Ø unter Last", "MHz", "0", true),
        ("cpu.power.max", "CPU-Leistung max.", "W", "0", null),
        ("cpu.throttle", "CPU Thermal Throttling", "% der Lastzeit", "0", false),
        ("gpu.temp.max", "GPU-Temperatur max.", "°C", "0", false),
        ("gpu.temp.avg", "GPU-Temperatur Ø unter Last", "°C", "0", false),
        ("gpu.hotspot.max", "GPU-Hotspot max.", "°C", "0", false),
        ("gpu.clock.avg", "GPU-Takt Ø unter Last", "MHz", "0", true),
        ("gpu.power.max", "GPU-Leistung max.", "W", "0", null),
        ("gpu.throttle", "GPU Thermal Throttling", "% der Lastzeit", "0", false),
        ("bench.cpu", "CPU-Benchmark", "Punkte", "0", true),
        ("bench.cb.multi", "Cinebench Multi-Core", "Punkte", "0", true),
        ("bench.cb.single", "Cinebench Single-Core", "Punkte", "0", true),
        ("bench.gpu", "GPU-Rechenleistung", "GFLOPS", "0", true),
        ("bench.3d", "GPU 3D-Last", "FPS", "0", true),
        ("disk.read", "Datenträger Lesen", "MB/s", "0", true),
        ("disk.write", "Datenträger Schreiben", "MB/s", "0", true),
        ("errors", "Rechen-/Speicherfehler", "", "0", false),
        ("whea", "Hardwarefehler (WHEA)", "", "0", false),
    };

    public static RunSummary From(TestRun run, SensorHub? hub)
    {
        var r = new RunSummary
        {
            Id = run.Id, PcId = MachineId.Value, PcName = Environment.MachineName, Title = run.Title, CompleteCheck = run.IsCompleteCheck,
            Customer = run.Customer?.Trim() ?? "", Start = run.StartTime, End = run.EndTime ?? DateTime.Now,
            Verdict = Ampel.Key(run.Verdict), VerdictText = run.VerdictText.Length > 0 ? run.VerdictText : run.ResultText,
        };
        var m = r.Metrics;
        var h = hub?.HistorySince(run.StartTime).Where(x => x.Time <= r.End).ToArray() ?? Array.Empty<SensorSnapshot>();
        void Put(string key, double? v) { if (v is double d && !double.IsNaN(d)) m[key] = Math.Round(d, 1); }
        double? Avg(IEnumerable<double?> v) { var l = v.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Average(); }
        double? Max(IEnumerable<double?> v) { var l = v.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Max(); }

        var cpuLoad = h.Where(Performance.CpuLoaded).ToList();
        var gpuLoad = h.Where(Performance.GpuLoaded).ToList();
        Put("cpu.temp.max", Max(h.Select(x => x.CpuTemp)));
        Put("cpu.temp.avg", Avg(cpuLoad.Select(x => x.CpuTemp)));
        Put("cpu.clock.avg", Avg(cpuLoad.Select(x => x.CpuClock)));
        Put("cpu.power.max", Max(h.Select(x => x.CpuPower)));
        Put("gpu.temp.max", Max(h.Select(x => x.GpuTemp)));
        Put("gpu.temp.avg", Avg(gpuLoad.Select(x => x.GpuTemp)));
        Put("gpu.hotspot.max", Max(h.Select(x => x.GpuHotspot)));
        Put("gpu.clock.avg", Avg(gpuLoad.Select(x => x.GpuClock)));
        Put("gpu.power.max", Max(h.Select(x => x.GpuPower)));
        if (h.Length > 10)
        {
            var p = Performance.Summarize(h, Hardware.SystemInfo.CpuName);
            if (p.CpuLoadedSeconds >= 20) Put("cpu.throttle", p.CpuThrottleShare * 100);
            if (p.GpuLoadedSeconds >= 20) Put("gpu.throttle", p.GpuThermalShare * 100);
        }
        // idle temperature: second half of the idle measurement (temperatures have settled)
        if (run.Sessions.FirstOrDefault(s => s.Tests.Any(t => t is IdleTest)) is { } idle)
        {
            var ih = h.Where(x => x.Time >= idle.StartTime && x.Time <= (idle.EndTime ?? r.End)).ToArray();
            Put("cpu.temp.idle", Avg(ih.Skip(ih.Length / 2).Select(x => x.CpuTemp)));
        }

        var tests = run.AllTests.ToList();
        if (tests.OfType<CpuBenchmark>().FirstOrDefault(b => b.Results.Count > 0) is { } cb) Put("bench.cpu", cb.Score);
        if (tests.OfType<CinebenchTest>().FirstOrDefault(c => c.MultiScore > 0) is { } cin)
        {
            Put("bench.cb.multi", cin.MultiScore);
            if (cin.SingleScore > 0) Put("bench.cb.single", cin.SingleScore);
        }
        var gpuBench = tests.OfType<GpuStressTest>().FirstOrDefault(g => g.StopAfterSeconds > 0 && g.AverageGflops > 0) ?? tests.OfType<GpuStressTest>().FirstOrDefault(g => g.AverageGflops > 0);
        if (gpuBench != null) Put("bench.gpu", gpuBench.AverageGflops);
        if (tests.OfType<Gpu3dTest>().FirstOrDefault(g => g.AverageFps > 0) is { } g3) Put("bench.3d", g3.AverageFps);
        if (tests.OfType<DiskStressTest>().FirstOrDefault(d => d.BestRead > 0) is { } disk) { Put("disk.read", disk.BestRead); Put("disk.write", disk.BestWrite); }
        m["errors"] = run.ErrorCount;
        if (OperatingSystem.IsWindows()) m["whea"] = run.WheaDuringRun.Count(w => w.IsInstability);

        foreach (var step in run.Steps)
        {
            var s = step.Session;
            var st = new StepSummary { Name = step.Name, Result = step.ResultLabel, Seconds = s != null ? Math.Round(s.Elapsed.TotalSeconds) : 0, Errors = s?.ErrorCount ?? 0 };
            if (s != null)
            {
                var sh = h.Where(x => x.Time >= s.StartTime && x.Time <= (s.EndTime ?? r.End)).ToArray();
                st.CpuTempMax = Max(sh.Select(x => x.CpuTemp));
                st.GpuTempMax = Max(sh.Select(x => x.GpuTemp));
            }
            r.Steps.Add(st);
        }
        return r;
    }
}

public sealed class StepSummary
{
    public string Name { get; set; } = "";
    public string Result { get; set; } = "";
    public double Seconds { get; set; }
    public long Errors { get; set; }
    public double? CpuTempMax { get; set; }
    public double? GpuTempMax { get; set; }
}

/// <summary>Finished runs as small JSON files ("Verlauf" in the RigCheck data folder, travels with the USB stick).</summary>
public static class RunArchive
{
    public static string Folder => Path.Combine(AppSettings.Folder, "Verlauf");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static void Save(RunSummary s)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, $"{s.Start:yyyy-MM-dd_HH-mm-ss}_{s.Id}.json"), JsonSerializer.Serialize(s, Json));
        }
        catch { }
    }

    /// <summary>Earlier runs of this PC, newest first (runs that did not get far are skipped).</summary>
    public static List<RunSummary> ForThisPc(string? exceptId = null)
    {
        var list = new List<RunSummary>();
        try
        {
            if (!Directory.Exists(Folder)) return list;
            foreach (var f in Directory.EnumerateFiles(Folder, "*.json"))
            {
                try
                {
                    var s = JsonSerializer.Deserialize<RunSummary>(File.ReadAllText(f));
                    if (s != null && s.PcId == MachineId.Value && s.Id != exceptId && (s.End - s.Start).TotalSeconds >= 20) list.Add(s);
                }
                catch { }
            }
        }
        catch { }
        return list.OrderByDescending(s => s.Start).ToList();
    }
}
