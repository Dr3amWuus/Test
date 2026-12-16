// Shared between RigCheck (client) and RigCheckHub (server) – the hub links this file.
namespace RigCheck.Remote;

/// <summary>Status report a RigCheck PC sends to the hub every few seconds.</summary>
public sealed class HubStatus
{
    public string PcId { get; set; } = "";
    public string PcName { get; set; } = "";
    public string? Customer { get; set; }
    public string AppVersion { get; set; } = "";
    public HubSystem? System { get; set; }
    public HubRun? Run { get; set; }
    public HubSensors Sensors { get; set; } = new();
    /// <summary>Last lines of the test protocol.</summary>
    public List<string> Log { get; set; } = new();
    public string? SensorHint { get; set; }
    /// <summary>IPv4 addresses of the PC (LAN / VPN).</summary>
    public List<string> Ips { get; set; } = new();
    /// <summary>What can be started remotely on this PC.</summary>
    public HubCaps? Caps { get; set; }
}

public sealed class HubCaps
{
    public List<HubOption> Presets { get; set; } = new();
    public List<HubOption> Tests { get; set; } = new();
    public string? Gpu { get; set; }
}

public sealed class HubOption
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>Estimated duration (presets) or default minutes × 60 (timed tests); 0 = ends by itself.</summary>
    public double Seconds { get; set; }
    public bool Timed { get; set; }
}

public sealed class HubFinding
{
    /// <summary>ok | info | warning | critical</summary>
    public string Severity { get; set; } = "ok";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Detail { get; set; }
}

public sealed class HubSystem
{
    public string? Cpu { get; set; }
    public string? Gpu { get; set; }
    public string? Ram { get; set; }
    public string? Os { get; set; }
    public string? Board { get; set; }
}

public sealed class HubRun
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool IsCompleteCheck { get; set; }
    public bool Running { get; set; }
    /// <summary>running | passed | notes | failed | aborted</summary>
    public string Result { get; set; } = "running";
    public string ResultText { get; set; } = "";
    public double Progress { get; set; }
    public double ElapsedSec { get; set; }
    public double RemainingSec { get; set; }
    public int StepIndex { get; set; }
    public string? StepName { get; set; }
    public bool InPause { get; set; }
    public long Errors { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public double? CpuTempMax { get; set; }
    public double? GpuTempMax { get; set; }
    public List<HubStep> Steps { get; set; } = new();
    /// <summary>Traffic light after the run: green | yellow | red | grey (null while running).</summary>
    public string? Verdict { get; set; }
    public string? VerdictText { get; set; }
    public List<HubFinding> Findings { get; set; } = new();
}

public sealed class HubStep
{
    public string Name { get; set; } = "";
    /// <summary>pending | running | done | skipped</summary>
    public string State { get; set; } = "pending";
    public string? Result { get; set; }
    public bool Failed { get; set; }
    public double PlannedSec { get; set; }
    public long Errors { get; set; }
    public double? CpuTempMax { get; set; }
    public double? GpuTempMax { get; set; }
}

public sealed class HubSensors
{
    public double? CpuTemp { get; set; }
    public double? CpuPower { get; set; }
    public double? CpuClock { get; set; }
    public double? CpuLoad { get; set; }
    public double? GpuTemp { get; set; }
    public double? GpuHotspot { get; set; }
    public double? GpuPower { get; set; }
    public double? GpuLoad { get; set; }
    public double? RamLoad { get; set; }
}

/// <summary>Hub answer to a status report: commands queued from the phone.</summary>
public sealed class HubReply
{
    public string HubName { get; set; } = "RigCheck Hub";
    public List<HubCommand> Commands { get; set; } = new();
}

public sealed class HubCommand
{
    public string Id { get; set; } = "";
    /// <summary>stop | start</summary>
    public string Type { get; set; } = "";
    /// <summary>Start: quick | standard | thorough | custom (= as configured on the PC). Ignored if <see cref="Test"/> is set.</summary>
    public string? Preset { get; set; }
    /// <summary>Start a single test instead of the complete check (key of a complete-check step, e.g. "cpu", "gpu3d").</summary>
    public string? Test { get; set; }
    public int? Minutes { get; set; }
    public string? Customer { get; set; }
    public string? Notes { get; set; }
}

public static class HubProtocol
{
    public const string TokenHeader = "X-RigCheck-Token";
    public const int Version = 1;
}

/// <summary>One benchmark result, stored by the hub (and locally) to compare PCs with the same hardware.</summary>
public sealed class BenchmarkSample
{
    /// <summary>cpu | gpu</summary>
    public string Kind { get; set; } = "";
    public string Model { get; set; } = "";
    public double Score { get; set; }
    public string RunId { get; set; } = "";
    public string PcId { get; set; } = "";
    public string PcName { get; set; } = "";
    public string? Customer { get; set; }
    public string? Extra { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;
}

public sealed class BenchmarkComparison
{
    /// <summary>Number of other results for the same model.</summary>
    public int Count { get; set; }
    public double Median { get; set; }
    public double Best { get; set; }
    /// <summary>Score / median.</summary>
    public double Ratio { get; set; }
}

public static class BenchmarkMath
{
    /// <summary>Valid benchmark kinds: "cpu", "gpu", "cinebench-&lt;version&gt;" (e.g. cinebench-2024).</summary>
    public static bool ValidKind(string? kind) => kind is "cpu" or "gpu" || (kind != null && System.Text.RegularExpressions.Regex.IsMatch(kind, "^cinebench-(r\\d{2}|20\\d{2}|)$"));

    /// <summary>"cinebench-2024" → "2024", "cinebench-r23" → "R23".</summary>
    public static string KindVersion(string kind) => kind.StartsWith("cinebench-") ? kind["cinebench-".Length..].ToUpperInvariant() : "";

    public static string NormalizeModel(string model)
    {
        var s = model.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Replace(" CPU", "");
        int at = s.IndexOf(" @ ", StringComparison.Ordinal);
        if (at > 0) s = s[..at];
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+(\d+-Core|\d+-Kern) Processor$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
    }

    /// <summary>Compares a new result with earlier results of the same kind/model (excluding the same run).</summary>
    public static BenchmarkComparison Compare(IEnumerable<BenchmarkSample> all, BenchmarkSample s)
    {
        var others = all.Where(x => x.Kind == s.Kind && NormalizeModel(x.Model) == NormalizeModel(s.Model) && x.RunId != s.RunId && x.Score > 0)
                        .Select(x => x.Score).OrderBy(x => x).ToList();
        if (others.Count == 0) return new BenchmarkComparison();
        double median = others.Count % 2 == 1 ? others[others.Count / 2] : (others[others.Count / 2 - 1] + others[others.Count / 2]) / 2;
        return new BenchmarkComparison { Count = others.Count, Median = median, Best = others[^1], Ratio = median > 0 ? s.Score / median : 0 };
    }
}

/// <summary>One part with serial number (parts list of a PC).</summary>
public sealed class HubPart
{
    public string Kind { get; set; } = "";
    public string Model { get; set; } = "";
    public string? Serial { get; set; }
    public string? Details { get; set; }
}

/// <summary>A finished test as kept in the hub's workshop history ("Werkstatt"). Sent after every run and for older runs from the "Verlauf" folder.</summary>
public sealed class HubRunRecord
{
    public string Id { get; set; } = "";
    /// <summary>Stable hardware id of the tested PC (same PC = same id, also after renaming).</summary>
    public string PcId { get; set; } = "";
    public string PcName { get; set; } = "";
    public string Customer { get; set; } = "";
    public string Title { get; set; } = "";
    public bool CompleteCheck { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    /// <summary>green | yellow | red | grey</summary>
    public string Verdict { get; set; } = "";
    public string VerdictText { get; set; } = "";
    public Dictionary<string, double> Metrics { get; set; } = new();
    public List<HubStep> Steps { get; set; } = new();
    public List<HubFinding> Findings { get; set; } = new();
    public HubSystem? System { get; set; }
    public List<HubPart> Parts { get; set; } = new();
    public string? AppVersion { get; set; }
}
