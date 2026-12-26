using System;
using System.Runtime.Intrinsics;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Internal.Pixels;

/// <summary>
/// An overlay converted once to the camera's own colour space, ready to be blended into every frame. Chroma is kept
/// for both 4:2:0 and 4:2:2, because a camera's working layout can differ from frame to frame. Rows remember where they
/// have anything to draw, so a mostly transparent overlay costs next to nothing.
/// </summary>
internal sealed unsafe class OverlayPlanes
{
    private readonly Plane luma;
    private readonly Plane u420;
    private readonly Plane v420;
    private readonly Plane u422;
    private readonly Plane v422;

    public OverlayPlanes(WebcamOverlay overlay, YuvColorSpace space)
    {
        Overlay = overlay;
        Width = overlay.Width;
        Height = overlay.Height;
        luma = new Plane(Width, Height);
        int chromaWidth = (Width + 1) / 2;
        u420 = new Plane(chromaWidth, (Height + 1) / 2);
        v420 = new Plane(chromaWidth, (Height + 1) / 2);
        u422 = new Plane(chromaWidth, Height);
        v422 = new Plane(chromaWidth, Height);
        Fill(overlay, space);
    }

    public WebcamOverlay Overlay { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Draws the overlay into an I420 or I422 picture of the same size.</summary>
    public void BlendInto(FrameBuffer frame)
    {
        luma.BlendInto(frame.Plane(0), frame.Stride(0));
        bool is422 = frame.Layout == VideoPixelLayout.I422;
        (is422 ? u422 : u420).BlendInto(frame.Plane(1), frame.Stride(1));
        (is422 ? v422 : v420).BlendInto(frame.Plane(2), frame.Stride(2));
    }

    private void Fill(WebcamOverlay overlay, YuvColorSpace space)
    {
        ReadOnlySpan<byte> pixels = overlay.Pixels;
        int redIndex = overlay.Layout == VideoPixelLayout.Rgba ? 0 : 2;
        int blueIndex = 2 - redIndex;
        int chromaWidth = (Width + 1) / 2;

        // Chroma sums per 2x1 block, weighted by alpha: an almost transparent pixel must not tint its neighbour.
        var sums = new double[chromaWidth * 3];
        var previous = new double[chromaWidth * 3];

        for (int row = 0; row < Height; row++)
        {
            Array.Clear(sums);
            for (int x = 0; x < Width; x++)
            {
                ReadOnlySpan<byte> pixel = pixels.Slice(4 * (row * Width + x), 4);
                int alpha = pixel[3];
                if (alpha == 0) continue;

                (double y, double u, double v) = space.FromRgb(pixel[redIndex] / 255.0, pixel[1] / 255.0, pixel[blueIndex] / 255.0);
                luma.Set(x, row, ToByte(y), (byte)alpha);
                int block = x / 2 * 3;
                sums[block] += u * alpha;
                sums[block + 1] += v * alpha;
                sums[block + 2] += alpha;
            }

            for (int block = 0; block < chromaWidth; block++)
            {
                int pixelsInBlock = 2 * block + 1 < Width ? 2 : 1;
                SetChroma(u422, v422, block, row, sums, null, pixelsInBlock);
            }

            if (row % 2 == 1 || row == Height - 1)
            {
                double[] other = row % 2 == 1 ? previous : null;
                for (int block = 0; block < chromaWidth; block++)
                {
                    int pixelsInBlock = (2 * block + 1 < Width ? 2 : 1) * (other == null ? 1 : 2);
                    SetChroma(u420, v420, block, row / 2, sums, other, pixelsInBlock);
                }
            }

            (sums, previous) = (previous, sums);
        }
    }

    private static void SetChroma(Plane u, Plane v, int x, int row, double[] sums, double[] other, int pixelsInBlock)
    {
        int block = 3 * x;
        double alphaSum = sums[block + 2] + (other == null ? 0 : other[block + 2]);
        if (alphaSum <= 0) return;
        byte alpha = ToByte(alphaSum / pixelsInBlock);
        if (alpha == 0) return;
        u.Set(x, row, ToByte((sums[block] + (other == null ? 0 : other[block])) / alphaSum), alpha);
        v.Set(x, row, ToByte((sums[block + 1] + (other == null ? 0 : other[block + 1])) / alphaSum), alpha);
    }

    private static byte ToByte(double value) => (byte)Math.Clamp((int)Math.Round(value), 0, 255);

    private sealed class Plane
    {
        private readonly int width;
        private readonly int height;
        private readonly byte[] values;
        private readonly byte[] alphas;
        private readonly int[] starts;
        private readonly int[] ends;

        public Plane(int width, int height)
        {
            this.width = width;
            this.height = height;
            values = new byte[width * height];
            alphas = new byte[width * height];
            starts = new int[height];
            ends = new int[height];
        }

        // Within a row, samples must be set from left to right.
        public void Set(int x, int row, byte value, byte alpha)
        {
            if (ends[row] == 0) starts[row] = x;
            ends[row] = x + 1;
            values[row * width + x] = value;
            alphas[row * width + x] = alpha;
        }

        public void BlendInto(byte* target, int stride)
        {
            fixed (byte* value = values)
            fixed (byte* alpha = alphas)
            {
                for (int row = 0; row < height; row++)
                {
                    int start = starts[row];
                    int count = ends[row] - start;
                    if (count <= 0) continue;
                    long offset = (long)row * width + start;
                    BlendRow(target + (long)row * stride + start, value + offset, alpha + offset, count);
                }
            }
        }

        // round((old * (255 - alpha) + new * alpha) / 255), exact for every input, in 16-bit arithmetic.
        private static void BlendRow(byte* target, byte* value, byte* alpha, int count)
        {
            int i = 0;
            if (Vector128.IsHardwareAccelerated)
            {
                Vector128<ushort> full = Vector128.Create((ushort)255);
                Vector128<ushort> half = Vector128.Create((ushort)128);
                for (; i <= count - Vector128<byte>.Count; i += Vector128<byte>.Count)
                {
                    Vector128<byte> alphas = Vector128.Load(alpha + i);
                    if (alphas == Vector128<byte>.Zero) continue;
                    (Vector128<ushort> a0, Vector128<ushort> a1) = Vector128.Widen(alphas);
                    (Vector128<ushort> n0, Vector128<ushort> n1) = Vector128.Widen(Vector128.Load(value + i));
                    (Vector128<ushort> o0, Vector128<ushort> o1) = Vector128.Widen(Vector128.Load(target + i));
                    Vector128<ushort> t0 = o0 * (full - a0) + n0 * a0 + half;
                    Vector128<ushort> t1 = o1 * (full - a1) + n1 * a1 + half;
                    Vector128.Narrow((t0 + (t0 >>> 8)) >>> 8, (t1 + (t1 >>> 8)) >>> 8).Store(target + i);
                }
            }

            for (; i < count; i++)
            {
                int t = target[i] * (255 - alpha[i]) + value[i] * alpha[i] + 128;
                target[i] = (byte)((t + (t >> 8)) >> 8);
            }
        }
    }
}
