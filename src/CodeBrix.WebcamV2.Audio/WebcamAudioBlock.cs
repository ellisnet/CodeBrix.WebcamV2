using System;
using System.Buffers;
using System.Threading;

namespace CodeBrix.WebcamV2.Audio;

/// <summary>
/// A short piece of sound from a microphone, on loan. Its memory is used again, so dispose the block as soon as it has
/// been used, and copy samples that are needed for longer.
/// </summary>
public sealed class WebcamAudioBlock : IDisposable
{
    private readonly int length;
    private float[] samples;

    internal WebcamAudioBlock(ReadOnlySpan<float> source, int channels, TimeSpan captureTime, TimeSpan duration, bool isDiscontinuity, double? driftPpm)
    {
        length = source.Length;
        samples = ArrayPool<float>.Shared.Rent(length);
        source.CopyTo(samples);
        Channels = channels;
        CaptureTime = captureTime;
        Duration = duration;
        IsDiscontinuity = isDiscontinuity;
        DriftPpm = driftPpm;
    }

    /// <summary>
    /// The samples from -1 to 1. With several channels they take turns: left, right, left, right.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The block has been disposed.</exception>
    public ReadOnlyMemory<float> Samples
    {
        get
        {
            float[] current = Volatile.Read(ref samples);
            ObjectDisposedException.ThrowIf(current == null, this);
            return current.AsMemory(0, length);
        }
    }

    /// <summary>The number of channels.</summary>
    public int Channels { get; }

    /// <summary>
    /// When the first sample was recorded, on <see cref="WebcamClock"/>, the clock that also stamps
    /// <see cref="Capture.WebcamFrame.CaptureTime"/>. It is counted in samples from the start of the recording, so it is
    /// free of jitter, and blocks follow each other without gaps unless sound was lost.
    /// </summary>
    public TimeSpan CaptureTime { get; }

    /// <summary>How long the block lasts.</summary>
    public TimeSpan Duration { get; }

    /// <summary>
    /// True when this block does not continue the one before: it is the first one, or sound was lost in between, by the
    /// device or because this program was too slow.
    /// </summary>
    public bool IsDiscontinuity { get; internal set; }

    /// <summary>
    /// How many millionths the microphone's own clock runs fast (positive) or slow (negative) compared with
    /// <see cref="WebcamClock"/>. Null until about a minute of sound has been measured. <see cref="CaptureTime"/> is not
    /// corrected for it: whoever combines sound and picture for hours has to allow for it.
    /// </summary>
    public double? DriftPpm { get; }

    /// <summary>Gives the memory back. Calling it again does nothing.</summary>
    public void Dispose()
    {
        float[] returned = Interlocked.Exchange(ref samples, null);
        if (returned != null) ArrayPool<float>.Shared.Return(returned);
    }
}
