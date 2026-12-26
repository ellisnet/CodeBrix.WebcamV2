using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Pixels;

public unsafe class PlaneConverterTests
{
    // Widths around the vector size, and odd ones, reach both the vector code and the code for the rest of a row.
    public static TheoryData<int, int, bool> Sizes => new TheoryData<int, int, bool>
    {
        { 64, 4, false }, { 64, 4, true }, { 94, 6, false }, { 94, 6, true }, { 33, 5, false }, { 33, 5, true }, { 2, 2, false }, { 1, 1, true }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Packed422ToI422_puts_every_sample_in_its_plane(int width, int height, bool chromaFirst)
    {
        //Arrange
        using var pool = new FramePool();
        byte[] packed = RandomPacked(width, height, out int stride);
        FrameBuffer target = pool.Rent(VideoPixelLayout.I422, width, height);

        //Act
        fixed (byte* source = packed) PlaneConverter.Packed422ToI422(source, stride, chromaFirst, target);

        //Assert
        int mismatches = 0;
        for (int row = 0; row < height; row++)
        {
            for (int x = 0; x < width; x++)
            {
                if (TestPictures.At(target, 0, x, row) != Luma(packed, stride, x, row, chromaFirst)) mismatches++;
                if (TestPictures.At(target, 1, x / 2, row) != Chroma(packed, stride, x / 2, row, 0, chromaFirst)) mismatches++;
                if (TestPictures.At(target, 2, x / 2, row) != Chroma(packed, stride, x / 2, row, 2, chromaFirst)) mismatches++;
            }
        }

        mismatches.Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Packed422ToI420_averages_two_chroma_rows(int width, int height, bool chromaFirst)
    {
        //Arrange
        using var pool = new FramePool();
        byte[] packed = RandomPacked(width, height, out int stride);
        FrameBuffer target = pool.Rent(VideoPixelLayout.I420, width, height);

        //Act
        fixed (byte* source = packed) PlaneConverter.Packed422ToI420(source, stride, chromaFirst, target);

        //Assert
        int mismatches = 0;
        for (int row = 0; row < height; row++)
        {
            for (int x = 0; x < width; x++)
            {
                if (TestPictures.At(target, 0, x, row) != Luma(packed, stride, x, row, chromaFirst)) mismatches++;
            }
        }

        for (int row = 0; row < target.ChromaHeight; row++)
        {
            int second = Math.Min(2 * row + 1, height - 1);
            for (int x = 0; x < target.ChromaWidth; x++)
            {
                for (int plane = 1; plane <= 2; plane++)
                {
                    int offset = 2 * (plane - 1);
                    int sum = Chroma(packed, stride, x, 2 * row, offset, chromaFirst) + Chroma(packed, stride, x, second, offset, chromaFirst);
                    if (TestPictures.At(target, plane, x, row) != (sum + 1) / 2) mismatches++;
                }
            }
        }

        mismatches.Should().Be(0);
    }

    [Theory]
    [InlineData(94, 6)]
    [InlineData(33, 5)]
    public void I420ToNv12_and_back_changes_nothing(int width, int height)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer original = TestPictures.Random(pool, VideoPixelLayout.I420, width, height);
        FrameBuffer semiPlanar = pool.Rent(VideoPixelLayout.Nv12, width, height);
        FrameBuffer result = pool.Rent(VideoPixelLayout.I420, width, height);

        //Act
        PlaneConverter.I420ToNv12(original, semiPlanar);
        PlaneConverter.Nv12ToI420(semiPlanar.Plane(0), semiPlanar.Stride(0), semiPlanar.Plane(1), semiPlanar.Stride(1), false, result);

        //Assert
        TestPictures.At(semiPlanar, 1, 2, 0).Should().Be(TestPictures.At(original, 1, 1, 0));
        TestPictures.At(semiPlanar, 1, 3, 0).Should().Be(TestPictures.At(original, 2, 1, 0));
        CountDifferences(original, result).Should().Be(0);
    }

    [Fact]
    public void Nv12ToI420_swaps_chroma_for_nv21()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer original = TestPictures.Random(pool, VideoPixelLayout.I420, 70, 4);
        FrameBuffer semiPlanar = pool.Rent(VideoPixelLayout.Nv12, 70, 4);
        FrameBuffer result = pool.Rent(VideoPixelLayout.I420, 70, 4);
        PlaneConverter.I420ToNv12(original, semiPlanar);

        //Act
        PlaneConverter.Nv12ToI420(semiPlanar.Plane(0), semiPlanar.Stride(0), semiPlanar.Plane(1), semiPlanar.Stride(1), true, result);

        //Assert
        TestPictures.At(result, 1, 34, 1).Should().Be(TestPictures.At(original, 2, 34, 1));
        TestPictures.At(result, 2, 5, 0).Should().Be(TestPictures.At(original, 1, 5, 0));
    }

    [Theory]
    [InlineData(94, 6)]
    [InlineData(33, 5)]
    public void I420ToI422_and_back_changes_nothing(int width, int height)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer original = TestPictures.Random(pool, VideoPixelLayout.I420, width, height);
        FrameBuffer wide = pool.Rent(VideoPixelLayout.I422, width, height);
        FrameBuffer result = pool.Rent(VideoPixelLayout.I420, width, height);

        //Act
        PlaneConverter.I420ToI422(original, wide);
        PlaneConverter.I422ToI420(wide, result);

        //Assert
        CountDifferences(original, result).Should().Be(0);
        result.Matrix.Should().Be(original.Matrix);
        result.Range.Should().Be(original.Range);
    }

    [Fact]
    public void AverageRows_rounds_up_for_every_pair()
    {
        //Arrange
        var first = new byte[65536];
        var second = new byte[65536];
        var result = new byte[65536];
        for (int i = 0; i < first.Length; i++) (first[i], second[i]) = ((byte)i, (byte)(i >> 8));

        //Act
        fixed (byte* a = first, b = second, target = result) PlaneConverter.AverageRows(a, b, target, result.Length);

        //Assert
        int mismatches = 0;
        for (int i = 0; i < result.Length; i++)
        {
            if (result[i] != (first[i] + second[i] + 1) / 2) mismatches++;
        }

        mismatches.Should().Be(0);
    }

    private static int CountDifferences(FrameBuffer expected, FrameBuffer actual)
    {
        int differences = 0;
        for (int plane = 0; plane < 3; plane++)
        {
            int width = plane == 0 ? expected.Width : expected.ChromaWidth;
            int height = plane == 0 ? expected.Height : expected.ChromaHeight;
            for (int row = 0; row < height; row++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (TestPictures.At(expected, plane, x, row) != TestPictures.At(actual, plane, x, row)) differences++;
                }
            }
        }

        return differences;
    }

    private static byte[] RandomPacked(int width, int height, out int stride)
    {
        stride = 4 * ((width + 1) / 2) + 6;
        var packed = new byte[stride * height];
        new Random(7).NextBytes(packed);
        return packed;
    }

    private static byte Luma(byte[] packed, int stride, int x, int row, bool chromaFirst) => packed[row * stride + 2 * x + (chromaFirst ? 1 : 0)];

    private static byte Chroma(byte[] packed, int stride, int pair, int row, int offset, bool chromaFirst) =>
        packed[row * stride + 4 * pair + offset + (chromaFirst ? 0 : 1)];
}
