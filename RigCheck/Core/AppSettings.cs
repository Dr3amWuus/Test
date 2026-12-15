using System.Text.Json;

namespace RigCheck.Core;

/// <summary>User settings, stored as JSON in %AppData%\RigCheck\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>Where reports (PDF) are saved – e.g. the Paperless "consume" folder.</summary>
    public string ReportFolder { get; set; } = Report.DefaultFolder;
    /// <summary>Company / technician shown in the report header.</summary>
    public string Technician { get; set; } = "";
    public bool AutoReport { get; set; } = true;
    /// <summary>Also keep the HTML file next to the PDF.</summary>
    public bool KeepHtml { get; set; }
    public bool StopOnError { get; set; } = true;
    public int CpuTempLimit { get; set; } = 95;
    public int GpuTempLimit { get; set; } = 90;
    public List<CheckStepConfig>? CompleteCheck { get; set; }

    // ---- remote monitoring ("RigCheck Hub" on the home server) ----
    public bool HubEnabled { get; set; }
    public string HubUrl { get; set; } = "";
    public string HubToken { get; set; } = "";
    /// <summary>Name shown in the phone app (default: computer name).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PcName
    {
        get => PcNames.TryGetValue(MachineId.Value, out var n) ? n : "";
        set { if (string.IsNullOrWhiteSpace(value)) PcNames.Remove(MachineId.Value); else PcNames[MachineId.Value] = value.Trim(); }
    }
    /// <summary>Display names per computer (the settings may be shared via USB stick).</summary>
    public Dictionary<string, string> PcNames { get; set; } = new();
    /// <summary>Single tests are hidden behind "Einzeltests" in the sidebar unless expanded.</summary>
    public bool ShowSingleTests { get; set; }
    /// <summary>Time range of the charts: "live" (30 s, scrolling), "5min" or "run" (whole test).</summary>
    public string ChartRange { get; set; } = "live";
    /// <summary>Height of the log below the charts and width of the right column (adjustable by dragging).</summary>
    public double LogHeight { get; set; } = 130;
    public double RightWidth { get; set; } = 330;
    /// <summary>Path of Cinebench.exe (empty = search automatically).</summary>
    public string CinebenchPath { get; set; } = "";
    /// <summary>Report sections switched off by the user (keys of Report.Sections; new sections are included by default).</summary>
    public List<string> ReportExcluded { get; set; } = new();

    /// <summary>Stable id of this PC (derived from the Windows installation, never stored – the settings may travel on a USB stick).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PcId => MachineId.Value;

    private static string AppDataFolder
    {
        get
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(dir)) dir = Path.GetTempPath();
            return Path.Combine(dir, "RigCheck");
        }
    }

    /// <summary>Folder "RigCheck-Daten" next to RigCheck.exe (portable mode, e.g. on a USB stick).</summary>
    public static string PortableFolder => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, "RigCheck-Daten");

    /// <summary>Portable if the folder next to the exe exists or the exe runs from a removable drive.</summary>
    public static bool IsPortable
    {
        get
        {
            try
            {
                if (Directory.Exists(PortableFolder)) return true;
                if (!OperatingSystem.IsWindows()) return false;
                var root = Path.GetPathRoot(PortableFolder);
                return root != null && new DriveInfo(root).DriveType == DriveType.Removable;
            }
            catch { return false; }
        }
    }

    /// <summary>Where settings and the local benchmark history are stored.</summary>
    public static string Folder => IsPortable ? PortableFolder : AppDataFolder;

    private static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>Switches to portable mode: copies the settings next to the exe.</summary>
    public bool MakePortable()
    {
        try
        {
            Directory.CreateDirectory(PortableFolder);
            var bench = Path.Combine(AppDataFolder, "benchmarks.json");
            var target = Path.Combine(PortableFolder, "benchmarks.json");
            if (File.Exists(bench) && !File.Exists(target)) File.Copy(bench, target);
            Save();
            return true;
        }
        catch { return false; }
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }
}

/// <summary>Stable, anonymous id of this computer (hash of the Windows MachineGuid / Linux machine-id).</summary>
public static class MachineId
{
    private static string? _value;
    public static string Value => _value ??= Compute();

    private static string Compute()
    {
        string? raw = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                raw = k?.GetValue("MachineGuid") as string;
            }
            else if (File.Exists("/etc/machine-id")) raw = File.ReadAllText("/etc/machine-id").Trim();
        }
        catch { }
        raw ??= Environment.MachineName;
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("rigcheck|" + raw));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
