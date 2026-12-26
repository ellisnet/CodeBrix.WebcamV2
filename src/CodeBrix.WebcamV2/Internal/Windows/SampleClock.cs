using System;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Finds out when a picture was taken. The best source is the driver's own time stamp, which counts like
/// <see cref="WebcamClock"/>. Without it there is the time since the stream began, which gives the exact distance between
/// pictures but not their place on the clock; that place is taken from the picture that arrived with the least delay.
/// </summary>
internal sealed class SampleClock
{
    private static readonly TimeSpan OldestPlausible = TimeSpan.FromSeconds(1);

    // The two clocks may run at slightly different speeds, so the smallest delay seen counts for less as time passes.
    private const double DriftAllowance = 0.0005;

    private bool hasOffset;
    private TimeSpan offset;
    private TimeSpan offsetTime;

    /// <summary>Places a picture on the clock.</summary>
    /// <param name="deviceTime">The driver's time stamp in units of 100 ns, or 0 when there is none.</param>
    /// <param name="streamTime">The sample's time in units of 100 ns.</param>
    /// <param name="now">The time now, never exceeded by the result.</param>
    public TimeSpan Place(ulong deviceTime, long streamTime, TimeSpan now)
    {
        if (deviceTime is > 0 and <= long.MaxValue && IsPlausible(TimeSpan.FromTicks((long)deviceTime), now)) return TimeSpan.FromTicks((long)deviceTime);
        if (IsPlausible(TimeSpan.FromTicks(streamTime), now)) return TimeSpan.FromTicks(streamTime);

        TimeSpan current = now - TimeSpan.FromTicks(streamTime);
        TimeSpan aged = offset + (now - offsetTime) * DriftAllowance;
        // A jump of more than a second is not a delay: the stream has started to count anew.
        if (!hasOffset || current < aged || current - aged > OldestPlausible) aged = current;
        hasOffset = true;
        offset = aged;
        offsetTime = now;
        return TimeSpan.FromTicks(streamTime) + offset;
    }

    private static bool IsPlausible(TimeSpan time, TimeSpan now) => time <= now && now - time <= OldestPlausible;
}
