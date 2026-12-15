using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;
using RigCheck.Remote;

namespace RigCheck.Core.Checks;

/// <summary>Turns a finished run into findings and a traffic light ("Ampel").</summary>
public static class Assessment
{
    public static List<Finding> Evaluate(TestRun run, SensorHub? hub)
    {
        var f = new List<Finding>();

        // ---- stability ----
        if (run.Result == RunResult.Failed)
            f.Add(new Finding(Severity.Critical, "Stabilität", run.ResultText,
                string.Join(" · ", run.Steps.Where(s => s.Session?.Result == SessionResult.Failed).Select(s => $"{s.Name}: {s.Session!.ErrorCount} Fehler"))));
        else if (run.Result == RunResult.Aborted)
            f.Add(new Finding(Severity.Info, "Stabilität", "Test vorzeitig abgebrochen", run.ResultText));
        else if (run.Sessions.Any())
            f.Add(new Finding(Severity.Ok, "Stabilität", "Alle Tests ohne Rechen- und Speicherfehler",
                string.Join(", ", run.Steps.Where(s => s.Session != null).Select(s => s.Name))));
        var skipped = run.Steps.Where(s => s.SkipReason != null && s.SkipReason != "Abgebrochen" && s.SkipReason != "Nach Fehler abgebrochen").ToList();
        if (skipped.Count > 0)
            f.Add(new Finding(Severity.Info, "Stabilität", $"{skipped.Count} Test(s) nicht möglich", string.Join(", ", skipped.Select(s => $"{s.Name} ({s.SkipReason})"))));

        // ---- WHEA during the run ----
        var whea = run.WheaDuringRun;
        var bad = whea.Where(w => w.IsInstability).ToList();
        var pcie = whea.Where(w => !w.IsInstability).ToList();
        if (bad.Count > 0)
            f.Add(new Finding(Severity.Critical, "Hardwarefehler (WHEA)", $"{bad.Count} Hardwarefehler während des Tests gemeldet",
                string.Join(", ", bad.GroupBy(w => w.KindText).Select(g => $"{g.Key}: {g.Count()}")) + " – typisch für zu wenig Spannung, zu hohen Takt/XMP oder defekte Hardware."));
        if (pcie.Count > 0)
            f.Add(new Finding(Severity.Warning, "Hardwarefehler (WHEA)", $"{pcie.Count} korrigierte PCIe-Fehler während des Tests",
                "Grafikkarte/SSD-Anbindung, Riser-Kabel oder Slot prüfen; ggf. PCIe-Generation im BIOS festlegen."));
        if (whea.Count == 0 && OperatingSystem.IsWindows() && run.Sessions.Any())
            f.Add(new Finding(Severity.Ok, "Hardwarefehler (WHEA)", "Keine Hardwarefehler während des Tests"));

        // ---- temperatures / throttling ----
        if (hub != null) Thermal(run, hub, f);

        // ---- benchmarks ----
        foreach (var (s, c) in run.Benchmarks)
        {
            bool cpuKind = s.Kind == "cpu" || s.Kind.StartsWith("cinebench");
            string what = s.Kind == "cpu" ? "CPU-Benchmark" : s.Kind.StartsWith("cinebench") ? $"Cinebench {Remote.BenchmarkMath.KindVersion(s.Kind)} Multi-Core".Replace("  ", " ") : "GPU-Benchmark";
            string unit = cpuKind ? "Punkte" : "GFLOPS";
            if (c == null || c.Count == 0)
                f.Add(new Finding(Severity.Ok, "Leistung", $"{what}: {s.Score:0} {unit}", "Erste Messung für dieses Modell – als Vergleichswert gespeichert."));
            else if (c.Ratio < 0.85)
                f.Add(new Finding(Severity.Warning, "Leistung", $"{what} {(1 - c.Ratio) * 100:0} % unter dem Durchschnitt",
                    $"{s.Score:0} {unit}, Ø von {c.Count} Messung(en) mit {BenchmarkMath.NormalizeModel(s.Model)}: {c.Median:0}. " +
                    (cpuKind ? "Power-Limits im BIOS, Kühlung, Energiesparplan und RAM-Konfiguration prüfen." : "Kühlung, Stromanschlüsse, PCIe-Anbindung und Treiber prüfen.")));
            else
                f.Add(new Finding(Severity.Ok, "Leistung", $"{what}: {s.Score:0} {unit} ({c.Ratio * 100:0} % vom Durchschnitt)",
                    $"Verglichen mit {c.Count} Messung(en) mit {BenchmarkMath.NormalizeModel(s.Model)} (Ø {c.Median:0}, bester Wert {c.Best:0})."));
        }

        // ---- configuration ----
        if (run.Check != null) f.AddRange(run.Check.Findings());
        return f;
    }

    private static void Thermal(TestRun run, SensorHub hub, List<Finding> f)
    {
        var all = hub.HistorySince(run.StartTime).Where(h => h.Time <= (run.EndTime ?? DateTime.Now)).ToArray();
        if (all.Length == 0) return;
        if (all.All(h => h.CpuTemp == null) && run.Sessions.Any(s => s.Tests.Any(t => t is CpuStressTest)))
            f.Add(new Finding(Severity.Info, "Temperatur", "Keine CPU-Temperatur verfügbar", hub.Hint ?? "Sensoren konnten nicht gelesen werden."));

        double? Max(IEnumerable<double?> v) { var l = v.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Max(); }
        double? Avg(IEnumerable<double?> v) { var l = v.Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Average(); }

        // CPU temperature
        if (Max(all.Select(h => h.CpuTemp)) is double ct)
        {
            if (ct >= run.CpuTempLimit - 3)
                f.Add(new Finding(Severity.Warning, "Temperatur", $"CPU-Temperatur sehr hoch (max. {ct:0} °C)", "Kühler-Montage, Wärmeleitpaste, Lüfterkurve und Gehäusebelüftung prüfen."));
            else if (ct >= 90)
                f.Add(new Finding(Severity.Info, "Temperatur", $"CPU erreicht {ct:0} °C", "Bei vielen aktuellen CPUs laut Hersteller zulässig (bis 95–100 °C), aber wenig Reserve für den Sommer."));
            else
                f.Add(new Finding(Severity.Ok, "Temperatur", $"CPU-Temperatur in Ordnung (max. {ct:0} °C)"));
        }
        // GPU temperature / hotspot
        if (Max(all.Select(h => h.GpuTemp)) is double gt)
        {
            double? hs = Max(all.Select(h => h.GpuHotspot));
            double? delta = Max(all.Where(h => h.GpuTemp >= 55 && h.GpuHotspot != null).Select(h => h.GpuHotspot - h.GpuTemp));
            if (gt >= 87) f.Add(new Finding(Severity.Warning, "Temperatur", $"GPU-Temperatur hoch (max. {gt:0} °C)", "Lüfter, Staub, Gehäusebelüftung prüfen."));
            if (hs >= 100) f.Add(new Finding(Severity.Warning, "Temperatur", $"GPU-Hotspot sehr hoch (max. {hs:0} °C)", "Wärmeleitpaste / Wärmeleitpads der Grafikkarte prüfen."));
            else if (delta >= 25) f.Add(new Finding(Severity.Warning, "Temperatur", $"GPU-Hotspot {delta:0} °C über der GPU-Temperatur",
                "Großer Abstand deutet auf ausgetrocknete Wärmeleitpaste oder schlechten Kühler-Kontakt hin (normal: 10–20 °C)."));
            if (gt < 87 && !(hs >= 100) && !(delta >= 25))
                f.Add(new Finding(Severity.Ok, "Temperatur", $"GPU-Temperatur in Ordnung (max. {gt:0} °C{(hs is double h ? $", Hotspot {h:0} °C" : "")})"));
        }

        // thermal throttling (temperature limit / NVIDIA driver flags) over the whole run
        var perf = Performance.Summarize(all, Hardware.SystemInfo.CpuName);
        int before = f.Count;
        f.AddRange(Performance.Findings(perf, Hardware.SystemInfo.CpuName));
        bool cpuThrottleReported = f.Skip(before).Any(x => x.Severity != Severity.Ok && x.Title.StartsWith("CPU"));
        bool gpuThrottleReported = f.Skip(before).Any(x => x.Severity != Severity.Ok && x.Title.StartsWith("Grafikkarte"));

        foreach (var step in run.Steps.Where(s => s.Session != null))
        {
            var s = step.Session!;
            var h = all.Where(x => x.Time >= s.StartTime && x.Time <= (s.EndTime ?? DateTime.Now)).ToArray();
            if (h.Length < 10) continue;
            double secs = (h[^1].Time - h[0].Time).TotalSeconds;

            if (s.Tests.Any(t => t is IdleTest) && Avg(h.Skip(h.Length / 2).Select(x => x.CpuTemp)) is double idle && idle > 60)
                f.Add(new Finding(Severity.Warning, "Temperatur", $"Leerlauf-Temperatur der CPU hoch ({idle:0} °C)", "Kühler richtig montiert? Lüfter laufen? Hintergrundprogramme?"));

            if (secs < 90) continue;
            bool cpuLoad = s.Tests.Any(t => t is CpuStressTest c && c.Pattern != CpuLoadPattern.CoreCycling);
            bool gpuLoad = s.Tests.Any(t => (t is GpuStressTest g && g.Mode == GpuTestMode.Compute) || t is Gpu3dTest);
            var t0 = h[0].Time;
            var early = h.Where(x => (x.Time - t0).TotalSeconds is >= 15 and <= 75).ToArray();
            var late = h.Skip((int)(h.Length * 0.65)).ToArray();

            if (cpuLoad && !cpuThrottleReported && Avg(early.Where(x => !(x.CpuLoad < 85)).Select(x => x.CpuClock)) is double c1 && Avg(late.Where(x => !(x.CpuLoad < 85)).Select(x => x.CpuClock)) is double c2 && c1 > 0)
            {
                double drop = 1 - c2 / c1;
                double lateTemp = Avg(late.Select(x => x.CpuTemp)) ?? 0;
                if (drop >= 0.08 && lateTemp >= 85)
                    f.Add(new Finding(Severity.Warning, "Temperatur", $"CPU drosselt unter Dauerlast ({step.Name})",
                        $"Takt fällt von Ø {c1:0} auf {c2:0} MHz (−{drop * 100:0} %) bei {lateTemp:0} °C – die Kühlung reicht nicht für volle Leistung."));
            }
            if (gpuLoad && !gpuThrottleReported && Avg(early.Where(x => !(x.GpuLoad < 85)).Select(x => x.GpuClock)) is double g1 && Avg(late.Where(x => !(x.GpuLoad < 85)).Select(x => x.GpuClock)) is double g2 && g1 > 0)
            {
                double drop = 1 - g2 / g1;
                double lateTemp = Avg(late.Select(x => x.GpuTemp)) ?? 0;
                if (drop >= 0.10 && lateTemp >= 80)
                    f.Add(new Finding(Severity.Warning, "Temperatur", $"Grafikkarte drosselt unter Dauerlast ({step.Name})",
                        $"GPU-Takt fällt von Ø {g1:0} auf {g2:0} MHz (−{drop * 100:0} %) bei {lateTemp:0} °C."));
            }
        }
    }

    public static (Verdict verdict, string text) Verdict(TestRun run, List<Finding> f)
    {
        var crit = f.FirstOrDefault(x => x.Severity == Severity.Critical);
        int warnings = f.Count(x => x.Severity == Severity.Warning);
        if (run.Result == RunResult.Failed) return (Checks.Verdict.Red, run.ResultText);
        if (crit != null) return (Checks.Verdict.Red, $"STABIL, ABER: {crit.Title}");
        if (run.Result == RunResult.Aborted) return (Checks.Verdict.Grey, run.ResultText);
        if (warnings > 0)
        {
            var first = f.First(x => x.Severity == Severity.Warning);
            return (Checks.Verdict.Yellow, $"STABIL – mit Hinweis{(warnings > 1 ? "en" : "")}: {first.Title}{(warnings > 1 ? $" (+{warnings - 1} weitere)" : "")}");
        }
        return (Checks.Verdict.Green, run.IsCompleteCheck || run.Sessions.Count() > 1
            ? $"IN ORDNUNG – stabil, keine Auffälligkeiten ({TestSession.Format(run.Elapsed)})"
            : run.ResultText);
    }
}
