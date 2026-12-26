using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Capture;

namespace CodeBrix.WebcamV2.Internal.Pipeline;

/// <summary>
/// A consumer seen as the pull-style frame source of CodeBrix.VideoProcessing.Core. Each frame stays valid until the
/// next one is read.
/// </summary>
internal sealed class ConsumerFrameSource : IVideoFrameSource
{
    private readonly WebcamFrameConsumer consumer;
    private WebcamFrame current;

    public ConsumerFrameSource(WebcamFrameConsumer consumer)
    {
        this.consumer = consumer;
        Info = consumer.Info;
    }

    public VideoSourceInfo Info { get; }

    public bool CanSeek => false;

    public bool TryReadFrame(out VideoFrameData frame)
    {
        current?.Dispose();
        current = consumer.Read();
        frame = current?.Frame ?? default;
        return current != null;
    }

    public void Seek(TimeSpan position) => throw new NotSupportedException("A live camera cannot seek.");

    public void Dispose()
    {
        consumer.Dispose();
        current?.Dispose();
        current = null;
    }
}
