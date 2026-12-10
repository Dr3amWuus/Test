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

    /// <summary>Console self test of the engines (used during development on Linux).</summary>
    private static int SelfTest(string[] args)
    {
        Console.WriteLine(SystemInfo.Describe());
        int secs = 6;
        var tests = new List<(string, Func<StressTest>)>
        {
            ("CPU auto", () => new CpuStressTest()),
            ("CPU sse medium variable", () => new CpuStressTest { Kernel = CpuKernel.Sse, Dataset = CpuDataset.Medium, Pattern = CpuLoadPattern.Variable }),
            ("CPU int large", () => new CpuStressTest { Kernel = CpuKernel.Integer, Dataset = CpuDataset.Large }),
            ("CPU avx2 large", () => new CpuStressTest { Kernel = CpuKernel.Avx2Fma, Dataset = CpuDataset.Large }),
            ("CPU core cycling", () => new CpuStressTest { Pattern = CpuLoadPattern.CoreCycling, SecondsPerCore = 1 }),
            ("RAM 20%", () => new RamStressTest { PercentOfFree = 20 }),
            ("Disk 1GB", () => new DiskStressTest { Drive = "/tmp", SizeGb = 1 }),
            ("Benchmark", () => new CpuBenchmark { SecondsPerPhase = 2 }),
        };
        string? only = args.SkipWhile(a => a != "--only").Skip(1).FirstOrDefault();
        using var hub = new SensorHub(new LinuxSensorProvider());
        int failures = 0;
        foreach (var (name, make) in tests)
        {
            if (only != null && !name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
            var t = make();
            var session = new TestSession(name, t) { Duration = TimeSpan.FromSeconds(secs), StopOnError = false };
            var run = session.RunAsync(hub);
            while (!run.IsCompleted)
            {
                Thread.Sleep(1000);
                foreach (var l in session.DrainLog()) Console.WriteLine("   " + l);
                Console.WriteLine($"   [{name}] {t.LiveStatus}  load={hub.Latest?.CpuLoad:0}%");
            }
            run.Wait();
            foreach (var l in session.DrainLog()) Console.WriteLine("   " + l);
            Console.WriteLine($"==> {name}: {session.Result} {session.ResultText}\n");
            if (args.Contains("--report")) Console.WriteLine("    Bericht: " + Report.Save(session, hub, "Max Mustermann – Auftrag 4711", "Testlauf", Path.GetTempPath()));
            if (session.Result is not (SessionResult.Passed)) failures++;
        }
        return failures;
    }
}
