using System.Management;
using System.Text.RegularExpressions;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;

namespace RigCheck.Core.Checks;

public sealed record RamModule(string Slot, string Bank, double Gb, string Manufacturer, string PartNumber, int ConfiguredMts, int JedecMts, int RatedMts, int DdrGen)
{
    /// <summary>Channel key, e.g. "A" or "0A" (controller + channel) – null if the slot name is unknown.</summary>
    public string? Channel
    {
        get
        {
            foreach (var s in new[] { Slot, Bank })
            {
                var m = Regex.Match(s, @"Controller\s*(\d+).*?Channel\s*([A-H])", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant();
                m = Regex.Match(s, @"Channel\s*([A-H])", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
                m = Regex.Match(s, @"(?:DIMM|DDR\d?)[\s_-]*([A-H])\s*\d", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
                m = Regex.Match(s.Trim(), @"^([A-H])\d$", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
            }
            return null;
        }
    }

    public string Text => $"{Slot}: {Gb:0} GB {Manufacturer} {PartNumber} @ {ConfiguredMts} MT/s".Replace("  ", " ");
}

/// <summary>Configuration check of the PC: RAM, PCIe, drivers, Windows, BIOS, drives, past hardware errors.</summary>
public sealed class SystemCheckResult
{
    public DateTime Time { get; init; } = DateTime.Now;
    public List<RamModule> Ram { get; init; } = new();
    public int RamSlots { get; set; }
    public List<PcieInfo> Pcie { get; init; } = new();
    public List<DriveHealthInfo> Drives { get; init; } = new();
    public string? BiosVersion { get; set; }
    public DateTime? BiosDate { get; set; }
    /// <summary>All display adapters (dedicated and integrated) with their driver.</summary>
    public List<GpuAdapter> GpuDrivers { get; init; } = new();
    /// <summary>Devices whose driver does not work (Device Manager error code).</summary>
    public List<DeviceProblem> MissingDrivers { get; init; } = new();
    /// <summary>CPU name – used to recognise the integrated graphics of the CPU.</summary>
    public string CpuName { get; set; } = "";
    public bool? WindowsActivated { get; set; }
    public bool? SecureBoot { get; set; }
    public string? Tpm { get; set; }
    public double? SystemDriveFreePercent { get; set; }
    public List<WheaEvent> RecentWhea { get; init; } = new();
    public List<CrashEvent> RecentCrashes { get; init; } = new();
    /// <summary>Driver overview (reiter "Treiber & Abstürze"); its chipset/audio/network hints also go into the assessment.</summary>
    public DriverReport? Drivers { get; set; }
    /// <summary>Blue screens / crashes of the last 90 days, explained.</summary>
    public CrashReport? Crashes { get; set; }
    public bool Supported { get; init; } = true;

    /// <summary>Findings of the configuration (without the stress test part).</summary>
    public List<Finding> Findings()
    {
        var f = new List<Finding>();
        if (!Supported) return f;

        // ---- RAM ----
        if (Ram.Count > 0)
        {
            var speed = Ram.Min(m => m.ConfiguredMts);
            int rated = Ram.Max(m => m.RatedMts);
            int jedec = Ram.Max(m => m.JedecMts);
            int gen = Ram.Max(m => m.DdrGen);
            string cfg = $"{Ram.Count}× {string.Join(" + ", Ram.GroupBy(m => m.Gb).Select(g => $"{g.Key:0} GB"))} @ {speed} MT/s";
            if (speed <= 0) { } // speed not reported (e.g. virtual machine)
            else if (rated > speed + 100)
                f.Add(new Finding(Severity.Warning, "Arbeitsspeicher", $"RAM läuft mit {speed} statt {rated} MT/s",
                    "Laut Modulbezeichnung schafft der RAM mehr. Im BIOS das XMP-/EXPO-Profil aktivieren (danach erneut testen)."));
            else if (jedec > speed + 100)
                f.Add(new Finding(Severity.Warning, "Arbeitsspeicher", $"RAM läuft unter Standardtakt ({speed} statt {jedec} MT/s)", "BIOS-Einstellungen zum Speichertakt prüfen."));
            else if (rated == 0 && ((gen == 4 && speed <= 2666) || (gen == 5 && speed <= 4800)))
                f.Add(new Finding(Severity.Info, "Arbeitsspeicher", $"RAM läuft mit Standardtakt ({speed} MT/s)", "Falls die Module für mehr ausgelegt sind: XMP/EXPO im BIOS aktivieren."));
            else
                f.Add(new Finding(Severity.Ok, "Arbeitsspeicher", $"RAM-Takt: {speed} MT/s{(rated > 0 ? " (wie spezifiziert)" : "")}", cfg));

            var channels = Ram.Select(m => m.Channel).ToList();
            if (Ram.Count == 1)
                f.Add(new Finding(Severity.Warning, "Arbeitsspeicher", "Nur ein RAM-Modul – Single-Channel",
                    "Mit zwei gleichen Modulen (Dual-Channel) ist der Speicher fast doppelt so schnell – wichtig vor allem bei integrierter Grafik und für Spiele."));
            else if (channels.All(c => c != null) && channels.Distinct().Count() == 1)
                f.Add(new Finding(Severity.Warning, "Arbeitsspeicher", "Alle RAM-Module im selben Kanal – kein Dual-Channel",
                    $"Steckplätze: {string.Join(", ", Ram.Select(m => m.Slot))}. Laut Mainboard-Handbuch umstecken (meist A2 + B2)."));
            else
            {
                f.Add(new Finding(Severity.Ok, "Arbeitsspeicher", channels.All(c => c != null) ? $"Mehrkanal-Betrieb ({channels.Distinct().Count()} Kanäle)" : "Mehrere RAM-Module verbaut", string.Join(", ", Ram.Select(m => m.Slot))));
                if (Ram.Count == 2 && RamSlots == 4 && Ram.All(m => Regex.IsMatch(m.Slot, @"[A-H]\s*1$", RegexOptions.IgnoreCase)))
                    f.Add(new Finding(Severity.Info, "Arbeitsspeicher", "RAM steckt in A1/B1",
                        "Bei 2 Modulen empfehlen die meisten Hersteller A2 + B2 (bessere Signalqualität) – bitte im Handbuch prüfen."));
            }
            if (Ram.All(m => !string.IsNullOrWhiteSpace(m.PartNumber)) && Ram.Select(m => (m.PartNumber.Trim(), m.Gb)).Distinct().Count() > 1)
                f.Add(new Finding(Severity.Info, "Arbeitsspeicher", "Unterschiedliche RAM-Module gemischt",
                    "Gemischte Module sind eine häufige Ursache für Instabilität mit XMP/EXPO."));
        }

        // ---- PCIe ----
        foreach (var p in Pcie.Where(p => p.Kind == "GPU"))
        {
            if (p.CurWidth < p.MaxWidth)
                f.Add(new Finding(Severity.Warning, "Grafikkarte", $"Grafikkarte nur mit x{p.CurWidth} statt x{p.MaxWidth} angebunden",
                    $"{p.Name}: {p.Text} (möglich: {p.MaxText}). Richtiger Slot? Teilt sich der Slot Lanes mit M.2/zweitem Slot? Karte richtig eingesteckt?"));
            else if (p.CurGen < p.MaxGen && p.MeasuredUnderLoad)
                f.Add(new Finding(Severity.Warning, "Grafikkarte", $"Grafikkarte läuft nur mit PCIe {PcieInfo.Gen(p.CurGen)} statt {PcieInfo.Gen(p.MaxGen)}",
                    $"{p.Name}: {p.Text} (möglich: {p.MaxText}). Häufige Ursachen: Riser-Kabel, BIOS-Einstellung (PCIe-Generation), Slot."));
            else
                f.Add(new Finding(Severity.Ok, "Grafikkarte", $"PCIe-Anbindung: {(p.MeasuredUnderLoad ? p.Text : $"x{p.CurWidth} (möglich {p.MaxText})")}", p.Name));
        }

        // ---- graphics drivers: judged over ALL adapters ----
        string cpuVendor = CpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase) || CpuName.Contains("Ryzen", StringComparison.OrdinalIgnoreCase) ? "AMD"
            : CpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel" : "";
        var working = GpuDrivers.Where(a => a.HasVendorDriver).ToList();
        var broken = GpuDrivers.Where(a => a.NeedsDriver).ToList();
        if (working.Count == 0 && broken.Count > 0)
            f.Add(new Finding(Severity.Warning, "Grafikkarte", "Kein Grafiktreiber installiert",
                // without any working adapter it cannot be told which one is the iGPU → describe them neutrally
                $"{string.Join(", ", broken.Select(b => b.Describe("")))} – Treiber von NVIDIA/AMD/Intel installieren."));
        else
            foreach (var b in broken)
            {
                if (b.IsIntegrated(cpuVendor))
                    f.Add(new Finding(Severity.Info, "Grafikkarte",
                        "Integrierte Grafik ohne Treiber – im BIOS deaktivieren oder Herstellertreiber installieren (bei dedizierter GPU unkritisch).",
                        $"Gerät: {b.Describe(cpuVendor)}. Die Grafikkarte {string.Join(", ", working.Select(w => w.Name))} läuft mit Herstellertreiber."));
                else
                    f.Add(new Finding(Severity.Warning, "Grafikkarte", $"Grafikadapter ohne funktionierenden Treiber: {b.Name}",
                        $"{b.Describe(cpuVendor)} – Treiber des Herstellers installieren bzw. Gerät im Geräte-Manager prüfen."));
            }
        foreach (var a in working)
        {
            if (a.Date is DateTime d && d < DateTime.Now.AddMonths(-12) && d.Year > 2010)
                f.Add(new Finding(Severity.Info, "Grafikkarte", $"Grafiktreiber älter als ein Jahr ({d:MM/yyyy})", $"{a.Name}: {a.Version}"));
            else
                f.Add(new Finding(Severity.Ok, "Grafikkarte", $"Grafiktreiber {a.Version}{(a.Date is DateTime dd ? $" vom {dd:dd.MM.yyyy}" : "")}", a.Name));
        }

        // ---- other devices without driver (graphics adapters are judged above) ----
        var devices = MissingDrivers.Where(m => !GpuDrivers.Any(g => g.NeedsDriver && g.PnpId.Length > 0 && string.Equals(g.PnpId, m.DeviceId, StringComparison.OrdinalIgnoreCase))
                                                && !(m.PnpClass == "Display" && broken.Count > 0)).ToList();
        if (devices.Count > 0)
            f.Add(new Finding(Severity.Warning, "Windows", $"{devices.Count} Gerät(e) ohne funktionierenden Treiber",
                string.Join(", ", devices.Take(8).Select(m => m.Describe()))));
        else f.Add(new Finding(Severity.Ok, "Windows", broken.Count > 0 ? "Alle übrigen Geräte mit Treiber" : "Alle Geräte mit Treiber"));
        if (WindowsActivated == false) f.Add(new Finding(Severity.Warning, "Windows", "Windows ist nicht aktiviert"));
        else if (WindowsActivated == true) f.Add(new Finding(Severity.Ok, "Windows", "Windows ist aktiviert"));
        if (SecureBoot == false) f.Add(new Finding(Severity.Info, "Windows", "Secure Boot ist aus", "Für Windows 11 und einige Spiele (Anti-Cheat) empfohlen."));
        if (Tpm == null && OperatingSystem.IsWindows()) f.Add(new Finding(Severity.Info, "Windows", "Kein TPM gefunden", "Für Windows 11 nötig – im BIOS fTPM/PTT aktivieren."));
        if (SecureBoot == true && Tpm != null) f.Add(new Finding(Severity.Ok, "Windows", $"Secure Boot an, TPM {Tpm}"));
        if (SystemDriveFreePercent is double free && free < 10)
            f.Add(new Finding(Severity.Warning, "Windows", $"Systemlaufwerk fast voll ({free:0} % frei)"));
        if (BiosVersion != null)
            f.Add(new Finding(BiosDate is DateTime bd && bd < DateTime.Now.AddYears(-2) ? Severity.Info : Severity.Ok, "Mainboard",
                $"BIOS {BiosVersion}{(BiosDate is DateTime b ? $" vom {b:dd.MM.yyyy}" : "")}",
                BiosDate is DateTime b2 && b2 < DateTime.Now.AddYears(-2) ? "Älter als 2 Jahre – ein BIOS-Update kann Stabilität und Kompatibilität verbessern." : null));

        // ---- drives ----
        foreach (var d in Drives)
        {
            string details = string.Join(" · ", new[]
            {
                d.LifeLeft is int l ? $"Lebensdauer {l} %" : null,
                d.PowerOnHours is long h ? $"{h:N0} Betriebsstunden".Replace(',', '.') : null,
                d.TemperatureText,
            }.Where(x => x != null).Concat(d.Notes));
            f.Add(new Finding(d.Severity == Severity.Info ? Severity.Ok : d.Severity, "Laufwerke", $"{d.Name}: {d.State}", details.Length > 0 ? details : null));
        }

        // ---- history ----
        int fatal = RecentWhea.Count(w => w.Kind == WheaKind.Fatal), corrected = RecentWhea.Count - fatal;
        if (fatal > 0) f.Add(new Finding(Severity.Warning, "Hardwarefehler (WHEA)", $"{fatal} schwere Hardwarefehler in den letzten 30 Tagen", "Im Windows-Ereignisprotokoll (WHEA-Logger) – deutet auf vorherige Abstürze durch Hardware hin."));
        if (corrected > 0) f.Add(new Finding(Severity.Info, "Hardwarefehler (WHEA)", $"{corrected} korrigierte Hardwarefehler in den letzten 30 Tagen",
            string.Join(", ", RecentWhea.Where(w => w.Kind != WheaKind.Fatal).GroupBy(w => w.KindText).Select(g => $"{g.Key}: {g.Count()}"))));
        int bsod = RecentCrashes.Count(c => c.Kind == "Bluescreen"), power = RecentCrashes.Count - bsod;
        if (bsod > 0) f.Add(new Finding(Severity.Warning, "Windows", $"{bsod} Bluescreen(s) in den letzten 30 Tagen",
            CrashAnalysis.Describe(RecentCrashes.Where(c => c.Kind == "Bluescreen")) + " – Details im Reiter „Treiber & Abstürze“."));
        if (power > 0) f.Add(new Finding(Severity.Info, "Windows", $"{power}× unerwartet ausgeschaltet in den letzten 30 Tagen",
            "Stromausfall, Reset-Taste, Absturz oder Netzteil – " + string.Join(", ", RecentCrashes.Where(c => c.Kind != "Bluescreen").Take(5).Select(c => $"{c.Time:dd.MM. HH:mm}"))));
        if (Crashes is { } cr && cr.DriverResets.Count > 0)
            f.Add(new Finding(Severity.Info, "Grafikkarte", $"Grafiktreiber {cr.DriverResets.Count}× abgestürzt und neu gestartet (letzte {cr.Days} Tage)",
                $"„{cr.DriverResets[0].Driver} reagiert nicht mehr“, zuletzt {cr.DriverResets[0].Time:dd.MM. HH:mm} – Grafiktreiber, GPU-Übertaktung oder Stromversorgung der Karte."));
        if (Drivers != null) f.AddRange(Drivers.Findings());
        if (RecentWhea.Count == 0 && RecentCrashes.Count == 0 && OperatingSystem.IsWindows())
            f.Add(new Finding(Severity.Ok, "Windows", "Keine Abstürze oder Hardwarefehler in den letzten 30 Tagen"));
        return f;
    }
}

public static class SystemCheck
{
    /// <summary>Demo data for screenshots / tests on non-Windows systems (env RIGCHECK_DEMO_CHECKS=1).</summary>
    public static readonly bool Demo = Environment.GetEnvironmentVariable("RIGCHECK_DEMO_CHECKS") == "1";

    public static SystemCheckResult Run(SensorSnapshot? sensors)
    {
        if (Demo) return DemoResult();
        if (!OperatingSystem.IsWindows()) return new SystemCheckResult { Supported = false };
        var since = DateTime.Now.AddDays(-30);
        var r = new SystemCheckResult
        {
            Ram = ReadRam(out int slots),
            Pcie = Pcie.Read(),
            Drives = DriveHealth.Read(sensors),
            CpuName = Hardware.SystemInfo.CpuName,
            RecentWhea = EventLogs.Whea(since),
            RecentCrashes = EventLogs.Crashes(since),
        };
        r.RamSlots = slots;
        Try(() => r.Drivers = Checks.Drivers.Check(r.CpuName));
        Try(() => r.Crashes = CrashAnalysis.Analyze());
        Try(() =>
        {
            using var s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS");
            foreach (var o in s.Get())
            {
                r.BiosVersion = (o["SMBIOSBIOSVersion"] as string)?.Trim();
                r.BiosDate = WmiDate(o["ReleaseDate"] as string);
            }
        });
        Try(() =>
        {
            using var s = new ManagementObjectSearcher("SELECT Name, DriverVersion, DriverDate, PNPDeviceID, ConfigManagerErrorCode FROM Win32_VideoController");
            foreach (var o in s.Get())
            {
                string pnp = o["PNPDeviceID"] as string ?? "";
                if (pnp.StartsWith("ROOT", StringComparison.OrdinalIgnoreCase)) continue; // virtual displays
                r.GpuDrivers.Add(new GpuAdapter((o["Name"] as string ?? "").Trim(), (o["DriverVersion"] as string ?? "").Trim(), WmiDate(o["DriverDate"] as string),
                    pnp, Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0)));
            }
        });
        Try(() =>
        {
            using var s = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode, PNPClass, PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
            foreach (var o in s.Get())
            {
                int code = Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0);
                if (code is 22 or 45) continue; // disabled by user / not connected
                r.MissingDrivers.Add(new DeviceProblem((o["Name"] as string ?? "Unbekanntes Gerät").Trim(), code, o["PNPClass"] as string, o["PNPDeviceID"] as string ?? ""));
            }
        });
        Try(() =>
        {
            using var s = new ManagementObjectSearcher("SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
            foreach (var o in s.Get()) r.WindowsActivated = (r.WindowsActivated ?? false) || Convert.ToInt32(o["LicenseStatus"] ?? 0) == 1;
        });
        Try(() =>
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            if (k?.GetValue("UEFISecureBootEnabled") is int v) r.SecureBoot = v == 1;
        });
        Try(() =>
        {
            using var s = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2\Security\MicrosoftTpm"), new ObjectQuery("SELECT SpecVersion, IsEnabled_InitialValue FROM Win32_Tpm"));
            foreach (var o in s.Get())
                if (o["IsEnabled_InitialValue"] is true) r.Tpm = ((o["SpecVersion"] as string ?? "").Split(',')[0].Trim() is { Length: > 0 } v ? v : "aktiv");
        });
        Try(() =>
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            r.SystemDriveFreePercent = 100.0 * d.AvailableFreeSpace / d.TotalSize;
        });
        return r;
    }

    private static void Try(Action a) { try { a(); } catch { } }

    internal static DateTime? WmiDate(string? s)
    {
        if (string.IsNullOrEmpty(s) || s.Length < 8) return null;
        return DateTime.TryParseExact(s[..8], "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    }

    private static List<RamModule> ReadRam(out int slots)
    {
        var list = new List<RamModule>();
        slots = 0;
        try
        {
            using (var a = new ManagementObjectSearcher("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray"))
                foreach (var o in a.Get()) slots += Convert.ToInt32(o["MemoryDevices"] ?? 0);
            using var s = new ManagementObjectSearcher("SELECT BankLabel, DeviceLocator, Capacity, Manufacturer, PartNumber, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
            foreach (var o in s.Get())
            {
                int jedec = Convert.ToInt32(o["Speed"] ?? 0), conf = Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0);
                if (conf == 0) conf = jedec;
                if (jedec > 0 && conf > 0 && conf < jedec / 1.8) conf *= 2; // some boards report MHz instead of MT/s
                string part = (o["PartNumber"] as string ?? "").Trim();
                int type = Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0);
                list.Add(new RamModule(
                    (o["DeviceLocator"] as string ?? "?").Trim(), (o["BankLabel"] as string ?? "").Trim(),
                    Convert.ToUInt64(o["Capacity"] ?? 0UL) / 1073741824.0, (o["Manufacturer"] as string ?? "").Trim(), part,
                    conf, jedec, RatedSpeed(part), type switch { 26 => 4, 34 => 5, 24 => 3, _ => conf >= 4400 ? 5 : 4 }));
            }
        }
        catch { }
        return list;
    }

    /// <summary>Rated (XMP/EXPO) speed from typical part numbers, e.g. F5-6000J3038F16G, CMK32GX5M2B5600C36, KF560C36BBE-16, CT16G56C46U5.</summary>
    public static int RatedSpeed(string part)
    {
        part = part.ToUpperInvariant();
        int Ok(int v) => v is >= 2133 and <= 10000 ? v : 0;
        Match m;
        if ((m = Regex.Match(part, @"F[45]-(\d{4})")).Success) return Ok(int.Parse(m.Groups[1].Value));
        if ((m = Regex.Match(part, @"(\d{4})H?C\d{2}")).Success) return Ok(int.Parse(m.Groups[1].Value));
        if ((m = Regex.Match(part, @"^KF(\d{3})C")).Success) return Ok(int.Parse(m.Groups[1].Value) * 10);
        if ((m = Regex.Match(part, @"\d+G(\d{2})C\d{2}")).Success) return Ok(int.Parse(m.Groups[1].Value) * 100);
        if ((m = Regex.Match(part, @"\d+G(\d{3})C\d")).Success) return Ok(int.Parse(m.Groups[1].Value) * 10);
        return 0;
    }

    private static SystemCheckResult DemoResult()
    {
        var r = new SystemCheckResult
        {
            Ram =
            {
                new RamModule("DIMM_A1", "BANK 0", 16, "G.Skill", "F5-6000J3038F16G", 4800, 4800, 6000, 5),
                new RamModule("DIMM_B1", "BANK 2", 16, "G.Skill", "F5-6000J3038F16G", 4800, 4800, 6000, 5),
            },
            RamSlots = 4,
            Pcie = { new PcieInfo { Name = "NVIDIA GeForce RTX 4070 SUPER", Kind = "GPU", InstanceId = "demo", CurGen = 4, CurWidth = 16, MaxGen = 4, MaxWidth = 16, MeasuredUnderLoad = true } },
            BiosVersion = "1813", BiosDate = new DateTime(2024, 3, 14),
            GpuDrivers = { new GpuAdapter("NVIDIA GeForce RTX 4070 SUPER", "32.0.15.6614", new DateTime(2024, 11, 20), @"PCI\VEN_10DE&DEV_2783", 0) },
            CpuName = "AMD Ryzen 7 7800X3D 8-Core Processor",
            WindowsActivated = true, SecureBoot = true, Tpm = "2.0", SystemDriveFreePercent = 71,
            RecentCrashes = { new CrashEvent(DateTime.Now.AddDays(-3), "Bluescreen", "Stopcode 0x00000124") },
        };
        var ssd = new DriveHealthInfo { Model = "Samsung SSD 990 PRO 2TB", Bus = "NVMe", Media = "SSD", SizeBytes = 2_000_398_934_016, LifeLeft = 99, AvailableSpare = 100, PowerOnHours = 41, Temperature = 38, TemperatureLimit = 82, WindowsHealth = 0 };
        var hdd = new DriveHealthInfo { Model = "WDC WD20EZRZ-00Z5HB0", Bus = "SATA", Media = "HDD", SizeBytes = 2_000_398_934_016, PowerOnHours = 31877, Temperature = 34, Reallocated = 8, Pending = 0, WindowsHealth = 0 };
        ssd.Evaluate(); hdd.Evaluate();
        r.Drivers = Checks.Drivers.Check(r.CpuName);
        r.Crashes = CrashAnalysis.Analyze();
        r.Drives.Add(ssd); r.Drives.Add(hdd);
        return r;
    }
}

/// <summary>One display adapter (Win32_VideoController).</summary>
public sealed record GpuAdapter(string Name, string Version, DateTime? Date, string PnpId, int ErrorCode)
{
    public string Vendor =>
        PnpId.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase) || Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ? "NVIDIA"
        : PnpId.Contains("VEN_1002", StringComparison.OrdinalIgnoreCase) || PnpId.Contains("VEN_1022", StringComparison.OrdinalIgnoreCase) || Name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || Name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ? "AMD"
        : PnpId.Contains("VEN_8086", StringComparison.OrdinalIgnoreCase) || Name.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel"
        : PnpId.Contains("VEN_1414", StringComparison.OrdinalIgnoreCase) || Name.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ? "Microsoft"
        : "";

    /// <summary>Windows' fallback driver ("Microsoft Basic Display Adapter") or a device error.</summary>
    public bool BasicDriver => Name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || Name.Contains("Basic Render", StringComparison.OrdinalIgnoreCase);

    /// <summary>A real NVIDIA/AMD/Intel driver that works.</summary>
    public bool HasVendorDriver => !BasicDriver && ErrorCode == 0 && Vendor is "NVIDIA" or "AMD" or "Intel";

    /// <summary>Hardware that should have a manufacturer driver but has none / a broken one. Virtual adapters (Hyper-V, RDP) do not count.</summary>
    public bool NeedsDriver => !HasVendorDriver && (BasicDriver || ErrorCode != 0) && !(Vendor == "Microsoft" && !BasicDriver);

    /// <summary>Integrated graphics of the CPU (same vendor as the CPU, or typical iGPU names).</summary>
    public bool IsIntegrated(string cpuVendor) =>
        (cpuVendor.Length > 0 && Vendor == cpuVendor && (BasicDriver || !Name.Contains(" RX ", StringComparison.OrdinalIgnoreCase) && !Name.Contains("Arc", StringComparison.OrdinalIgnoreCase)))
        || Name.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase) || Name.Contains("Radeon Graphics", StringComparison.OrdinalIgnoreCase)
        || Name.Contains("UHD Graphics", StringComparison.OrdinalIgnoreCase) || Name.Contains("Iris", StringComparison.OrdinalIgnoreCase);

    public string Describe(string cpuVendor)
    {
        string type = IsIntegrated(cpuVendor) ? $"integrierte Grafik{(Vendor.Length > 0 && Vendor != "Microsoft" ? " " + Vendor : "")}" : $"Grafikadapter{(Vendor.Length > 0 && Vendor != "Microsoft" ? " " + Vendor : "")}";
        return $"{Name} ({type}{(ErrorCode != 0 ? $", {DeviceProblem.CodeText(ErrorCode)}" : BasicDriver ? ", Windows-Standardtreiber" : "")})";
    }
}

/// <summary>A device with a Device Manager error (no / broken driver).</summary>
public sealed record DeviceProblem(string Name, int Code, string? PnpClass, string DeviceId)
{
    public string TypeText => PnpClass switch
    {
        "Display" => "Grafikadapter",
        "Net" => "Netzwerk",
        "Media" or "AudioEndpoint" => "Audio",
        "Bluetooth" => "Bluetooth",
        "USB" or "USBDevice" => "USB",
        "HIDClass" or "Keyboard" or "Mouse" => "Eingabegerät",
        "System" => "Systemgerät (Chipsatz)",
        "SCSIAdapter" or "HDC" or "DiskDrive" => "Speicher-Controller",
        "Camera" or "Image" => "Kamera",
        "Biometric" => "Biometrie",
        "SmartCardReader" => "Kartenleser",
        "Monitor" => "Monitor",
        "Printer" or "PrintQueue" => "Drucker",
        null or "" => "unbekanntes Gerät",
        _ => PnpClass,
    };

    public string Describe() => $"{Name} ({TypeText}, {CodeText(Code)})";

    /// <summary>Device Manager error codes in plain words.</summary>
    public static string CodeText(int code) => code switch
    {
        1 or 18 or 28 => $"Code {code}: kein Treiber installiert",
        10 => "Code 10: Gerät kann nicht gestartet werden",
        31 => "Code 31: Treiber kann nicht geladen werden",
        39 => "Code 39: Treiber beschädigt oder fehlt",
        43 => "Code 43: Gerät hat einen Fehler gemeldet",
        52 => "Code 52: Treibersignatur ungültig",
        _ => $"Code {code}",
    };
}
