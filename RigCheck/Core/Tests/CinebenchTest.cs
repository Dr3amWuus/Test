using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RigCheck.Core.Tests;

/// <summary>
/// Runs an installed Maxon Cinebench (R23 / 2024 / newer) via its command line and reads the scores.
/// Cinebench itself is not shipped with RigCheck (Maxon license) – it is found on the PC or next to RigCheck.exe.
/// </summary>
public sealed class CinebenchTest : StressTest
{
    public string ExePath { get; init; } = "";
    public bool SingleCore { get; init; } = true;

    private volatile string _phase = "startet …";
    private readonly Stopwatch _clock = new();

    public double MultiScore { get; private set; }
    public double SingleScore { get; private set; }
    public string Version => Cinebench.VersionOf(ExePath);

    public override string Name => "Cinebench";
    public override string Settings => $"Cinebench {Version} – Multi-Core{(SingleCore ? " + Single-Core" : "")}, je 1 Durchlauf";
    public override string LiveStatus => MultiScore > 0 && _phase.StartsWith("Single")
        ? $"Multi {MultiScore:0} Pkt · {_phase} {_clock.Elapsed:mm\\:ss}"
        : $"{_phase} {_clock.Elapsed:mm\\:ss}";

    public override IEnumerable<string> ReportLines()
    {
        if (MultiScore > 0) yield return $"Cinebench {Version} Multi-Core: {MultiScore:0} Punkte";
        if (SingleScore > 0) yield return $"Cinebench {Version} Single-Core: {SingleScore:0} Punkte";
    }

    public override async Task RunAsync(CancellationToken ct)
    {
        if (!File.Exists(ExePath)) throw new InvalidOperationException("Cinebench wurde nicht gefunden.");
        Log($"Cinebench {Version}: {ExePath}");
        MarkLoadStarted();
        _phase = "Multi-Core";
        MultiScore = await RunOnce("g_CinebenchCpuXTest=true", ct);
        if (MultiScore > 0) Log($"Multi-Core: {MultiScore:0} Punkte");
        if (SingleCore && !ct.IsCancellationRequested)
        {
            _phase = "Single-Core";
            SingleScore = await RunOnce("g_CinebenchCpu1Test=true", ct);
            if (SingleScore > 0) Log($"Single-Core: {SingleScore:0} Punkte");
        }
        MarkLoadStopped();
        _phase = "fertig";
        if (MultiScore <= 0 && SingleScore <= 0 && !ct.IsCancellationRequested)
            throw new InvalidOperationException("Cinebench hat keine Punktzahl geliefert. Bitte Cinebench einmal von Hand starten (Lizenz bestätigen) und erneut testen.");
    }

    private async Task<double> RunOnce(string test, CancellationToken ct)
    {
        _clock.Restart();
        // Cinebench only writes its results to a console when started this way (documented by Maxon).
        var psi = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(ExePath)!,
        };
        // raw command line: cmd.exe does not understand the escaped quotes ArgumentList would produce
        psi.Arguments = $"/c start /b /wait \"parentconsole\" \"{ExePath}\" {test} g_CinebenchMinimumTestDuration=1";
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Cinebench konnte nicht gestartet werden.");
        var output = new List<string>();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.Add(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.Add(e.Data); };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            KillCinebench();
            return 0;
        }
        string[] lines; lock (output) lines = output.ToArray();
        double score = ParseScore(lines);
        if (score <= 0)
            foreach (var l in lines.Where(l => l.Trim().Length > 0).TakeLast(6)) Log("  " + l.Trim());
        return score;
    }

    /// <summary>Reads the last "CB 1234.56" value from the Cinebench console output.</summary>
    public static double ParseScore(IEnumerable<string> lines)
    {
        double score = 0;
        foreach (var l in lines)
        {
            var m = Regex.Match(l, @"\bCB\s*:?\s*(\d+(?:[.,]\d+)?)");
            if (m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0) score = v;
        }
        return score;
    }

    private void KillCinebench()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExePath)))
            {
                try { if (string.Equals(p.MainModule?.FileName, ExePath, StringComparison.OrdinalIgnoreCase)) p.Kill(true); } catch { }
            }
        }
        catch { }
    }
}

/// <summary>Finds an installed / unpacked Cinebench.</summary>
public static class Cinebench
{
    private static (string? path, DateTime at) _cache;

    /// <summary>Path of Cinebench.exe or null. <paramref name="configured"/> = path chosen by the user (settings).</summary>
    public static string? Find(string? configured = null, bool refresh = false)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        if (!refresh && DateTime.Now - _cache.at < TimeSpan.FromMinutes(2)) return _cache.path;

        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[]
        {
            Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory,
            AppSettings.PortableFolder,
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(user, "Downloads"),
            Path.Combine(user, "Desktop"),
        }.Where(r => !string.IsNullOrEmpty(r) && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase);

        var found = new List<string>();
        foreach (var r in roots) Search(r, 0, found);
        string? best = found.OrderByDescending(Rank).ThenByDescending(f => File.GetLastWriteTime(f)).FirstOrDefault();
        _cache = (best, DateTime.Now);
        return best;
    }

    private static void Search(string dir, int depth, List<string> found)
    {
        try
        {
            var exe = Path.Combine(dir, "Cinebench.exe");
            if (File.Exists(exe)) { found.Add(exe); return; }
            if (depth >= 3) return;
            foreach (var d in Directory.EnumerateDirectories(dir))
            {
                string name = Path.GetFileName(d);
                if (name.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase) || name.StartsWith('.') || name.StartsWith('$')) continue;
                // below Program Files only look into Maxon / Cinebench folders (fast)
                if (depth == 0 && dir.Contains("Program Files", StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("Maxon", StringComparison.OrdinalIgnoreCase) && !name.Contains("Cinebench", StringComparison.OrdinalIgnoreCase)) continue;
                Search(d, depth + 1, found);
            }
        }
        catch { }
    }

    private static int Rank(string exe)
    {
        var v = VersionOf(exe);
        return v.StartsWith('R') && int.TryParse(v[1..], out var r) ? r : int.TryParse(v, out var y) ? y : 0;
    }

    /// <summary>"2024", "R23", … – from the folder name or the file version (scores of different versions are not comparable).</summary>
    public static string VersionOf(string exe)
    {
        var m = Regex.Match(exe, @"(?i)cinebench[ _-]*(R\d{2}|20\d{2})");
        if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
        try
        {
            if (OperatingSystem.IsWindows() && File.Exists(exe))
            {
                int major = FileVersionInfo.GetVersionInfo(exe).FileMajorPart;
                if (major >= 2000) return major.ToString();
                if (major is >= 15 and < 100) return "R" + major;
            }
        }
        catch { }
        return "";
    }
}
