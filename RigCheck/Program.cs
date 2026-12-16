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
        // PawnIO setup next to RigCheck.exe (USB stick)? Offer to install it before the sensors are opened.
        if (OperatingSystem.IsWindows()) PawnIoSetup.OfferInstall();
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
        TestRun? current = null;
        ISensorProvider provider = args.Contains("--demo-sensors")
            ? new DemoSensorProvider { Loaded = () => current?.IsRunning == true && !current.InPause && current.Current?.Name != "Leerlauf-Messung" }
            : OperatingSystem.IsWindows() ? SensorHub.CreateDefaultProvider() : new LinuxSensorProvider();
        using var hub = new SensorHub(provider);
        string? Arg(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();
        if (args.Contains("--checktests")) return RigCheck.Core.Checks.CheckSelfTest.Run() == 0 ? 0 : 1;
        if (args.Contains("--syscheck"))
        {
            // Prints the automatic configuration / health check of this machine.
            hub.SampleOnce();
            var chk = RigCheck.Core.Checks.SystemCheck.Run(hub.Latest);
            foreach (var f in chk.Findings()) Console.WriteLine($"  [{f.Severity,-8}] {f.Category}: {f.Title}{(f.Detail != null ? " – " + f.Detail : "")}");
            var inv = RigCheck.Core.Hardware.Inventory.Collect();
            Console.WriteLine($"\nTeileliste ({inv.Count}):");
            foreach (var i in inv) Console.WriteLine($"  {i.Kind,-16} {i.Model}  |  SN: {i.Serial ?? "–"}  |  {i.Details}");
            var drv = chk.Drivers ?? RigCheck.Core.Checks.Drivers.Check(SystemInfo.CpuName);
            Console.WriteLine($"\nTreiber ({drv.Important.Count} wichtige, {drv.OtherCount} weitere):");
            foreach (var h in drv.Hints) Console.WriteLine($"  [{h.Severity,-8}] {h.Title}");
            foreach (var d in drv.Important) Console.WriteLine($"  [{d.Severity,-8}] {d.ClassText,-22} {d.Device}  |  {d.Provider} {d.Version} {d.Date:dd.MM.yyyy}  |  {d.Note}");
            var cr = chk.Crashes ?? RigCheck.Core.Checks.CrashAnalysis.Analyze();
            Console.WriteLine($"\nAbstürze ({cr.Days} Tage): {cr.Bluescreens.Count} Bluescreens, {cr.PowerLosses.Count} ohne Bluescreen, {cr.DriverResets.Count} Grafiktreiber-Neustarts");
            foreach (var g in cr.Groups) Console.WriteLine($"  {g.Count}× {g.Code.Short} {g.Code.Name} – {g.Code.Meaning}");
            return 0;
        }
        double stepSec = double.TryParse(Arg("--step-seconds"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ss) ? ss : 6;

        // Optional: report to a RigCheck Hub (end-to-end test of the remote monitoring).
        Remote.HubClient? hubClient = null;
        if (Arg("--hub") is string hubUrl)
        {
            hubClient = new Remote.HubClient(hubUrl, Arg("--token") ?? "", Arg("--pc-id") ?? "selftest-" + Environment.MachineName, Arg("--pc-name") ?? "Selbsttest", hub)
            {
                GetRun = () => current,
                GetCustomer = () => "Max Mustermann - Auftrag 4711",
                Interval = TimeSpan.FromSeconds(1),
                GetArchive = () => RunArchive.All().Select(r => r.ToHubRecord()),
            };
            hubClient.CommandReceived += c => { Console.WriteLine($"   << Hub-Befehl: {c.Type}"); if (c.Type == "stop") current?.Stop(); };
            hubClient.Start();
        }

        TestRun Single(string name, StressTest t) => new(name, false, new[] { new RunStep { Name = name, Factory = () => new[] { t }, Duration = TimeSpan.FromSeconds(stepSec) } }) { StopOnError = false };

        var runs = new List<Func<TestRun>>();
        if (args.Contains("--complete"))
        {
            // Complete check with every timed step shortened to 6 seconds.
            var gpu = SystemInfo.Gpus.FirstOrDefault();
            var steps = CompleteCheck.Build(CompleteCheck.DefaultConfig(), gpu, OperatingSystem.IsWindows() ? "C:\\" : Path.GetTempPath())
                .Select(s => new RunStep { Name = s.Name, Description = s.Description, Factory = s.Factory, Duration = s.Duration == null ? null : TimeSpan.FromSeconds(stepSec), Estimate = s.Estimate })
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
            if (Cinebench.Find() is { } cbExe)
                tests.Add(("Cinebench", () => new CinebenchTest { ExePath = cbExe }));
            // GPU tests on the first adapter (on CI: software renderer via RIGCHECK_ALLOW_WARP=1).
            if (SystemInfo.Gpus.FirstOrDefault() is { } g0)
            {
                tests.Add(("GPU compute", () => new GpuStressTest { AdapterIndex = g0.Index, AdapterName = g0.Name, Mode = GpuTestMode.Compute }));
                tests.Add(("GPU vram", () => new GpuStressTest { AdapterIndex = g0.Index, AdapterName = g0.Name, Mode = GpuTestMode.Vram }));
                tests.Add(("GPU 3d", () => new Gpu3dTest { AdapterIndex = g0.Index, AdapterName = g0.Name }));
            }
            foreach (var (name, make) in tests)
                if (only == null || name.Contains(only, StringComparison.OrdinalIgnoreCase)) runs.Add(() => Single(name, make()));
        }

        int failures = 0;
        foreach (var make in runs)
        {
            var run = make();
            current = run;
            if (hubClient != null) run.CompareBenchmark = smp => hubClient.CompareBenchmark(smp);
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
            Console.WriteLine($"==> {run.Title}: {run.Result} {run.ResultText}");
            Console.WriteLine($"    Ampel: {run.Verdict} – {run.VerdictText}\n");
            run.Customer = "Max Mustermann - Auftrag 4711";
            // --compare-last: before/after with the previous run of this PC (the run is archived like in the app)
            RunSummary? before = args.Contains("--compare-last") ? RunArchive.ForThisPc(run.Id).FirstOrDefault() : null;
            if (args.Contains("--compare-last")) Console.WriteLine($"    Vergleich mit: {before?.Label ?? "(kein früherer Test)"}");
            var summary = RunSummary.From(run, hub).WithMachineInfo(run);
            RunArchive.Save(summary);
            if (hubClient != null) Console.WriteLine("    Test an Hub-Werkstatt gesendet: " + hubClient.UploadRunAsync(summary.ToHubRecord()).GetAwaiter().GetResult());
            if (args.Contains("--report"))
            {
                var r = Report.Save(run, hub, "Max Mustermann - Auftrag 4711", "Testlauf", "PC-Service Muster", Path.Combine(Path.GetTempPath(), "rigcheck-reports"), keepHtml: true, compare: before);
                Console.WriteLine($"    PDF: {r.PdfPath}  HTML: {r.HtmlPath}  {r.Problem}");
                if (hubClient != null && r.PdfPath != null)
                    Console.WriteLine("    Bericht an Hub gesendet: " + hubClient.UploadReportAsync(r.PdfPath, run.Id).GetAwaiter().GetResult());
            }
            if (run.Result is not (RunResult.Passed or RunResult.PassedWithNotes)) failures++;
        }
        if (hubClient != null)
        {
            hubClient.SendStatusAsync().GetAwaiter().GetResult();
            Console.WriteLine($"Hub: {(hubClient.Connected ? "verbunden mit " + hubClient.HubName : "FEHLER " + hubClient.LastError)}");
            if (!hubClient.Connected) failures++;
            hubClient.Dispose();
        }
        return failures;
    }
}
