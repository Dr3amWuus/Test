using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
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
        // It writes straight into the console window (not to stdout), so RigCheck reads the text of
        // that (hidden) console as well as the redirected output.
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
        // stay attached to the console while Cinebench runs: it then lives on after cmd exits and can be read completely
        using var console = OperatingSystem.IsWindows() ? ConsoleText.Attach(p.Id) : null;
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            KillCinebench();
            return 0;
        }
        try { p.WaitForExit(); } catch { } // flush redirected output
        string[] lines; lock (output) lines = output.ToArray();
        string[] screen = console?.ReadAll() ?? [];
        double score = ParseScore(lines.Concat(screen));
        if (score <= 0)
        {
            var tail = screen.Concat(lines).Where(l => l.Trim().Length > 0).TakeLast(8).ToList();
            if (tail.Count == 0) Log(console == null ? "  Keine Ausgabe von Cinebench erhalten (Konsole nicht lesbar)." : "  Keine Ausgabe von Cinebench erhalten.");
            foreach (var l in tail) Log("  " + l.Trim());
        }
        return score;
    }

    /// <summary>Reads the last "CB 1234.56" value from the Cinebench console output.</summary>
    public static double ParseScore(IEnumerable<string> lines)
    {
        double score = 0;
        foreach (var l in lines)
        {
            var m = Regex.Match(l, @"\bCB\s*:?\s*(\d+(?:[.,]\d+)?)");
            if (!m.Success) m = Regex.Match(l, @"(?i)\b(?:score|punkte|points)\s*[:=]?\s*(\d+(?:[.,]\d+)?)\b");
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

/// <summary>
/// Reads the text of another process's console window (Windows). Cinebench writes its scores directly
/// into the console it is attached to, which bypasses redirected output. Only works while RigCheck itself
/// has no console of its own (normal start); then RigCheck attaches to the console of the started cmd.exe.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class ConsoleText : IDisposable
{
    private static int _attached;

    private ConsoleText() { }

    /// <summary>Attaches to the console of <paramref name="pid"/>; null if not possible.</summary>
    public static ConsoleText? Attach(int pid)
    {
        if (Interlocked.CompareExchange(ref _attached, 1, 0) != 0) return null;
        for (int i = 0; i < 20; i++)
        {
            if (AttachConsole((uint)pid)) return new ConsoleText();
            // 5 = access denied: RigCheck already has a console (started from a terminal)
            if (Marshal.GetLastWin32Error() == 5) break;
            Thread.Sleep(50);
        }
        Volatile.Write(ref _attached, 0);
        return null;
    }

    public string[] ReadAll()
    {
        var h = CreateFileW("CONOUT$", 0x80000000 | 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) return [];
        try
        {
            if (!GetConsoleScreenBufferInfo(h, out var info) || info.SizeX <= 0) return [];
            int width = info.SizeX, rows = Math.Min(info.CursorY + 1, info.SizeY);
            var lines = new List<string>(rows);
            var buf = new char[width];
            for (int y = 0; y < rows; y++)
            {
                if (!ReadConsoleOutputCharacterW(h, buf, (uint)width, (uint)(y << 16), out uint read)) break;
                lines.Add(new string(buf, 0, (int)read).TrimEnd());
            }
            return lines.ToArray();
        }
        finally { CloseHandle(h); }
    }

    public void Dispose()
    {
        FreeConsole();
        Volatile.Write(ref _attached, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenBufferInfo
    {
        public short SizeX, SizeY, CursorX, CursorY;
        public ushort Attributes;
        public short Left, Top, Right, Bottom, MaxX, MaxY;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] private static extern bool GetConsoleScreenBufferInfo(IntPtr h, out ScreenBufferInfo info);
    // coord is passed as one DWORD: X in the low word, Y in the high word
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool ReadConsoleOutputCharacterW(IntPtr h, [Out] char[] buffer, uint length, uint coord, out uint read);
}
