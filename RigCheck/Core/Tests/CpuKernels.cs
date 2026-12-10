using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace RigCheck.Core.Tests;

public enum CpuKernel { Auto, Avx512, Avx2Fma, Sse, Integer }

/// <summary>
/// Compute kernels for the CPU test. Every kernel is fully deterministic: the same seed always gives the
/// bit-identical result on healthy hardware. The FP kernels iterate the chaotic logistic map
/// x = r·(x − x²) on many independent vector chains – this keeps the FMA units saturated, makes the data
/// toggle constantly (= maximum heat) and amplifies any single bit error into a completely different result.
/// </summary>
public static unsafe class CpuKernels
{
    public static CpuKernel Best =>
        Avx512F.IsSupported ? CpuKernel.Avx512 :
        Fma.IsSupported && Avx2.IsSupported ? CpuKernel.Avx2Fma :
        Sse2.IsSupported ? CpuKernel.Sse : CpuKernel.Integer;

    public static CpuKernel Resolve(CpuKernel k) => k == CpuKernel.Auto ? Best : k;

    public static bool IsSupported(CpuKernel k) => k switch
    {
        CpuKernel.Auto or CpuKernel.Integer => true,
        CpuKernel.Avx512 => Avx512F.IsSupported,
        CpuKernel.Avx2Fma => Fma.IsSupported && Avx2.IsSupported,
        CpuKernel.Sse => Sse2.IsSupported,
        _ => false,
    };

    public static string DisplayName(CpuKernel k) => k switch
    {
        CpuKernel.Auto => $"Automatisch ({DisplayName(Best)})",
        CpuKernel.Avx512 => "AVX-512 (maximale Last)",
        CpuKernel.Avx2Fma => "AVX2 + FMA (sehr hohe Last)",
        CpuKernel.Sse => "SSE (mittlere Last)",
        CpuKernel.Integer => "Integer / ALU (niedrige Last, hohe Taktraten)",
        _ => k.ToString(),
    };

    /// <summary>Number of floating point (or integer) operations per step, used for GFLOPS.</summary>
    public static long OpsPerStep(CpuKernel k) => k switch
    {
        CpuKernel.Avx512 => 16 * 8 * 3,   // 16 chains * 8 lanes * (FMA=2 + MUL=1)
        CpuKernel.Avx2Fma => 12 * 4 * 3,
        CpuKernel.Sse => 12 * 2 * 3,
        CpuKernel.Integer => 8 * 5,
        _ => 1,
    };

    // ---------------------------------------------------------------- helpers

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SplitMix(ref ulong s)
    {
        s += 0x9E3779B97F4A7C15UL;
        ulong z = s;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform double in [0.1, 0.9].</summary>
    private static double U(ref ulong s) => 0.1 + 0.8 * ((SplitMix(ref s) >> 11) * (1.0 / 9007199254740992.0));

    private static Vector128<double> V128(ref ulong s) { double a = U(ref s), b = U(ref s); return Vector128.Create(a, b); }
    private static Vector256<double> V256(ref ulong s) { double a = U(ref s), b = U(ref s), c = U(ref s), d = U(ref s); return Vector256.Create(a, b, c, d); }
    private static Vector512<double> V512(ref ulong s) => Vector512.Create(V256(ref s), V256(ref s));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mix(ulong h, ulong v)
    {
        h ^= v;
        h *= 0x100000001B3UL;
        return h ^ (h >> 29);
    }

    private static ulong H(ulong h, Vector128<double> v) { var u = v.AsUInt64(); for (int i = 0; i < 2; i++) h = Mix(h, u.GetElement(i)); return h; }
    private static ulong H(ulong h, Vector256<double> v) { var u = v.AsUInt64(); for (int i = 0; i < 4; i++) h = Mix(h, u.GetElement(i)); return h; }
    private static ulong H(ulong h, Vector512<double> v) { var u = v.AsUInt64(); for (int i = 0; i < 8; i++) h = Mix(h, u.GetElement(i)); return h; }

    private const ulong HashInit = 0xCBF29CE484222325UL;

    // ---------------------------------------------------------------- register kernels ("small" data set)

    public static ulong RunRegisters(CpuKernel k, ulong seed, long steps) => Resolve(k) switch
    {
        CpuKernel.Avx512 => Avx512Regs(seed, steps),
        CpuKernel.Avx2Fma => Avx2Regs(seed, steps),
        CpuKernel.Sse => SseRegs(seed, steps),
        _ => IntegerRegs(seed, steps),
    };

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public static ulong Avx2Regs(ulong seed, long steps)
    {
        ulong s = seed;
        var r = Vector256.Create(3.9701, 3.9802, 3.9903, 3.9954);
        Vector256<double> x0 = V256(ref s), x1 = V256(ref s), x2 = V256(ref s), x3 = V256(ref s),
                          x4 = V256(ref s), x5 = V256(ref s), x6 = V256(ref s), x7 = V256(ref s),
                          x8 = V256(ref s), x9 = V256(ref s), x10 = V256(ref s), x11 = V256(ref s);
        for (long i = 0; i < steps; i++)
        {
            x0 = Avx.Multiply(Fma.MultiplyAddNegated(x0, x0, x0), r);
            x1 = Avx.Multiply(Fma.MultiplyAddNegated(x1, x1, x1), r);
            x2 = Avx.Multiply(Fma.MultiplyAddNegated(x2, x2, x2), r);
            x3 = Avx.Multiply(Fma.MultiplyAddNegated(x3, x3, x3), r);
            x4 = Avx.Multiply(Fma.MultiplyAddNegated(x4, x4, x4), r);
            x5 = Avx.Multiply(Fma.MultiplyAddNegated(x5, x5, x5), r);
            x6 = Avx.Multiply(Fma.MultiplyAddNegated(x6, x6, x6), r);
            x7 = Avx.Multiply(Fma.MultiplyAddNegated(x7, x7, x7), r);
            x8 = Avx.Multiply(Fma.MultiplyAddNegated(x8, x8, x8), r);
            x9 = Avx.Multiply(Fma.MultiplyAddNegated(x9, x9, x9), r);
            x10 = Avx.Multiply(Fma.MultiplyAddNegated(x10, x10, x10), r);
            x11 = Avx.Multiply(Fma.MultiplyAddNegated(x11, x11, x11), r);
        }
        ulong h = HashInit;
        h = H(h, x0); h = H(h, x1); h = H(h, x2); h = H(h, x3); h = H(h, x4); h = H(h, x5);
        h = H(h, x6); h = H(h, x7); h = H(h, x8); h = H(h, x9); h = H(h, x10); h = H(h, x11);
        return h;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public static ulong Avx512Regs(ulong seed, long steps)
    {
        ulong s = seed;
        var r = Vector512.Create(3.9701, 3.9802, 3.9903, 3.9954, 3.9711, 3.9812, 3.9913, 3.9964);
        Vector512<double> x0 = V512(ref s), x1 = V512(ref s), x2 = V512(ref s), x3 = V512(ref s),
                          x4 = V512(ref s), x5 = V512(ref s), x6 = V512(ref s), x7 = V512(ref s),
                          x8 = V512(ref s), x9 = V512(ref s), x10 = V512(ref s), x11 = V512(ref s),
                          x12 = V512(ref s), x13 = V512(ref s), x14 = V512(ref s), x15 = V512(ref s);
        for (long i = 0; i < steps; i++)
        {
            x0 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x0, x0, x0), r);
            x1 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x1, x1, x1), r);
            x2 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x2, x2, x2), r);
            x3 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x3, x3, x3), r);
            x4 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x4, x4, x4), r);
            x5 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x5, x5, x5), r);
            x6 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x6, x6, x6), r);
            x7 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x7, x7, x7), r);
            x8 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x8, x8, x8), r);
            x9 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x9, x9, x9), r);
            x10 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x10, x10, x10), r);
            x11 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x11, x11, x11), r);
            x12 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x12, x12, x12), r);
            x13 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x13, x13, x13), r);
            x14 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x14, x14, x14), r);
            x15 = Avx512F.Multiply(Avx512F.FusedMultiplyAddNegated(x15, x15, x15), r);
        }
        ulong h = HashInit;
        h = H(h, x0); h = H(h, x1); h = H(h, x2); h = H(h, x3); h = H(h, x4); h = H(h, x5); h = H(h, x6); h = H(h, x7);
        h = H(h, x8); h = H(h, x9); h = H(h, x10); h = H(h, x11); h = H(h, x12); h = H(h, x13); h = H(h, x14); h = H(h, x15);
        return h;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public static ulong SseRegs(ulong seed, long steps)
    {
        ulong s = seed;
        var r = Vector128.Create(3.9701, 3.9903);
        Vector128<double> x0 = V128(ref s), x1 = V128(ref s), x2 = V128(ref s), x3 = V128(ref s),
                          x4 = V128(ref s), x5 = V128(ref s), x6 = V128(ref s), x7 = V128(ref s),
                          x8 = V128(ref s), x9 = V128(ref s), x10 = V128(ref s), x11 = V128(ref s);
        for (long i = 0; i < steps; i++)
        {
            x0 = Sse2.Multiply(Sse2.Subtract(x0, Sse2.Multiply(x0, x0)), r);
            x1 = Sse2.Multiply(Sse2.Subtract(x1, Sse2.Multiply(x1, x1)), r);
            x2 = Sse2.Multiply(Sse2.Subtract(x2, Sse2.Multiply(x2, x2)), r);
            x3 = Sse2.Multiply(Sse2.Subtract(x3, Sse2.Multiply(x3, x3)), r);
            x4 = Sse2.Multiply(Sse2.Subtract(x4, Sse2.Multiply(x4, x4)), r);
            x5 = Sse2.Multiply(Sse2.Subtract(x5, Sse2.Multiply(x5, x5)), r);
            x6 = Sse2.Multiply(Sse2.Subtract(x6, Sse2.Multiply(x6, x6)), r);
            x7 = Sse2.Multiply(Sse2.Subtract(x7, Sse2.Multiply(x7, x7)), r);
            x8 = Sse2.Multiply(Sse2.Subtract(x8, Sse2.Multiply(x8, x8)), r);
            x9 = Sse2.Multiply(Sse2.Subtract(x9, Sse2.Multiply(x9, x9)), r);
            x10 = Sse2.Multiply(Sse2.Subtract(x10, Sse2.Multiply(x10, x10)), r);
            x11 = Sse2.Multiply(Sse2.Subtract(x11, Sse2.Multiply(x11, x11)), r);
        }
        ulong h = HashInit;
        h = H(h, x0); h = H(h, x1); h = H(h, x2); h = H(h, x3); h = H(h, x4); h = H(h, x5);
        h = H(h, x6); h = H(h, x7); h = H(h, x8); h = H(h, x9); h = H(h, x10); h = H(h, x11);
        return h;
    }

    /// <summary>Integer ALU / multiplier kernel: 8 independent chains of bijective mixing steps.</summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public static ulong IntegerRegs(ulong seed, long steps)
    {
        ulong s = seed;
        ulong a = SplitMix(ref s), b = SplitMix(ref s), c = SplitMix(ref s), d = SplitMix(ref s),
              e = SplitMix(ref s), f = SplitMix(ref s), g = SplitMix(ref s), k = SplitMix(ref s);
        const ulong M = 0xBF58476D1CE4E5B9UL, K = 0x9E3779B97F4A7C15UL;
        for (long i = 0; i < steps; i++)
        {
            a *= M; a ^= a >> 29; a = BitOperations.RotateLeft(a, 17) + K;
            b *= M; b ^= b >> 29; b = BitOperations.RotateLeft(b, 17) + K;
            c *= M; c ^= c >> 29; c = BitOperations.RotateLeft(c, 17) + K;
            d *= M; d ^= d >> 29; d = BitOperations.RotateLeft(d, 17) + K;
            e *= M; e ^= e >> 29; e = BitOperations.RotateLeft(e, 17) + K;
            f *= M; f ^= f >> 29; f = BitOperations.RotateLeft(f, 17) + K;
            g *= M; g ^= g >> 29; g = BitOperations.RotateLeft(g, 17) + K;
            k *= M; k ^= k >> 29; k = BitOperations.RotateLeft(k, 17) + K;
        }
        ulong h = HashInit;
        h = Mix(h, a); h = Mix(h, b); h = Mix(h, c); h = Mix(h, d); h = Mix(h, e); h = Mix(h, f); h = Mix(h, g); h = Mix(h, k);
        return h;
    }

    // ---------------------------------------------------------------- array kernel ("medium"/"large" data set)

    /// <summary>
    /// Logistic map over a buffer of <paramref name="len"/> vectors (multiple of 8): stresses caches / memory
    /// controller together with the FPU. Uses AVX2+FMA if available, otherwise SSE2.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public static ulong RunArray(Vector256<double>* buf, int len, ulong seed, int passes, int steps)
    {
        ulong s = seed;
        for (int i = 0; i < len; i++) buf[i] = V256(ref s);
        var r = Vector256.Create(3.9701, 3.9802, 3.9903, 3.9954);
        bool fma = Fma.IsSupported;
        for (int p = 0; p < passes; p++)
        {
            for (int i = 0; i < len; i += 8)
            {
                Vector256<double> a = buf[i], b = buf[i + 1], c = buf[i + 2], d = buf[i + 3],
                                  e = buf[i + 4], f = buf[i + 5], g = buf[i + 6], h = buf[i + 7];
                if (fma)
                {
                    for (int k = 0; k < steps; k++)
                    {
                        a = Avx.Multiply(Fma.MultiplyAddNegated(a, a, a), r);
                        b = Avx.Multiply(Fma.MultiplyAddNegated(b, b, b), r);
                        c = Avx.Multiply(Fma.MultiplyAddNegated(c, c, c), r);
                        d = Avx.Multiply(Fma.MultiplyAddNegated(d, d, d), r);
                        e = Avx.Multiply(Fma.MultiplyAddNegated(e, e, e), r);
                        f = Avx.Multiply(Fma.MultiplyAddNegated(f, f, f), r);
                        g = Avx.Multiply(Fma.MultiplyAddNegated(g, g, g), r);
                        h = Avx.Multiply(Fma.MultiplyAddNegated(h, h, h), r);
                    }
                }
                else
                {
                    for (int k = 0; k < steps; k++)
                    {
                        a = (a - a * a) * r; b = (b - b * b) * r; c = (c - c * c) * r; d = (d - d * d) * r;
                        e = (e - e * e) * r; f = (f - f * f) * r; g = (g - g * g) * r; h = (h - h * h) * r;
                    }
                }
                buf[i] = a; buf[i + 1] = b; buf[i + 2] = c; buf[i + 3] = d;
                buf[i + 4] = e; buf[i + 5] = f; buf[i + 6] = g; buf[i + 7] = h;
            }
        }
        // Cheap vector hash over the whole buffer.
        var acc = Vector256<ulong>.Zero;
        var mul = Vector256.Create(0x9E3779B97F4A7C15UL);
        for (int i = 0; i < len; i++)
        {
            acc ^= buf[i].AsUInt64();
            acc = Vector256.ShiftLeft(acc, 7) ^ Vector256.ShiftRightLogical(acc, 57);
            acc += mul;
        }
        ulong hh = HashInit;
        for (int i = 0; i < 4; i++) hh = Mix(hh, acc.GetElement(i));
        return hh;
    }
}
