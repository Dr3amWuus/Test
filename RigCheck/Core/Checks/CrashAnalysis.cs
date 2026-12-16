using System.Globalization;
using System.Text.RegularExpressions;

namespace RigCheck.Core.Checks;

public enum CrashCause { Gpu, Ram, Driver, Cpu, Hardware, Storage, Power, Windows, Unknown }

/// <summary>Meaning of a Windows stop code in plain German.</summary>
public sealed record StopCode(uint Code, string Name, CrashCause Cause, string Meaning)
{
    public string Hex => $"0x{Code:X8}";
    public string Short => $"0x{Code:X}";
}

/// <summary>All crashes of one stop code.</summary>
public sealed record CrashGroup(StopCode Code, List<DateTime> Times)
{
    public int Count => Times.Count;
    public DateTime Last => Times.Max();
}

public sealed class CrashReport
{
    public bool Supported { get; init; } = true;
    public int Days { get; init; }
    public List<CrashEvent> Bluescreens { get; init; } = new();
    /// <summary>Kernel-Power 41 without a blue screen around the same time: power cut, reset button, PSU or hard freeze.</summary>
    public List<DateTime> PowerLosses { get; init; } = new();
    /// <summary>"Display driver stopped responding and has recovered" (Display 4101) – driver name → times.</summary>
    public List<(DateTime Time, string Driver)> DriverResets { get; init; } = new();
    public List<WheaEvent> Whea { get; init; } = new();
    public List<CrashGroup> Groups { get; init; } = new();
    public int MinidumpCount { get; init; }

    public bool Any => Bluescreens.Count + PowerLosses.Count + DriverResets.Count + Whea.Count(w => w.Kind != WheaKind.Pcie) > 0;

    /// <summary>Most likely cause over all events (null if nothing happened).</summary>
    public CrashCause? MainCause
    {
        get
        {
            var score = new Dictionary<CrashCause, int>();
            void Add(CrashCause c, int n) { if (n > 0) score[c] = score.GetValueOrDefault(c) + n; }
            foreach (var g in Groups) Add(g.Code.Cause, g.Count * 3);
            Add(CrashCause.Gpu, DriverResets.Count * 2);
            Add(CrashCause.Hardware, Whea.Count(w => w.IsInstability) * 2);
            Add(CrashCause.Power, PowerLosses.Count);
            return score.Count == 0 ? null : score.OrderByDescending(kv => kv.Value).First().Key;
        }
    }

    public static string CauseText(CrashCause c) => c switch
    {
        CrashCause.Gpu => "Grafikkarte / Grafiktreiber",
        CrashCause.Ram => "Arbeitsspeicher (oder Treiber)",
        CrashCause.Driver => "Fehlerhafter Treiber",
        CrashCause.Cpu => "Prozessor (Übertaktung / Spannung)",
        CrashCause.Hardware => "Hardwarefehler (CPU, RAM, Mainboard)",
        CrashCause.Storage => "SSD / Festplatte",
        CrashCause.Power => "Stromversorgung (Netzteil, Kabel, Stromausfall)",
        CrashCause.Windows => "Windows-Systemdateien",
        _ => "Unklar",
    };

    public static string Advice(CrashCause c) => c switch
    {
        CrashCause.Gpu => "Grafiktreiber sauber neu installieren (DDU im abgesicherten Modus, dann aktuellen Treiber), GPU-Übertaktung/Undervolt zurücksetzen, PCIe-Stromkabel prüfen (keine Y-Splitter), mit dem GPU- und VRAM-Test prüfen, Netzteil-Leistung kontrollieren.",
        CrashCause.Ram => "RAM-Test laufen lassen, XMP/EXPO testweise aus, RAM einzeln testen, BIOS aktualisieren.",
        CrashCause.Driver => "Treiber prüfen (Reiter Treiber) – vor allem Grafik, Netzwerk/WLAN, Audio und Chipsatz aktualisieren; zuletzt installierte Programme/Treiber prüfen.",
        CrashCause.Cpu => "CPU-Übertaktung, PBO/Curve Optimizer bzw. Undervolt zurücknehmen, BIOS aktualisieren, CPU-Test laufen lassen.",
        CrashCause.Hardware => "Übertaktung/XMP/EXPO zurücksetzen, BIOS aktualisieren, CPU- und RAM-Test laufen lassen; bleibt es, Bauteile einzeln tauschen.",
        CrashCause.Storage => "SMART-Werte prüfen (Reiter System), SSD-Firmware aktualisieren, Kabel/M.2-Sitz prüfen, Datenträgertest laufen lassen.",
        CrashCause.Power => "Netzteil und Stromkabel prüfen, Steckdosenleiste/Stromausfall ausschließen, Kombi-Test (CPU+GPU) zur Lastprüfung laufen lassen. Ohne Bluescreen kann es auch ein komplettes Einfrieren mit Reset gewesen sein.",
        CrashCause.Windows => "„sfc /scannow“ und „DISM /Online /Cleanup-Image /RestoreHealth“ ausführen, SSD prüfen.",
        _ => "Minidump mit WinDbg / BlueScreenView auswerten.",
    };
}

/// <summary>Explains blue screens and crashes from the Windows event log.</summary>
public static class CrashAnalysis
{
    private static readonly StopCode[] Table =
    {
        new(0x0A, "IRQL_NOT_LESS_OR_EQUAL", CrashCause.Driver, "Ein Treiber hat auf unerlaubten Speicher zugegriffen – meist Treiber, manchmal instabiler RAM."),
        new(0x19, "BAD_POOL_HEADER", CrashCause.Driver, "Beschädigte Speicherverwaltung – meist Treiber, seltener RAM."),
        new(0x1A, "MEMORY_MANAGEMENT", CrashCause.Ram, "Fehler in der Speicherverwaltung – sehr oft instabiler oder defekter Arbeitsspeicher (XMP/EXPO)."),
        new(0x1E, "KMODE_EXCEPTION_NOT_HANDLED", CrashCause.Driver, "Ein Treiber ist abgestürzt."),
        new(0x24, "NTFS_FILE_SYSTEM", CrashCause.Storage, "Fehler im Dateisystem – Datenträger oder Kabel prüfen."),
        new(0x3B, "SYSTEM_SERVICE_EXCEPTION", CrashCause.Driver, "Fehler in einem Systemdienst – meist Treiber (oft Grafik), manchmal RAM."),
        new(0x4E, "PFN_LIST_CORRUPT", CrashCause.Ram, "Speicherverwaltung beschädigt – typisch für RAM-Fehler."),
        new(0x50, "PAGE_FAULT_IN_NONPAGED_AREA", CrashCause.Ram, "Zugriff auf ungültigen Speicher – RAM oder Treiber."),
        new(0x7A, "KERNEL_DATA_INPAGE_ERROR", CrashCause.Storage, "Daten konnten nicht von der SSD/HDD gelesen werden – Laufwerk, Kabel oder RAM."),
        new(0x7E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", CrashCause.Driver, "Ein Treiber-Thread ist abgestürzt."),
        new(0x7F, "UNEXPECTED_KERNEL_MODE_TRAP", CrashCause.Hardware, "Prozessor hat einen schweren Fehler gemeldet – Übertaktung, RAM oder Hardware."),
        new(0x80, "NMI_HARDWARE_FAILURE", CrashCause.Hardware, "Hardware hat einen nicht behebbaren Fehler gemeldet."),
        new(0x9F, "DRIVER_POWER_STATE_FAILURE", CrashCause.Driver, "Ein Treiber hängt beim Energiesparen / Aufwachen."),
        new(0xC2, "BAD_POOL_CALLER", CrashCause.Driver, "Ein Treiber hat Speicher falsch angefordert."),
        new(0xD1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL", CrashCause.Driver, "Treiberfehler – häufig Netzwerk/WLAN, Grafik oder Virenscanner."),
        new(0xEF, "CRITICAL_PROCESS_DIED", CrashCause.Windows, "Ein wichtiger Windows-Prozess ist beendet worden – Systemdateien oder Datenträger."),
        new(0xF4, "CRITICAL_OBJECT_TERMINATION", CrashCause.Storage, "Wichtiger Prozess beendet – oft Datenträger- oder Kabelproblem."),
        new(0x101, "CLOCK_WATCHDOG_TIMEOUT", CrashCause.Cpu, "Ein CPU-Kern antwortet nicht mehr – typisch für zu starke Übertaktung/Undervolt oder zu wenig Spannung."),
        new(0x10E, "VIDEO_MEMORY_MANAGEMENT_INTERNAL", CrashCause.Gpu, "Fehler im Grafikspeicher – Grafiktreiber oder VRAM."),
        new(0x113, "VIDEO_DXGKRNL_FATAL_ERROR", CrashCause.Gpu, "Fehler im DirectX-Grafikkern – Grafiktreiber."),
        new(0x116, "VIDEO_TDR_FAILURE", CrashCause.Gpu, "Die Grafikkarte hat nicht mehr reagiert und konnte nicht neu gestartet werden – Grafiktreiber, GPU-Übertaktung, Stromversorgung der Karte oder defekte Grafikkarte."),
        new(0x117, "VIDEO_TDR_TIMEOUT_DETECTED", CrashCause.Gpu, "Die Grafikkarte hat zu lange nicht reagiert – Grafiktreiber oder GPU."),
        new(0x119, "VIDEO_SCHEDULER_INTERNAL_ERROR", CrashCause.Gpu, "Fehler bei der Aufgabenverteilung der Grafikkarte – Grafiktreiber oder GPU."),
        new(0x124, "WHEA_UNCORRECTABLE_ERROR", CrashCause.Hardware, "Die Hardware selbst hat einen schweren Fehler gemeldet – CPU, RAM, Mainboard, oft Übertaktung/EXPO oder zu wenig Spannung."),
        new(0x133, "DPC_WATCHDOG_VIOLATION", CrashCause.Driver, "Ein Treiber hat das System zu lange blockiert – Treiber oder SSD-Firmware."),
        new(0x139, "KERNEL_SECURITY_CHECK_FAILURE", CrashCause.Driver, "Beschädigte Datenstruktur – Treiber oder RAM."),
        new(0x154, "UNEXPECTED_STORE_EXCEPTION", CrashCause.Storage, "Fehler beim Speicherzugriff – SSD/Festplatte prüfen."),
        new(0x1C4, "DRIVER_VERIFIER_DETECTED_VIOLATION", CrashCause.Driver, "Treiberprüfung hat einen Fehler gefunden."),
    };

    public static StopCode Lookup(uint code)
    {
        uint c = code & ~0x10000000u; // 0x1000007E = 0x7E with extended parameters
        return Table.FirstOrDefault(t => t.Code == c && t.Meaning.Length > 0) ?? new StopCode(c, "unbekannt", CrashCause.Unknown, "Ohne Eintrag in der Liste – Minidump auswerten.");
    }

    public static uint? ParseCode(string? detail)
    {
        var m = Regex.Match(detail ?? "", @"0x([0-9a-fA-F]{1,8})\b");
        return m.Success && uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) ? v : null;
    }

    public static string MinidumpFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");

    public static CrashReport Analyze(int days = 90)
    {
        if (SystemCheck.Demo) return Build(DemoCrashes(), new() { (DateTime.Now.AddDays(-2).AddHours(-3), "nvlddmkm") }, new(), days, 4);
        if (!OperatingSystem.IsWindows()) return new CrashReport { Supported = false, Days = days };
        var since = DateTime.Now.AddDays(-days);
        int dumps = 0;
        try { if (Directory.Exists(MinidumpFolder)) dumps = Directory.GetFiles(MinidumpFolder, "*.dmp").Length; } catch { }
        return Build(EventLogs.Crashes(since, 200), EventLogs.DisplayResets(since), EventLogs.Whea(since), days, dumps);
    }

    /// <summary>Groups and correlates the raw events (testable without Windows).</summary>
    public static CrashReport Build(List<CrashEvent> crashes, List<(DateTime, string)> resets, List<WheaEvent> whea, int days, int dumps = 0)
    {
        var bsod = crashes.Where(c => c.Kind == "Bluescreen").OrderByDescending(c => c.Time).ToList();
        // Kernel-Power 41 is logged at the next boot, the BugCheck report too → same reboot if within 10 minutes
        var power = crashes.Where(c => c.Kind != "Bluescreen" && !bsod.Any(b => Math.Abs((b.Time - c.Time).TotalMinutes) < 10))
                           .Select(c => c.Time).OrderByDescending(t => t).ToList();
        var groups = bsod.GroupBy(b => ParseCode(b.Detail) is uint v ? Lookup(v).Code : 0u)
            .Select(g => new CrashGroup(g.Key == 0 ? new StopCode(0, "unbekannt", CrashCause.Unknown, "Kein Stopcode im Ereignis gefunden.") : Lookup(g.Key), g.Select(x => x.Time).ToList()))
            .OrderByDescending(g => g.Count).ThenByDescending(g => g.Last).ToList();
        return new CrashReport
        {
            Days = days, Bluescreens = bsod, PowerLosses = power, Groups = groups, MinidumpCount = dumps,
            DriverResets = resets.OrderByDescending(r => r.Item1).ToList(), Whea = whea,
        };
    }

    /// <summary>Short text for the assessment ("4× 0x116 VIDEO_TDR_FAILURE – Grafikkarte / Grafiktreiber").</summary>
    public static string Describe(IEnumerable<CrashEvent> bluescreens) => string.Join("; ",
        Build(bluescreens.ToList(), new(), new(), 0).Groups.Select(g => $"{g.Count}× {g.Code.Short} {g.Code.Name} ({CrashReport.CauseText(g.Code.Cause)}, zuletzt {g.Last:dd.MM.})"));

    private static List<CrashEvent> DemoCrashes()
    {
        var n = DateTime.Now;
        return new()
        {
            new(n.AddDays(-1).AddHours(-2), "Bluescreen", "Stopcode 0x00000116"), new(n.AddDays(-1).AddHours(-2).AddSeconds(20), "Unerwartet ausgeschaltet / neu gestartet", "Kernel-Power 41"),
            new(n.AddDays(-4), "Bluescreen", "Stopcode 0x00000116"), new(n.AddDays(-4).AddSeconds(15), "Unerwartet ausgeschaltet / neu gestartet", "Kernel-Power 41"),
            new(n.AddDays(-9), "Bluescreen", "Stopcode 0x00000116"),
            new(n.AddDays(-12), "Bluescreen", "Stopcode 0x0000003b"),
            new(n.AddDays(-20), "Unerwartet ausgeschaltet / neu gestartet", "Kernel-Power 41"),
        };
    }
}
