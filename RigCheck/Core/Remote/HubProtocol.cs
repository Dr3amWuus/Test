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
    /// <summary>stop | start (start = Komplettcheck with the PC's saved configuration)</summary>
    public string Type { get; set; } = "";
}

public static class HubProtocol
{
    public const string TokenHeader = "X-RigCheck-Token";
    public const int Version = 1;
}
