using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Tests;

internal static unsafe class TestPictures
{
    public static FrameBuffer Random(FramePool pool, VideoPixelLayout layout, int width, int height, int seed = 1)
    {
        FrameBuffer buffer = pool.Rent(layout, width, height);
        var random = new Random(seed);
        random.NextBytes(new Span<byte>(buffer.Plane(0), buffer.Stride(0) * height));
        random.NextBytes(new Span<byte>(buffer.Plane(1), buffer.Stride(1) * buffer.ChromaHeight));
        random.NextBytes(new Span<byte>(buffer.Plane(2), buffer.Stride(2) * buffer.ChromaHeight));
        buffer.Range = VideoColorRange.Limited;
        buffer.Matrix = VideoColorMatrix.Bt601;
        return buffer;
    }

    public static FrameBuffer Solid(FramePool pool, VideoPixelLayout layout, int width, int height, byte y, byte u, byte v)
    {
        FrameBuffer buffer = pool.Rent(layout, width, height);
        new Span<byte>(buffer.Plane(0), buffer.Stride(0) * height).Fill(y);
        new Span<byte>(buffer.Plane(1), buffer.Stride(1) * buffer.ChromaHeight).Fill(u);
        new Span<byte>(buffer.Plane(2), buffer.Stride(2) * buffer.ChromaHeight).Fill(v);
        buffer.Range = VideoColorRange.Limited;
        buffer.Matrix = VideoColorMatrix.Bt601;
        return buffer;
    }

    /// <summary>One sample of a plane; packed RGB counts as one plane of four bytes per pixel.</summary>
    public static byte At(FrameBuffer buffer, int plane, int x, int row) => buffer.Plane(plane)[(long)row * buffer.Stride(plane) + x];
}
