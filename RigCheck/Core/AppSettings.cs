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

    private static string FilePath
    {
        get
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(dir)) dir = Path.GetTempPath();
            return Path.Combine(dir, "RigCheck", "settings.json");
        }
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
