using System;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Devices;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Capture;

public class WebcamSessionTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task ReadAsync_returns_live_frames()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        await using WebcamSession session = await Open(platform);
        using WebcamFrameConsumer consumer = session.AddConsumer();

        //Act
        using WebcamFrame first = await consumer.ReadAsync(TestContext.Current.CancellationToken);
        using WebcamFrame second = await consumer.ReadAsync(TestContext.Current.CancellationToken);

        //Assert
        session.IsConnected.Should().BeTrue();
        session.SourceInfo.Width.Should().Be(32);
        second.CaptureTime.Should().BeGreaterThan(first.CaptureTime);
        second.Sequence.Should().BeGreaterThan(first.Sequence);
        first.Frame.Y.GetRow(0)[0].Should().Be(100);
    }

    [Fact]
    public async Task Dispose_closes_the_camera_and_ends_consumers()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        WebcamSession session = await Open(platform);
        WebcamFrameConsumer consumer = session.AddConsumer();
        (await consumer.ReadAsync(TestContext.Current.CancellationToken)).Dispose();

        //Act
        await session.DisposeAsync();
        session.Dispose();
        WebcamFrame last = await consumer.ReadAsync(TestContext.Current.CancellationToken);
        last?.Dispose();
        WebcamFrame end = last == null ? null : await consumer.ReadAsync(TestContext.Current.CancellationToken);
        Action add = () => session.AddConsumer();

        //Assert
        end.Should().BeNull();
        platform.IsOpen.Should().BeFalse();
        session.IsConnected.Should().BeFalse();
        add.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task session_reconnects_after_unplugging()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        await using WebcamSession session = await Open(platform);
        using WebcamFrameConsumer consumer = session.AddConsumer();
        var disconnected = new TaskCompletionSource<WebcamDisconnectedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Disconnected += (_, args) => disconnected.TrySetResult(args);
        session.Reconnected += (_, _) => reconnected.TrySetResult();

        //Act
        platform.Unplug();
        WebcamDisconnectedEventArgs loss = await disconnected.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        bool connectedMeanwhile = session.IsConnected;
        platform.IsPlugged = true;
        await reconnected.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        bool connectedAfterwards = session.IsConnected;
        while (consumer.TryRead(out WebcamFrame old)) old.Dispose();
        using WebcamFrame frame = await consumer.ReadAsync(TestContext.Current.CancellationToken);

        //Assert
        loss.WillReconnect.Should().BeTrue();
        loss.Reason.Message.Should().Contain("unplugged");
        connectedMeanwhile.Should().BeFalse();
        connectedAfterwards.Should().BeTrue();
        frame.Should().NotBeNull();
        platform.TimesOpened.Should().Be(2);
    }

    [Fact]
    public async Task without_reconnection_a_lost_camera_ends_the_consumers()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        await using WebcamSession session = await Open(platform, new WebcamSessionOptions { AutoReconnect = false });
        using WebcamFrameConsumer consumer = session.AddConsumer();
        var disconnected = new TaskCompletionSource<WebcamDisconnectedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Disconnected += (_, args) => disconnected.TrySetResult(args);

        //Act
        platform.Unplug();
        WebcamDisconnectedEventArgs loss = await disconnected.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        while (await consumer.ReadAsync(TestContext.Current.CancellationToken) is { } frame) frame.Dispose();

        //Assert
        loss.WillReconnect.Should().BeFalse();
        consumer.IsCompleted.Should().BeTrue();
        session.IsConnected.Should().BeFalse();
    }

    [Fact]
    public async Task Dispose_does_not_wait_for_a_missing_camera()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        WebcamSession session = await Open(platform);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Disconnected += (_, _) => disconnected.TrySetResult();
        platform.Unplug();
        await disconnected.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);

        //Act
        await session.DisposeAsync().AsTask().WaitAsync(Limit, TestContext.Current.CancellationToken);

        //Assert
        platform.IsOpen.Should().BeFalse();
    }

    [Fact]
    public async Task OpenAsync_reports_a_camera_that_refuses()
    {
        //Arrange
        var platform = new FakeWebcamPlatform { RefuseToOpen = true };

        //Act
        Func<Task> open = () => Open(platform);

        //Assert
        await open.Should().ThrowAsync<WebcamException>();
        platform.IsOpen.Should().BeFalse();
    }

    [Fact]
    public async Task OpenAsync_explains_why_no_mode_can_be_used()
    {
        //Arrange
        var mode = new WebcamMode(WebcamPixelFormat.Mjpeg, "MJPG", 640, 480, FakeWebcamPlatform.Mode.FrameRate, "The decoder is missing.");
        var device = new WebcamDevice("fake:2", "Other", null, [mode], null, null);

        //Act
        Func<Task> open = () => WebcamSession.OpenAsync(new FakeWebcamPlatform(), device, null, TestContext.Current.CancellationToken);

        //Assert
        (await open.Should().ThrowAsync<WebcamException>()).Which.Message.Should().Contain("The decoder is missing.");
    }

    [Fact]
    public async Task CapturePhotoAsync_returns_a_copy()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        WebcamSession session = await Open(platform);

        //Act
        VideoFrameData photo = await session.CapturePhotoAsync(cancellationToken: TestContext.Current.CancellationToken);
        await session.DisposeAsync();

        //Assert
        photo.Layout.Should().Be(VideoPixelLayout.Bgra);
        photo.Bgra.GetRow(15)[4 * 31 + 3].Should().Be(255);
    }

    [Fact]
    public async Task CreateFrameSource_reads_frames_until_the_session_ends()
    {
        //Arrange
        var platform = new FakeWebcamPlatform();
        WebcamSession session = await Open(platform);
        using IVideoFrameSource source = session.CreateFrameSource(new WebcamConsumerOptions { Layout = VideoPixelLayout.Nv12 });

        //Act
        bool read = source.TryReadFrame(out VideoFrameData frame);
        VideoPixelLayout layout = frame.Layout;
        await session.DisposeAsync();
        int left = 0;
        while (source.TryReadFrame(out _)) left++;

        //Assert
        read.Should().BeTrue();
        layout.Should().Be(VideoPixelLayout.Nv12);
        source.CanSeek.Should().BeFalse();
        left.Should().BeLessThanOrEqualTo(1);
    }

    private static Task<WebcamSession> Open(FakeWebcamPlatform platform, WebcamSessionOptions options = null) =>
        WebcamSession.OpenAsync(platform, FakeWebcamPlatform.Device, options, TestContext.Current.CancellationToken);
}
