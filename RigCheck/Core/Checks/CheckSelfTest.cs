using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck.Core.Checks;

/// <summary>
/// Regression tests of the automatic assessment (RigCheck --selftest --checktests), with cases from real test runs.
/// </summary>
public static class CheckSelfTest
{
    private static int _fail;

    private static void Expect(bool ok, string what)
    {
        Console.WriteLine($"  {(ok ? "OK  " : "FAIL")}  {what}");
        if (!ok) _fail++;
    }

    private static void Print(List<Finding> f)
    {
        foreach (var x in f) Console.WriteLine($"        [{x.Severity,-8}] {x.Category}: {x.Title}{(x.Detail != null ? " – " + x.Detail : "")}");
    }

    /// <summary>v4 report: Ryzen 7 9850X3D (iGPU without AMD driver, Code 10), RTX 5080 with NVIDIA driver,
    /// Samsung 970 EVO / 970 EVO Plus at 37–42 °C with WCTEMP 85 / 82 °C.</summary>
    public static SystemCheckResult ReportedPc()
    {
        const string igpuId = @"PCI\VEN_1002&DEV_13C0&SUBSYS_00000000&REV_C9\4&1A2B3C4D&0&0041";
        var r = new SystemCheckResult
        {
            CpuName = "AMD Ryzen 7 9850X3D 8-Core Processor",
            Ram =
            {
                new RamModule("DIMM_A2", "BANK 1", 16, "G.Skill", "F5-6000J3038F16G", 6000, 4800, 6000, 5),
                new RamModule("DIMM_B2", "BANK 3", 16, "G.Skill", "F5-6000J3038F16G", 6000, 4800, 6000, 5),
            },
            RamSlots = 4,
            Pcie = { new PcieInfo { Name = "NVIDIA GeForce RTX 5080", Kind = "GPU", InstanceId = "t", CurGen = 5, CurWidth = 16, MaxGen = 5, MaxWidth = 16, MeasuredUnderLoad = true } },
            BiosVersion = "1.20", BiosDate = DateTime.Now.AddMonths(-3),
            GpuDrivers =
            {
                new GpuAdapter("NVIDIA GeForce RTX 5080", "32.0.15.9159", DateTime.Now.AddMonths(-1), @"PCI\VEN_10DE&DEV_2C02&SUBSYS_00000000", 0),
                new GpuAdapter("Microsoft Basic Display Adapter", "10.0.26100.1", new DateTime(2006, 6, 21), igpuId, 10),
            },
            MissingDrivers = { new DeviceProblem("Microsoft Basic Display Adapter", 10, "Display", igpuId) },
            WindowsActivated = true, SecureBoot = true, Tpm = "2.0", SystemDriveFreePercent = 60,
        };
        var evo = new DriveHealthInfo { Model = "Samsung SSD 970 EVO 500GB", Bus = "NVMe", Media = "SSD", SizeBytes = 500_107_862_016, LifeLeft = 96, AvailableSpare = 100, PowerOnHours = 8100, Temperature = 37, TemperatureLimit = 85, WindowsHealth = 0 };
        var plus = new DriveHealthInfo { Model = "Samsung SSD 970 EVO Plus 1TB", Bus = "NVMe", Media = "SSD", SizeBytes = 1_000_204_886_016, LifeLeft = 98, AvailableSpare = 100, PowerOnHours = 5300, Temperature = 40, TemperatureLimit = 82, WindowsHealth = 0 };
        evo.Evaluate(); plus.Evaluate();
        r.Drives.Add(evo); r.Drives.Add(plus);
        return r;
    }

    /// <summary>Sensor history of the test: drive temperatures 37–42 °C, plus the threshold "sensors" that must be ignored.</summary>
    private static List<SensorSnapshot> DriveHistory()
    {
        var list = new List<SensorSnapshot>();
        for (int i = 0; i < 60; i++)
        {
            var s = new SensorSnapshot { Time = DateTime.Now.AddSeconds(i - 60) };
            s.All.Add(new SensorReading(HwKind.Storage, "Samsung SSD 970 EVO 500GB", "Temperature", "Composite Temperature", 37 + i % 5, "°C"));
            s.All.Add(new SensorReading(HwKind.Storage, "Samsung SSD 970 EVO 500GB", "Temperature", "Warning Composite Temperature Threshold", 85, "°C"));
            s.All.Add(new SensorReading(HwKind.Storage, "Samsung SSD 970 EVO 500GB", "Temperature", "Critical Composite Temperature Threshold", 85, "°C"));
            s.All.Add(new SensorReading(HwKind.Storage, "Samsung SSD 970 EVO Plus 1TB", "Temperature", "Composite Temperature", 38 + i % 5, "°C"));
            s.All.Add(new SensorReading(HwKind.Storage, "Samsung SSD 970 EVO Plus 1TB", "Temperature", "Warning Composite Temperature Threshold", 82, "°C"));
            list.Add(s);
        }
        return list;
    }

    public static int Run()
    {
        _fail = 0;

        Console.WriteLine("\n[1] Gemeldeter PC: Ryzen 7 9850X3D + RTX 5080, Samsung 970 EVO / EVO Plus");
        var pc = ReportedPc();
        DriveHealth.ApplyHistory(pc.Drives, DriveHistory());
        var f = pc.Findings();
        Print(f);
        Expect(!f.Any(x => x.Severity >= Severity.Warning), "keine Warnung und nichts Kritisches");
        Expect(!f.Any(x => x.Title.Contains("Hohe Temperatur") || x.Title.Contains("Herstellergrenze")), "kein Temperatur-Fehlalarm bei den SSDs");
        Expect(pc.Drives[0].TemperatureMeasuredMax == 41 && pc.Drives[1].TemperatureMeasuredMax == 42, "gemessenes Maximum aus dem Testverlauf (41 / 42 °C), Grenzwerte ignoriert");
        Expect(pc.Drives[0].TemperatureLimit == 85 && pc.Drives[1].TemperatureLimit == 82, "Herstellergrenze bleibt Grenzwert (85 / 82 °C)");
        Expect(f.Any(x => x.Detail?.Contains("gemessen max. 41 °C · Herstellergrenze 85 °C") == true), "Bericht: „gemessen max. 41 °C · Herstellergrenze 85 °C“");
        Expect(!f.Any(x => x.Title == "Kein Grafiktreiber installiert"), "kein „Kein Grafiktreiber installiert“");
        Expect(f.Any(x => x.Severity == Severity.Info && x.Title.StartsWith("Integrierte Grafik ohne Treiber") && x.Detail!.Contains("integrierte Grafik AMD") && x.Detail.Contains("Code 10")),
            "Hinweis „Integrierte Grafik ohne Treiber“ mit Gerät und Typ");
        Expect(f.Any(x => x.Severity == Severity.Ok && x.Title.StartsWith("Grafiktreiber 32.0.15.9159")), "NVIDIA-Treiber als in Ordnung erkannt");
        Expect(!f.Any(x => x.Title.Contains("ohne funktionierenden Treiber")), "iGPU nicht zusätzlich als „Gerät ohne Treiber“ gewarnt");

        Console.WriteLine("\n[2] Nur Windows-Standardtreiber (kein Herstellertreiber)");
        var noDrv = new SystemCheckResult
        {
            CpuName = "AMD Ryzen 7 9850X3D",
            GpuDrivers = { new GpuAdapter("Microsoft Basic Display Adapter", "10.0", new DateTime(2006, 6, 21), @"PCI\VEN_10DE&DEV_2C02", 0) },
        };
        f = noDrv.Findings(); Print(f.Where(x => x.Category == "Grafikkarte").ToList());
        Expect(f.Any(x => x.Severity == Severity.Warning && x.Title == "Kein Grafiktreiber installiert"), "Warnung „Kein Grafiktreiber installiert“");

        Console.WriteLine("\n[3] Dedizierte GPU mit Fehler (Code 43), iGPU läuft");
        var dgpuBroken = new SystemCheckResult
        {
            CpuName = "Intel Core i7-14700K",
            GpuDrivers =
            {
                new GpuAdapter("NVIDIA GeForce RTX 4070", "32.0.15.6614", DateTime.Now.AddMonths(-2), @"PCI\VEN_10DE&DEV_2786", 43),
                new GpuAdapter("Intel(R) UHD Graphics 770", "31.0.101.5186", DateTime.Now.AddMonths(-2), @"PCI\VEN_8086&DEV_A780", 0),
            },
        };
        f = dgpuBroken.Findings(); Print(f.Where(x => x.Category == "Grafikkarte").ToList());
        Expect(f.Any(x => x.Severity == Severity.Warning && x.Title.Contains("NVIDIA GeForce RTX 4070") && x.Detail!.Contains("Code 43")), "Warnung für die defekte RTX 4070 (Code 43)");

        Console.WriteLine("\n[4] Anderes Gerät ohne Treiber");
        var net = new SystemCheckResult { MissingDrivers = { new DeviceProblem("Realtek Gaming 2.5GbE Family Controller", 28, "Net", @"PCI\VEN_10EC&DEV_8125") } };
        f = net.Findings();
        var w = f.FirstOrDefault(x => x.Title.Contains("ohne funktionierenden Treiber"));
        Console.WriteLine($"        {w?.Title} – {w?.Detail}");
        Expect(w?.Severity == Severity.Warning && w.Detail == "Realtek Gaming 2.5GbE Family Controller (Netzwerk, Code 28: kein Treiber installiert)", "Gerätename und Typ werden genannt");

        Console.WriteLine("\n[5] SSD-Temperaturen gegen Herstellergrenze");
        DriveHealthInfo Ssd(double t, double? lim) { var d = new DriveHealthInfo { Model = "SSD", Bus = "NVMe", Media = "SSD", Temperature = t, TemperatureLimit = lim, WindowsHealth = 0 }; d.Evaluate(); return d; }
        var a = Ssd(42, 85); Expect(a.Severity == Severity.Ok, $"42 °C / Grenze 85 °C → in Ordnung ({a.State})");
        var b = Ssd(76, 85); Expect(b.Severity == Severity.Warning && b.Notes.Any(n => n.Contains("nahe der Herstellergrenze")), $"76 °C / Grenze 85 °C → Warnung „nahe“ ({string.Join("; ", b.Notes)})");
        var c = Ssd(86, 85); Expect(c.Severity == Severity.Warning && c.Notes.Any(n => n.Contains("über der Herstellergrenze")), $"86 °C / Grenze 85 °C → Warnung „über“ ({string.Join("; ", c.Notes)})");
        var d0 = Ssd(45, null); Expect(d0.Severity == Severity.Ok, "45 °C ohne Herstellergrenze → in Ordnung");

        Console.WriteLine("\n[6] Kompletter Testlauf mit dem gemeldeten PC → Ergebnis");
        var demo = new DemoSensorProvider { Loaded = () => false };
        using (var hub = new SensorHub(demo))
        {
            var run = new TestRun("Komplettcheck", true, new[] { new RunStep { Name = "Leerlauf-Messung", Factory = () => new StressTest[] { new IdleTest() }, Duration = TimeSpan.FromSeconds(4) } })
            {
                SystemCheckSource = _ => ReportedPc(),
            };
            run.RunAsync(hub).Wait();
            foreach (var l in run.DrainLog()) Console.WriteLine("        " + l);
            Console.WriteLine($"        => {run.VerdictText}");
            Expect(run.Verdict == Verdict.Green && run.VerdictText.Contains("stabil"), "Ergebnis grün/„stabil“ ohne die beiden Fehlalarme");
            Expect(!run.Findings.Any(x => x.Title.Contains("Grafiktreiber installiert") || x.Title.Contains("Hohe Temperatur")), "keine der beiden Fehlmeldungen im Ergebnis");
        }

        Console.WriteLine("\n[7] v5: GPU-Auslastung, Thermal Throttling, Engpass");
        {
            var snap = new SensorSnapshot();
            snap.All.Add(new SensorReading(HwKind.Gpu, "NVIDIA GeForce RTX 5080", "Temperature", "GPU Core", 64, "°C"));
            snap.All.Add(new SensorReading(HwKind.Gpu, "NVIDIA GeForce RTX 5080", "Load", "GPU Core", 0, "%"));
            snap.All.Add(new SensorReading(HwKind.Gpu, "NVIDIA GeForce RTX 5080", "Load", "D3D 3D", 97, "%"));
            snap.All.Add(new SensorReading(HwKind.Gpu, "NVIDIA GeForce RTX 5080", "Load", "D3D Copy", 100, "%"));
            snap.FillHeadlines();
            Expect(snap.GpuLoad == 97, $"„GPU Core“ 0 %, „D3D 3D“ 97 % → GPU-Last {snap.GpuLoad} % (vorher immer 0 %)");

            var intel = new SensorSnapshot();
            intel.All.Add(new SensorReading(HwKind.Cpu, "Intel Core i9-13900K", "Temperature", "CPU Package", 99, "°C"));
            intel.All.Add(new SensorReading(HwKind.Cpu, "Intel Core i9-13900K", "Temperature", "Core #1 Distance to TjMax", 1, "°C"));
            intel.All.Add(new SensorReading(HwKind.Cpu, "Intel Core i9-13900K", "Load", "CPU Total", 100, "%"));
            intel.FillHeadlines();
            Expect(intel.CpuTemp == 99 && intel.CpuTempHeadroom == 1, $"Intel: Package {intel.CpuTemp} °C, Abstand zu TjMax {intel.CpuTempHeadroom} °C erkannt");
            Expect(Performance.CpuThrottling(intel, 100), "Intel 1 °C unter TjMax unter Last → Thermal Throttling");

            Expect(Performance.CpuThrottleTemp("AMD Ryzen 7 7800X3D 8-Core Processor") == 89, "Ryzen 7 7800X3D → Grenze 89 °C");
            Expect(Performance.CpuThrottleTemp("AMD Ryzen 7 9850X3D 8-Core Processor") == 95, "Ryzen 7 9850X3D → Grenze 95 °C");
            Expect(Performance.CpuThrottleTemp("AMD Ryzen 9 5900X 12-Core Processor") == 90, "Ryzen 9 5900X → Grenze 90 °C");

            SensorSnapshot S(int i, double cpuT, double cpuLoad, double core, double? gpuLoad, double gpuT = 60, bool? nvThermal = null) => new()
            {
                Time = DateTime.Today.AddSeconds(i), CpuTemp = cpuT, CpuLoad = cpuLoad, CpuCoreLoadMax = core, CpuClock = cpuT >= 94 ? 4800 : 5200,
                GpuLoad = gpuLoad, GpuTemp = gpuLoad == null ? null : gpuT, GpuThrottleThermal = nvThermal,
            };
            const string zen5 = "AMD Ryzen 9 9950X 16-Core Processor";
            var hot = Enumerable.Range(0, 120).Select(i => S(i, i < 40 ? 85 : 95, 100, 100, 2)).ToList();
            var ph = Performance.Summarize(hot, zen5);
            Console.WriteLine($"        CPU: {ph.CpuText}");
            Expect(ph.CpuThrottleShare is > 0.6 and < 0.7 && ph.CpuClockDrop is > 0.07 and < 0.08, "Ryzen 9950X 80 von 120 s bei 95 °C → 67 % gedrosselt, Takt −8 %");
            var hf = Performance.Findings(ph, zen5).First();
            Expect(hf.Severity == Severity.Info && hf.Title.Contains("Thermal Throttling"), $"bei Ryzen 9000 als Hinweis (vorgesehen): {hf.Title}");
            var ff = Performance.Findings(Performance.Summarize(hot, "Intel Core i7-12700K"), "Intel Core i7-12700K").ToList();
            Expect(!ff.Any(x => x.Severity == Severity.Warning && x.Title.StartsWith("CPU")), "Intel bei 95 °C (Grenze 100 °C) → keine Drosselung");
            var cool = Performance.Summarize(Enumerable.Range(0, 120).Select(i => S(i, 72, 100, 100, null)).ToList(), zen5);
            Expect(Performance.Findings(cool, zen5).Single().Severity == Severity.Ok, $"72 °C unter Last → {cool.CpuText}");

            var gpuHot = Performance.Summarize(Enumerable.Range(0, 120).Select(i => S(i, 60, 20, 40, 99, 84, nvThermal: i >= 60)).ToList(), zen5);
            Expect(gpuHot.GpuThermalShare is > 0.45 and < 0.55 && gpuHot.GpuDriverFlags, $"NVIDIA meldet Thermal Slowdown → {gpuHot.GpuText}");
            Expect(Performance.Findings(gpuHot, zen5).Any(x => x.Severity == Severity.Warning && x.Title.StartsWith("Grafikkarte")), "→ Hinweis „Grafikkarte drosselt wegen Temperatur“");

            Expect(Performance.Classify(Enumerable.Range(0, 10).Select(i => S(i, 60, 30, 50, 98)).ToList()).kind == Bottleneck.Gpu, "GPU 98 % → GPU-Limit");
            Expect(Performance.Classify(Enumerable.Range(0, 10).Select(i => S(i, 60, 35, 99, 62)).ToList()).kind == Bottleneck.Cpu, "GPU 62 %, ein CPU-Kern 99 % → CPU-Limit");
            Expect(Performance.Classify(Enumerable.Range(0, 10).Select(i => S(i, 60, 25, 45, 55)).ToList()).kind == Bottleneck.Unclear, "GPU 55 %, CPU 25 % → kein klarer Engpass (FPS-Limit)");
            Expect(Performance.Classify(Enumerable.Range(0, 10).Select(i => S(i, 60, 5, 10, 2)).ToList()).kind == Bottleneck.None, "keine GPU-Last → kein Engpass messbar");
            var live = Performance.Live(Enumerable.Range(0, 10).Select(i => S(i, 60, 35, 99, 62)).ToList(), zen5);
            Console.WriteLine($"        Live: {live.BottleneckText}");

            Expect(NvidiaThrottle.Parse("Not Active, Active, Not Active, Not Active") == (true, false), "nvidia-smi: Thermal Slowdown erkannt");
            Expect(NvidiaThrottle.Parse("Not Active, Not Active, Active, Not Active") == (false, true), "nvidia-smi: Power-Limit erkannt");
            Expect(NvidiaThrottle.Parse("[N/A], [N/A], [N/A], [N/A]") == null, "nvidia-smi: unbekannte Werte ignoriert");
            Expect(GpuNames.IsIntegrated("AMD Radeon(TM) Graphics") && !GpuNames.IsIntegrated("AMD Radeon RX 7900 XTX"), "AMD-iGPU wird nicht als Haupt-Grafikkarte genommen");
        }

        Console.WriteLine("\n[8] v5: Bericht ohne Fehlerliste / Protokoll");
        {
            var demo2 = new DemoSensorProvider { Loaded = () => false };
            using var hub2 = new SensorHub(demo2);
            var run2 = new TestRun("Komplettcheck", true, new[] { new RunStep { Name = "Leerlauf-Messung", Factory = () => new StressTest[] { new IdleTest() }, Duration = TimeSpan.FromSeconds(3) } })
            {
                SystemCheckSource = _ => ReportedPc(),
            };
            run2.RunAsync(hub2).Wait();
            var full = Report.Build(run2, hub2, "", "", "");
            var part = Report.Build(run2, hub2, "", "", "", new HashSet<string> { "log", "sensors", "system" });
            Expect(full.Contains(">Protokoll</h2>") && full.Contains(">System</h2>"), "voller Bericht enthält System und Protokoll");
            Expect(!part.Contains(">Protokoll</h2>") && !part.Contains(">System</h2>") && !part.Contains("Sensorwerte während"), "abgewählte Abschnitte fehlen");
            Expect(part.Contains("Testübersicht") && part.Contains("Bewertung"), "übrige Abschnitte bleiben");
        }

        Console.WriteLine(_fail == 0 ? "\nAlle Prüfungen bestanden." : $"\n{_fail} Prüfung(en) fehlgeschlagen.");
        return _fail;
    }
}
