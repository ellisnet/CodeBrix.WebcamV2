using System;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Android.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Android;

public class Camera2DescriptionTests
{
    [Theory]
    [InlineData(0, VideoColorRange.Full, VideoColorMatrix.Bt601)]
    [InlineData(146931712, VideoColorRange.Full, VideoColorMatrix.Bt601)]
    [InlineData(281149440, VideoColorRange.Limited, VideoColorMatrix.Bt601)]
    [InlineData(281083904, VideoColorRange.Limited, VideoColorMatrix.Bt709)]
    [InlineData(147193856, VideoColorRange.Full, VideoColorMatrix.Bt2020NonConstant)]
    public void Read_follows_the_data_space(int dataSpace, VideoColorRange range, VideoColorMatrix matrix) =>
        Camera2Colors.Read(dataSpace).Should().Be((range, matrix));

    [Fact]
    public void Device_ids_lead_back_to_the_camera_id()
    {
        //Arrange
        string deviceId = Camera2Naming.ToDeviceId("0");

        //Act
        string cameraId = Camera2Naming.ToCameraId(deviceId);

        //Assert
        deviceId.Should().Be("camera2:0");
        cameraId.Should().Be("0");
    }

    [Fact]
    public void ToCameraId_refuses_an_id_from_another_system()
    {
        //Arrange
        Action act = () => Camera2Naming.ToCameraId("/dev/video0");

        //Act and Assert
        act.Should().Throw<WebcamException>();
    }

    [Fact]
    public void MakeUnique_numbers_only_repeated_names() =>
        string.Join('|', Camera2Naming.MakeUnique(["Back camera", "Front camera", "Back camera"]))
            .Should().Be("Back camera 1|Front camera|Back camera 2");

    [Theory]
    [InlineData(0.6f, 10f, 60, 1000)]
    [InlineData(1f, 1f, 100, 100)]
    [InlineData(0.505f, 7.999f, 51, 799)]
    public void Zoom_percentages_stay_inside_the_ratios(float lowest, float highest, int expectedLowest, int expectedHighest)
    {
        //Act
        (int from, int to) = Camera2Zoom.ToPercent(lowest, highest);

        //Assert
        from.Should().Be(expectedLowest);
        to.Should().Be(expectedHighest);
        Camera2Zoom.ToRatio(from).Should().BeGreaterThanOrEqualTo(lowest);
        Camera2Zoom.ToRatio(to).Should().BeLessThanOrEqualTo(highest);
    }
}
