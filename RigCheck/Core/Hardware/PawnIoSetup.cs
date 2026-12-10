using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RigCheck.Core.Hardware;

/// <summary>
/// Installs the PawnIO driver (needed for CPU temperatures) from a setup file that lies next to RigCheck.exe,
/// e.g. on the USB stick. Runs before the sensors are opened, so no restart is needed afterwards.
/// </summary>
public static class PawnIoSetup
{
    /// <summary>PawnIO setup file next to RigCheck.exe / in the portable folder (up to 2 subfolders deep), or null.</summary>
    public static string? FindSetup()
    {
        if (!OperatingSystem.IsWindows()) return null;
        string exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        foreach (var root in new[] { exeDir, AppSettings.PortableFolder }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var hit = Directory.EnumerateFiles(root, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true })
                    .Where(f => Path.GetFileName(f).Contains("pawnio", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(File.GetLastWriteTime)
                    .FirstOrDefault();
                if (hit != null) return hit;
            }
            catch { }
        }
        return null;
    }

    /// <summary>
    /// At startup: if PawnIO is missing and its setup is available, ask once and install it.
    /// Returns a short status text for the log (or null if nothing was done).
    /// </summary>
    public static string? OfferInstall()
    {
        if (!OperatingSystem.IsWindows() || SystemInfo.PawnIoInstalled || !SystemInfo.IsAdministrator) return null;
        var setup = FindSetup();
        if (setup == null) return null;

        int answer = MessageBoxW(IntPtr.Zero,
            "Für CPU-Temperaturen und -Leistung braucht RigCheck den kostenlosen Treiber „PawnIO“.\n\n" +
            $"Die Installationsdatei liegt bereits neben RigCheck:\n{Path.GetFileName(setup)}\n\nJetzt installieren?",
            "RigCheck – PawnIO installieren", MB_YESNO | MB_ICONQUESTION | MB_TOPMOST);
        if (answer != IDYES) return "PawnIO-Installation übersprungen.";
        return Install(setup);
    }

    public static string Install(string setup)
    {
        try
        {
            // 1st try: silent install; if that does not work, show the normal setup window.
            Run(setup, "-install -silent");
            if (SystemInfo.PawnIoInstalled) return "PawnIO wurde installiert.";
            Run(setup, "");
            return SystemInfo.PawnIoInstalled ? "PawnIO wurde installiert." : "PawnIO wurde nicht installiert.";
        }
        catch (Exception ex) { return "PawnIO konnte nicht installiert werden: " + ex.Message; }
    }

    private static void Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! };
        using var p = Process.Start(psi);
        if (p != null && !p.WaitForExit(TimeSpan.FromMinutes(5))) { try { p.Kill(); } catch { } }
    }

    private const uint MB_YESNO = 0x4, MB_ICONQUESTION = 0x20, MB_TOPMOST = 0x40000;
    private const int IDYES = 6;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
