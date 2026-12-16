using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RigCheck.Core.Checks;

public enum WheaKind { Cpu, Memory, Pcie, Fatal, Other }

/// <summary>A WHEA hardware error event ("Windows Hardware Error Architecture").</summary>
public sealed record WheaEvent(DateTime Time, int Id, WheaKind Kind, string Component, string Message)
{
    /// <summary>CPU / memory / fatal errors under load indicate instability; PCIe corrected errors are a warning.</summary>
    public bool IsInstability => Kind is WheaKind.Cpu or WheaKind.Memory or WheaKind.Fatal;

    public string KindText => Kind switch
    {
        WheaKind.Cpu => "Prozessor (Machine Check)",
        WheaKind.Memory => "Arbeitsspeicher",
        WheaKind.Pcie => "PCI Express",
        WheaKind.Fatal => "Schwerer Hardwarefehler",
        _ => "Hardware",
    };
}

public sealed record CrashEvent(DateTime Time, string Kind, string Detail);

/// <summary>Reads hardware errors and crash traces from the Windows event log.</summary>
public static class EventLogs
{
    /// <summary>Developer switch (env RIGCHECK_INJECT_WHEA=1): simulates a WHEA error ~20 s into each GPU/CPU step.</summary>
    public static readonly bool InjectWhea = Environment.GetEnvironmentVariable("RIGCHECK_INJECT_WHEA") == "1";

    private static string IsoUtc(DateTime t) => t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    public static List<WheaEvent> Whea(DateTime since, int max = 200)
    {
        var list = new List<WheaEvent>();
        if (!OperatingSystem.IsWindows()) return list;
        string xpath = $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and TimeCreated[@SystemTime>='{IsoUtc(since)}']]]";
        foreach (var (time, id, msg) in Query(xpath, max))
        {
            string comp = Regex.Match(msg, @"(?:Component|Komponente)\s*:\s*(.+)", RegexOptions.IgnoreCase).Groups[1].Value.Trim();
            WheaKind kind;
            string c = (comp + " " + msg).ToLowerInvariant();
            if (id is 18 or 1 or 20 || c.Contains("fatal") || c.Contains("schwerwiegend")) kind = WheaKind.Fatal;
            else if (comp.Contains("PCI", StringComparison.OrdinalIgnoreCase)) kind = WheaKind.Pcie;
            else if (comp.Contains("Memory", StringComparison.OrdinalIgnoreCase) || comp.Contains("Speicher", StringComparison.OrdinalIgnoreCase)) kind = WheaKind.Memory;
            else if (comp.Contains("Processor", StringComparison.OrdinalIgnoreCase) || comp.Contains("Prozessor", StringComparison.OrdinalIgnoreCase)) kind = WheaKind.Cpu;
            else kind = id switch { 17 => WheaKind.Pcie, 19 => WheaKind.Cpu, 46 or 47 => WheaKind.Memory, _ => WheaKind.Other };
            string first = msg.Split('\n', 2)[0].Trim();
            list.Add(new WheaEvent(time, id, kind, comp.Length > 0 ? comp : $"Ereignis {id}", first.Length > 160 ? first[..160] : first));
        }
        return list;
    }

    /// <summary>Unexpected shutdowns (Kernel-Power 41) and blue screens (BugCheck 1001) since the given time.</summary>
    public static List<CrashEvent> Crashes(DateTime since, int max = 50)
    {
        var list = new List<CrashEvent>();
        if (!OperatingSystem.IsWindows()) return list;
        string t = IsoUtc(since);
        foreach (var (time, _, _) in Query($"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41) and TimeCreated[@SystemTime>='{t}']]]", max))
            list.Add(new CrashEvent(time, "Unerwartet ausgeschaltet / neu gestartet", "Kernel-Power 41"));
        foreach (var (time, _, msg) in Query($"*[System[Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and (EventID=1001) and TimeCreated[@SystemTime>='{t}']]]", max))
        {
            var code = Regex.Match(msg, @"0x[0-9a-fA-F]{8}").Value;
            list.Add(new CrashEvent(time, "Bluescreen", code.Length > 0 ? $"Stopcode {code}" : "BugCheck"));
        }
        return list.OrderByDescending(c => c.Time).ToList();
    }

    /// <summary>"Display driver … stopped responding and has successfully recovered" (Display 4101 = GPU timeout without blue screen).</summary>
    public static List<(DateTime, string)> DisplayResets(DateTime since, int max = 100)
    {
        var list = new List<(DateTime, string)>();
        if (!OperatingSystem.IsWindows()) return list;
        foreach (var (time, _, msg) in Query($"*[System[Provider[@Name='Display'] and (EventID=4101) and TimeCreated[@SystemTime>='{IsoUtc(since)}']]]", max))
            list.Add((time, DisplayDriver(msg)));
        return list;
    }

    public static string DisplayDriver(string msg)
    {
        var m = Regex.Match(msg, @"(?:driver|treiber)\s+(\S+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "Grafiktreiber";
    }

    private static List<(DateTime time, int id, string message)> Query(string xpath, int max)
    {
        var list = new List<(DateTime, int, string)>();
        try
        {
            var q = new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true };
            using var reader = new EventLogReader(q);
            for (EventRecord? r = reader.ReadEvent(); r != null && list.Count < max; r = reader.ReadEvent())
            {
                using (r)
                {
                    string msg = "";
                    try { msg = r.FormatDescription() ?? ""; } catch { }
                    list.Add((r.TimeCreated ?? DateTime.Now, r.Id, msg));
                }
            }
        }
        catch { }
        return list;
    }
}
