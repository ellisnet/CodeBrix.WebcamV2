using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Internal.Pixels;

/// <summary>Converts I420 and I422 pictures to opaque RGBA or BGRA with 16-bit fixed-point arithmetic.</summary>
internal static unsafe class YuvToRgbConverter
{
    private const int Shift = 16;
    private const int Half = 1 << (Shift - 1);

    public static void Convert(FrameBuffer source, FrameBuffer target)
    {
        var factors = new Factors(new YuvColorSpace(source.Matrix, source.Range));
        bool redFirst = target.Layout == VideoPixelLayout.Rgba;
        int chromaShift = source.Layout == VideoPixelLayout.I422 ? 0 : 1;
        for (int row = 0; row < source.Height; row++)
        {
            ConvertRow(
                source.Plane(0) + (long)row * source.Stride(0),
                source.Plane(1) + (long)(row >> chromaShift) * source.Stride(1),
                source.Plane(2) + (long)(row >> chromaShift) * source.Stride(2),
                target.Plane(0) + (long)row * target.Stride(0),
                source.Width,
                in factors,
                redFirst);
        }

        target.Range = VideoColorRange.Full;
        target.Matrix = VideoColorMatrix.Rgb;
    }

    private static void ConvertRow(byte* luma, byte* u, byte* v, byte* target, int width, in Factors factors, bool redFirst)
    {
        int x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            int redShift = redFirst ? 0 : 16;
            int blueShift = redFirst ? 16 : 0;
            Vector128<int> lumaOffset = Vector128.Create(factors.LumaOffset);
            Vector128<int> center = Vector128.Create(128);
            Vector128<int> half = Vector128.Create(Half);
            Vector128<int> max = Vector128.Create(255);
            Vector128<int> alpha = Vector128.Create(unchecked((int)0xFF000000));

            for (; x <= width - 8; x += 8)
            {
                Vector128<ushort> lumaWide = Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(luma + x)).AsByte());
                Vector128<int> uFour = LoadFour(u + x / 2) - center;
                Vector128<int> vFour = LoadFour(v + x / 2) - center;

                for (int half8 = 0; half8 < 2; half8++)
                {
                    Vector128<int> y = (half8 == 0 ? Vector128.WidenLower(lumaWide) : Vector128.WidenUpper(lumaWide)).AsInt32();
                    Vector128<int> pairs = half8 == 0 ? Vector128.Create(0, 0, 1, 1) : Vector128.Create(2, 2, 3, 3);
                    Vector128<int> cb = Vector128.Shuffle(uFour, pairs);
                    Vector128<int> cr = Vector128.Shuffle(vFour, pairs);

                    Vector128<int> scaled = (y - lumaOffset) * factors.Luma + half;
                    Vector128<int> red = Clamp((scaled + cr * factors.RedFromV) >> Shift, max);
                    Vector128<int> green = Clamp((scaled + cb * factors.GreenFromU + cr * factors.GreenFromV) >> Shift, max);
                    Vector128<int> blue = Clamp((scaled + cb * factors.BlueFromU) >> Shift, max);

                    Vector128<int> pixels = alpha | (red << redShift) | (green << 8) | (blue << blueShift);
                    pixels.AsByte().Store(target + 4 * (x + 4 * half8));
                }
            }
        }

        for (; x < width; x++)
        {
            int scaled = (luma[x] - factors.LumaOffset) * factors.Luma + Half;
            int cb = u[x / 2] - 128;
            int cr = v[x / 2] - 128;
            byte red = Clamp((scaled + cr * factors.RedFromV) >> Shift);
            byte green = Clamp((scaled + cb * factors.GreenFromU + cr * factors.GreenFromV) >> Shift);
            byte blue = Clamp((scaled + cb * factors.BlueFromU) >> Shift);
            byte* pixel = target + 4 * x;
            pixel[0] = redFirst ? red : blue;
            pixel[1] = green;
            pixel[2] = redFirst ? blue : red;
            pixel[3] = 255;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> LoadFour(byte* source) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(source)).AsByte())).AsInt32();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Clamp(Vector128<int> value, Vector128<int> max) =>
        Vector128.Min(Vector128.Max(value, Vector128<int>.Zero), max);

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private readonly struct Factors
    {
        public Factors(YuvColorSpace space)
        {
            double luma = 255 / space.LumaScale;
            double chroma = 255 / space.ChromaScale;
            LumaOffset = space.LumaOffset;
            Luma = Fixed(luma);
            RedFromV = Fixed(2 * (1 - space.RedWeight) * chroma);
            BlueFromU = Fixed(2 * (1 - space.BlueWeight) * chroma);
            GreenFromU = Fixed(-2 * (1 - space.BlueWeight) * space.BlueWeight / space.GreenWeight * chroma);
            GreenFromV = Fixed(-2 * (1 - space.RedWeight) * space.RedWeight / space.GreenWeight * chroma);
        }

        public readonly int LumaOffset;
        public readonly int Luma;
        public readonly int RedFromV;
        public readonly int BlueFromU;
        public readonly int GreenFromU;
        public readonly int GreenFromV;

        private static int Fixed(double value) => (int)Math.Round(value * (1 << Shift));
    }
}
