using System.Diagnostics;
using System.Runtime.InteropServices;
using RigCheck.Core.Hardware;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace RigCheck.Core.Tests;

public enum GpuTestMode { Compute, Vram }

/// <summary>Direct3D 11 device helpers (Windows only).</summary>
public static class GpuDevice
{
    /// <summary>Developer switch (env RIGCHECK_ALLOW_WARP=1): use the software renderer, e.g. on CI machines without GPU.</summary>
    public static readonly bool AllowSoftware = Environment.GetEnvironmentVariable("RIGCHECK_ALLOW_WARP") == "1";

    public static byte[] CompileBytes(string hlsl, string entry, string profile) =>
        Compiler.Compile(hlsl, entry, "rigcheck.hlsl", profile, ShaderFlags.OptimizationLevel3, EffectFlags.None).ToArray();

    public static List<GpuAdapterInfo> EnumerateAdapters()
    {
        var list = new List<GpuAdapterInfo>();
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint i = 0; factory.EnumAdapters1(i, out IDXGIAdapter1 adapter).Success; i++)
        {
            using (adapter)
            {
                var d = adapter.Description1;
                // skip WARP / Basic Render Driver (allowed for automated tests on machines without GPU)
                if (((d.Flags & AdapterFlags.Software) != 0 || d.VendorId == 0x1414) && !AllowSoftware) continue;
                list.Add(new GpuAdapterInfo((int)i, d.Description.Trim(), (ulong)(nuint)d.DedicatedVideoMemory, d.VendorId));
            }
        }
        return list;
    }

    public static (ID3D11Device device, ID3D11DeviceContext ctx) Create(int adapterIndex)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        factory.EnumAdapters1((uint)adapterIndex, out IDXGIAdapter1 adapter).CheckError();
        using (adapter)
        {
            D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.None,
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 }, out ID3D11Device device, out ID3D11DeviceContext ctx).CheckError();
            return (device, ctx);
        }
    }

    public static ID3D11ComputeShader Compile(ID3D11Device device, string hlsl)
    {
        var bytecode = Compiler.Compile(hlsl, "main", "rigcheck.hlsl", "cs_5_0", ShaderFlags.OptimizationLevel3, EffectFlags.None);
        return device.CreateComputeShader(bytecode.Span, null);
    }

    public static ID3D11Buffer StructuredUav(ID3D11Device device, uint elements, out ID3D11UnorderedAccessView uav)
    {
        var desc = new BufferDescription(elements * 4, BindFlags.UnorderedAccess, ResourceUsage.Default, CpuAccessFlags.None,
            ResourceOptionFlags.BufferStructured, 4);
        var buf = device.CreateBuffer(desc);
        uav = device.CreateUnorderedAccessView(buf, new UnorderedAccessViewDescription(buf, Format.Unknown, 0, elements, BufferUnorderedAccessViewFlags.None));
        return buf;
    }

    public static ID3D11Buffer Staging(ID3D11Device device, uint bytes) =>
        device.CreateBuffer(new BufferDescription(bytes, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read, ResourceOptionFlags.None, 0));

    public static ID3D11Buffer Constants(ID3D11Device device) =>
        device.CreateBuffer(new BufferDescription(16, BindFlags.ConstantBuffer, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0));

    public static void SetConstants(ID3D11DeviceContext ctx, ID3D11Buffer cb, uint a, uint b, uint c, uint d)
    {
        uint[] data = { a, b, c, d };
        ctx.UpdateSubresource(data, cb, 0, 0, 0, null);
    }

    /// <summary>Copies a GPU buffer to a staging buffer and reads the first uint (blocks until the GPU is done).</summary>
    public static uint ReadUInt(ID3D11DeviceContext ctx, ID3D11Buffer src, ID3D11Buffer staging, int index = 0)
    {
        ctx.CopyResource(staging, src);
        var map = ctx.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try { return (uint)Marshal.ReadInt32(map.DataPointer, index * 4); }
        finally { ctx.Unmap(staging, 0); }
    }
}

/// <summary>
/// GPU stability test.
///  - Compute: ~1 million GPU threads iterate a chaotic FP map; every result is compared on the GPU against
///    the reference from the first run. Mismatches = calculation errors (unstable core clock / undervolt).
///  - VRAM: fills most of the video memory with patterns and verifies them (memory OC / defective VRAM).
/// A driver crash / "device removed" (TDR) is reported as error as well.
/// </summary>
public sealed class GpuStressTest : StressTest
{
    public int AdapterIndex { get; set; }
    public string AdapterName { get; set; } = "";
    public GpuTestMode Mode { get; set; } = GpuTestMode.Compute;
    public int LoadPercent { get; set; } = 100;
    public int VramPercent { get; set; } = 80;
    /// <summary>&gt; 0: benchmark mode – ends by itself after this many seconds of full load.</summary>
    public int StopAfterSeconds { get; set; }

    public double AverageGflops => Mode == GpuTestMode.Compute && RunSeconds > 1 ? _rate.Total / RunSeconds / 1e9 : 0;

    private readonly RateMeter _rate = new();
    private long _dispatches;
    private uint _iterations;
    private long _vramBytes;

    public override string Name => StopAfterSeconds > 0 ? "GPU-Benchmark" : "GPU";

    public override IEnumerable<string> ReportLines()
    {
        if (RunSeconds <= 1) yield break;
        if (Mode == GpuTestMode.Compute)
        {
            yield return $"Ø Rechenleistung: {AverageGflops:0} GFLOPS (FP32)";
            if (StopAfterSeconds > 0) yield return $"GPU-Punkte: {AverageGflops / 10:0}";
        }
        else yield return $"Getesteter Grafikspeicher: {SystemInfo.FormatBytes(_vramBytes)}, Ø {_rate.Total / RunSeconds / 1e9:0.0} GB/s";
    }

    public override string Settings => Mode == GpuTestMode.Compute
        ? $"{AdapterName}, Rechenlast {LoadPercent} %"
        : $"{AdapterName}, VRAM-Test {VramPercent} % des Grafikspeichers";

    public override string LiveStatus => Mode == GpuTestMode.Compute
        ? $"{_rate.Rate / 1e9:0} GFLOPS · {_dispatches} Durchläufe"
        : $"{_rate.Rate / 1e9:0.0} GB/s · {SystemInfo.FormatBytes(_vramBytes)} VRAM · {_dispatches} Durchläufe";

    private const uint Groups = 4096, GroupSize = 256, ThreadsTotal = Groups * GroupSize;

    private const string ComputeShader = @"
cbuffer Params : register(b0) { uint Iterations; uint Mode; uint Seed; uint Pad; };
RWStructuredBuffer<uint> Reference : register(u0);
RWStructuredBuffer<uint> Errors    : register(u1);

float4 init4(uint id, uint k)
{
    uint4 h = uint4(id * 747796405u + k * 2891336453u + Seed, id ^ (k * 0x9E3779B9u), id + k * 0x85EBCA6Bu, id * 0xC2B2AE35u + k);
    h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
    return 0.1 + 0.8 * (float4(h & 0xFFFFFF) / 16777216.0);
}

[numthreads(256, 1, 1)]
void main(uint3 tid : SV_DispatchThreadID)
{
    uint id = tid.x;
    const float4 r = float4(3.9701, 3.9802, 3.9903, 3.9954);
    float4 a = init4(id, 0), b = init4(id, 1), c = init4(id, 2), d = init4(id, 3);
    float4 e = init4(id, 4), f = init4(id, 5), g = init4(id, 6), h = init4(id, 7);
    [loop] for (uint i = 0; i < Iterations; i++)
    {
        a = mad(-a, a, a) * r; b = mad(-b, b, b) * r; c = mad(-c, c, c) * r; d = mad(-d, d, d) * r;
        e = mad(-e, e, e) * r; f = mad(-f, f, f) * r; g = mad(-g, g, g) * r; h = mad(-h, h, h) * r;
    }
    uint4 s = asuint(a) ^ (asuint(b) * 3u) ^ (asuint(c) * 5u) ^ (asuint(d) * 7u) ^ (asuint(e) * 11u) ^ (asuint(f) * 13u) ^ (asuint(g) * 17u) ^ (asuint(h) * 19u);
    uint v = s.x ^ (s.y * 0x9E3779B9u) ^ (s.z * 0x85EBCA6Bu) ^ (s.w * 0xC2B2AE35u);
    if (Mode == 0) Reference[id] = v;
    else if (Reference[id] != v) InterlockedAdd(Errors[0], 1);
}";

    private const string VramShader = @"
cbuffer Params : register(b0) { uint Count; uint PassNo; uint Phase; uint Stride; };
RWStructuredBuffer<uint> Buf    : register(u0);
RWStructuredBuffer<uint> Errors : register(u1);

uint pattern(uint i)
{
    uint x = i * 2654435761u ^ (PassNo * 0x9E3779B9u);
    x ^= x >> 15; x *= 0x2c1b3c6du; x ^= x >> 12; x *= 0x297a2d39u; x ^= x >> 15;
    return (PassNo & 1) ? ~x : x;
}

[numthreads(256, 1, 1)]
void main(uint3 tid : SV_DispatchThreadID)
{
    for (uint i = tid.x; i < Count; i += Stride)
    {
        if (Phase == 0) Buf[i] = pattern(i);
        else if (Buf[i] != pattern(i)) InterlockedAdd(Errors[0], 1);
    }
}";

    public override Task RunAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Der GPU-Test benötigt Windows (Direct3D 11).");
        return Task.Factory.StartNew(() =>
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            if (Mode == GpuTestMode.Compute) RunCompute(ct); else RunVram(ct);
        }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void RunCompute(CancellationToken ct)
    {
        var (device, ctx) = GpuDevice.Create(AdapterIndex);
        using var _d = device; using var _c = ctx;
        using var shader = GpuDevice.Compile(device, ComputeShader);
        using var reference = GpuDevice.StructuredUav(device, ThreadsTotal, out var refUav);
        using var errors = GpuDevice.StructuredUav(device, 4, out var errUav);
        using var staging = GpuDevice.Staging(device, 16);
        using var cb = GpuDevice.Constants(device);
        using var _u1 = refUav; using var _u2 = errUav;

        ctx.CSSetShader(shader);
        ctx.CSSetConstantBuffer(0, cb);
        ctx.CSSetUnorderedAccessViews(0, new[] { refUav, errUav });

        try
        {
            // Calibrate: one dispatch should take ~40 ms (well below the 2 s driver watchdog).
            _iterations = 256;
            for (int i = 0; i < 6 && !ct.IsCancellationRequested; i++)
            {
                GpuDevice.SetConstants(ctx, cb, _iterations, 0, 12345, 0);
                var sw = Stopwatch.StartNew();
                ctx.Dispatch(Groups, 1, 1);
                GpuDevice.ReadUInt(ctx, errors, staging);
                double ms = Math.Max(0.05, sw.Elapsed.TotalMilliseconds);
                _iterations = (uint)Math.Clamp(_iterations * 40 / ms, 64, 1 << 20);
            }
            // Reference run with the final iteration count.
            GpuDevice.SetConstants(ctx, cb, _iterations, 0, 12345, 0);
            ctx.Dispatch(Groups, 1, 1);
            ctx.ClearUnorderedAccessView(errUav, new Vortice.Mathematics.Int4(0, 0, 0, 0));
            GpuDevice.ReadUInt(ctx, errors, staging);
            GpuDevice.SetConstants(ctx, cb, _iterations, 1, 12345, 0);
            Log($"Gestartet: {Settings} ({_iterations} Iterationen pro Durchlauf)");

            long flopsPerDispatch = (long)ThreadsTotal * _iterations * 8 * 4 * 3;
            uint lastErrors = 0;
            MarkLoadStarted();
            while (!ct.IsCancellationRequested && (StopAfterSeconds <= 0 || RunSeconds < StopAfterSeconds))
            {
                var sw = Stopwatch.StartNew();
                ctx.Dispatch(Groups, 1, 1);
                ctx.Dispatch(Groups, 1, 1);
                uint e = GpuDevice.ReadUInt(ctx, errors, staging);
                double ms = sw.Elapsed.TotalMilliseconds;
                _dispatches += 2;
                _rate.Add(2 * flopsPerDispatch);
                if (e != lastErrors)
                {
                    ReportError($"GPU-Rechenfehler: {e - lastErrors} falsche Ergebnisse in Durchlauf {_dispatches}");
                    lastErrors = e;
                }
                if (LoadPercent < 100 && LoadPercent > 0)
                    ct.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(ms * (100 - LoadPercent) / LoadPercent));
            }
        }
        catch (SharpGen.Runtime.SharpGenException ex) when (!ct.IsCancellationRequested)
        {
            ReportError($"GPU-Treiber abgestürzt / Gerät entfernt: {device.DeviceRemovedReason} ({ex.Message})");
        }
        finally
        {
            MarkLoadStopped();
            try { ctx.ClearState(); } catch { }
        }
    }

    private void RunVram(CancellationToken ct)
    {
        var (device, ctx) = GpuDevice.Create(AdapterIndex);
        using var _d = device; using var _c = ctx;
        using var shader = GpuDevice.Compile(device, VramShader);
        using var errors = GpuDevice.StructuredUav(device, 4, out var errUav);
        using var staging = GpuDevice.Staging(device, 16);
        using var cb = GpuDevice.Constants(device);
        using var _u = errUav;

        var info = SystemInfo.Gpus.FirstOrDefault(g => g.Index == AdapterIndex);
        ulong vram = info?.DedicatedVideoMemory ?? (2UL << 30);
        ulong target = vram * (ulong)Math.Clamp(VramPercent, 10, 95) / 100;
        const uint BlockElems = 32u << 20; // 128 MB per buffer (always allowed in D3D11)
        var buffers = new List<(ID3D11Buffer buf, ID3D11UnorderedAccessView uav)>();
        try
        {
            while ((ulong)buffers.Count * BlockElems * 4 < target && !ct.IsCancellationRequested)
            {
                try
                {
                    var b = GpuDevice.StructuredUav(device, BlockElems, out var uav);
                    buffers.Add((b, uav));
                }
                catch { break; }
            }
            _vramBytes = (long)buffers.Count * BlockElems * 4;
            if (buffers.Count == 0) throw new InvalidOperationException("Konnte keinen Grafikspeicher reservieren.");
            Log($"Gestartet: {SystemInfo.FormatBytes(_vramBytes)} VRAM reserviert ({Settings})");

            ctx.CSSetShader(shader);
            ctx.CSSetConstantBuffer(0, cb);
            uint pass = 0, lastErrors = 0;
            MarkLoadStarted();
            while (!ct.IsCancellationRequested)
            {
                for (uint phase = 0; phase < 2 && !ct.IsCancellationRequested; phase++)
                {
                    GpuDevice.SetConstants(ctx, cb, BlockElems, pass, phase, ThreadsTotal);
                    foreach (var (_, uav) in buffers)
                    {
                        ctx.CSSetUnorderedAccessViews(0, new[] { uav, errUav });
                        ctx.Dispatch(Groups, 1, 1);
                    }
                }
                uint e = GpuDevice.ReadUInt(ctx, errors, staging);
                _rate.Add(2L * _vramBytes);
                _dispatches++;
                if (e != lastErrors)
                {
                    ReportError($"VRAM-Fehler: {e - lastErrors} falsche Werte in Durchlauf {pass + 1}");
                    lastErrors = e;
                }
                pass++;
            }
        }
        catch (SharpGen.Runtime.SharpGenException ex) when (!ct.IsCancellationRequested)
        {
            ReportError($"GPU-Treiber abgestürzt / Gerät entfernt: {device.DeviceRemovedReason} ({ex.Message})");
        }
        finally
        {
            MarkLoadStopped();
            try { ctx.ClearState(); } catch { }
            foreach (var (b, u) in buffers) { u.Dispose(); b.Dispose(); }
        }
    }
}
