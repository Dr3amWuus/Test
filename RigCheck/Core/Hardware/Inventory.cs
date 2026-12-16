using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace RigCheck.Core.Hardware;

/// <summary>One part of the PC with manufacturer, model and serial number.</summary>
public sealed record InventoryItem(string Kind, string Model, string? Serial, string Details = "");

/// <summary>
/// Parts list with serial numbers (for warranty, invoice and documentation): mainboard, BIOS, RAM modules,
/// drives, graphics card (board partner, NVIDIA serial / VBIOS), network adapters (MAC), monitors.
/// CPU, power supply, case and cooler cannot be read with a serial number by software.
/// </summary>
public static class Inventory
{
    private static List<InventoryItem>? _cache;

    public static List<InventoryItem> Collect(bool refresh = false)
    {
        if (_cache != null && !refresh) return _cache;
        var list = new List<InventoryItem>();
        if (OperatingSystem.IsWindows())
        {
            try { CollectWindows(list); } catch { }
        }
        else list.AddRange(Demo());
        return _cache = list;
    }

    /// <summary>Example list (development on Linux, screenshots).</summary>
    public static List<InventoryItem> Demo() => new List<InventoryItem>
    {
        new("System", "Micro-Star International MS-7E26", "To be filled by O.E.M.", ""),
        new("Mainboard", "MSI MAG X870 TOMAHAWK WIFI (MS-7E51)", "07E5112_P81E123456", "Version 1.0"),
        new("BIOS", "Version 1.A20", null, "vom 12.09.2026 · 3 Monate alt · American Megatrends"),
        new("Prozessor", SystemInfo.CpuName, null, "Sockel AM5 · Seriennummer nicht auslesbar"),
        new("Arbeitsspeicher", "G.Skill F5-6000J3038F16G (16 GB)", "00000000", "DIMM_A2 · DDR5 6000 MT/s"),
        new("Arbeitsspeicher", "G.Skill F5-6000J3038F16G (16 GB)", "00000000", "DIMM_B2 · DDR5 6000 MT/s"),
        new("Grafikkarte", "NVIDIA GeForce RTX 5080 – Hersteller: ASUS", "1324021012345", "VBIOS 98.03.4B.00.2A"),
        new("Laufwerk", "Samsung SSD 990 PRO 2TB", "S7KHNJ0X123456A", "NVMe · 2,0 TB · Firmware 4B2QJXD7"),
        new("Netzwerk", "Realtek Gaming 2.5GbE Family Controller", null, "MAC 04:7C:16:AB:CD:EF"),
        new("Monitor", "LG ULTRAGEAR 27GR95QE", "312NTXR4K123", "Baujahr 2025"),
    }.Select(i => i with { Serial = Clean(i.Serial) }).ToList();

    // ---------------------------------------------------------------------------------------------- Windows

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static IEnumerable<System.Management.ManagementBaseObject> Wmi(string query, string scope = @"root\cimv2")
    {
        var result = new List<System.Management.ManagementBaseObject>();
        try
        {
            using var s = new System.Management.ManagementObjectSearcher(new System.Management.ManagementScope(scope), new System.Management.ObjectQuery(query));
            foreach (var o in s.Get()) result.Add(o);
        }
        catch { }
        return result;
    }

    private static string? Str(System.Management.ManagementBaseObject o, string p)
    {
        try { return Clean(o[p]?.ToString()); } catch { return null; }
    }

    /// <summary>Removes blanks and placeholder serials ("Default string", "To be filled by O.E.M.", "0").</summary>
    public static string? Clean(string? s)
    {
        if (s == null) return null;
        s = s.Trim().Trim('\0').Trim();
        if (s.Length == 0) return null;
        string l = s.ToLowerInvariant();
        if (l is "default string" or "to be filled by o.e.m." or "system serial number" or "none" or "n/a" or "[n/a]" or "not specified" or "not applicable"
            || Regex.IsMatch(s, "^[0F]+$") || Regex.IsMatch(l, @"^[x.\s]+$")) return null;
        return s;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void CollectWindows(List<InventoryItem> list)
    {
        foreach (var o in Wmi("SELECT Vendor, Name, IdentifyingNumber FROM Win32_ComputerSystemProduct"))
        {
            string model = $"{Str(o, "Vendor")} {Str(o, "Name")}".Trim();
            if (model.Length > 0 && Str(o, "IdentifyingNumber") is { } sn) list.Add(new("System", model, sn));
        }
        foreach (var o in Wmi("SELECT Manufacturer, Product, SerialNumber, Version FROM Win32_BaseBoard"))
            list.Add(new("Mainboard", $"{Str(o, "Manufacturer")} {Str(o, "Product")}".Trim(), Str(o, "SerialNumber"), Str(o, "Version") is { } v && v.Any(char.IsDigit) ? "Revision " + v : ""));
        foreach (var o in Wmi("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
        {
            string date = Str(o, "ReleaseDate") is { Length: >= 8 } d ? $"vom {d[6..8]}.{d[4..6]}.{d[..4]}" : "";
            var bios = SystemInfo.Bios;
            list.Add(new("BIOS", "Version " + (Str(o, "SMBIOSBIOSVersion") ?? "unbekannt"), null,
                string.Join(" · ", new[] { date, bios.AgeText, Str(o, "Manufacturer") }.Where(x => !string.IsNullOrEmpty(x)))));
        }
        foreach (var o in Wmi("SELECT Name, SocketDesignation FROM Win32_Processor"))
            list.Add(new("Prozessor", Str(o, "Name") ?? SystemInfo.CpuName, null, $"{(Str(o, "SocketDesignation") is { } so ? "Sockel " + so + " · " : "")}Seriennummer nicht auslesbar"));

        foreach (var o in Wmi("SELECT BankLabel, DeviceLocator, Capacity, Manufacturer, PartNumber, SerialNumber, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
        {
            long cap = long.TryParse(Str(o, "Capacity"), out var c) ? c : 0;
            string type = Str(o, "SMBIOSMemoryType") switch { "26" => "DDR4 ", "34" => "DDR5 ", "24" => "DDR3 ", _ => "" };
            string speed = Str(o, "Speed") is { } sp ? $"{type}{sp} MT/s" : type.Trim();
            list.Add(new("Arbeitsspeicher", string.Join(" ", new[] { Str(o, "Manufacturer"), Str(o, "PartNumber"), $"({cap / 1073741824} GB)" }.Where(x => x != null)), Str(o, "SerialNumber"),
                string.Join(" · ", new[] { Str(o, "DeviceLocator"), speed }.Where(x => !string.IsNullOrEmpty(x)))));
        }

        // graphics cards: board partner from the PCI subsystem vendor, NVIDIA serial / VBIOS from nvidia-smi
        var nv = NvidiaInfo();
        int nvIndex = 0;
        foreach (var o in Wmi("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
        {
            string name = Str(o, "Name") ?? "Grafikkarte";
            string pnp = Str(o, "PNPDeviceID") ?? "";
            if (pnp.Contains("VEN_1414", StringComparison.OrdinalIgnoreCase)) continue; // Microsoft Basic Display
            string? partner = BoardPartner(pnp);
            string? serial = null, details = "";
            if (pnp.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase) && nvIndex < nv.Count)
            {
                var g = nv[nvIndex++];
                serial = Clean(g.serial);
                if (Clean(g.vbios) is { } vb) details = "VBIOS " + vb;
            }
            list.Add(new("Grafikkarte", name + (partner != null && !name.Contains(partner, StringComparison.OrdinalIgnoreCase) ? " – Hersteller: " + partner : ""), serial, details));
        }

        foreach (var o in Wmi("SELECT Model, SerialNumber, Size, FirmwareRevision, InterfaceType, MediaType FROM Win32_DiskDrive"))
        {
            if (Str(o, "MediaType") is { } mt && mt.Contains("Removable", StringComparison.OrdinalIgnoreCase)) continue;
            long size = long.TryParse(Str(o, "Size"), out var sz) ? sz : 0;
            list.Add(new("Laufwerk", Str(o, "Model") ?? "Laufwerk", Str(o, "SerialNumber")?.Replace(" ", "").TrimEnd('.'),
                string.Join(" · ", new[] { size > 0 ? SystemInfo.FormatBytes(size) : null, Str(o, "FirmwareRevision") is { } fw ? "Firmware " + fw : null }.Where(x => x != null))));
        }

        foreach (var o in Wmi("SELECT Name, MACAddress, PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE"))
        {
            string pnp = Str(o, "PNPDeviceID") ?? "";
            if (!pnp.StartsWith("PCI", StringComparison.OrdinalIgnoreCase) && !pnp.StartsWith("USB", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new("Netzwerk", Str(o, "Name") ?? "Netzwerkadapter", null, Str(o, "MACAddress") is { } mac ? "MAC " + mac : ""));
        }

        foreach (var o in Wmi("SELECT ManufacturerName, UserFriendlyName, SerialNumberID, YearOfManufacture FROM WmiMonitorID", @"root\wmi"))
        {
            string name = $"{Chars(o, "ManufacturerName")} {Chars(o, "UserFriendlyName")}".Trim();
            if (name.Length == 0) continue;
            list.Add(new("Monitor", name, Clean(Chars(o, "SerialNumberID")), Str(o, "YearOfManufacture") is { } y && y != "0" ? "Baujahr " + y : ""));
        }
    }

    /// <summary>WmiMonitorID stores texts as arrays of character codes.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string Chars(System.Management.ManagementBaseObject o, string p)
    {
        try
        {
            if (o[p] is ushort[] a) return new string(a.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
        }
        catch { }
        return "";
    }

    private static readonly Dictionary<string, string> Partners = new(StringComparer.OrdinalIgnoreCase)
    {
        ["1043"] = "ASUS", ["1462"] = "MSI", ["1458"] = "Gigabyte", ["3842"] = "EVGA", ["19DA"] = "Zotac", ["1569"] = "Palit",
        ["10B0"] = "Gainward", ["196E"] = "PNY", ["1DA2"] = "Sapphire", ["148C"] = "PowerColor", ["1682"] = "XFX", ["1849"] = "ASRock",
        ["10DE"] = "NVIDIA (Founders Edition)", ["1002"] = "AMD (Referenzdesign)", ["8086"] = "Intel", ["1B4C"] = "KFA2/Galax", ["17AA"] = "Lenovo",
        ["1028"] = "Dell", ["103C"] = "HP", ["1025"] = "Acer", ["7377"] = "Colorful", ["16F3"] = "Jetway",
    };

    /// <summary>"PCI\VEN_10DE&amp;DEV_2C02&amp;SUBSYS_89D41043" → "ASUS" (the last 4 digits of SUBSYS are the card maker).</summary>
    public static string? BoardPartner(string pnp)
    {
        var m = Regex.Match(pnp, @"SUBSYS_[0-9A-F]{4}([0-9A-F]{4})", RegexOptions.IgnoreCase);
        return m.Success && Partners.TryGetValue(m.Groups[1].Value, out var p) ? p : null;
    }

    private static List<(string serial, string vbios)> NvidiaInfo()
    {
        var r = new List<(string, string)>();
        string exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(exe)) return r;
        try
        {
            var psi = new ProcessStartInfo(exe, "--query-gpu=serial,vbios_version --format=csv,noheader") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            foreach (var line in output.Split('\n').Where(l => l.Contains(',')))
            {
                var v = line.Split(',');
                r.Add((v[0].Trim(), v[1].Trim()));
            }
        }
        catch { }
        return r;
    }

    /// <summary>Tab separated text (paste into Excel / the invoice).</summary>
    public static string AsText(IEnumerable<InventoryItem> items)
    {
        var sb = new StringBuilder("Komponente\tHersteller / Modell\tSeriennummer\tDetails\n");
        foreach (var i in items) sb.Append($"{i.Kind}\t{i.Model}\t{i.Serial ?? "–"}\t{i.Details}\n");
        return sb.ToString();
    }
}
