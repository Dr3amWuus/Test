using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace RigCheck.Core.Tests;

/// <summary>
/// 3D rendering load (like a game): thousands of lit, textured objects with depth test are rendered off-screen.
/// Uses the whole graphics pipeline (geometry, rasterizer, texture units, ROPs) – unlike the compute test.
/// Every ~2 s a fixed reference frame is rendered again and its checksum compared on the GPU:
/// a different image = rendering artefact (unstable GPU/VRAM). Driver crashes (TDR) count as errors as well.
/// </summary>
public sealed class Gpu3dTest : StressTest
{
    public int AdapterIndex { get; set; }
    public string AdapterName { get; set; } = "";

    public override string Name => "GPU-3D";
    public override string Settings => $"{AdapterName}, 3D-Rendering {_width}×{_height} mit Bildfehler-Prüfung";
    public override string LiveStatus => $"{_fps:0} FPS · {_objects} Objekte · {_checks} Bildprüfungen";

    public double AverageFps => RunSeconds > 1 ? _frames / RunSeconds : 0;

    private uint _width = 1920, _height = 1080, _objects;
    private long _frames, _checks;
    private double _fps;
    private bool _verify = true;

    public override IEnumerable<string> ReportLines()
    {
        if (RunSeconds <= 1) yield break;
        yield return $"Ø {AverageFps:0.0} FPS bei {_width}×{_height}, {_objects} Objekte (~{_objects * Tris / 1e6:0.0} Mio. Dreiecke pro Bild)";
        yield return _verify ? $"{_checks} Referenzbilder geprüft" : "Bildprüfung nicht möglich (GPU rendert nicht deterministisch)";
    }

    private const uint SegU = 48, SegV = 24, VertsPerObject = SegU * SegV * 6, Tris = SegU * SegV * 2;

    private const string SceneShader = @"
cbuffer P : register(b0) { float Time; float Aspect; uint Count; uint Iter; };
Texture2D Tex : register(t0);
SamplerState Smp : register(s0);
struct VO { float4 pos : SV_Position; float3 n : NORMAL; float3 w : TEXCOORD0; float2 uv : TEXCOORD1; float3 tint : COLOR; };

static const uint SU = 48, SV = 24;
static const uint2 Corner[6] = { uint2(0,0), uint2(1,0), uint2(0,1), uint2(0,1), uint2(1,0), uint2(1,1) };

float3 rotY(float3 p, float a) { float c = cos(a), s = sin(a); return float3(c*p.x + s*p.z, p.y, -s*p.x + c*p.z); }
float3 rotX(float3 p, float a) { float c = cos(a), s = sin(a); return float3(p.x, c*p.y - s*p.z, s*p.y + c*p.z); }
float hash(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return (x & 0xFFFFFF) / 16777216.0; }

VO vs(uint vid : SV_VertexID, uint iid : SV_InstanceID)
{
    uint quad = vid / 6; uint2 c = Corner[vid % 6];
    uint iu = quad % SU + c.x, iv = quad / SU + c.y;
    float u = iu * (6.2831853 / SU), v = iv * (6.2831853 / SV);
    const float R = 1.0, r = 0.38;
    float3 p = float3((R + r*cos(v))*cos(u), r*sin(v), (R + r*cos(v))*sin(u));
    float3 n = float3(cos(v)*cos(u), sin(v), cos(v)*sin(u));
    float a = Time * (0.6 + 0.9*hash(iid*3u+1u)) + iid;
    p = rotX(rotY(p, a), a*0.7); n = rotX(rotY(n, a), a*0.7);
    float z = 5.0 + 40.0 * hash(iid*7u+2u);
    float3 wpos = p + float3((hash(iid*5u+3u)*2-1) * z * 0.62 * Aspect, (hash(iid*11u+4u)*2-1) * z * 0.62, z);
    VO o;
    const float f = 1.5, zn = 0.5, zf = 100.0;
    o.pos = float4(wpos.x * f / Aspect, wpos.y * f, wpos.z * (zf/(zf-zn)) - zn*zf/(zf-zn), wpos.z);
    o.n = n; o.w = wpos; o.uv = float2(u * 0.6366, v * 0.3183);
    o.tint = 0.45 + 0.55 * float3(hash(iid*13u+5u), hash(iid*17u+6u), hash(iid*19u+7u));
    return o;
}

float4 ps(VO i) : SV_Target
{
    float3 n = normalize(i.n), l = normalize(float3(0.4, 0.7, -0.6)), v = normalize(-i.w), h = normalize(l + v);
    float diff = saturate(dot(n, l)), spec = pow(saturate(dot(n, h)), 48.0);
    float2 uv = i.uv; float3 acc = 0;
    [loop] for (uint k = 0; k < Iter; k++)
    {
        float3 t = Tex.SampleLevel(Smp, uv, 0).rgb;
        acc += t * (1.0 / (k + 1));
        acc += sin(acc * 3.1 + float3(uv, uv.x * uv.y)) * 0.04;
        uv = uv * 1.37 + t.rg * 0.11 + 0.013 * k;
    }
    float3 col = i.tint * (0.12 + diff) * (0.55 + 0.45 * saturate(acc)) + spec;
    return float4(saturate(col), 1);
}";

    private const string HashShader = @"
cbuffer P : register(b0) { uint W; uint H; uint A; uint B; };
Texture2D<float4> Img : register(t0);
RWStructuredBuffer<uint> Out : register(u0);
groupshared uint sSum[256];
groupshared uint sX[256];
[numthreads(16, 16, 1)]
void main(uint3 id : SV_DispatchThreadID, uint gi : SV_GroupIndex)
{
    uint v = 0, x = 0;
    if (id.x < W && id.y < H)
    {
        float4 c = Img.Load(int3(id.xy, 0));
        uint idx = id.y * W + id.x;
        v = ((asuint(c.r) * 3u) ^ (asuint(c.g) * 5u) ^ (asuint(c.b) * 7u) ^ (asuint(c.a) * 11u)) * (idx * 2654435761u | 1u);
        x = v ^ idx;
    }
    sSum[gi] = v; sX[gi] = x;
    GroupMemoryBarrierWithGroupSync();
    for (uint s = 128; s > 0; s >>= 1)
    {
        if (gi < s) { sSum[gi] += sSum[gi + s]; sX[gi] ^= sX[gi + s]; }
        GroupMemoryBarrierWithGroupSync();
    }
    if (gi == 0) { InterlockedAdd(Out[0], sSum[0]); InterlockedXor(Out[1], sX[0]); }
}";

    public override Task RunAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Der 3D-Test benötigt Windows (Direct3D 11).");
        return Task.Factory.StartNew(() =>
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            Run(ct);
        }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void Run(CancellationToken ct)
    {
        var (device, ctx) = GpuDevice.Create(AdapterIndex);
        using var _d = device; using var _c = ctx;
        bool software = AdapterName.Contains("Basic Render", StringComparison.OrdinalIgnoreCase) || AdapterName.Contains("WARP", StringComparison.OrdinalIgnoreCase);
        if (software) { _width = 640; _height = 360; }

        using var vs = device.CreateVertexShader(GpuDevice.CompileBytes(SceneShader, "vs", "vs_5_0"));
        using var ps = device.CreatePixelShader(GpuDevice.CompileBytes(SceneShader, "ps", "ps_5_0"));
        using var hashCs = device.CreateComputeShader(GpuDevice.CompileBytes(HashShader, "main", "cs_5_0"));

        using var color = device.CreateTexture2D(new Texture2DDescription
        {
            Width = _width, Height = _height, MipLevels = 1, ArraySize = 1, Format = Format.R8G8B8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
        });
        using var rtv = device.CreateRenderTargetView(color);
        using var colorSrv = device.CreateShaderResourceView(color);
        using var depth = device.CreateTexture2D(new Texture2DDescription
        {
            Width = _width, Height = _height, MipLevels = 1, ArraySize = 1, Format = Format.D32_Float,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.DepthStencil,
        });
        using var dsv = device.CreateDepthStencilView(depth);

        // Procedural texture (1024², noise + rings) – keeps the texture units busy.
        const uint T = 1024;
        var texData = new uint[T * T];
        for (uint y = 0; y < T; y++)
            for (uint x = 0; x < T; x++)
            {
                uint h = (x * 73856093u) ^ (y * 19349663u); h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                double ring = 0.5 + 0.5 * Math.Sin(Math.Sqrt((x - 512.0) * (x - 512.0) + (y - 512.0) * (y - 512.0)) * 0.15);
                uint r = (uint)(ring * 200) + (h & 55), g = (uint)((h >> 8) & 255), b = (uint)(255 - ring * 180);
                texData[y * T + x] = Math.Min(r, 255u) | (g << 8) | (Math.Min(b, 255u) << 16) | 0xFF000000u;
            }
        using var tex = device.CreateTexture2D(new Texture2DDescription
        {
            Width = T, Height = T, MipLevels = 1, ArraySize = 1, Format = Format.R8G8B8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource,
        });
        ctx.UpdateSubresource(texData, tex, 0, T * 4, 0, null);
        using var texSrv = device.CreateShaderResourceView(tex);
        using var sampler = device.CreateSamplerState(SamplerDescription.LinearWrap);
        using var raster = device.CreateRasterizerState(RasterizerDescription.CullNone);
        using var cb = device.CreateBuffer(new BufferDescription(16, BindFlags.ConstantBuffer, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0));
        using var hashCb = GpuDevice.Constants(device);
        using var hashBuf = GpuDevice.StructuredUav(device, 4, out var hashUav);
        using var _hu = hashUav;
        using var staging = GpuDevice.Staging(device, 16);

        uint iter = software ? 2u : 12u;
        float aspect = (float)_width / _height;
        void SetScene(float time, uint count)
        {
            uint[] p = { BitConverter.SingleToUInt32Bits(time), BitConverter.SingleToUInt32Bits(aspect), count, iter };
            ctx.UpdateSubresource(p, cb, 0, 0, 0, null);
        }

        void Draw(float time, uint count)
        {
            SetScene(time, count);
            ctx.OMSetRenderTargets(rtv, dsv);
            ctx.RSSetViewport(new Viewport(0, 0, _width, _height, 0, 1));
            ctx.RSSetState(raster);
            ctx.IASetInputLayout(null);
            ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            ctx.VSSetShader(vs); ctx.VSSetConstantBuffer(0, cb);
            ctx.PSSetShader(ps); ctx.PSSetConstantBuffer(0, cb);
            ctx.PSSetShaderResource(0, texSrv); ctx.PSSetSampler(0, sampler);
            ctx.ClearRenderTargetView(rtv, new Color4(0.05f, 0.06f, 0.08f, 1f));
            ctx.ClearDepthStencilView(dsv, DepthStencilClearFlags.Depth, 1f, 0);
            ctx.DrawInstanced(VertsPerObject, count, 0, 0);
        }

        (uint sum, uint xor) Hash()
        {
            ctx.OMSetRenderTargets((ID3D11RenderTargetView?)null!, (ID3D11DepthStencilView?)null);
            ctx.ClearUnorderedAccessView(hashUav, new Int4(0, 0, 0, 0));
            GpuDevice.SetConstants(ctx, hashCb, _width, _height, 0, 0);
            ctx.CSSetShader(hashCs);
            ctx.CSSetConstantBuffer(0, hashCb);
            ctx.CSSetShaderResource(0, colorSrv);
            ctx.CSSetUnorderedAccessView(0, hashUav);
            ctx.Dispatch((_width + 15) / 16, (_height + 15) / 16, 1);
            ctx.CSSetShaderResource(0, null!);
            ctx.CopyResource(staging, hashBuf);
            var map = ctx.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            try { return ((uint)Marshal.ReadInt32(map.DataPointer, 0), (uint)Marshal.ReadInt32(map.DataPointer, 4)); }
            finally { ctx.Unmap(staging, 0); }
        }

        void Sync() => GpuDevice.ReadUInt(ctx, hashBuf, staging);

        try
        {
            // Calibrate the number of objects: one frame ~25 ms.
            _objects = software ? 6u : 400u;
            for (int i = 0; i < 6 && !ct.IsCancellationRequested; i++)
            {
                Draw(0.5f, _objects); Sync();
                var sw = Stopwatch.StartNew();
                Draw(0.6f, _objects); Draw(0.7f, _objects); Sync();
                double ms = Math.Max(0.1, sw.Elapsed.TotalMilliseconds / 2);
                _objects = (uint)Math.Clamp(_objects * 25 / ms, 4, 20000);
            }

            // Reference frame (rendered three times – must be identical, otherwise verification is not possible).
            const float RefTime = 1.2345f;
            Draw(RefTime, _objects); var reference = Hash();
            for (int i = 0; i < 2; i++)
            {
                Draw(RefTime, _objects);
                if (Hash() != reference && !InjectFaults) { _verify = false; break; }
            }
            Log(_verify ? $"Gestartet: {Settings}, {_objects} Objekte pro Bild" : "Bildprüfung deaktiviert – die Grafikkarte liefert nicht bei jedem Durchlauf identische Bilder.");

            var clock = Stopwatch.StartNew();
            var fpsWatch = Stopwatch.StartNew();
            long fpsFrames = 0, lastCheck = 0;
            MarkLoadStarted();
            while (!ct.IsCancellationRequested)
            {
                Draw((float)clock.Elapsed.TotalSeconds, _objects);
                _frames++; fpsFrames++;
                if (_frames % 3 == 0) Sync();
                if (fpsWatch.ElapsedMilliseconds >= 1000)
                {
                    _fps = fpsFrames * 1000.0 / fpsWatch.ElapsedMilliseconds;
                    fpsFrames = 0; fpsWatch.Restart();
                }
                if (_verify && clock.ElapsedMilliseconds - lastCheck >= 2000)
                {
                    lastCheck = clock.ElapsedMilliseconds;
                    Draw(RefTime, _objects);
                    var hsh = Hash();
                    _checks++;
                    if (InjectFaults && _checks == 3) hsh.sum ^= 1;
                    if (hsh != reference) ReportError($"Bildfehler (Artefakt) im Referenzbild – Prüfung {_checks}");
                }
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
}
