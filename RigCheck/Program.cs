using Avalonia;
using RigCheck.Core;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--selftest")) return SelfTest(args);
        if (args.Contains("--screenshot")) return UI.Screenshot.Run(args);
        if (OperatingSystem.IsWindows() && !SystemInfo.IsAdministrator && !args.Contains("--no-admin") && TryRestartElevated(args)) return 0;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<UI.App>().UsePlatformDetect().WithInterFont().LogToTrace();

    /// <summary>
    /// CPU temperatures/voltages need admin rights. The exe manifest already requests them; this is the fallback
    /// (e.g. for builds without manifest). If the user declines the UAC prompt, RigCheck simply runs without.
    /// </summary>
    private static bool TryRestartElevated(string[] args)
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add("--no-admin");
            System.Diagnostics.Process.Start(psi);
            return true;
        }
        catch { return false; } // UAC declined
    }

    /// <summary>Console self test of the engines (used during development and in CI).</summary>
    private static int SelfTest(string[] args)
    {
        Console.WriteLine(SystemInfo.Describe());
        string? only = args.SkipWhile(a => a != "--only").Skip(1).FirstOrDefault();
        using var hub = new SensorHub(OperatingSystem.IsWindows() ? SensorHub.CreateDefaultProvider() : new LinuxSensorProvider());

        TestRun Single(string name, StressTest t) => new(name, false, new[] { new RunStep { Name = name, Factory = () => new[] { t }, Duration = TimeSpan.FromSeconds(6) } }) { StopOnError = false };

        var runs = new List<Func<TestRun>>();
        if (args.Contains("--complete"))
        {
            // Complete check with every timed step shortened to 6 seconds.
            var gpu = SystemInfo.Gpus.FirstOrDefault();
            var steps = CompleteCheck.Build(CompleteCheck.DefaultConfig(), gpu, OperatingSystem.IsWindows() ? "C:\\" : Path.GetTempPath())
                .Select(s => new RunStep { Name = s.Name, Description = s.Description, Factory = s.Factory, Duration = s.Duration == null ? null : TimeSpan.FromSeconds(6), Estimate = s.Estimate })
                .ToList();
            runs.Add(() => new TestRun("Komplettcheck", true, steps) { StopOnError = true, PauseBetweenSteps = TimeSpan.FromSeconds(1) });
        }
        else
        {
            var tests = new List<(string, Func<StressTest>)>
            {
                ("CPU auto", () => new CpuStressTest()),
                ("CPU sse medium variable", () => new CpuStressTest { Kernel = CpuKernel.Sse, Dataset = CpuDataset.Medium, Pattern = CpuLoadPattern.Variable }),
                ("CPU int large", () => new CpuStressTest { Kernel = CpuKernel.Integer, Dataset = CpuDataset.Large }),
                ("CPU avx2 large", () => new CpuStressTest { Kernel = CpuKernel.Avx2Fma, Dataset = CpuDataset.Large }),
                ("CPU core cycling", () => new CpuStressTest { Pattern = CpuLoadPattern.CoreCycling, SecondsPerCore = 1 }),
                ("RAM 20%", () => new RamStressTest { PercentOfFree = 20 }),
                ("Disk 1GB", () => new DiskStressTest { Drive = Path.GetTempPath(), SizeGb = 1 }),
            };
            foreach (var (name, make) in tests)
                if (only == null || name.Contains(only, StringComparison.OrdinalIgnoreCase)) runs.Add(() => Single(name, make()));
        }

        int failures = 0;
        foreach (var make in runs)
        {
            var run = make();
            var task = run.RunAsync(hub);
            while (!task.IsCompleted)
            {
                Thread.Sleep(1000);
                foreach (var l in run.DrainLog()) Console.WriteLine("   " + l);
                var cur = run.Current?.Session;
                if (cur != null) Console.WriteLine($"   [{run.Current!.Name}] {string.Join(" | ", cur.Tests.Select(t => t.LiveStatus))}");
            }
            task.Wait();
            foreach (var l in run.DrainLog()) Console.WriteLine("   " + l);
            Console.WriteLine($"==> {run.Title}: {run.Result} {run.ResultText}\n");
            if (args.Contains("--report"))
            {
                var r = Report.Save(run, hub, "Max Mustermann - Auftrag 4711", "Testlauf", "PC-Service Muster", Path.Combine(Path.GetTempPath(), "rigcheck-reports"), keepHtml: true);
                Console.WriteLine($"    PDF: {r.PdfPath}  HTML: {r.HtmlPath}  {r.Problem}");
            }
            if (run.Result is not (RunResult.Passed or RunResult.PassedWithNotes)) failures++;
        }
        return failures;
    }
}
