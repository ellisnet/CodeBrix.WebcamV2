using System;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Capture;

public class OptionsTests
{
    [Fact]
    public async Task AddConsumer_refuses_options_out_of_range()
    {
        //Arrange
        await using WebcamSession session = await WebcamSession.OpenAsync(new FakeWebcamPlatform(), FakeWebcamPlatform.Device, null, TestContext.Current.CancellationToken);

        //Act
        Action layout = () => session.AddConsumer(new WebcamConsumerOptions { Layout = VideoPixelLayout.I444 });
        Action matrix = () => session.AddConsumer(new WebcamConsumerOptions { ColorMatrix = VideoColorMatrix.Rgb });
        Action empty = () => session.AddConsumer(new WebcamConsumerOptions { QueueDepth = 0 });
        Action deep = () => session.AddConsumer(new WebcamConsumerOptions { QueueDepth = WebcamConsumerOptions.MaxQueueDepth + 1 });

        //Assert
        layout.Should().Throw<ArgumentOutOfRangeException>();
        matrix.Should().Throw<ArgumentOutOfRangeException>();
        empty.Should().Throw<ArgumentOutOfRangeException>();
        deep.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void WebcamOverlay_refuses_wrong_sizes()
    {
        //Arrange
        var pixels = new byte[4 * 4 * 4];

        //Act
        Action tooShort = () => _ = new WebcamOverlay(pixels, 4, 5);
        Action narrowStride = () => _ = new WebcamOverlay(pixels, 4, 4, VideoPixelLayout.Bgra, 15);
        Action wrongLayout = () => _ = new WebcamOverlay(pixels, 4, 4, VideoPixelLayout.I420);

        //Assert
        tooShort.Should().Throw<ArgumentException>();
        narrowStride.Should().Throw<ArgumentOutOfRangeException>();
        wrongLayout.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void DeviceListWatcher_reports_only_changes()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        using var changed = new AutoResetEvent(false);
        using var watcher = new DeviceListWatcher(platform, TimeSpan.FromMilliseconds(20), () => changed.Set());

        //Act
        bool withoutChange = changed.WaitOne(200);
        platform.IsPlugged = false;
        bool afterUnplugging = changed.WaitOne(TimeSpan.FromSeconds(10));
        platform.IsPlugged = true;
        bool afterPlugging = changed.WaitOne(TimeSpan.FromSeconds(10));

        //Assert
        withoutChange.Should().BeFalse();
        afterUnplugging.Should().BeTrue();
        afterPlugging.Should().BeTrue();
    }
}
