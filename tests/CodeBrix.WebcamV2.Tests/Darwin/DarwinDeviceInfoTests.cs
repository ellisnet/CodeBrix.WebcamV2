using System;
using System.Collections.Generic;
using System.Linq;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Darwin;
using SilverAssertions;
using Xunit;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinDeviceInfo;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Tests.Darwin;

public class DarwinDeviceInfoTests
{
    private const string CameraId = "0x14200000046d0825";

    private static readonly DurationRange OneToThirty = new DurationRange(Seconds(1, 30), Seconds(1, 1));

    [Theory]
    [InlineData(Nv12Limited, "420v", WebcamPixelFormat.Nv12)]
    [InlineData(Nv12Full, "420f", WebcamPixelFormat.Nv12)]
    [InlineData(0x79757673u, "yuvs", WebcamPixelFormat.Yuyv)]
    [InlineData(0x32767579u, "2vuy", WebcamPixelFormat.Uyvy)]
    [InlineData(0x646D6231u, "dmb1", WebcamPixelFormat.Mjpeg)]
    [InlineData(0x00000020u, "0x00000020", WebcamPixelFormat.Rgb)]
    [InlineData(0x78343230u, "x420", WebcamPixelFormat.Unknown)]
    public void Format_codes_are_named_and_mapped(uint code, string expectedText, object expectedFormat)
    {
        ToFourCc(code).Should().Be(expectedText);
        MapFormat(code).Should().Be((WebcamPixelFormat)expectedFormat);
    }

    [Fact]
    public void ParseUniqueId_reads_a_USB_camera()
    {
        ParseUniqueId(CameraId).Should().Be((0x14200000u, (ushort)0x046D, (ushort)0x0825));
        ParseUniqueId("0x100000046d085e").Should().Be((0x100000u, (ushort)0x046D, (ushort)0x085E));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0x046d0825")]
    [InlineData("47B4B64B-7067-4B9C-AD2B-AE273A71F4B5")]
    public void ParseUniqueId_leaves_other_ids_alone(string id) => ParseUniqueId(id).Should().Be((0u, (ushort)0, (ushort)0));

    [Fact]
    public void ParseModelId_reads_decimal_ids()
    {
        ParseModelId("UVC Camera VendorID_1133 ProductID_2085").Should().Be(((ushort)1133, (ushort)2085));
        ParseModelId("UVC Camera VendorID_99999 ProductID_1").Should().Be(((ushort)0, (ushort)0));
        ParseModelId(null).Should().Be(((ushort)0, (ushort)0));
    }

    [Fact]
    public void FindMicrophone_prefers_the_same_USB_location()
    {
        //Arrange
        var atOtherPort = new AudioInput("AppleUSBAudioEngine:Maker:Camera:14100000:3", "Camera:046D:0825", "Camera");
        var atSamePort = new AudioInput("AppleUSBAudioEngine:Maker:Camera:14200000:3", "Camera:046D:0825", "Camera");

        //Act
        AudioInput found = FindMicrophone(CameraId, (0x046D, 0x0825), "Camera", false, [atOtherPort, atSamePort]);

        //Assert
        found.Should().Be(atSamePort);
    }

    [Fact]
    public void FindMicrophone_uses_ids_and_name_only_when_they_are_unambiguous()
    {
        //Arrange
        var byIds = new AudioInput("AppleUSBAudioEngine:Maker:Mic:ABC123:3", "Mic:046D:0825", "Mic");
        var byName = new AudioInput("Other", "Other", "Studio Camera Microphone");
        var second = new AudioInput("AppleUSBAudioEngine:Maker:Mic:DEF456:3", "Mic:046D:0825", "Mic");

        //Assert
        FindMicrophone(CameraId, (0x046D, 0x0825), "Studio Camera", true, [byName, byIds]).Should().Be(byIds);
        FindMicrophone("virtual", (0, 0), "Studio Camera", true, [byIds, byName]).Should().Be(byName);
        FindMicrophone(CameraId, (0x046D, 0x0825), "Mic", false, [byIds]).Should().BeNull();
        FindMicrophone(CameraId, (0x046D, 0x0825), "Mic", true, [byIds, second]).Should().BeNull();
        FindMicrophone("virtual", (0, 0), "", true, [byIds]).Should().BeNull();
    }

    [Fact]
    public void ToRates_names_the_usual_rates_in_spite_of_rounded_durations()
    {
        //Arrange
        DurationRange[] ranges = [Single(1000000, 5000000), Single(333333, 10000000), Single(1001, 30000), Single(333333, 10000000)];

        //Act
        List<FrameRate> rates = ToRates(ranges);

        //Assert
        rates.Should().Equal(new FrameRate(30, 1), new FrameRate(30000, 1001), new FrameRate(5, 1));
    }

    [Fact]
    public void ToRates_offers_common_rates_within_a_range() =>
        ToRates([OneToThirty]).Select(rate => rate.FramesPerSecond).Should().Equal(30.0, 25.0, 15.0, 10.0, 5.0);

    [Fact]
    public void ToRates_assumes_30_when_a_camera_names_none() => ToRates([]).Should().Equal(new FrameRate(30, 1));

    [Fact]
    public void TryFindDurations_uses_the_cameras_own_numbers()
    {
        //Arrange
        DurationRange[] ranges = [Single(1000000, 5000000), Single(333333, 10000000)];

        //Act
        bool isFound = TryFindDurations(ranges, new FrameRate(30, 1), true, out MediaTime shortest, out MediaTime longest);

        //Assert
        isFound.Should().BeTrue();
        (shortest.Value, shortest.Timescale).Should().Be((333333L, 10000000));
        longest.Should().Be(shortest);
    }

    [Fact]
    public void TryFindDurations_lets_the_camera_slow_down_when_the_rate_is_not_held()
    {
        TryFindDurations([OneToThirty], new FrameRate(15, 1), false, out MediaTime shortest, out MediaTime longest).Should().BeTrue();
        (shortest.Value, shortest.Timescale, shortest.Flags).Should().Be((1L, 15, TimeFlagValid));
        (longest.Value, longest.Timescale).Should().Be((1L, 1));
    }

    [Fact]
    public void TryFindDurations_refuses_a_rate_the_format_does_not_have()
    {
        TryFindDurations([OneToThirty], new FrameRate(60, 1), true, out _, out _).Should().BeFalse();
        TryFindDurations([Single(1, 30)], new FrameRate(30000, 1001), true, out _, out _).Should().BeFalse();
        TryFindDurations([], new FrameRate(30, 1), true, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void ToCaptureTime_converts_host_time() =>
        ToCaptureTime(Seconds(99_950_000_000, 1_000_000_000), TimeSpan.FromSeconds(100)).Should().Be(TimeSpan.FromSeconds(99.95));

    [Fact]
    public void ToCaptureTime_replaces_implausible_times_by_now()
    {
        //Arrange
        TimeSpan now = TimeSpan.FromSeconds(100);
        MediaTime indefinite = Seconds(100, 1);
        indefinite.Flags |= 0x10;

        //Assert
        ToCaptureTime(Seconds(101, 1), now).Should().Be(now);
        ToCaptureTime(Seconds(98, 1), now).Should().Be(now);
        ToCaptureTime(Seconds(long.MaxValue, 1), now).Should().Be(now);
        ToCaptureTime(in indefinite, now).Should().Be(now);
        ToCaptureTime(default, now).Should().Be(now);
    }

    private static MediaTime Seconds(long value, int timescale) => new MediaTime { Value = value, Timescale = timescale, Flags = TimeFlagValid };

    private static DurationRange Single(long value, int timescale) => new DurationRange(Seconds(value, timescale), Seconds(value, timescale));
}
