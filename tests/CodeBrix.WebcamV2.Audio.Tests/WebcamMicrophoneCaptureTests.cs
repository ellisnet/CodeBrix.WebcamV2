using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Audio.Tests;

public class WebcamMicrophoneCaptureTests
{
    [Fact]
    public void TryRead_returns_blocks_that_follow_each_other()
    {
        //Arrange
        var device = new FakeCaptureDevice(2);
        using var capture = new WebcamMicrophoneCapture(device, new WebcamMicrophoneOptions { Channels = 2 });

        //Act
        device.Send(0.25f);
        device.Send(0.5f);
        capture.TryRead(out WebcamAudioBlock first);
        capture.TryRead(out WebcamAudioBlock second);
        bool third = capture.TryRead(out _);

        //Assert
        first.Samples.Length.Should().Be(960);
        first.Samples.Span[959].Should().Be(0.25f);
        second.Samples.Span[0].Should().Be(0.5f);
        first.Channels.Should().Be(2);
        first.IsDiscontinuity.Should().BeTrue();
        second.IsDiscontinuity.Should().BeFalse();
        second.CaptureTime.Should().BeCloseTo(first.CaptureTime + first.Duration, TimeSpan.FromMilliseconds(1));
        first.Duration.Should().BeCloseTo(TimeSpan.FromMilliseconds(10), TimeSpan.FromTicks(10));
        third.Should().BeFalse();
        capture.IsReceiving.Should().BeTrue();
        first.Dispose();
        second.Dispose();
    }

    [Fact]
    public void a_slow_reader_loses_the_oldest_blocks_and_is_told()
    {
        //Arrange
        var device = new FakeCaptureDevice();
        using var capture = new WebcamMicrophoneCapture(device, new WebcamMicrophoneOptions { MaxDelay = TimeSpan.FromMilliseconds(35) });

        //Act
        for (int i = 1; i <= 10; i++) device.Send(i / 100f);
        capture.TryRead(out WebcamAudioBlock first);
        capture.TryRead(out WebcamAudioBlock second);

        //Assert
        first.Samples.Span[0].Should().Be(0.08f);
        first.IsDiscontinuity.Should().BeTrue();
        second.IsDiscontinuity.Should().BeFalse();
        capture.DroppedBlocks.Should().Be(7);
        first.Dispose();
        second.Dispose();
    }

    [Fact]
    public void OnAudio_receives_every_block_in_order()
    {
        //Arrange
        var device = new FakeCaptureDevice();
        var values = new ConcurrentQueue<float>();
        using var done = new CountdownEvent(3);
        var options = new WebcamMicrophoneOptions
        {
            OnAudio = block =>
            {
                values.Enqueue(block.Samples.Span[0]);
                done.Signal();
                throw new InvalidOperationException("test");
            }
        };

        //Act
        var capture = new WebcamMicrophoneCapture(device, options);
        for (int i = 1; i <= 3; i++) device.Send(i);
        bool all = done.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        capture.Dispose();
        Action read = () => capture.TryRead(out _);

        //Assert
        all.Should().BeTrue();
        values.ToArray().Should().Equal(1f, 2f, 3f);
        capture.LastCallbackError.Should().BeOfType<InvalidOperationException>();
        read.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Dispose_ends_a_waiting_reader()
    {
        //Arrange
        var device = new FakeCaptureDevice();
        var capture = new WebcamMicrophoneCapture(device, new WebcamMicrophoneOptions());
        Task<WebcamAudioBlock> reading = capture.ReadAsync(TestContext.Current.CancellationToken).AsTask();

        //Act
        capture.Dispose();
        WebcamAudioBlock block = await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        //Assert
        block.Should().BeNull();
        device.IsDisposed.Should().BeTrue();
        capture.IsReceiving.Should().BeFalse();
    }
}
