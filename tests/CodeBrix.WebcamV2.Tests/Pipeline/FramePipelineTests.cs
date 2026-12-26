using System;
using System.Collections.Generic;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Internal;
using CodeBrix.WebcamV2.Internal.Pipeline;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Pipeline;

public class FramePipelineTests
{
    private const int Width = 32;
    private const int Height = 16;

    [Fact]
    public void Deliver_shares_one_picture_between_equal_consumers()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        using WebcamFrameConsumer first = pipeline.Add(new WebcamConsumerOptions());
        using WebcamFrameConsumer second = pipeline.Add(new WebcamConsumerOptions());

        //Act
        Send(pipeline, 1);
        first.TryRead(out WebcamFrame a);
        second.TryRead(out WebcamFrame b);

        //Assert
        using (a)
        using (b)
        {
            a.Frame.Y.Data.Equals(b.Frame.Y.Data).Should().BeTrue();
            a.Frame.Y.GetRow(0)[0].Should().Be(100);
        }
    }

    [Fact]
    public void Deliver_gives_every_consumer_its_own_layout_and_colours()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        using WebcamFrameConsumer plain = pipeline.Add(new WebcamConsumerOptions());
        using WebcamFrameConsumer rgb = pipeline.Add(new WebcamConsumerOptions { Layout = VideoPixelLayout.Bgra });
        using WebcamFrameConsumer nv12 = pipeline.Add(new WebcamConsumerOptions { Layout = VideoPixelLayout.Nv12, ColorRange = VideoColorRange.Full });
        using WebcamFrameConsumer wide = pipeline.Add(new WebcamConsumerOptions { Layout = VideoPixelLayout.I422 });

        //Act
        Send(pipeline, 1);

        //Assert
        plain.TryRead(out WebcamFrame plainFrame).Should().BeTrue();
        rgb.TryRead(out WebcamFrame rgbFrame).Should().BeTrue();
        nv12.TryRead(out WebcamFrame nv12Frame).Should().BeTrue();
        wide.TryRead(out WebcamFrame wideFrame).Should().BeTrue();
        plainFrame.Frame.Y.GetRow(3)[5].Should().Be(100);
        // (100 - 16) * 255 / 219 = 97.8, for a grey picture in every channel.
        rgbFrame.Frame.Bgra.GetRow(3)[21].Should().Be(98);
        nv12Frame.Frame.Y.GetRow(3)[5].Should().Be(98);
        wideFrame.Frame.U.Rows.Should().Be(Height);
        nv12.Info.ColorRange.Should().Be(VideoColorRange.Full);
        rgb.Info.ColorMatrix.Should().Be(VideoColorMatrix.Rgb);
        plain.Info.ColorRange.Should().Be(VideoColorRange.Limited);
        foreach (WebcamFrame frame in new[] { plainFrame, rgbFrame, nv12Frame, wideFrame }) frame.Dispose();
    }

    [Fact]
    public void overlay_reaches_only_the_consumers_that_want_it()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        using WebcamFrameConsumer with = pipeline.Add(new WebcamConsumerOptions());
        using WebcamFrameConsumer without = pipeline.Add(new WebcamConsumerOptions { IncludeOverlay = false });
        using WebcamFrameConsumer withoutRgb = pipeline.Add(new WebcamConsumerOptions { IncludeOverlay = false, Layout = VideoPixelLayout.Rgba });
        pipeline.SetOverlay(WhiteOverlay(Width, Height));

        //Act
        Send(pipeline, 1);
        byte drawn = ReadLuma(with);
        byte clean = ReadLuma(without);
        withoutRgb.TryRead(out WebcamFrame rgb);
        byte cleanRgb = rgb.Frame.Rgba.GetRow(0)[0];
        rgb.Dispose();
        pipeline.SetOverlay(null);
        Send(pipeline, 2);
        byte afterwards = ReadLuma(with);

        //Assert
        drawn.Should().Be(235);
        clean.Should().Be(100);
        cleanRgb.Should().Be(98);
        afterwards.Should().Be(100);
    }

    [Fact]
    public void SetOverlay_refuses_another_size()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();

        //Act
        Action set = () => pipeline.SetOverlay(WhiteOverlay(Width, Height + 2));

        //Assert
        set.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void slow_consumers_get_the_newest_frame_and_count_the_others()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        using WebcamFrameConsumer consumer = pipeline.Add(new WebcamConsumerOptions());

        //Act
        for (int i = 1; i <= 5; i++) Send(pipeline, i);
        consumer.TryRead(out WebcamFrame frame);
        bool another = consumer.TryRead(out _);

        //Assert
        frame.Sequence.Should().Be(4);
        frame.CaptureTime.Should().Be(TimeSpan.FromSeconds(5));
        frame.Frame.Timestamp.Should().Be(TimeSpan.FromSeconds(4));
        another.Should().BeFalse();
        consumer.DroppedFrames.Should().Be(4);
        frame.Dispose();
    }

    [Fact]
    public void capture_time_always_moves_forward()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        using WebcamFrameConsumer consumer = pipeline.Add(new WebcamConsumerOptions { QueueDepth = 3 });

        //Act
        Send(pipeline, 5);
        Send(pipeline, 5);
        Send(pipeline, 4);

        //Assert
        var times = new List<TimeSpan>();
        while (consumer.TryRead(out WebcamFrame frame))
        {
            times.Add(frame.CaptureTime);
            frame.Dispose();
        }

        times.Should().HaveCount(3);
        times.Should().BeInAscendingOrder();
        times.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void constant_frame_rate_repeats_a_picture_with_even_times()
    {
        //Arrange
        using var pipeline = new FramePipeline(new FrameRate(4, 1), _ => { });
        pipeline.SetFormat(new CaptureFormat(Width, Height, new FrameRate(30, 1), VideoColorRange.Limited, VideoColorMatrix.Bt601));
        using WebcamFrameConsumer consumer = pipeline.Add(new WebcamConsumerOptions { QueueDepth = 8 });

        //Act
        Send(pipeline, 1);
        Send(pipeline, 2);

        //Assert
        var stamps = new List<double>();
        while (consumer.TryRead(out WebcamFrame frame))
        {
            stamps.Add(frame.Frame.Timestamp.TotalSeconds);
            frame.Dispose();
        }

        stamps.Should().Equal(0, 0.25, 0.5, 0.75, 1);
        consumer.Info.FrameRate.Should().Be(new FrameRate(4, 1));
    }

    [Fact]
    public void a_failing_callback_keeps_receiving_frames()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        using var twice = new CountdownEvent(2);
        using WebcamFrameConsumer consumer = pipeline.Add(new WebcamConsumerOptions
        {
            QueueDepth = 2,
            OnFrame = _ =>
            {
                twice.Signal();
                throw new InvalidOperationException("test");
            }
        });

        //Act
        Send(pipeline, 1);
        Send(pipeline, 2);
        bool both = twice.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        consumer.Dispose();

        //Assert
        both.Should().BeTrue();
        consumer.LastCallbackError.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void all_memory_comes_back_to_be_used_again()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        FrameBuffer first = pipeline.RentFrame(VideoPixelLayout.I420, Width, Height);
        first.Release();
        WebcamFrameConsumer consumer = pipeline.Add(new WebcamConsumerOptions { QueueDepth = 4 });
        WebcamFrameConsumer clean = pipeline.Add(new WebcamConsumerOptions { QueueDepth = 4, IncludeOverlay = false });
        pipeline.SetOverlay(WhiteOverlay(Width, Height));

        //Act
        for (int i = 1; i <= 10; i++) Send(pipeline, i);
        consumer.Dispose();
        clean.Dispose();

        //Assert
        // Four queued frames per consumer, plus the two being made while both queues are full.
        pipeline.IdleBuffers.Should().BeInRange(8, 10);
    }

    [Fact]
    public void PreferredLayout_follows_the_consumers()
    {
        //Arrange
        using FramePipeline pipeline = CreatePipeline();
        bool before = pipeline.WantsFrames;
        using WebcamFrameConsumer first = pipeline.Add(new WebcamConsumerOptions { Layout = VideoPixelLayout.Bgra });
        VideoPixelLayout normal = pipeline.PreferredLayout;

        //Act
        using WebcamFrameConsumer second = pipeline.Add(new WebcamConsumerOptions { Layout = VideoPixelLayout.I422 });

        //Assert
        before.Should().BeFalse();
        pipeline.WantsFrames.Should().BeTrue();
        normal.Should().Be(VideoPixelLayout.I420);
        pipeline.PreferredLayout.Should().Be(VideoPixelLayout.I422);
    }

    private static FramePipeline CreatePipeline()
    {
        var pipeline = new FramePipeline(FrameRate.Unspecified, _ => { });
        pipeline.SetFormat(new CaptureFormat(Width, Height, new FrameRate(30, 1), VideoColorRange.Limited, VideoColorMatrix.Bt601));
        return pipeline;
    }

    private static unsafe void Send(FramePipeline pipeline, double seconds)
    {
        FrameBuffer frame = pipeline.RentFrame(VideoPixelLayout.I420, Width, Height);
        new Span<byte>(frame.Plane(0), frame.Stride(0) * Height).Fill(100);
        new Span<byte>(frame.Plane(1), frame.Stride(1) * frame.ChromaHeight).Fill(128);
        new Span<byte>(frame.Plane(2), frame.Stride(2) * frame.ChromaHeight).Fill(128);
        frame.Range = VideoColorRange.Limited;
        frame.Matrix = VideoColorMatrix.Bt601;
        pipeline.Deliver(frame, TimeSpan.FromSeconds(seconds));
    }

    private static byte ReadLuma(WebcamFrameConsumer consumer)
    {
        consumer.TryRead(out WebcamFrame frame).Should().BeTrue();
        using (frame) return frame.Frame.Y.GetRow(0)[0];
    }

    private static WebcamOverlay WhiteOverlay(int width, int height)
    {
        var pixels = new byte[4 * width * height];
        Array.Fill(pixels, (byte)255);
        return new WebcamOverlay(pixels, width, height);
    }
}
