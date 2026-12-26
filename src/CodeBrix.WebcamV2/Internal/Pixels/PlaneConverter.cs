using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Internal.Pixels;

/// <summary>
/// Moves samples between the planar, semi-planar and packed YUV layouts without changing any colour. Where 4:2:2
/// becomes 4:2:0, two chroma rows are averaged, rounding up.
/// </summary>
internal static unsafe class PlaneConverter
{
    public static void CopyPlane(byte* source, int sourceStride, byte* target, int targetStride, int rowLength, int rows)
    {
        for (int row = 0; row < rows; row++)
        {
            Unsafe.CopyBlockUnaligned(target + (long)row * targetStride, source + (long)row * sourceStride, (uint)rowLength);
        }
    }

    /// <summary>Copies a picture into a buffer of the same layout and size.</summary>
    public static void Copy(FrameBuffer source, FrameBuffer target)
    {
        CopyPlane(source.Plane(0), source.Stride(0), target.Plane(0), target.Stride(0), source.Width, source.Height);
        CopyPlane(source.Plane(1), source.Stride(1), target.Plane(1), target.Stride(1), source.ChromaWidth, source.ChromaHeight);
        CopyPlane(source.Plane(2), source.Stride(2), target.Plane(2), target.Stride(2), source.ChromaWidth, source.ChromaHeight);
        target.Range = source.Range;
        target.Matrix = source.Matrix;
    }

    /// <summary>Packed 4:2:2 (YUYV, or UYVY when <paramref name="chromaFirst"/>) to I422.</summary>
    public static void Packed422ToI422(byte* source, int sourceStride, bool chromaFirst, FrameBuffer target)
    {
        for (int row = 0; row < target.Height; row++)
        {
            SplitPacked422Row(
                source + (long)row * sourceStride,
                target.Plane(0) + (long)row * target.Stride(0),
                target.Plane(1) + (long)row * target.Stride(1),
                target.Plane(2) + (long)row * target.Stride(2),
                target.Width,
                chromaFirst);
        }
    }

    /// <summary>Packed 4:2:2 (YUYV, or UYVY when <paramref name="chromaFirst"/>) to I420.</summary>
    public static void Packed422ToI420(byte* source, int sourceStride, bool chromaFirst, FrameBuffer target)
    {
        int width = target.Width;
        int height = target.Height;
        for (int row = 0; row < height; row += 2)
        {
            byte* first = source + (long)row * sourceStride;
            // An odd height leaves the last row without a partner; it is then averaged with itself.
            byte* second = row + 1 < height ? first + sourceStride : first;
            byte* luma = target.Plane(0) + (long)row * target.Stride(0);
            SplitPacked422Luma(first, luma, width, chromaFirst);
            if (row + 1 < height) SplitPacked422Luma(second, luma + target.Stride(0), width, chromaFirst);

            SplitPacked422AveragedChroma(
                first,
                second,
                target.Plane(1) + (long)(row / 2) * target.Stride(1),
                target.Plane(2) + (long)(row / 2) * target.Stride(2),
                target.ChromaWidth,
                chromaFirst);
        }
    }

    /// <summary>NV12 (or NV21 when <paramref name="vFirst"/>) to I420.</summary>
    public static void Nv12ToI420(byte* luma, int lumaStride, byte* chroma, int chromaStride, bool vFirst, FrameBuffer target)
    {
        CopyPlane(luma, lumaStride, target.Plane(0), target.Stride(0), target.Width, target.Height);
        int first = vFirst ? 2 : 1;
        int second = vFirst ? 1 : 2;
        for (int row = 0; row < target.ChromaHeight; row++)
        {
            Deinterleave(
                chroma + (long)row * chromaStride,
                target.Plane(first) + (long)row * target.Stride(first),
                target.Plane(second) + (long)row * target.Stride(second),
                target.ChromaWidth);
        }
    }

    public static void I420ToNv12(FrameBuffer source, FrameBuffer target)
    {
        CopyPlane(source.Plane(0), source.Stride(0), target.Plane(0), target.Stride(0), source.Width, source.Height);
        for (int row = 0; row < source.ChromaHeight; row++)
        {
            Interleave(
                source.Plane(1) + (long)row * source.Stride(1),
                source.Plane(2) + (long)row * source.Stride(2),
                target.Plane(1) + (long)row * target.Stride(1),
                source.ChromaWidth);
        }

        target.Range = source.Range;
        target.Matrix = source.Matrix;
    }

    public static void I422ToI420(FrameBuffer source, FrameBuffer target)
    {
        CopyPlane(source.Plane(0), source.Stride(0), target.Plane(0), target.Stride(0), source.Width, source.Height);
        for (int plane = 1; plane <= 2; plane++)
        {
            for (int row = 0; row < target.ChromaHeight; row++)
            {
                byte* first = source.Plane(plane) + (long)(2 * row) * source.Stride(plane);
                byte* second = 2 * row + 1 < source.Height ? first + source.Stride(plane) : first;
                AverageRows(first, second, target.Plane(plane) + (long)row * target.Stride(plane), source.ChromaWidth);
            }
        }

        target.Range = source.Range;
        target.Matrix = source.Matrix;
    }

    public static void I420ToI422(FrameBuffer source, FrameBuffer target)
    {
        CopyPlane(source.Plane(0), source.Stride(0), target.Plane(0), target.Stride(0), source.Width, source.Height);
        for (int plane = 1; plane <= 2; plane++)
        {
            for (int row = 0; row < target.ChromaHeight; row++)
            {
                Unsafe.CopyBlockUnaligned(
                    target.Plane(plane) + (long)row * target.Stride(plane),
                    source.Plane(plane) + (long)(row / 2) * source.Stride(plane),
                    (uint)source.ChromaWidth);
            }
        }

        target.Range = source.Range;
        target.Matrix = source.Matrix;
    }

    /// <summary>Rounded-up average of two rows.</summary>
    public static void AverageRows(byte* first, byte* second, byte* target, int count)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                Average(Vector128.Load(first + i), Vector128.Load(second + i)).Store(target + i);
            }
        }

        for (; i < count; i++) target[i] = (byte)((first[i] + second[i] + 1) >> 1);
    }

    public static void Deinterleave(byte* source, byte* first, byte* second, int pairs)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<ushort> low = Vector128.Create((ushort)0x00FF);
            for (; i <= pairs - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                Vector128<ushort> a = Vector128.Load(source + 2 * i).AsUInt16();
                Vector128<ushort> b = Vector128.Load(source + 2 * i + 16).AsUInt16();
                Vector128.Narrow(a & low, b & low).Store(first + i);
                Vector128.Narrow(a >>> 8, b >>> 8).Store(second + i);
            }
        }

        for (; i < pairs; i++)
        {
            first[i] = source[2 * i];
            second[i] = source[2 * i + 1];
        }
    }

    public static void Interleave(byte* first, byte* second, byte* target, int pairs)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i <= pairs - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                (Vector128<ushort> a0, Vector128<ushort> a1) = Vector128.Widen(Vector128.Load(first + i));
                (Vector128<ushort> b0, Vector128<ushort> b1) = Vector128.Widen(Vector128.Load(second + i));
                (a0 | (b0 << 8)).AsByte().Store(target + 2 * i);
                (a1 | (b1 << 8)).AsByte().Store(target + 2 * i + 16);
            }
        }

        for (; i < pairs; i++)
        {
            target[2 * i] = first[i];
            target[2 * i + 1] = second[i];
        }
    }

    private static void SplitPacked422Row(byte* source, byte* luma, byte* u, byte* v, int width, bool chromaFirst)
    {
        SplitPacked422Luma(source, luma, width, chromaFirst);
        SplitPacked422AveragedChroma(source, source, u, v, (width + 1) / 2, chromaFirst);
    }

    private static void SplitPacked422Luma(byte* source, byte* luma, int width, bool chromaFirst)
    {
        int offset = chromaFirst ? 1 : 0;
        int x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<ushort> low = Vector128.Create((ushort)0x00FF);
            for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
            {
                Vector128<ushort> a = Vector128.Load(source + 2 * x).AsUInt16();
                Vector128<ushort> b = Vector128.Load(source + 2 * x + 16).AsUInt16();
                Vector128<byte> samples = chromaFirst ? Vector128.Narrow(a >>> 8, b >>> 8) : Vector128.Narrow(a & low, b & low);
                samples.Store(luma + x);
            }
        }

        for (; x < width; x++) luma[x] = source[2 * x + offset];
    }

    private static void SplitPacked422AveragedChroma(byte* first, byte* second, byte* u, byte* v, int pairs, bool chromaFirst)
    {
        int offset = chromaFirst ? 0 : 1;
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i <= pairs - Vector128<byte>.Count; i += Vector128<byte>.Count)
            {
                Vector128<byte> uv0 = ChromaOf(first + 4 * i, second + 4 * i, chromaFirst);
                Vector128<byte> uv1 = ChromaOf(first + 4 * i + 32, second + 4 * i + 32, chromaFirst);
                Vector128<ushort> low = Vector128.Create((ushort)0x00FF);
                Vector128.Narrow(uv0.AsUInt16() & low, uv1.AsUInt16() & low).Store(u + i);
                Vector128.Narrow(uv0.AsUInt16() >>> 8, uv1.AsUInt16() >>> 8).Store(v + i);
            }
        }

        for (; i < pairs; i++)
        {
            u[i] = (byte)((first[4 * i + offset] + second[4 * i + offset] + 1) >> 1);
            v[i] = (byte)((first[4 * i + offset + 2] + second[4 * i + offset + 2] + 1) >> 1);
        }
    }

    // Sixteen chroma bytes (U V U V ...) from 32 bytes of each packed row, averaged.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ChromaOf(byte* first, byte* second, bool chromaFirst)
    {
        Vector128<ushort> a = Average(Vector128.Load(first), Vector128.Load(second)).AsUInt16();
        Vector128<ushort> b = Average(Vector128.Load(first + 16), Vector128.Load(second + 16)).AsUInt16();
        Vector128<ushort> low = Vector128.Create((ushort)0x00FF);
        return chromaFirst ? Vector128.Narrow(a & low, b & low) : Vector128.Narrow(a >>> 8, b >>> 8);
    }

    // a + b = 2(a | b) - (a ^ b), so this is (a + b + 1) / 2 without needing a ninth bit.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Average(Vector128<byte> a, Vector128<byte> b)
    {
        Vector128<ushort> half = ((a ^ b) & Vector128.Create((byte)0xFE)).AsUInt16() >>> 1;
        return (a | b) - half.AsByte();
    }
}
