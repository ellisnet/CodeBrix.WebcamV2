using System;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>
/// One picture from the camera, on loan. Its memory is shared and used again for later frames, so dispose the frame as
/// soon as it has been used, and keep nothing that points into it. To keep the picture itself, use
/// <see cref="VideoFrameData.Copy"/>.
/// </summary>
public sealed class WebcamFrame : IDisposable
{
    private readonly VideoFrameData frame;
    private FrameBuffer buffer;

    internal WebcamFrame(FrameBuffer buffer, TimeSpan captureTime, TimeSpan timestamp, long sequence)
    {
        buffer.AddReference();
        this.buffer = buffer;
        frame = buffer.ToFrameData(timestamp, sequence);
        CaptureTime = captureTime;
        Sequence = sequence;
    }

    /// <summary>
    /// The picture. Its timestamp counts from the session's first frame, and its frame index equals
    /// <see cref="Sequence"/>.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The frame has been disposed.</exception>
    public VideoFrameData Frame
    {
        get
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref buffer) == null, this);
            return frame;
        }
    }

    /// <summary>When the picture was taken, on <see cref="WebcamClock"/>. It increases with every frame of a session.</summary>
    public TimeSpan CaptureTime { get; }

    /// <summary>
    /// The number of this frame in the session, starting at 0. Numbers that are missing are frames this consumer was too
    /// slow for.
    /// </summary>
    public long Sequence { get; }

    /// <summary>Gives the memory back. Calling it again does nothing.</summary>
    public void Dispose() => Interlocked.Exchange(ref buffer, null)?.Release();
}
