using System;
using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Internal.Pipeline;

/// <summary>
/// Turns unevenly spaced frames into an exact rate. Time is divided into equal slots from the first frame on; each
/// frame goes to the nearest slot, also fills the empty slots before it, and is left out when its slot is taken.
/// </summary>
internal sealed class FrameRateNormalizer
{
    private readonly FrameRate rate;
    private readonly int maxRepeats;
    private TimeSpan origin;
    private long nextSlot;
    private bool started;

    public FrameRateNormalizer(FrameRate rate)
    {
        this.rate = rate;
        // A gap of more than a second is a break (an unplugged camera), not something to fill with a still picture.
        maxRepeats = Math.Max(1, (int)Math.Ceiling(rate.FramesPerSecond));
    }

    /// <summary>Decides how often a frame is delivered: 0 to leave it out, 1, or more to fill empty slots.</summary>
    public int Next(TimeSpan captureTime)
    {
        if (!started)
        {
            started = true;
            origin = captureTime;
        }

        TimeSpan sinceOrigin = captureTime - origin + rate.FrameDuration / 2;
        long slot = sinceOrigin <= TimeSpan.Zero ? 0 : rate.FrameIndexAt(sinceOrigin);
        if (slot < nextSlot) return 0;

        long count = slot - nextSlot + 1;
        if (count > maxRepeats)
        {
            nextSlot = slot;
            count = 1;
        }

        return (int)count;
    }

    /// <summary>The time of the next slot; call it once for every delivery <see cref="Next"/> asked for.</summary>
    public TimeSpan TakeSlotTime() => origin + rate.TimestampOf(nextSlot++);
}
