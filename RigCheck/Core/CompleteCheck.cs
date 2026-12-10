using RigCheck.Core.Hardware;
using RigCheck.Core.Tests;

namespace RigCheck.Core;

/// <summary>Configuration of one complete-check step (persisted in the settings).</summary>
public sealed class CheckStepConfig
{
    public string Key { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>Duration in minutes (ignored for self-ending steps).</summary>
    public int Minutes { get; set; }
}

public sealed record CheckStepInfo(string Key, string Name, string Description, bool Timed, int Quick, int Standard, int Thorough);

/// <summary>The "complete check": every common test once, one after the other, with one combined report.</summary>
public static class CompleteCheck
{
    /// <summary>Cinebench.exe chosen by the user (settings); otherwise it is searched automatically.</summary>
    public static string? CinebenchPath { get; set; }

    public static readonly CheckStepInfo[] Steps =
    {
        new("idle",     "Leerlauf-Messung",          "Temperaturen ohne Last (Ausgangswerte)",                         true,  1,  2,  3),
        new("cpubench", "CPU-Benchmark",             "Punktzahl Single-/Multi-Core (RigCheck-Punkte)",                 false, 0,  0,  0),
        new("cinebench","Cinebench",                 "Maxon Cinebench Multi-/Single-Core (nur wenn auf dem PC vorhanden)", false, 0, 0,  0),
        new("gpubench", "GPU-Benchmark",             "Rechenleistung der Grafikkarte",                                 false, 0,  0,  0),
        new("disk",     "Datenträger-Schnelltest",   "Lesen/Schreiben mit Datenprüfung, MB/s (2 GB)",                  false, 0,  0,  0),
        new("cpu",      "CPU – Volllast",            "Alle Kerne, AVX/FMA, maximale Hitze und Stromaufnahme",          true,  10, 30, 60),
        new("cores",    "CPU – Kern-Zyklus",         "Jeder Kern einzeln mit maximalem Boost-Takt",                    true,  5,  15, 30),
        new("ram",      "Arbeitsspeicher",           "Mustertest über ~80 % des freien RAMs",                          true,  10, 30, 60),
        new("cpuram",   "CPU + Arbeitsspeicher",     "Speichercontroller unter CPU-Last",                              true,  5,  20, 30),
        new("gpu",      "Grafikkarte – Rechenlast",  "GPU-Kern mit Fehlerprüfung",                                     true,  10, 30, 60),
        new("gpu3d",    "Grafikkarte – 3D-Last",     "Spielähnliche 3D-Last mit Bildfehler-Prüfung",                   true,  5,  15, 30),
        new("vram",     "Grafikkarte – VRAM",        "Grafikspeicher mit Mustertest",                                  true,  5,  10, 20),
        new("cpugpu",   "CPU + GPU (Netzteil)",      "Maximale Gesamtleistung: Netzteil, Kühlung, Gehäuse",            true,  10, 30, 60),
    };

    public enum Preset { Quick, Standard, Thorough }

    public static List<CheckStepConfig> DefaultConfig(Preset p = Preset.Standard) =>
        Steps.Select(s => new CheckStepConfig
        {
            Key = s.Key,
            Enabled = true,
            Minutes = p switch { Preset.Quick => s.Quick, Preset.Thorough => s.Thorough, _ => s.Standard },
        }).ToList();

    /// <summary>Makes sure the stored configuration contains every step exactly once (new versions may add steps).</summary>
    public static List<CheckStepConfig> Normalize(List<CheckStepConfig>? stored)
    {
        var def = DefaultConfig();
        if (stored == null) return def;
        return def.Select(d => stored.FirstOrDefault(s => s.Key == d.Key) is { } s
            ? new CheckStepConfig { Key = d.Key, Enabled = s.Enabled, Minutes = Math.Clamp(s.Minutes, 0, 24 * 60) }
            : d).ToList();
    }

    public static TimeSpan Estimate(CheckStepInfo info, CheckStepConfig cfg) => info.Key switch
    {
        "cpubench" => TimeSpan.FromSeconds(40),
        "cinebench" => TimeSpan.FromMinutes(6),
        "gpubench" => TimeSpan.FromSeconds(45),
        "disk" => TimeSpan.FromSeconds(60),
        _ => TimeSpan.FromMinutes(Math.Max(1, cfg.Minutes)),
    };

    /// <summary>Creates the run steps. <paramref name="gpu"/> = selected GPU (null = none), <paramref name="drive"/> = drive for the disk test.</summary>
    public static List<RunStep> Build(List<CheckStepConfig> config, GpuAdapterInfo? gpu, string drive)
    {
        var steps = new List<RunStep>();
        foreach (var cfg in config.Where(c => c.Enabled))
        {
            var info = Steps.FirstOrDefault(s => s.Key == cfg.Key);
            if (info == null) continue;
            TimeSpan? dur = info.Timed ? TimeSpan.FromMinutes(Math.Max(1, cfg.Minutes)) : null;

            GpuStressTest? Gpu(GpuTestMode mode, int stopAfter = 0) => gpu == null ? null
                : new GpuStressTest { AdapterIndex = gpu.Index, AdapterName = gpu.Name, Mode = mode, StopAfterSeconds = stopAfter };

            Func<StressTest[]?> factory = cfg.Key switch
            {
                "idle" => () => new StressTest[] { new IdleTest() },
                "cpubench" => () => new StressTest[] { new CpuBenchmark() },
                "gpubench" => () => Gpu(GpuTestMode.Compute, 30) is { } g ? new StressTest[] { g } : null,
                "disk" => () => new StressTest[] { new DiskStressTest { Drive = drive, SizeGb = 2, MaxPasses = 1 } },
                "cinebench" => () => Cinebench.Find(CinebenchPath) is { } cb ? new StressTest[] { new CinebenchTest { ExePath = cb } } : null,
                "cpu" => () => new StressTest[] { new CpuStressTest() },
                "cores" => () => new StressTest[]
                {
                    new CpuStressTest
                    {
                        Pattern = CpuLoadPattern.CoreCycling,
                        // one full round over all cores within the step time (at least 10 s per core)
                        SecondsPerCore = Math.Max(10, (int)(dur!.Value.TotalSeconds / Math.Max(1, Topology.PhysicalCount))),
                    },
                },
                "ram" => () => new StressTest[] { new RamStressTest() },
                "cpuram" => () => new StressTest[]
                {
                    new CpuStressTest { Dataset = CpuDataset.Large, Threads = Topology.LogicalCount },
                    new RamStressTest { PercentOfFree = 60, Threads = Math.Max(1, Topology.LogicalCount / 2) },
                },
                "gpu" => () => Gpu(GpuTestMode.Compute) is { } g ? new StressTest[] { g } : null,
                "gpu3d" => () => gpu == null ? null : new StressTest[] { new Gpu3dTest { AdapterIndex = gpu.Index, AdapterName = gpu.Name } },
                "vram" => () => Gpu(GpuTestMode.Vram) is { } g ? new StressTest[] { g } : null,
                "cpugpu" => () => Gpu(GpuTestMode.Compute) is { } g ? new StressTest[] { new CpuStressTest(), g } : null,
                _ => () => null,
            };
            steps.Add(new RunStep { Name = info.Name, Description = info.Description, Factory = factory, Duration = dur, Estimate = Estimate(info, cfg) });
        }
        return steps;
    }
}
