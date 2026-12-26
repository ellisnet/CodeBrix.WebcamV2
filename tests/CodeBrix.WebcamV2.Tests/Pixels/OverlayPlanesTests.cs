using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Pixels;

public class OverlayPlanesTests
{
    private static readonly YuvColorSpace Bt601 = new YuvColorSpace(VideoColorMatrix.Bt601, VideoColorRange.Limited);

    [Theory]
    [InlineData(VideoPixelLayout.I420)]
    [InlineData(VideoPixelLayout.I422)]
    public void BlendInto_replaces_opaque_pixels_and_leaves_the_rest(VideoPixelLayout layout)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer frame = TestPictures.Solid(pool, layout, 48, 8, 100, 90, 80);
        // Opaque red in the columns 10 to 41 of the rows 2 to 5.
        WebcamOverlay overlay = Overlay(48, 8, (x, row) => x is >= 10 and < 42 && row is >= 2 and < 6 ? (255, 0, 0, 255) : (0, 0, 0, 0));

        //Act
        new OverlayPlanes(overlay, Bt601).BlendInto(frame);

        //Assert
        ((int)TestPictures.At(frame, 0, 10, 2)).Should().BeInRange(81, 82);
        ((int)TestPictures.At(frame, 0, 41, 5)).Should().BeInRange(81, 82);
        TestPictures.At(frame, 0, 9, 2).Should().Be(100);
        TestPictures.At(frame, 0, 42, 5).Should().Be(100);
        TestPictures.At(frame, 0, 20, 1).Should().Be(100);
        TestPictures.At(frame, 0, 20, 6).Should().Be(100);
        int chromaRow = layout == VideoPixelLayout.I422 ? 3 : 1;
        TestPictures.At(frame, 1, 8, chromaRow).Should().Be(90);
        TestPictures.At(frame, 2, 8, chromaRow).Should().Be(240);
        TestPictures.At(frame, 1, 4, chromaRow).Should().Be(90);
        TestPictures.At(frame, 2, 4, chromaRow).Should().Be(80);
    }

    [Fact]
    public void BlendInto_mixes_exactly_for_every_alpha()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer frame = TestPictures.Solid(pool, VideoPixelLayout.I420, 256, 2, 37, 128, 128);
        WebcamOverlay overlay = Overlay(256, 2, (x, _) => (255, 255, 255, x));

        //Act
        new OverlayPlanes(overlay, Bt601).BlendInto(frame);

        //Assert
        int mismatches = 0;
        for (int x = 0; x < 256; x++)
        {
            int expected = (int)Math.Round((37 * (255 - x) + 235 * x) / 255.0, MidpointRounding.AwayFromZero);
            if (TestPictures.At(frame, 0, x, 0) != expected) mismatches++;
        }

        mismatches.Should().Be(0);
    }

    [Fact]
    public void an_almost_transparent_pixel_does_not_tint_its_neighbour()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer frame = TestPictures.Solid(pool, VideoPixelLayout.I420, 2, 2, 100, 128, 128);
        // Three opaque white pixels and a faint blue one share the only chroma sample.
        WebcamOverlay overlay = Overlay(2, 2, (x, row) => x == 1 && row == 1 ? (0, 0, 255, 2) : (255, 255, 255, 255));

        //Act
        new OverlayPlanes(overlay, Bt601).BlendInto(frame);

        //Assert
        ((int)TestPictures.At(frame, 1, 0, 0)).Should().BeInRange(128, 129);
    }

    [Fact]
    public void channel_order_and_stride_are_respected()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer first = TestPictures.Solid(pool, VideoPixelLayout.I420, 2, 2, 0, 128, 128);
        FrameBuffer second = TestPictures.Solid(pool, VideoPixelLayout.I420, 2, 2, 0, 128, 128);
        byte[] rgba = [255, 0, 0, 255, 255, 0, 0, 255, 9, 9, 9, 9, 255, 0, 0, 255, 255, 0, 0, 255];
        byte[] bgra = [0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255];

        //Act
        new OverlayPlanes(new WebcamOverlay(rgba, 2, 2, VideoPixelLayout.Rgba, 12), Bt601).BlendInto(first);
        new OverlayPlanes(new WebcamOverlay(bgra, 2, 2), Bt601).BlendInto(second);

        //Assert
        TestPictures.At(first, 0, 1, 1).Should().Be(TestPictures.At(second, 0, 1, 1));
        TestPictures.At(first, 2, 0, 0).Should().Be(TestPictures.At(second, 2, 0, 0));
        TestPictures.At(first, 2, 0, 0).Should().Be(240);
    }

    private static WebcamOverlay Overlay(int width, int height, Func<int, int, (int Red, int Green, int Blue, int Alpha)> color)
    {
        var pixels = new byte[4 * width * height];
        for (int row = 0; row < height; row++)
        {
            for (int x = 0; x < width; x++)
            {
                (int red, int green, int blue, int alpha) = color(x, row);
                int i = 4 * (row * width + x);
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)blue, (byte)green, (byte)red, (byte)alpha);
            }
        }

        return new WebcamOverlay(pixels, width, height);
    }
}
