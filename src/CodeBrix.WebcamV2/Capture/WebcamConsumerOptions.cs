using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>What one consumer of a session's frames wants to receive.</summary>
public sealed class WebcamConsumerOptions
{
    /// <summary>The largest accepted <see cref="QueueDepth"/>.</summary>
    public const int MaxQueueDepth = 64;

    /// <summary>
    /// The pixel layout: <see cref="VideoPixelLayout.I420"/> (the default, and what most encoders take),
    /// <see cref="VideoPixelLayout.Nv12"/>, <see cref="VideoPixelLayout.I422"/>, <see cref="VideoPixelLayout.Rgba"/> or
    /// <see cref="VideoPixelLayout.Bgra"/>. Consumers that ask for the same thing share one conversion.
    /// </summary>
    public VideoPixelLayout Layout { get; set; } = VideoPixelLayout.I420;

    /// <summary>
    /// The range of YUV samples, or <see cref="VideoColorRange.Unspecified"/> (the default) for whatever the camera sends.
    /// Players assume <see cref="VideoColorRange.Limited"/> when a stream does not say, so ask for that when encoding.
    /// Not used for RGB layouts.
    /// </summary>
    public VideoColorRange ColorRange { get; set; }

    /// <summary>
    /// The YUV matrix, <see cref="VideoColorMatrix.Bt601"/> or <see cref="VideoColorMatrix.Bt709"/>, or
    /// <see cref="VideoColorMatrix.Unspecified"/> (the default) for whatever the camera sends. Players assume BT.709 for HD
    /// sizes and BT.601 for small ones when a stream does not say. Not used for RGB layouts.
    /// </summary>
    public VideoColorMatrix ColorMatrix { get; set; }

    /// <summary>Whether the session's overlay is drawn into this consumer's frames. True by default.</summary>
    public bool IncludeOverlay { get; set; } = true;

    /// <summary>
    /// How many frames may wait for this consumer, from 1 (the default) to <see cref="MaxQueueDepth"/>. When the queue is
    /// full the oldest frame is dropped, so a slow consumer sees fewer frames but never old ones, and never holds up the
    /// camera or other consumers.
    /// </summary>
    public int QueueDepth { get; set; } = 1;

    /// <summary>
    /// Called with every frame, one at a time, on a thread that belongs to this consumer. The frame is disposed when the
    /// call returns. Leave it null to read frames from the <see cref="WebcamFrameConsumer"/> instead.
    /// </summary>
    public Action<WebcamFrame> OnFrame { get; set; }

    internal WebcamConsumerOptions Clone() => (WebcamConsumerOptions)MemberwiseClone();

    internal void Validate()
    {
        if (Layout is not (VideoPixelLayout.I420 or VideoPixelLayout.Nv12 or VideoPixelLayout.I422 or VideoPixelLayout.Rgba or VideoPixelLayout.Bgra))
            throw new ArgumentOutOfRangeException(nameof(Layout), Layout, "Webcam frames come as I420, Nv12, I422, Rgba or Bgra.");
        if (!Enum.IsDefined(ColorRange))
            throw new ArgumentOutOfRangeException(nameof(ColorRange), ColorRange, "Unknown colour range.");
        if (ColorMatrix is not (VideoColorMatrix.Unspecified or VideoColorMatrix.Bt601 or VideoColorMatrix.Bt709))
            throw new ArgumentOutOfRangeException(nameof(ColorMatrix), ColorMatrix, "The matrix is Bt601, Bt709, or Unspecified for the camera's own.");
        if (QueueDepth < 1 || QueueDepth > MaxQueueDepth)
            throw new ArgumentOutOfRangeException(nameof(QueueDepth), QueueDepth, $"The queue depth is 1 to {MaxQueueDepth}.");
    }
}
