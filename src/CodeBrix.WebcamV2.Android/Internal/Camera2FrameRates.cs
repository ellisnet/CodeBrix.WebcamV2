using System;
using System.Collections.Generic;
using System.Linq;
using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// Turns what Camera2 says about speed into frame rates and back. A camera has a list of frame rate ranges within which
/// its automatic exposure can work, and for each picture size a shortest time per frame.
/// </summary>
internal static class Camera2FrameRates
{
    private const double NanosecondsPerSecond = 1e9;
    private const double Tolerance = 0.01;

    /// <summary>The rates to offer for one size, fastest first.</summary>
    /// <param name="ranges">The frame rate ranges of the camera.</param>
    /// <param name="shortestFrame">The shortest time per frame at this size in nanoseconds, or 0 when unknown.</param>
    public static IReadOnlyList<FrameRate> RatesFor(IReadOnlyList<(int Lowest, int Highest)> ranges, long shortestFrame)
    {
        double limit = shortestFrame > 0 ? NanosecondsPerSecond / shortestFrame : double.PositiveInfinity;
        List<FrameRate> rates = ranges
            .Select(range => range.Highest)
            .Where(highest => highest > 0 && highest <= limit * (1 + Tolerance))
            .Distinct()
            .Select(highest => new FrameRate(highest, 1))
            .ToList();

        // A large size can be too slow for the upper end of a range that it still fits into; it then runs at its own speed.
        bool isLimiting = ranges.Any(range => range.Highest > limit * (1 + Tolerance) && range.Lowest <= limit);
        if (double.IsFinite(limit) && (isLimiting || rates.Count == 0))
        {
            FrameRate own = ToRate(limit);
            if (!rates.Contains(own)) rates.Add(own);
        }

        if (rates.Count == 0) rates.Add(new FrameRate(30, 1));
        rates.Sort((first, second) => second.FramesPerSecond.CompareTo(first.FramesPerSecond));
        return rates;
    }

    /// <summary>
    /// The range to ask the automatic exposure to stay in, as an index into the list, or -1 when the list is empty. To hold
    /// the rate, it is the narrowest range that ends there; otherwise the widest, which lets the camera slow down in the dark.
    /// </summary>
    public static int ChooseRange(IReadOnlyList<(int Lowest, int Highest)> ranges, FrameRate rate, bool hold)
    {
        double wanted = rate.FramesPerSecond;
        int best = -1;
        (double Distance, int Highest, int Lowest) bestScore = default;
        for (int i = 0; i < ranges.Count; i++)
        {
            (int lowest, int highest) = ranges[i];
            double distance = Math.Max(0, Math.Max(lowest - wanted * (1 + Tolerance), wanted * (1 - Tolerance) - highest));
            (double Distance, int Highest, int Lowest) score = (distance, highest, hold ? -lowest : lowest);
            if (best >= 0 && score.CompareTo(bestScore) >= 0) continue;
            best = i;
            bestScore = score;
        }

        return best;
    }

    // Times per frame are rounded to nanoseconds or worse, so a rate next to a whole number is meant to be that number.
    private static FrameRate ToRate(double framesPerSecond)
    {
        double whole = Math.Round(framesPerSecond);
        return whole >= 1 && Math.Abs(whole - framesPerSecond) <= Tolerance * whole
            ? new FrameRate((int)whole, 1)
            : new FrameRate(Math.Max(1, (int)Math.Round(framesPerSecond * 1000)), 1000);
    }
}
