using System;
using System.Collections.Generic;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Internal.Pixels;

namespace CodeBrix.WebcamV2.Internal.Pipeline;

/// <summary>
/// Takes each picture from the camera, draws the overlay, produces every distinct version the consumers want exactly
/// once, and puts it in their queues. Pictures come from one capture thread at a time; everything else may be called
/// from any thread and takes effect between two frames.
/// </summary>
internal sealed class FramePipeline : ICaptureSink, IDisposable
{
    private readonly object gate = new object();
    private readonly FramePool pool = new FramePool();
    private readonly List<(OutputKey Key, FrameBuffer Buffer)> produced = [];
    private readonly FrameRateNormalizer normalizer;
    private readonly Action<WebcamException> onLost;
    private WebcamFrameConsumer[] consumers = [];
    private OverlayPlanes overlay;
    private CaptureFormat format;
    private bool completed;

    private bool hasDelivered;
    private TimeSpan firstCaptureTime;
    private TimeSpan lastCaptureTime;
    private long sequence;

    public FramePipeline(FrameRate constantFrameRate, Action<WebcamException> onLost)
    {
        this.onLost = onLost;
        ConstantFrameRate = constantFrameRate;
        if (constantFrameRate.IsSpecified) normalizer = new FrameRateNormalizer(constantFrameRate);
    }

    public FrameRate ConstantFrameRate { get; }

    public bool WantsFrames => Volatile.Read(ref consumers).Length > 0;

    public VideoPixelLayout PreferredLayout
    {
        get
        {
            foreach (WebcamFrameConsumer consumer in Volatile.Read(ref consumers))
            {
                if (consumer.Options.Layout == VideoPixelLayout.I422) return VideoPixelLayout.I422;
            }

            return VideoPixelLayout.I420;
        }
    }

    /// <summary>How many buffers wait to be used again.</summary>
    public int IdleBuffers => pool.IdleCount;

    /// <summary>The overlay in use, or null.</summary>
    public WebcamOverlay Overlay => Volatile.Read(ref overlay)?.Overlay;

    /// <summary>States what the camera delivers from now on. An overlay already set is converted again if the colours changed.</summary>
    public void SetFormat(CaptureFormat value)
    {
        lock (gate)
        {
            bool colorsChanged = !ColorsOf(value).Equals(ColorsOf(format));
            format = value;
            if (overlay == null) return;
            if (overlay.Width != value.Width || overlay.Height != value.Height) Volatile.Write(ref overlay, null);
            else if (colorsChanged) Volatile.Write(ref overlay, new OverlayPlanes(overlay.Overlay, ColorsOf(value)));
        }
    }

    public void SetOverlay(WebcamOverlay value)
    {
        CaptureFormat current;
        lock (gate) current = format;
        if (value != null && (value.Width != current.Width || value.Height != current.Height))
        {
            throw new ArgumentException(
                $"The overlay is {value.Width}x{value.Height}, but the session's frames are {current.Width}x{current.Height}.", nameof(value));
        }

        // The conversion takes a while for a large overlay, so it is done here, on the caller's thread, outside the lock.
        OverlayPlanes planes = value == null ? null : new OverlayPlanes(value, ColorsOf(current));
        lock (gate)
        {
            if (planes != null && !ColorsOf(current).Equals(ColorsOf(format))) planes = new OverlayPlanes(value, ColorsOf(format));
            Volatile.Write(ref overlay, planes);
        }
    }

    public VideoSourceInfo DescribeOutput(WebcamConsumerOptions options)
    {
        CaptureFormat current;
        lock (gate) current = format;
        bool isRgb = IsRgb(options.Layout);
        YuvColorSpace colors = Resolve(options, ColorsOf(current));
        return new VideoSourceInfo
        {
            Width = current.Width,
            Height = current.Height,
            FrameRate = ConstantFrameRate.IsSpecified ? ConstantFrameRate : current.FrameRate,
            PixelLayout = options.Layout,
            BitDepth = 8,
            SourceBitDepth = 8,
            ColorRange = isRgb ? VideoColorRange.Full : colors.Range,
            ColorMatrix = isRgb ? VideoColorMatrix.Rgb : colors.Matrix
        };
    }

    public WebcamFrameConsumer Add(WebcamConsumerOptions options)
    {
        var consumer = new WebcamFrameConsumer(this, options);
        lock (gate)
        {
            if (completed) consumer.Complete();
            else Volatile.Write(ref consumers, [.. consumers, consumer]);
        }

        consumer.Start();
        return consumer;
    }

    public void Remove(WebcamFrameConsumer consumer)
    {
        lock (gate) Volatile.Write(ref consumers, Array.FindAll(consumers, other => other != consumer));
    }

    /// <summary>Ends every consumer; frames they already have can still be read.</summary>
    public void Complete()
    {
        WebcamFrameConsumer[] ending;
        lock (gate)
        {
            completed = true;
            ending = consumers;
            Volatile.Write(ref consumers, []);
        }

        foreach (WebcamFrameConsumer consumer in ending) consumer.Complete();
    }

    public void Dispose()
    {
        Complete();
        pool.Dispose();
    }

    public FrameBuffer RentFrame(VideoPixelLayout layout, int width, int height) => pool.Rent(layout, width, height);

    public void CaptureLost(WebcamException reason) => onLost(reason);

    public void Deliver(FrameBuffer frame, TimeSpan captureTime)
    {
        try
        {
            // Consumers rely on time moving forward even if a driver repeats a timestamp.
            if (hasDelivered && captureTime <= lastCaptureTime) captureTime = lastCaptureTime + TimeSpan.FromTicks(1);
            lastCaptureTime = captureTime;

            int repeats = normalizer?.Next(captureTime) ?? 1;
            if (repeats == 0) return;

            WebcamFrameConsumer[] receivers = Volatile.Read(ref consumers);
            produced.Clear();
            bool overlayDrawn = Prepare(frame, receivers);

            for (int i = 0; i < repeats; i++)
            {
                TimeSpan time = normalizer?.TakeSlotTime() ?? captureTime;
                if (!hasDelivered)
                {
                    hasDelivered = true;
                    firstCaptureTime = time;
                }

                TimeSpan timestamp = time - firstCaptureTime;
                foreach (WebcamFrameConsumer consumer in receivers)
                {
                    FrameBuffer output = Produce(KeyOf(consumer.Options, frame, overlayDrawn));
                    consumer.Enqueue(new WebcamFrame(output, time, timestamp, sequence));
                }

                sequence++;
            }
        }
        finally
        {
            foreach ((OutputKey _, FrameBuffer buffer) in produced) buffer.Release();
            produced.Clear();
            frame.Release();
        }
    }

    // Puts the camera's picture with and without the overlay, as far as anybody wants them, at the start of the list of
    // outputs. Returns whether there is an overlay at all; without one everybody shares the same picture.
    private bool Prepare(FrameBuffer frame, WebcamFrameConsumer[] receivers)
    {
        OverlayPlanes planes = Volatile.Read(ref overlay);
        if (planes != null && (planes.Width != frame.Width || planes.Height != frame.Height)) planes = null;

        bool wantsOverlay = false;
        bool wantsClean = false;
        foreach (WebcamFrameConsumer consumer in receivers)
        {
            if (consumer.Options.IncludeOverlay) wantsOverlay = true;
            else wantsClean = true;
        }

        var colors = new YuvColorSpace(frame.Matrix, frame.Range);
        bool draw = planes != null && wantsOverlay;
        if (draw)
        {
            if (wantsClean)
            {
                FrameBuffer clean = pool.Rent(frame.Layout, frame.Width, frame.Height);
                PlaneConverter.Copy(frame, clean);
                produced.Add((new OutputKey(frame.Layout, false, colors), clean));
            }

            planes.BlendInto(frame);
        }

        frame.AddReference();
        produced.Add((new OutputKey(frame.Layout, draw, colors), frame));
        return draw;
    }

    private static OutputKey KeyOf(WebcamConsumerOptions options, FrameBuffer frame, bool overlayDrawn)
    {
        var source = new YuvColorSpace(frame.Matrix, frame.Range);
        return new OutputKey(options.Layout, overlayDrawn && options.IncludeOverlay, IsRgb(options.Layout) ? source : Resolve(options, source));
    }

    // Finds a version of the current picture or makes it, going through the cheaper versions it can be made from.
    private FrameBuffer Produce(OutputKey key)
    {
        foreach ((OutputKey existing, FrameBuffer buffer) in produced)
        {
            if (existing == key) return buffer;
        }

        FrameBuffer source = CameraVersion(key.WithOverlay);
        var sourceColors = new YuvColorSpace(source.Matrix, source.Range);
        FrameBuffer output;
        if (IsRgb(key.Layout))
        {
            output = pool.Rent(key.Layout, source.Width, source.Height);
            YuvToRgbConverter.Convert(source, output);
        }
        else if (key.Layout == VideoPixelLayout.Nv12)
        {
            source = Produce(key with { Layout = VideoPixelLayout.I420 });
            output = pool.Rent(key.Layout, source.Width, source.Height);
            PlaneConverter.I420ToNv12(source, output);
        }
        else if (!key.Colors.Equals(sourceColors))
        {
            source = Produce(key with { Colors = sourceColors });
            output = pool.Rent(key.Layout, source.Width, source.Height);
            YuvColorConverter.Convert(source, output, key.Colors);
        }
        else
        {
            output = pool.Rent(key.Layout, source.Width, source.Height);
            if (key.Layout == VideoPixelLayout.I420) PlaneConverter.I422ToI420(source, output);
            else PlaneConverter.I420ToI422(source, output);
        }

        produced.Add((key, output));
        return output;
    }

    private FrameBuffer CameraVersion(bool withOverlay)
    {
        foreach ((OutputKey key, FrameBuffer buffer) in produced)
        {
            if (key.WithOverlay == withOverlay) return buffer;
        }

        throw new InvalidOperationException("The camera's picture is missing.");
    }

    private static bool IsRgb(VideoPixelLayout layout) => layout is VideoPixelLayout.Rgba or VideoPixelLayout.Bgra;

    private static YuvColorSpace ColorsOf(CaptureFormat format) => new YuvColorSpace(format.Matrix, format.Range);

    private static YuvColorSpace Resolve(WebcamConsumerOptions options, YuvColorSpace source) =>
        new YuvColorSpace(
            options.ColorMatrix == VideoColorMatrix.Unspecified ? source.Matrix : options.ColorMatrix,
            options.ColorRange == VideoColorRange.Unspecified ? source.Range : options.ColorRange);

    private readonly record struct OutputKey(VideoPixelLayout Layout, bool WithOverlay, YuvColorSpace Colors);
}
