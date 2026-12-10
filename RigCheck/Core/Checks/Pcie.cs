using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace RigCheck.Core.Checks;

/// <summary>One PCIe link (between a device and its upstream port).</summary>
public sealed record PcieLink(string DeviceId, int CurGen, int CurWidth, int MaxGen, int MaxWidth);

/// <summary>PCIe connection of a device (GPU / NVMe): the narrowest link on the way to the CPU.</summary>
public sealed class PcieInfo
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "GPU";
    public string InstanceId { get; init; } = "";
    /// <summary>Worst link in the chain (lowest ratio actual/possible), measured values = best seen during the run.</summary>
    public int CurGen { get; set; }
    public int CurWidth { get; set; }
    public int MaxGen { get; set; }
    public int MaxWidth { get; set; }
    public bool MeasuredUnderLoad { get; set; }

    public static string Gen(int g) => g switch { 1 => "1.0", 2 => "2.0", 3 => "3.0", 4 => "4.0", 5 => "5.0", 6 => "6.0", _ => "?" };
    public string Text => CurGen > 0 ? $"PCIe {Gen(CurGen)} x{CurWidth}" : "unbekannt";
    public string MaxText => MaxGen > 0 ? $"PCIe {Gen(MaxGen)} x{MaxWidth}" : "unbekannt";
}

/// <summary>Reads PCIe link speed/width of GPUs and NVMe controllers via the Windows configuration manager.</summary>
public static class Pcie
{
    private const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string ScsiClass = "{4d36e97b-e325-11ce-bfc1-08002be10318}";
    private static readonly Guid PciProps = new("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");
    private static readonly Guid DevProps = new("a45c254e-df1c-4efd-8020-67d146a850e0");

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_List_SizeW(out uint len, string? filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_ID_ListW(string? filter, char[] buffer, uint len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint devInst, string id, uint flags);
    [DllImport("cfgmgr32.dll")] private static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_IDW(uint devInst, char[] buffer, uint len, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint type, byte[]? buffer, ref uint size, uint flags);

    private const uint FilterClass = 0x200, FilterPresent = 0x100;

    /// <summary>Reads all GPUs and NVMe controllers. Empty list on non-Windows or if nothing could be read.</summary>
    public static List<PcieInfo> Read()
    {
        var list = new List<PcieInfo>();
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            foreach (var id in DeviceIds(DisplayClass)) if (Describe(id, "GPU") is { } p) list.Add(p);
            foreach (var id in DeviceIds(ScsiClass))
                if (Describe(id, "NVMe") is { } p && (p.Name.Contains("NVM", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("NVMe", StringComparison.OrdinalIgnoreCase))) list.Add(p);
        }
        catch { }
        return list;
    }

    /// <summary>Merges a new reading into the known list: keeps the best actual values seen (links slow down at idle).</summary>
    public static void Merge(List<PcieInfo> known, List<PcieInfo> fresh, bool underLoad)
    {
        foreach (var f in fresh)
        {
            var k = known.FirstOrDefault(x => x.InstanceId == f.InstanceId);
            if (k == null) { f.MeasuredUnderLoad |= underLoad; known.Add(f); continue; }
            if (f.CurGen > k.CurGen) k.CurGen = f.CurGen;
            if (f.CurWidth > k.CurWidth) k.CurWidth = f.CurWidth;
            k.MeasuredUnderLoad |= underLoad;
        }
    }

    private static IEnumerable<string> DeviceIds(string cls)
    {
        if (CM_Get_Device_ID_List_SizeW(out uint len, cls, FilterClass | FilterPresent) != 0 || len == 0) return Array.Empty<string>();
        var buf = new char[len];
        if (CM_Get_Device_ID_ListW(cls, buf, len, FilterClass | FilterPresent) != 0) return Array.Empty<string>();
        return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(s => s.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase));
    }

    private static PcieInfo? Describe(string instanceId, string kind)
    {
        if (CM_Locate_DevNodeW(out uint dev, instanceId, 0) != 0) return null;
        string name = String(dev, DevProps, 14) ?? String(dev, DevProps, 2) ?? instanceId;

        // Walk up to the root port. Every (child, parent) pair is one link: actual = child current,
        // possible = min(child max, parent max). The weakest link limits the device.
        var links = new List<PcieLink>();
        uint node = dev;
        for (int depth = 0; depth < 8; depth++)
        {
            if (CM_Get_Parent(out uint parent, node, 0) != 0) break;
            string pid = Id(parent);
            if (!pid.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) break;
            int cg = UInt(node, 9), cw = UInt(node, 10), mg = UInt(node, 11), mw = UInt(node, 12);
            int pmg = UInt(parent, 11), pmw = UInt(parent, 12);
            if (cg > 0 && cw > 0 && mg > 0 && mw > 0)
                links.Add(new PcieLink(Id(node), cg, cw, pmg > 0 ? Math.Min(mg, pmg) : mg, pmw > 0 ? Math.Min(mw, pmw) : mw));
            node = parent;
        }
        if (links.Count == 0) return null;
        // Bandwidth ~ gen speed × width; pick the link with the lowest share of its possible bandwidth (width counts most).
        static double Bw(int gen, int width) => width * Math.Pow(2, Math.Max(0, gen - 1));
        var worst = links.OrderBy(l => l.CurWidth / (double)l.MaxWidth).ThenBy(l => Bw(l.CurGen, l.CurWidth)).First();
        var bottleneck = links.OrderBy(l => Bw(l.CurGen, l.CurWidth)).First();
        var pick = worst.CurWidth < worst.MaxWidth ? worst : bottleneck;
        return new PcieInfo
        {
            Name = Regex.Replace(name, @"\s+", " ").Trim(), Kind = kind, InstanceId = instanceId,
            CurGen = pick.CurGen, CurWidth = pick.CurWidth, MaxGen = pick.MaxGen, MaxWidth = pick.MaxWidth,
        };
    }

    private static string Id(uint dev)
    {
        var buf = new char[400];
        return CM_Get_Device_IDW(dev, buf, (uint)buf.Length, 0) == 0 ? new string(buf).TrimEnd('\0') : "";
    }

    private static int UInt(uint dev, uint pid)
    {
        var key = new DEVPROPKEY { fmtid = PciProps, pid = pid };
        uint size = 4;
        var buf = new byte[4];
        return CM_Get_DevNode_PropertyW(dev, ref key, out _, buf, ref size, 0) == 0 ? BitConverter.ToInt32(buf, 0) : 0;
    }

    private static string? String(uint dev, Guid fmt, uint pid)
    {
        var key = new DEVPROPKEY { fmtid = fmt, pid = pid };
        uint size = 0;
        CM_Get_DevNode_PropertyW(dev, ref key, out _, null, ref size, 0);
        if (size == 0 || size > 4096) return null;
        var buf = new byte[size];
        if (CM_Get_DevNode_PropertyW(dev, ref key, out _, buf, ref size, 0) != 0) return null;
        var s = System.Text.Encoding.Unicode.GetString(buf).TrimEnd('\0');
        return s.Length == 0 ? null : s;
    }
}
