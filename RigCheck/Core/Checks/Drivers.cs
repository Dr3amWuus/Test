using System.Management;

namespace RigCheck.Core.Checks;

/// <summary>One device with its driver (Win32_PnPSignedDriver + Device Manager error code).</summary>
public sealed record DriverInfo(string Device, string? Class, string? Version, DateTime? Date, string? Provider, string? Manufacturer, string DeviceId, int ErrorCode)
{
    public Severity Severity { get; init; } = Severity.Ok;
    public string? Note { get; init; }

    public string ClassText => new DeviceProblem(Device, ErrorCode, Class, DeviceId).TypeText;

    public string AgeText
    {
        get
        {
            if (Date is not DateTime d || d.Year < 2006) return "";
            int months = (DateTime.Now.Year - d.Year) * 12 + DateTime.Now.Month - d.Month;
            if (months < 1) return "neu";
            if (months < 12) return $"{months} Monat{(months == 1 ? "" : "e")} alt";
            int y = months / 12, m = months % 12;
            return $"{y} Jahr{(y == 1 ? "" : "e")}{(m > 0 ? $" {m} Monat{(m == 1 ? "" : "e")}" : "")} alt";
        }
    }

    public bool IsMicrosoft => (Provider ?? "").Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
    public bool IsPhysical => DeviceId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) || DeviceId.StartsWith(@"HDAUDIO\", StringComparison.OrdinalIgnoreCase)
                              || DeviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) || DeviceId.StartsWith(@"BTH", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A hint that is not tied to one device (e.g. "chipset driver missing").</summary>
public sealed record DriverHint(Severity Severity, string Title, string? Detail = null);

public sealed class DriverReport
{
    public bool Supported { get; init; } = true;
    /// <summary>Devices worth showing: problems, graphics, audio, network, Bluetooth, chipset and controllers with vendor drivers.</summary>
    public List<DriverInfo> Important { get; init; } = new();
    /// <summary>Number of further devices that run fine with Windows' own drivers.</summary>
    public int OtherCount { get; init; }
    public List<DriverHint> Hints { get; init; } = new();
    public string CpuVendor { get; init; } = "";
    public List<string> GpuVendors { get; init; } = new();

    public int Problems => Important.Count(d => d.Severity >= Severity.Warning) + Hints.Count(h => h.Severity >= Severity.Warning);

    /// <summary>Official download pages of the manufacturers (never downloaded automatically).</summary>
    public List<(string Label, string Url)> Links
    {
        get
        {
            var l = new List<(string, string)>();
            if (GpuVendors.Contains("NVIDIA")) l.Add(("NVIDIA-Grafiktreiber", "https://www.nvidia.com/de-de/drivers/"));
            if (GpuVendors.Contains("AMD") || CpuVendor == "AMD") l.Add((CpuVendor == "AMD" && !GpuVendors.Contains("AMD") ? "AMD-Chipsatztreiber" : "AMD-Treiber (Grafik & Chipsatz)", "https://www.amd.com/de/support/download/drivers.html"));
            if (GpuVendors.Contains("Intel") || CpuVendor == "Intel") l.Add(("Intel Treiber-Assistent", "https://www.intel.de/content/www/de/de/support/detect.html"));
            return l;
        }
    }

    public IEnumerable<Finding> Findings()
    {
        // graphics drivers and devices without driver are already judged by the system check
        foreach (var d in Important.Where(d => d.Severity >= Severity.Info && d.ErrorCode == 0 && d.Class != "Display"))
            yield return new Finding(d.Severity, "Treiber", $"{d.Device}: {d.Note}", $"{d.ClassText} · {d.Provider} {d.Version}{(d.Date is DateTime dt ? $" vom {dt:dd.MM.yyyy}" : "")}");
        foreach (var h in Hints) yield return new Finding(h.Severity, "Treiber", h.Title, h.Detail);
    }
}

/// <summary>Checks which devices have which driver, whether vendor drivers are installed and how old the important ones are.</summary>
public static class Drivers
{
    private static readonly string[] ShownClasses = { "Display", "Media", "Net", "Bluetooth", "System", "SCSIAdapter", "HDC", "USB", "Camera", "Image", "Biometric", "SmartCardReader" };

    public static DriverReport Check(string cpuName)
    {
        if (SystemCheck.Demo) return Analyze(Demo(), cpuName);
        if (!OperatingSystem.IsWindows()) return new DriverReport { Supported = false };
        return Analyze(Collect(), cpuName);
    }

    public static List<DriverInfo> Collect()
    {
        var list = new List<DriverInfo>();
        if (!OperatingSystem.IsWindows()) return list;
        var codes = new Dictionary<string, (int code, string name, string? cls)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode, PNPClass, PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0");
            foreach (var o in s.Get())
                if (o["PNPDeviceID"] is string id)
                    codes[id] = (Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0), (o["Name"] as string ?? "Unbekanntes Gerät").Trim(), o["PNPClass"] as string);
        }
        catch { }
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DeviceName, DeviceClass, DriverVersion, DriverDate, DriverProviderName, Manufacturer, DeviceID FROM Win32_PnPSignedDriver");
            foreach (var o in s.Get())
            {
                string id = o["DeviceID"] as string ?? "";
                string name = (o["DeviceName"] as string ?? "").Trim();
                if (name.Length == 0 && !codes.ContainsKey(id)) continue;
                int code = codes.TryGetValue(id, out var c) ? c.code : 0;
                list.Add(new DriverInfo(name.Length > 0 ? name : c.name, NormClass(o["DeviceClass"] as string), (o["DriverVersion"] as string)?.Trim(),
                    SystemCheck.WmiDate(o["DriverDate"] as string), (o["DriverProviderName"] as string)?.Trim(), (o["Manufacturer"] as string)?.Trim(), id, code));
                codes.Remove(id);
            }
        }
        catch { }
        // devices without any driver do not show up in Win32_PnPSignedDriver
        foreach (var (id, c) in codes) list.Add(new DriverInfo(c.name, c.cls, null, null, null, null, id, c.code));
        return list;
    }

    /// <summary>Win32_PnPSignedDriver reports the class in upper case ("DISPLAY") – map it to the PnP class names.</summary>
    private static string? NormClass(string? cls) => cls == null ? null
        : ShownClasses.Concat(new[] { "AudioEndpoint", "HIDClass", "Keyboard", "Mouse", "DiskDrive", "Monitor", "Printer", "SoftwareDevice" })
            .FirstOrDefault(k => k.Equals(cls, StringComparison.OrdinalIgnoreCase)) ?? cls;

    public static DriverReport Analyze(List<DriverInfo> all, string cpuName)
    {
        string cpuVendor = cpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase) || cpuName.Contains("Ryzen", StringComparison.OrdinalIgnoreCase) ? "AMD"
            : cpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel" : "";
        var important = new List<DriverInfo>();
        int other = 0;
        var gpuVendors = new List<string>();
        foreach (var d0 in all)
        {
            var d = d0;
            bool show;
            if (d.ErrorCode != 0)
            {
                d = d with
                {
                    Severity = d.ErrorCode == 22 ? Severity.Info : Severity.Critical,
                    Note = d.ErrorCode == 22 ? "deaktiviert" : DeviceProblem.CodeText(d.ErrorCode) + " – Treiber vom Hersteller installieren",
                };
                show = d.ErrorCode != 45; // 45 = currently not connected
            }
            else if (d.Class == "Display")
            {
                if (d.DeviceId.StartsWith("ROOT", StringComparison.OrdinalIgnoreCase) || d.DeviceId.StartsWith("SWD", StringComparison.OrdinalIgnoreCase)
                    || d.DeviceId.StartsWith("VMBUS", StringComparison.OrdinalIgnoreCase)) { other++; continue; } // virtual displays (remote desktop, Hyper-V)
                string vendor = GpuVendor(d);
                if (vendor.Length > 0 && !d.IsMicrosoft && !gpuVendors.Contains(vendor)) gpuVendors.Add(vendor);
                int months = d.Date is DateTime dt ? (DateTime.Now.Year - dt.Year) * 12 + DateTime.Now.Month - dt.Month : 0;
                if (d.IsMicrosoft)
                    d = d with { Severity = Severity.Warning, Note = "nur Windows-Standardtreiber – Grafiktreiber vom Hersteller installieren" };
                else if (d.Date is DateTime && months >= 12)
                    d = d with { Severity = Severity.Warning, Note = "älter als ein Jahr – Update empfohlen" };
                else if (d.Date is DateTime && months >= 6)
                    d = d with { Severity = Severity.Info, Note = "älter als ein halbes Jahr – neuere Version vermutlich verfügbar" };
                else d = d with { Note = "Herstellertreiber" };
                show = true;
            }
            else if (d.Class is "Media" or "Net" or "Bluetooth" && d.IsPhysical)
            {
                bool onboard = d.DeviceId.StartsWith(@"HDAUDIO\", StringComparison.OrdinalIgnoreCase) || d.DeviceId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase);
                if (d.IsMicrosoft && onboard)
                    d = d with { Severity = Severity.Info, Note = "Windows-Standardtreiber – Herstellertreiber oft besser (Funktionen, Stabilität)" };
                else d = d with { Note = d.IsMicrosoft ? "Windows-Treiber" : "Herstellertreiber" };
                show = !d.DeviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) || !d.IsMicrosoft || d.Severity > Severity.Ok;
            }
            else if (d.Class is "System" or "SCSIAdapter" or "HDC" or "USB" or "Camera" or "Image" or "Biometric" or "SmartCardReader")
            {
                show = !d.IsMicrosoft && !string.IsNullOrEmpty(d.Provider) && (d.IsPhysical || d.DeviceId.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase));
                if (show) d = d with { Note = "Herstellertreiber" };
            }
            else show = false;
            if (show) important.Add(d); else other++;
        }

        var hints = new List<DriverHint>();
        bool Chipset(string v) => all.Any(d => d.Class == "System" && (d.Provider ?? "").Contains(v, StringComparison.OrdinalIgnoreCase));
        if (all.Count > 0)
        {
            // only on real AMD/Intel chipsets (not in virtual machines)
            bool Hw(string ven) => all.Any(d => d.DeviceId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase) && d.DeviceId.Contains(ven, StringComparison.OrdinalIgnoreCase));
            if (cpuVendor == "AMD" && Hw("VEN_1022") && !Chipset("AMD") && !Chipset("Advanced Micro Devices"))
                hints.Add(new DriverHint(Severity.Warning, "AMD-Chipsatztreiber fehlt",
                    "Ohne ihn fehlen u. a. die Energiesparpläne und bei X3D-CPUs die richtige Kernverteilung in Spielen – bei AMD herunterladen (Chipsatz zum Mainboard, z. B. B650/X870)."));
            else if (cpuVendor == "Intel" && Hw("VEN_8086") && !Chipset("Intel"))
                hints.Add(new DriverHint(Severity.Info, "Kein Intel-Chipsatztreiber gefunden",
                    "Windows bringt Basistreiber mit; der Intel-Treiber-Assistent oder die Mainboard-Herstellerseite liefern den aktuellen Chipsatz-/ME-Treiber."));
            int broken = important.Count(d => d.Severity == Severity.Critical);
            if (broken == 0 && !important.Any(d => d.Severity >= Severity.Warning) && hints.Count == 0)
                hints.Add(new DriverHint(Severity.Ok, "Alle Geräte haben einen Treiber, wichtige Treiber vom Hersteller"));
        }
        return new DriverReport
        {
            Important = important.OrderByDescending(d => d.Severity).ThenBy(d => ClassOrder(d.Class)).ThenBy(d => d.Device).ToList(),
            OtherCount = other, Hints = hints, CpuVendor = cpuVendor, GpuVendors = gpuVendors,
        };
    }

    private static string GpuVendor(DriverInfo d)
    {
        string s = d.DeviceId + " " + d.Device + " " + d.Manufacturer;
        if (s.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase) || s.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
        if (s.Contains("VEN_1002", StringComparison.OrdinalIgnoreCase) || s.Contains("AMD", StringComparison.OrdinalIgnoreCase) || s.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) return "AMD";
        if (s.Contains("VEN_8086", StringComparison.OrdinalIgnoreCase) || s.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
        return "";
    }

    public static int ClassOrder(string? cls) => cls switch
    {
        "Display" => 0, "System" => 1, "Media" => 2, "Net" => 3, "Bluetooth" => 4, "SCSIAdapter" or "HDC" => 5, "USB" => 6, _ => 9,
    };

    /// <summary>Asks Windows Update (online) which driver updates it offers for this PC. Slow (up to a few minutes). Returns titles or throws.</summary>
    public static List<string> WindowsUpdateSearch()
    {
        var list = new List<string>();
        if (!OperatingSystem.IsWindows()) return list;
        var type = Type.GetTypeFromProgID("Microsoft.Update.Session") ?? throw new InvalidOperationException("Windows Update ist nicht verfügbar.");
        dynamic session = Activator.CreateInstance(type)!;
        dynamic searcher = session.CreateUpdateSearcher();
        searcher.Online = true;
        dynamic result = searcher.Search("IsInstalled=0 and Type='Driver'");
        int n = result.Updates.Count;
        for (int i = 0; i < n; i++) list.Add((string)result.Updates.Item(i).Title);
        return list;
    }

    public static List<DriverInfo> Demo() => new()
    {
        new("NVIDIA GeForce RTX 4070 SUPER", "Display", "32.0.15.6614", DateTime.Now.AddMonths(-14), "NVIDIA", "NVIDIA", @"PCI\VEN_10DE&DEV_2783&SUBSYS_88EE1043", 0),
        new("AMD Radeon(TM) Graphics", "Display", "31.0.21912.14", DateTime.Now.AddMonths(-3), "Advanced Micro Devices, Inc.", "Advanced Micro Devices, Inc.", @"PCI\VEN_1002&DEV_164E", 0),
        new("AMD GPIO Controller", "System", "2.2.0.130", DateTime.Now.AddMonths(-10), "Advanced Micro Devices, Inc", "Advanced Micro Devices, Inc", @"ACPI\AMDI0030\0", 0),
        new("AMD PSP 11.0 Device", "System", "5.24.0.0", DateTime.Now.AddMonths(-9), "Advanced Micro Devices Inc.", "Advanced Micro Devices Inc.", @"PCI\VEN_1022&DEV_1649", 0),
        new("Realtek USB Audio", "Media", "6.4.0.2361", DateTime.Now.AddMonths(-20), "Realtek Semiconductor Corp.", "Realtek", @"USB\VID_0B05&PID_1A52&MI_00", 0),
        new("NVIDIA High Definition Audio", "Media", "1.4.0.1", DateTime.Now.AddMonths(-14), "NVIDIA Corporation", "NVIDIA", @"HDAUDIO\FUNC_01&VEN_10DE&DEV_00A5", 0),
        new("Realtek Gaming 2.5GbE Family Controller", "Net", "1125.18.1031.2024", DateTime.Now.AddMonths(-8), "Realtek", "Realtek", @"PCI\VEN_10EC&DEV_8125", 0),
        new("MediaTek Wi-Fi 7 MT7925 Wireless LAN Card", "Net", "5.4.0.2125", DateTime.Now.AddMonths(-7), "Microsoft", "MediaTek, Inc.", @"PCI\VEN_14C3&DEV_7925", 0),
        new("MediaTek Bluetooth Adapter", "Bluetooth", "1.1037.0.395", DateTime.Now.AddMonths(-7), "MediaTek Inc.", "MediaTek, Inc.", @"USB\VID_0489&PID_E10A", 0),
        new("Standard NVM Express Controller", "SCSIAdapter", "10.0.26100.1", DateTime.Now.AddMonths(-24), "Microsoft", "Standard NVM Express Controller", @"PCI\VEN_144D&DEV_A80C", 0),
        new("PCI-Gerät", null, null, null, null, null, @"PCI\VEN_1022&DEV_14E3", 28),
        new("HID-konformes Gerät", "HIDClass", "10.0.26100.1", DateTime.Now.AddMonths(-24), "Microsoft", "Microsoft", @"HID\VID_046D&PID_C547", 0),
        new("USB-Massenspeichergerät", "USB", "10.0.26100.1", DateTime.Now.AddMonths(-24), "Microsoft", "Microsoft", @"USB\VID_0781&PID_5581", 0),
    };
}
