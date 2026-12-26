using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Pixels;

public class ColorConversionTests
{
    public static TheoryData<VideoColorMatrix, VideoColorRange, VideoPixelLayout> Spaces
    {
        get
        {
            var data = new TheoryData<VideoColorMatrix, VideoColorRange, VideoPixelLayout>();
            foreach (VideoColorMatrix matrix in new[] { VideoColorMatrix.Bt601, VideoColorMatrix.Bt709 })
            {
                foreach (VideoColorRange range in new[] { VideoColorRange.Limited, VideoColorRange.Full })
                {
                    data.Add(matrix, range, VideoPixelLayout.I420);
                    data.Add(matrix, range, VideoPixelLayout.I422);
                }
            }

            return data;
        }
    }

    [Theory]
    [InlineData(16, 128, 128, 0, 0, 0)]
    [InlineData(235, 128, 128, 255, 255, 255)]
    [InlineData(81, 90, 240, 255, 0, 0)]
    [InlineData(145, 54, 34, 0, 255, 0)]
    [InlineData(41, 240, 110, 0, 0, 255)]
    public void rgb_conversion_gives_the_well_known_bt601_colours(int y, int u, int v, int red, int green, int blue)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer source = TestPictures.Solid(pool, VideoPixelLayout.I420, 18, 2, (byte)y, (byte)u, (byte)v);
        FrameBuffer rgba = pool.Rent(VideoPixelLayout.Rgba, 18, 2);
        FrameBuffer bgra = pool.Rent(VideoPixelLayout.Bgra, 18, 2);

        //Act
        YuvToRgbConverter.Convert(source, rgba);
        YuvToRgbConverter.Convert(source, bgra);

        //Assert
        // The first pixel comes from the vector code, the last one from the scalar code.
        foreach (int x in new[] { 0, 17 })
        {
            ((int)TestPictures.At(rgba, 0, 4 * x, 1)).Should().BeInRange(red - 2, red + 2);
            ((int)TestPictures.At(rgba, 0, 4 * x + 1, 1)).Should().BeInRange(green - 2, green + 2);
            ((int)TestPictures.At(rgba, 0, 4 * x + 2, 1)).Should().BeInRange(blue - 2, blue + 2);
            TestPictures.At(rgba, 0, 4 * x + 3, 1).Should().Be(255);
            TestPictures.At(bgra, 0, 4 * x, 1).Should().Be(TestPictures.At(rgba, 0, 4 * x + 2, 1));
            TestPictures.At(bgra, 0, 4 * x + 2, 1).Should().Be(TestPictures.At(rgba, 0, 4 * x, 1));
        }
    }

    [Theory]
    [MemberData(nameof(Spaces))]
    public void rgb_conversion_matches_exact_arithmetic(VideoColorMatrix matrix, VideoColorRange range, VideoPixelLayout layout)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer source = TestPictures.Random(pool, layout, 45, 7);
        source.Matrix = matrix;
        source.Range = range;
        var space = new YuvColorSpace(matrix, range);
        FrameBuffer target = pool.Rent(VideoPixelLayout.Rgba, 45, 7);

        //Act
        YuvToRgbConverter.Convert(source, target);

        //Assert
        double worst = 0;
        for (int row = 0; row < 7; row++)
        {
            int chromaRow = layout == VideoPixelLayout.I422 ? row : row / 2;
            for (int x = 0; x < 45; x++)
            {
                (double red, double green, double blue) = space.ToRgb(
                    TestPictures.At(source, 0, x, row), TestPictures.At(source, 1, x / 2, chromaRow), TestPictures.At(source, 2, x / 2, chromaRow));
                worst = Math.Max(worst, Error(red, TestPictures.At(target, 0, 4 * x, row)));
                worst = Math.Max(worst, Error(green, TestPictures.At(target, 0, 4 * x + 1, row)));
                worst = Math.Max(worst, Error(blue, TestPictures.At(target, 0, 4 * x + 2, row)));
            }
        }

        worst.Should().BeLessThan(0.6);
    }

    [Theory]
    [MemberData(nameof(Spaces))]
    public void yuv_conversion_matches_exact_arithmetic(VideoColorMatrix matrix, VideoColorRange range, VideoPixelLayout layout)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer source = TestPictures.Random(pool, layout, 45, 7);
        source.Matrix = matrix;
        source.Range = range;
        var from = new YuvColorSpace(matrix, range);
        var to = new YuvColorSpace(VideoColorMatrix.Bt709, VideoColorRange.Limited);
        FrameBuffer target = pool.Rent(layout, 45, 7);

        //Act
        YuvColorConverter.Convert(source, target, to);

        //Assert
        double worst = 0;
        for (int row = 0; row < 7; row++)
        {
            int chromaRow = layout == VideoPixelLayout.I422 ? row : row / 2;
            for (int x = 0; x < 45; x++)
            {
                (double red, double green, double blue) = from.ToRgb(
                    TestPictures.At(source, 0, x, row), TestPictures.At(source, 1, x / 2, chromaRow), TestPictures.At(source, 2, x / 2, chromaRow));
                (double y, double u, double v) = to.FromRgb(red, green, blue);
                worst = Math.Max(worst, Error(y / 255, TestPictures.At(target, 0, x, row)));
                worst = Math.Max(worst, Error(u / 255, TestPictures.At(target, 1, x / 2, chromaRow)));
                worst = Math.Max(worst, Error(v / 255, TestPictures.At(target, 2, x / 2, chromaRow)));
            }
        }

        worst.Should().BeLessThan(0.6);
        target.Matrix.Should().Be(VideoColorMatrix.Bt709);
        target.Range.Should().Be(VideoColorRange.Limited);
    }

    [Fact]
    public void yuv_conversion_keeps_grey_grey()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer source = TestPictures.Solid(pool, VideoPixelLayout.I420, 16, 2, 255, 128, 128);
        source.Range = VideoColorRange.Full;
        FrameBuffer target = pool.Rent(VideoPixelLayout.I420, 16, 2);

        //Act
        YuvColorConverter.Convert(source, target, new YuvColorSpace(VideoColorMatrix.Bt709, VideoColorRange.Limited));

        //Assert
        TestPictures.At(target, 0, 3, 1).Should().Be(235);
        TestPictures.At(target, 1, 3, 0).Should().Be(128);
        TestPictures.At(target, 2, 3, 0).Should().Be(128);
    }

    private static double Error(double exact, byte actual) => Math.Abs(Math.Clamp(exact * 255, 0, 255) - actual);
}
