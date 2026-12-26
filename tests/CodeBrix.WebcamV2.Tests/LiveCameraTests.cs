using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Devices;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests;

/// <summary>
/// Tests with a real camera. They run only when the environment variable CODEBRIX_WEBCAM_TEST is set to (a part of) the
/// name of a connected camera, because they switch that camera on.
/// </summary>
public class LiveCameraTests
{
    private static readonly string CameraName = Environment.GetEnvironmentVariable("CODEBRIX_WEBCAM_TEST");

    [Fact]
    public async Task camera_delivers_frames_at_the_agreed_rate()
    {
        //Arrange
        WebcamDevice device = await FindCamera();
        await using WebcamSession session = await WebcamSession.OpenAsync(device, null, TestContext.Current.CancellationToken);
        using WebcamFrameConsumer consumer = session.AddConsumer(new WebcamConsumerOptions { QueueDepth = 4 });

        //Act
        // The first seconds are left out: automatic exposure still changes the rate then.
        TimeSpan start = WebcamClock.Now + TimeSpan.FromSeconds(3);
        var times = new List<TimeSpan>();
        while (times.Count < 90)
        {
            using WebcamFrame frame = await consumer.ReadAsync(TestContext.Current.CancellationToken);
            if (frame.CaptureTime >= start) times.Add(frame.CaptureTime);
        }

        //Assert
        double rate = (times.Count - 1) / (times[^1] - times[0]).TotalSeconds;
        double expected = session.SourceInfo.FrameRate.FramesPerSecond;
        rate.Should().BeInRange(expected * 0.95, expected * 1.05);
        (WebcamClock.Now - times[^1]).Should().BeLessThan(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task camera_can_be_opened_again_at_once()
    {
        //Arrange
        WebcamDevice device = await FindCamera();

        //Act
        for (int i = 0; i < 3; i++)
        {
            await using WebcamSession session = await WebcamSession.OpenAsync(device, null, TestContext.Current.CancellationToken);
            await session.CapturePhotoAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        WebcamDevice again = await WebcamDevices.FindDeviceAsync(device.Id, TestContext.Current.CancellationToken);

        //Assert
        again.Should().NotBeNull();
    }

    private static async Task<WebcamDevice> FindCamera()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(CameraName), "Set CODEBRIX_WEBCAM_TEST to a camera's name to run this test.");
        foreach (WebcamDevice device in await WebcamDevices.GetDevicesAsync(TestContext.Current.CancellationToken))
        {
            if (device.Name.Contains(CameraName, StringComparison.OrdinalIgnoreCase)) return device;
        }

        throw new InvalidOperationException($"There is no camera named '{CameraName}'.");
    }
}
