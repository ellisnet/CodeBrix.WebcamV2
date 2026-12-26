using System;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public class MediaFoundationFormatsTests
{
    [Theory]
    [InlineData("47504a4d-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Mjpeg, "MJPG")]
    [InlineData("32595559-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Yuyv, "YUY2")]
    [InlineData("59565955-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Uyvy, "UYVY")]
    [InlineData("3231564e-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Nv12, "NV12")]
    [InlineData("30323449-0000-0010-8000-00aa00389b71", WebcamPixelFormat.I420, "I420")]
    [InlineData("56555949-0000-0010-8000-00aa00389b71", WebcamPixelFormat.I420, "IYUV")]
    [InlineData("34363248-0000-0010-8000-00aa00389b71", WebcamPixelFormat.H264, "H264")]
    [InlineData("3f40f4f0-5622-4ff8-b6d8-a17a584bee5e", WebcamPixelFormat.H264, "H264")]
    [InlineData("00000014-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Rgb, "RGB24")]
    [InlineData("00000016-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Rgb, "RGB32")]
    [InlineData("00000032-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Gray, "L8")]
    [InlineData("43564548-0000-0010-8000-00aa00389b71", WebcamPixelFormat.Unknown, "HEVC")]
    [InlineData("11111111-2222-3333-4444-555555555555", WebcamPixelFormat.Unknown, "11111111-2222-3333-4444-555555555555")]
    public void MapSubtype_names_the_format(string subtype, WebcamPixelFormat format, string fourCc) =>
        MediaFoundationFormats.MapSubtype(new Guid(subtype)).Should().Be((format, fourCc));

    [Theory]
    [InlineData(WebcamPixelFormat.H264, false)]
    [InlineData(WebcamPixelFormat.Unknown, false)]
    [InlineData(WebcamPixelFormat.Mjpeg, true)]
    [InlineData(WebcamPixelFormat.Rgb, true)]
    [InlineData(WebcamPixelFormat.Nv12, true)]
    public void UnavailableReason_is_given_for_what_is_not_decoded(WebcamPixelFormat format, bool isAvailable) =>
        (MediaFoundationFormats.UnavailableReason(format) == null).Should().Be(isAvailable);

    [Fact]
    public void Packed_sizes_and_rates_have_their_first_part_on_top()
    {
        MediaFoundationFormats.ToSize((1920UL << 32) | 1080).Should().Be((1920, 1080));
        MediaFoundationFormats.ToRate((30000UL << 32) | 1001).Should().Be(new FrameRate(30000, 1001));
        MediaFoundationFormats.ToRate(30UL << 32).IsSpecified.Should().BeFalse();
        MediaFoundationFormats.ToRate(1).IsSpecified.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 0, WebcamPixelFormat.Mjpeg, VideoColorRange.Full, VideoColorMatrix.Bt601)]
    [InlineData(2, 0, WebcamPixelFormat.Mjpeg, VideoColorRange.Limited, VideoColorMatrix.Bt601)]
    [InlineData(0, 0, WebcamPixelFormat.Yuyv, VideoColorRange.Limited, VideoColorMatrix.Bt601)]
    [InlineData(1, 1, WebcamPixelFormat.Nv12, VideoColorRange.Full, VideoColorMatrix.Bt709)]
    [InlineData(2, 2, WebcamPixelFormat.Nv12, VideoColorRange.Limited, VideoColorMatrix.Bt601)]
    public void MapColors_uses_the_attributes_and_else_what_is_usual(uint range, uint matrix, WebcamPixelFormat format, VideoColorRange expectedRange, VideoColorMatrix expectedMatrix) =>
        MediaFoundationFormats.MapColors(range, matrix, format).Should().Be((expectedRange, expectedMatrix));
}
