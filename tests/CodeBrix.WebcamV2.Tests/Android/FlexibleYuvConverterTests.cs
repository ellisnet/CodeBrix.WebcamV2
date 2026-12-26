using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Android.Internal;
using CodeBrix.WebcamV2.Internal.Pipeline;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Android;

public unsafe class FlexibleYuvConverterTests
{
    private const int Guard = 0xEE;

    //uOffset and vOffset are where the first chroma samples are, counted from the end of the brightness plane.
    [Theory]
    [InlineData(70, 38, 1, 40, 0, 40 * 19)]
    [InlineData(70, 38, 1, 40, 40 * 19, 0)]
    [InlineData(70, 38, 2, 80, 0, 1)]
    [InlineData(70, 38, 2, 80, 1, 0)]
    [InlineData(71, 37, 2, 72, 0, 1)]
    [InlineData(70, 38, 2, 80, 0, 80 * 19)]
    [InlineData(70, 38, 4, 160, 2, 0)]
    public void ToI420_reads_every_chroma_arrangement(int width, int height, int pixelStride, int chromaStride, int uOffset, int vOffset)
    {
        //Arrange
        const int lumaStride = 80;
        int chromaWidth = (width + 1) / 2;
        int chromaHeight = (height + 1) / 2;
        byte[] memory = GC.AllocateArray<byte>(lumaStride * height + 2 * chromaStride * chromaHeight + 2, pinned: true);
        Array.Fill(memory, (byte)Guard);
        int chromaStart = lumaStride * height;
        Fill(memory, 0, lumaStride, 1, width, height, 1);
        Fill(memory, chromaStart + uOffset, chromaStride, pixelStride, chromaWidth, chromaHeight, 2);
        Fill(memory, chromaStart + vOffset, chromaStride, pixelStride, chromaWidth, chromaHeight, 3);
        using var pool = new FramePool();
        FrameBuffer frame = pool.Rent(VideoPixelLayout.I420, width, height);

        //Act
        fixed (byte* start = memory)
        {
            long chromaLength = (long)chromaStride * (chromaHeight - 1) + (long)pixelStride * (chromaWidth - 1) + 1;
            var luma = new YuvPlane((nint)start, lumaStride * height, lumaStride, 1);
            var u = new YuvPlane((nint)(start + chromaStart + uOffset), chromaLength, chromaStride, pixelStride);
            var v = new YuvPlane((nint)(start + chromaStart + vOffset), chromaLength, chromaStride, pixelStride);
            u.Holds(chromaWidth, chromaHeight).Should().BeTrue();
            u.Holds(chromaWidth + 1, chromaHeight).Should().BeFalse();
            FlexibleYuvConverter.ToI420(in luma, in u, in v, frame);
        }

        //Assert
        CountWrong(frame, 0, width, height, 1).Should().Be(0);
        CountWrong(frame, 1, chromaWidth, chromaHeight, 2).Should().Be(0);
        CountWrong(frame, 2, chromaWidth, chromaHeight, 3).Should().Be(0);
        frame.Release();
    }

    private static byte Sample(int x, int y, int seed) => (byte)(x * 7 + y * 31 + seed * 67);

    private static void Fill(byte[] memory, int start, int stride, int pixelStride, int samples, int rows, int seed)
    {
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < samples; x++) memory[start + y * stride + x * pixelStride] = Sample(x, y, seed);
        }
    }

    private static int CountWrong(FrameBuffer frame, int plane, int samples, int rows, int seed)
    {
        int wrong = 0;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < samples; x++)
            {
                if (frame.Plane(plane)[y * frame.Stride(plane) + x] != Sample(x, y, seed)) wrong++;
            }
        }

        return wrong;
    }
}
