using System;
using System.Diagnostics;

namespace CodeBrix.WebcamV2;

/// <summary>
/// The clock behind every <see cref="Capture.WebcamFrame.CaptureTime"/>: <see cref="Stopwatch"/> time, which never
/// goes backwards and does not follow changes to the computer's date and time. Anything else stamped with
/// <see cref="Stopwatch.GetTimestamp"/> in the same process, such as sound, can be compared with it directly.
/// </summary>
public static class WebcamClock
{
    /// <summary>The current time on this clock.</summary>
    public static TimeSpan Now => FromStopwatchTicks(Stopwatch.GetTimestamp());

    /// <summary>Converts a <see cref="Stopwatch.GetTimestamp"/> value to a time on this clock.</summary>
    /// <param name="stopwatchTicks">The value to convert, in <see cref="Stopwatch"/> ticks.</param>
    /// <returns>The same moment as a <see cref="TimeSpan"/> since the clock's own zero.</returns>
    public static TimeSpan FromStopwatchTicks(long stopwatchTicks) =>
        TimeSpan.FromTicks((long)((Int128)stopwatchTicks * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
}
