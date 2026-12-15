using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using RigCheck.Core.Sensors;

namespace RigCheck.UI;

/// <summary>
/// Developer tool: renders the main window off-screen with demo sensor data and saves a PNG.
/// Usage: RigCheck --screenshot out.png [--page Cpu] [--run seconds] [--serve seconds]
/// </summary>
public static class Screenshot
{
    public static int Run(string[] args)
    {
        string Arg(string name, string def) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def; }
        string output = Arg("--screenshot", "screenshot.png");
        var page = Enum.Parse<Page>(Arg("--page", "Cpu"), true);
        int runSeconds = int.Parse(Arg("--run", "0"));

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();

        var demo = new DemoSensorProvider { Start = DateTime.Now.AddSeconds(-299) };
        bool loaded = false;
        demo.Loaded = () => loaded;
        var hub = new SensorHub(demo, startThread: false);
        for (int i = 0; i < 300; i++) { loaded = i > 60 && i < 290; hub.SampleOnce(); }

        var w = new MainWindow(hub, startTimer: false) { Width = 1440, Height = int.Parse(Arg("--height", "900")) };
        w.Show();
        w.SelectPage(page);
        if (args.Contains("--select-all")) w.SetAllChecks(true);
        if (Arg("--chart-range", "") is { Length: > 0 } range) w.SetChartRange(range);
        if (int.TryParse(Arg("--big-chart", ""), out int big)) w.EnlargeChart(big);
        if (runSeconds > 0)
        {
            w.StartOrStop();
            var end = DateTime.Now.AddSeconds(runSeconds);
            int n = 0;
            while (DateTime.Now < end)
            {
                if (++n % 4 == 0) hub.SampleOnce();
                Dispatcher.UIThread.RunJobs();
                w.Tick(force: true);
                Thread.Sleep(250);
            }
        }
        // --serve N: keep the window "alive" for N seconds (hub connection, remote commands) before the screenshot.
        int serveSeconds = int.Parse(Arg("--serve", "0"));
        var serveEnd = DateTime.Now.AddSeconds(serveSeconds);
        while (DateTime.Now < serveEnd)
        {
            hub.SampleOnce();
            Dispatcher.UIThread.RunJobs();
            w.Tick(force: true);
            Thread.Sleep(500);
        }
        Dispatcher.UIThread.RunJobs();
        w.Tick(force: true);
        Dispatcher.UIThread.RunJobs();
        if (args.Contains("--select-none")) w.SetAllChecks(false);
        if (Arg("--hover", "") is { Length: > 0 } hover)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var f = hover.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            w.HoverChart(int.Parse(Arg("--hover-chart", "0")), f[0], f[1]);
            Dispatcher.UIThread.RunJobs();
        }
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Window shot = w;
        if (args.Contains("--report-dialog"))
        {
            var dlg = w.CreateReportDialog();
            dlg.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            shot = dlg;
        }
        using var frame = shot.CaptureRenderedFrame();
        frame?.Save(output);
        Console.WriteLine($"Saved {output}");
        if (args.Contains("--keep-running")) return 0;
        Environment.Exit(0);
        return 0;
    }
}
