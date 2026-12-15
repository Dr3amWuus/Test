using System.Diagnostics;

namespace RigCheck.Core.Sensors;

/// <summary>
/// Asks the NVIDIA driver (nvidia-smi, installed with every GeForce driver) why the GPU lowers its clock:
/// temperature (thermal slowdown) or power limit. Polled every 2 s on a background thread while the GPU is busy.
/// </summary>
public static class NvidiaThrottle
{
    private static readonly object Lock = new();
    private static Thread? _thread;
    private static volatile bool _wanted;
    private static (bool thermal, bool power, DateTime at)? _last;
    private static string? _fields;

    /// <summary>Latest result if it is at most 6 s old, else null.</summary>
    public static (bool thermal, bool power)? Current
    {
        get
        {
            var l = _last;
            return l is { } v && DateTime.Now - v.at < TimeSpan.FromSeconds(6) ? (v.thermal, v.power) : null;
        }
    }

    /// <summary>Called for every sample: polls only while the GPU has load (no background work when idle).</summary>
    public static void Want(bool gpuBusy)
    {
        _wanted = gpuBusy;
        if (!gpuBusy || !OperatingSystem.IsWindows()) return;
        lock (Lock)
        {
            if (_thread != null || Exe == null) return;
            _thread = new Thread(Loop) { IsBackground = true, Name = "nvidia-smi" };
            _thread.Start();
        }
    }

    private static readonly Lazy<string?> ExeLazy = new(() =>
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var p in new[]
                 {
                     Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvidia-smi.exe"),
                 })
            if (File.Exists(p)) return p;
        return null;
    });
    private static string? Exe => ExeLazy.Value;

    private static void Loop()
    {
        int failures = 0;
        while (failures < 5)
        {
            if (!_wanted) { Thread.Sleep(1000); continue; }
            var r = Query();
            if (r == null) failures++;
            else { failures = 0; _last = (r.Value.thermal, r.Value.power, DateTime.Now); }
            Thread.Sleep(2000);
        }
        // nvidia-smi does not work here: give up quietly (the heuristics on temperatures still apply)
    }

    private static (bool thermal, bool power)? Query()
    {
        // newer drivers call them "clocks_event_reasons", older ones "clocks_throttle_reasons"
        foreach (var prefix in _fields != null ? new[] { _fields } : new[] { "clocks_event_reasons", "clocks_throttle_reasons" })
        {
            var line = Run($"--query-gpu={prefix}.sw_thermal_slowdown,{prefix}.hw_thermal_slowdown,{prefix}.sw_power_cap,{prefix}.hw_power_brake_slowdown --format=csv,noheader");
            if (line == null) continue;
            var parsed = Parse(line);
            if (parsed == null) continue;
            _fields = prefix;
            return parsed;
        }
        return null;
    }

    /// <summary>"Not Active, Active, Not Active, Not Active" → (thermal, power).</summary>
    public static (bool thermal, bool power)? Parse(string line)
    {
        var v = line.Split(',').Select(x => x.Trim()).ToArray();
        if (v.Length < 4 || v.Any(x => x != "Active" && x != "Not Active")) return null;
        return (v[0] == "Active" || v[1] == "Active", v[2] == "Active" || v[3] == "Active");
    }

    private static string? Run(string args)
    {
        try
        {
            var psi = new ProcessStartInfo(Exe!, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(5000)) { try { p.Kill(); } catch { } return null; }
            return p.ExitCode == 0 ? output.Result.Split('\n').FirstOrDefault(l => l.Trim().Length > 0) : null;
        }
        catch { return null; }
    }
}
