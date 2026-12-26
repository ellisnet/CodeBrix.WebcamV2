using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Internal.Pixels;

/// <summary>
/// Changes the range and matrix of an I420 or I422 picture: typically a camera's full-range BT.601 JPEG picture to the
/// limited-range BT.709 that video players assume for HD when a stream cannot say otherwise.
/// </summary>
/// <remarks>
/// Grey stays grey under every matrix, so new chroma depends on old chroma only, and new luma on old luma plus a
/// correction from chroma.
/// </remarks>
internal static unsafe class YuvColorConverter
{
    private const int Shift = 16;
    private const int Half = 1 << (Shift - 1);

    public static void Convert(FrameBuffer source, FrameBuffer target, YuvColorSpace to)
    {
        var factors = new Factors(new YuvColorSpace(source.Matrix, source.Range), to);
        int chromaShift = source.Layout == VideoPixelLayout.I422 ? 0 : 1;
        for (int row = 0; row < source.Height; row++)
        {
            int chromaRow = row >> chromaShift;
            ConvertLumaRow(
                source.Plane(0) + (long)row * source.Stride(0),
                source.Plane(1) + (long)chromaRow * source.Stride(1),
                source.Plane(2) + (long)chromaRow * source.Stride(2),
                target.Plane(0) + (long)row * target.Stride(0),
                source.Width,
                in factors);
        }

        for (int row = 0; row < source.ChromaHeight; row++)
        {
            ConvertChromaRow(
                source.Plane(1) + (long)row * source.Stride(1),
                source.Plane(2) + (long)row * source.Stride(2),
                target.Plane(1) + (long)row * target.Stride(1),
                target.Plane(2) + (long)row * target.Stride(2),
                source.ChromaWidth,
                in factors);
        }

        target.Range = to.Range;
        target.Matrix = to.Matrix;
    }

    private static void ConvertLumaRow(byte* luma, byte* u, byte* v, byte* target, int width, in Factors factors)
    {
        int x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<int> center = Vector128.Create(128);
            Vector128<int> bias = Vector128.Create(factors.LumaBias);
            for (; x <= width - 8; x += 8)
            {
                Vector128<ushort> wide = Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(luma + x)).AsByte());
                Vector128<int> correction = (LoadFour(u + x / 2) - center) * factors.LumaFromU + (LoadFour(v + x / 2) - center) * factors.LumaFromV + bias;
                Vector128<int> low = (Vector128.WidenLower(wide).AsInt32() * factors.Luma + Vector128.Shuffle(correction, Vector128.Create(0, 0, 1, 1))) >> Shift;
                Vector128<int> high = (Vector128.WidenUpper(wide).AsInt32() * factors.Luma + Vector128.Shuffle(correction, Vector128.Create(2, 2, 3, 3))) >> Shift;
                StoreEight(low, high, target + x);
            }
        }

        for (; x < width; x++)
        {
            int value = luma[x] * factors.Luma + (u[x / 2] - 128) * factors.LumaFromU + (v[x / 2] - 128) * factors.LumaFromV + factors.LumaBias;
            target[x] = (byte)Math.Clamp(value >> Shift, 0, 255);
        }
    }

    private static void ConvertChromaRow(byte* u, byte* v, byte* targetU, byte* targetV, int width, in Factors factors)
    {
        const int bias = (128 << Shift) + Half;
        int x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<int> center = Vector128.Create(128);
            Vector128<int> biases = Vector128.Create(bias);
            for (; x <= width - 8; x += 8)
            {
                Vector128<int> u0 = LoadFour(u + x) - center;
                Vector128<int> u1 = LoadFour(u + x + 4) - center;
                Vector128<int> v0 = LoadFour(v + x) - center;
                Vector128<int> v1 = LoadFour(v + x + 4) - center;
                StoreEight((u0 * factors.UFromU + v0 * factors.UFromV + biases) >> Shift, (u1 * factors.UFromU + v1 * factors.UFromV + biases) >> Shift, targetU + x);
                StoreEight((u0 * factors.VFromU + v0 * factors.VFromV + biases) >> Shift, (u1 * factors.VFromU + v1 * factors.VFromV + biases) >> Shift, targetV + x);
            }
        }

        for (; x < width; x++)
        {
            int cb = u[x] - 128;
            int cr = v[x] - 128;
            targetU[x] = (byte)Math.Clamp((cb * factors.UFromU + cr * factors.UFromV + bias) >> Shift, 0, 255);
            targetV[x] = (byte)Math.Clamp((cb * factors.VFromU + cr * factors.VFromV + bias) >> Shift, 0, 255);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> LoadFour(byte* source) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(source)).AsByte())).AsInt32();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreEight(Vector128<int> low, Vector128<int> high, byte* target)
    {
        Vector128<int> max = Vector128.Create(255);
        low = Vector128.Min(Vector128.Max(low, Vector128<int>.Zero), max);
        high = Vector128.Min(Vector128.Max(high, Vector128<int>.Zero), max);
        Vector128<ushort> words = Vector128.Narrow(low.AsUInt32(), high.AsUInt32());
        Unsafe.WriteUnaligned(target, Vector128.Narrow(words, words).AsUInt64().ToScalar());
    }

    private readonly struct Factors
    {
        public Factors(YuvColorSpace from, YuvColorSpace to)
        {
            // Every relation is linear, so its factors are what a unit step of each input does to the output.
            (double Y, double U, double V) origin = Through(from, to, from.LumaOffset, 128, 128);
            (double Y, double U, double V) lumaStep = Through(from, to, from.LumaOffset + 1, 128, 128);
            (double Y, double U, double V) uStep = Through(from, to, from.LumaOffset, 129, 128);
            (double Y, double U, double V) vStep = Through(from, to, from.LumaOffset, 128, 129);

            Luma = Fixed(lumaStep.Y - origin.Y);
            LumaFromU = Fixed(uStep.Y - origin.Y);
            LumaFromV = Fixed(vStep.Y - origin.Y);
            LumaBias = (to.LumaOffset << Shift) - from.LumaOffset * Luma + Half;
            UFromU = Fixed(uStep.U - origin.U);
            UFromV = Fixed(vStep.U - origin.U);
            VFromU = Fixed(uStep.V - origin.V);
            VFromV = Fixed(vStep.V - origin.V);
        }

        public readonly int Luma;
        public readonly int LumaFromU;
        public readonly int LumaFromV;
        public readonly int LumaBias;
        public readonly int UFromU;
        public readonly int UFromV;
        public readonly int VFromU;
        public readonly int VFromV;

        private static (double Y, double U, double V) Through(YuvColorSpace from, YuvColorSpace to, double y, double u, double v)
        {
            (double red, double green, double blue) = from.ToRgb(y, u, v);
            return to.FromRgb(red, green, blue);
        }

        private static int Fixed(double value) => (int)Math.Round(value * (1 << Shift));
    }
}
