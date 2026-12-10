using System.Management;
using System.Text.RegularExpressions;
using RigCheck.Core.Sensors;

namespace RigCheck.Core.Checks;

/// <summary>Health of one physical drive (SMART / NVMe health log).</summary>
public sealed class DriveHealthInfo
{
    public string Model { get; set; } = "";
    public string? Serial { get; set; }
    public string? Firmware { get; set; }
    public string Bus { get; set; } = "";
    public string Media { get; set; } = "";
    public ulong SizeBytes { get; set; }
    /// <summary>Remaining life in % (100 = new).</summary>
    public int? LifeLeft { get; set; }
    public int? AvailableSpare { get; set; }
    public long? PowerOnHours { get; set; }
    /// <summary>Currently measured temperature.</summary>
    public double? Temperature { get; set; }
    /// <summary>Highest temperature actually measured (current value and, after a test, the maximum during the test).</summary>
    public double? TemperatureMeasuredMax { get; set; }
    /// <summary>Manufacturer limit (NVMe WCTEMP – "Warning Composite Temperature Threshold"). A limit, never a measurement.</summary>
    public double? TemperatureLimit { get; set; }
    /// <summary>Manufacturer critical limit (NVMe CCTEMP).</summary>
    public double? TemperatureCritical { get; set; }

    /// <summary>Highest measured value (current or during the test).</summary>
    public double? MeasuredMax => Temperature is double t && TemperatureMeasuredMax is double m ? Math.Max(t, m) : Temperature ?? TemperatureMeasuredMax;

    /// <summary>"gemessen max. 42 °C · Herstellergrenze 85 °C" (report / findings).</summary>
    public string? TemperatureText => MeasuredMax is double mx
        ? $"gemessen max. {mx:0} °C{(TemperatureLimit is double l ? $" · Herstellergrenze {l:0} °C" : "")}"
        : TemperatureLimit is double l2 ? $"Herstellergrenze {l2:0} °C" : null;
    public long? Reallocated { get; set; }
    public long? Pending { get; set; }
    public long? Uncorrectable { get; set; }
    public long? CrcErrors { get; set; }
    public long? MediaErrors { get; set; }
    public bool PredictFailure { get; set; }
    /// <summary>Windows storage health: 0 healthy, 1 warning, 2 unhealthy, other unknown.</summary>
    public int WindowsHealth { get; set; } = 5;
    public string? Link { get; set; }

    public Severity Severity { get; set; } = Severity.Ok;
    public List<string> Notes { get; } = new();

    public string Name => $"{Model} ({Core.Hardware.SystemInfo.FormatBytes(SizeBytes)})";
    public string State => Severity switch { Severity.Critical => "Kritisch", Severity.Warning => "Auffällig", _ => "Gut" };

    public void Evaluate()
    {
        Notes.Clear();
        var s = Severity.Ok;
        void Bad(Severity v, string note) { if (v > s) s = v; Notes.Add(note); }
        if (WindowsHealth == 2) Bad(Severity.Critical, "Windows meldet das Laufwerk als fehlerhaft");
        else if (WindowsHealth == 1) Bad(Severity.Warning, "Windows meldet eine Warnung für das Laufwerk");
        if (PredictFailure) Bad(Severity.Critical, "SMART sagt einen baldigen Ausfall voraus");
        if (Pending > 0) Bad(Severity.Critical, $"{Pending} instabile Sektoren (warten auf Ersetzung)");
        if (Uncorrectable > 0) Bad(Severity.Critical, $"{Uncorrectable} nicht korrigierbare Sektoren");
        if (MediaErrors > 0) Bad(Severity.Critical, $"{MediaErrors} Datenfehler (Media Errors)");
        if (Reallocated > 0) Bad(Reallocated > 50 ? Severity.Critical : Severity.Warning, $"{Reallocated} ersetzte Sektoren");
        if (LifeLeft is int l)
        {
            if (l <= 10) Bad(Severity.Critical, $"Lebensdauer fast aufgebraucht ({l} % übrig)");
            else if (l <= 30) Bad(Severity.Warning, $"Lebensdauer zu großen Teilen aufgebraucht ({l} % übrig)");
        }
        if (AvailableSpare is int sp && sp <= 10) Bad(Severity.Critical, $"Reserve-Speicher fast aufgebraucht ({sp} %)");
        // Only measured temperatures are judged; WCTEMP/CCTEMP are limits.
        if (MeasuredMax is double mx)
        {
            if (TemperatureCritical is double crit && mx >= crit)
                Bad(Severity.Critical, $"Temperatur über der kritischen Herstellergrenze (gemessen max. {mx:0} °C, Grenze {crit:0} °C) – Kühlung sofort prüfen");
            else if (TemperatureLimit is double lim && mx >= lim)
                Bad(Severity.Warning, $"Temperatur über der Herstellergrenze (gemessen max. {mx:0} °C, Herstellergrenze {lim:0} °C) – Kühlung prüfen");
            else if (TemperatureLimit is double lim2 && mx >= lim2 - 10)
                Bad(Severity.Warning, $"Temperatur nahe der Herstellergrenze (gemessen max. {mx:0} °C, Herstellergrenze {lim2:0} °C) – Kühlung prüfen");
            else if (TemperatureLimit == null && mx >= (Media == "HDD" ? 55 : Bus == "NVMe" ? 75 : 65))
                Bad(Severity.Warning, $"Hohe Temperatur (gemessen max. {mx:0} °C) – Kühlung prüfen");
        }
        if (CrcErrors > 0) Bad(Severity.Info, $"{CrcErrors} Übertragungsfehler (CRC) – SATA-Kabel/Anschluss prüfen");
        Severity = s;
    }
}

/// <summary>Collects drive health from Windows storage WMI, legacy SMART data and LibreHardwareMonitor sensors.</summary>
public static class DriveHealth
{
    public static List<DriveHealthInfo> Read(SensorSnapshot? sensors)
    {
        var list = new List<DriveHealthInfo>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk"));
            foreach (ManagementObject d in searcher.Get())
            {
                int bus = Convert.ToInt32(d["BusType"] ?? 0);
                if (bus == 7) continue; // USB sticks / external drives
                var info = new DriveHealthInfo
                {
                    Model = (d["FriendlyName"] as string ?? d["Model"] as string ?? "Laufwerk").Trim(),
                    Serial = (d["SerialNumber"] as string)?.Trim(),
                    Firmware = (d["FirmwareVersion"] as string)?.Trim(),
                    SizeBytes = Convert.ToUInt64(d["Size"] ?? 0UL),
                    Bus = bus switch { 17 => "NVMe", 11 => "SATA", 8 => "RAID", 10 => "SAS", 3 => "ATA", _ => $"Bus {bus}" },
                    Media = Convert.ToInt32(d["MediaType"] ?? 0) switch { 3 => "HDD", 4 => "SSD", 5 => "SSD", _ => bus == 17 ? "SSD" : "" },
                    WindowsHealth = Convert.ToInt32(d["HealthStatus"] ?? 5),
                };
                try
                {
                    foreach (ManagementObject r in d.GetRelated("MSFT_StorageReliabilityCounter"))
                    {
                        long? L(string n) => r[n] is { } v ? Convert.ToInt64(v) : null;
                        if (L("Wear") is long wear && wear is >= 0 and <= 100) info.LifeLeft = (int)(100 - wear);
                        if (L("Temperature") is long t && t > 0 && t < 150) info.Temperature = t;
                        // NVMe: Windows reports the manufacturer's warning threshold (WCTEMP) here, not a measured maximum.
                        if (L("TemperatureMax") is long tm && tm is >= 40 and < 150) info.TemperatureLimit = tm;
                        if (L("PowerOnHours") is long h && h > 0) info.PowerOnHours = h;
                        if (info.Bus == "NVMe" && L("ReadErrorsUncorrected") is long re && re > 0) info.MediaErrors = re;
                    }
                }
                catch { }
                list.Add(info);
            }
        }
        catch { }

        ReadLegacySmart(list);
        ApplySensors(list, sensors);
        foreach (var d in list) d.Evaluate();
        return list;
    }

    private static string Norm(string s) => Regex.Replace(s.ToUpperInvariant(), "[^A-Z0-9]", "");

    /// <summary>SATA SMART attributes via root\wmi (reallocated/pending sectors, CRC errors, SSD wear).</summary>
    private static void ReadLegacySmart(List<DriveHealthInfo> drives)
    {
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            var predict = new Dictionary<string, bool>();
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus")))
                foreach (ManagementObject o in s.Get()) predict[o["InstanceName"] as string ?? ""] = o["PredictFailure"] is true;

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData"));
            foreach (ManagementObject o in searcher.Get())
            {
                string inst = o["InstanceName"] as string ?? "";
                if (o["VendorSpecific"] is not byte[] data || data.Length < 362) continue;
                string ni = Norm(inst);
                var candidates = drives.Where(d => d.Bus != "NVMe").ToList();
                var drive = candidates.FirstOrDefault(d =>
                {
                    var words = d.Model.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    return ni.Contains(Norm(d.Model)) || (words.Length > 1 && ni.Contains(Norm(string.Join("", words.Skip(1)))));
                }) ?? (candidates.Count == 1 ? candidates[0] : null);
                if (drive == null) continue;
                if (predict.TryGetValue(inst, out bool pf) && pf) drive.PredictFailure = true;

                for (int i = 0; i < 30; i++)
                {
                    int off = 2 + i * 12;
                    int id = data[off];
                    if (id == 0) continue;
                    int current = data[off + 3];
                    long raw = 0;
                    for (int b = 5; b >= 0; b--) raw = (raw << 8) | data[off + 5 + b];
                    switch (id)
                    {
                        case 5: drive.Reallocated = raw; break;
                        case 9: drive.PowerOnHours ??= raw & 0xFFFFFFFF; break;
                        case 197: drive.Pending = raw; break;
                        case 198: drive.Uncorrectable = raw; break;
                        case 199: drive.CrcErrors = raw; break;
                        case 194: if (drive.Temperature == null && (raw & 0xFF) is > 0 and < 100) drive.Temperature = raw & 0xFF; break;
                        case 169 or 177 or 202 or 231 or 233:
                            if (drive.LifeLeft == null && current is > 0 and <= 100 && drive.Media != "HDD") drive.LifeLeft = current;
                            break;
                    }
                }
            }
        }
        catch { }
    }

    /// <summary>"Warning/Critical Composite Temperature Threshold" etc. are limits, not measurements.</summary>
    public static bool IsThreshold(string name, out bool critical)
    {
        critical = name.Contains("Critical", StringComparison.OrdinalIgnoreCase);
        return name.Contains("Threshold", StringComparison.OrdinalIgnoreCase) || name.Contains("Limit", StringComparison.OrdinalIgnoreCase)
               || name.Contains("Warning", StringComparison.OrdinalIgnoreCase) || critical;
    }

    /// <summary>
    /// After a test: highest drive temperature measured during the test (from the sensor history), then re-evaluate.
    /// </summary>
    public static void ApplyHistory(List<DriveHealthInfo> drives, IEnumerable<SensorSnapshot> history)
    {
        foreach (var snap in history)
            foreach (var g in snap.All.Where(r => r.Kind == HwKind.Storage && r.Type == "Temperature").GroupBy(r => r.Hardware))
            {
                var d = Match(drives, g.Key);
                if (d == null) continue;
                foreach (var r in g)
                    if (!IsThreshold(r.Name, out _) && r.Value is > 0 and < 150 && (d.TemperatureMeasuredMax == null || r.Value > d.TemperatureMeasuredMax))
                        d.TemperatureMeasuredMax = r.Value;
            }
        foreach (var d in drives) d.Evaluate();
    }

    private static DriveHealthInfo? Match(List<DriveHealthInfo> drives, string hw) =>
        drives.FirstOrDefault(x => Norm(x.Model) == Norm(hw) || Norm(hw).Contains(Norm(x.Model)) || Norm(x.Model).Contains(Norm(hw)));

    /// <summary>Remaining life / spare / temperature from LibreHardwareMonitor (reliable for NVMe).</summary>
    private static void ApplySensors(List<DriveHealthInfo> drives, SensorSnapshot? snap)
    {
        if (snap == null) return;
        foreach (var g in snap.All.Where(r => r.Kind == HwKind.Storage).GroupBy(r => r.Hardware))
        {
            var d = Match(drives, g.Key);
            if (d == null) continue;
            foreach (var r in g)
            {
                if (r.Type == "Level" && r.Name.Contains("Percentage Used", StringComparison.OrdinalIgnoreCase)) d.LifeLeft = (int)Math.Clamp(100 - r.Value, 0, 100);
                else if (r.Type == "Level" && r.Name.Contains("Remaining Life", StringComparison.OrdinalIgnoreCase)) d.LifeLeft = (int)Math.Clamp(r.Value, 0, 100);
                else if (r.Type == "Level" && r.Name.Equals("Available Spare", StringComparison.OrdinalIgnoreCase)) d.AvailableSpare = (int)r.Value;
                else if (r.Type == "Temperature" && IsThreshold(r.Name, out bool critical))
                {
                    if (r.Value is >= 40 and < 150) { if (critical) d.TemperatureCritical = r.Value; else d.TemperatureLimit = r.Value; }
                }
                else if (r.Type == "Temperature" && d.Temperature == null && r.Value is > 0 and < 150) d.Temperature = r.Value;
            }
        }
    }
}
