using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Devices;

public class WebcamModeSelectorTests
{
    private static readonly WebcamMode[] Modes =
    [
        Mode(WebcamPixelFormat.Yuyv, 640, 480, 30),
        Mode(WebcamPixelFormat.Yuyv, 1280, 720, 10),
        Mode(WebcamPixelFormat.Mjpeg, 640, 480, 30),
        Mode(WebcamPixelFormat.Mjpeg, 1280, 720, 60),
        Mode(WebcamPixelFormat.Mjpeg, 1280, 720, 30),
        Mode(WebcamPixelFormat.Mjpeg, 1920, 1080, 30),
        new WebcamMode(WebcamPixelFormat.H264, "H264", 1280, 720, new FrameRate(30, 1), "not decoded")
    ];

    [Fact]
    public void Choose_aims_for_720p_at_30_by_default() => WebcamModeSelector.Choose(Modes, new WebcamSessionOptions()).Should().BeSameAs(Modes[4]);

    [Fact]
    public void Choose_prefers_uncompressed_when_it_is_fast_enough() =>
        WebcamModeSelector.Choose(Modes, new WebcamSessionOptions { Width = 640, Height = 480 }).Should().BeSameAs(Modes[0]);

    [Fact]
    public void Choose_accepts_uncompressed_for_a_low_rate() =>
        WebcamModeSelector.Choose(Modes, new WebcamSessionOptions { Width = 1280, FrameRate = new FrameRate(10, 1) }).Should().BeSameAs(Modes[1]);

    [Fact]
    public void Choose_takes_the_nearest_size() =>
        WebcamModeSelector.Choose(Modes, new WebcamSessionOptions { Width = 1800, Height = 1000 }).Should().BeSameAs(Modes[5]);

    [Fact]
    public void Choose_never_takes_an_unavailable_mode() =>
        WebcamModeSelector.Choose([Modes[6]], new WebcamSessionOptions()).Should().BeNull();

    private static WebcamMode Mode(WebcamPixelFormat format, int width, int height, int rate) =>
        new WebcamMode(format, format == WebcamPixelFormat.Mjpeg ? "MJPG" : "YUYV", width, height, new FrameRate(rate, 1));
}
