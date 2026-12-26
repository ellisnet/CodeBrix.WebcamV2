using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Linux;

public class V4l2Tests
{
    [Theory]
    [InlineData("MJPG", WebcamPixelFormat.Mjpeg)]
    [InlineData("YUYV", WebcamPixelFormat.Yuyv)]
    [InlineData("YU12", WebcamPixelFormat.I420)]
    [InlineData("H264", WebcamPixelFormat.H264)]
    [InlineData("pBAA", WebcamPixelFormat.Unknown)]
    public void MapFormat_knows_the_camera_formats(string fourCc, WebcamPixelFormat expected)
    {
        //Act
        string roundTrip = LinuxNativeMethods.ToText(LinuxNativeMethods.ToFourCc(fourCc));

        //Assert
        roundTrip.Should().Be(fourCc);
        V4l2DeviceProvider.MapFormat(fourCc).Should().Be(expected);
    }

    [Theory]
    [InlineData(LinuxNativeMethods.ColorspaceSrgb, 0u, 0u, VideoColorRange.Limited, VideoColorMatrix.Bt601)]
    [InlineData(LinuxNativeMethods.ColorspaceRec709, 0u, 0u, VideoColorRange.Limited, VideoColorMatrix.Bt709)]
    [InlineData(LinuxNativeMethods.ColorspaceSrgb, LinuxNativeMethods.Encoding709, LinuxNativeMethods.QuantizationFull, VideoColorRange.Full, VideoColorMatrix.Bt709)]
    [InlineData(LinuxNativeMethods.ColorspaceJpeg, 0u, 0u, VideoColorRange.Full, VideoColorMatrix.Bt601)]
    public void ReadColors_follows_the_driver(uint colorspace, uint encoding, uint quantization, VideoColorRange range, VideoColorMatrix matrix)
    {
        //Arrange
        var format = new LinuxNativeMethods.Format { Colorspace = colorspace, YcbcrEncoding = encoding, Quantization = quantization };

        //Act
        (VideoColorRange actualRange, VideoColorMatrix actualMatrix) = V4l2CaptureBackend.ReadColors(in format);

        //Assert
        actualRange.Should().Be(range);
        actualMatrix.Should().Be(matrix);
    }

    [Fact]
    public void ToRate_turns_a_frame_time_into_a_rate()
    {
        //Act
        FrameRate ntsc = V4l2DeviceProvider.ToRate(1001, 30000);
        FrameRate nonsense = V4l2DeviceProvider.ToRate(0, 30);

        //Assert
        ntsc.Should().Be(new FrameRate(30000, 1001));
        nonsense.IsSpecified.Should().BeFalse();
    }
}
