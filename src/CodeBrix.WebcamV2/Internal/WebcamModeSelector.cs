using System;
using System.Collections.Generic;
using CodeBrix.WebcamV2.Capture;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>Picks the mode that fits a wish for a size and a frame rate best.</summary>
internal static class WebcamModeSelector
{
    private const int DefaultWidth = 1280;
    private const int DefaultHeight = 720;
    private const double DefaultRate = 30;

    /// <summary>
    /// The nearest size wins; then a frame rate that reaches the wish, as little above it as possible; then
    /// uncompressed over JPEG. Returns null when no mode is available.
    /// </summary>
    public static WebcamMode Choose(IReadOnlyList<WebcamMode> modes, WebcamSessionOptions options)
    {
        double rate = options.FrameRate.IsSpecified ? options.FrameRate.FramesPerSecond : DefaultRate;
        int width = options.Width;
        int height = options.Height;
        if (width == 0 && height == 0)
        {
            width = DefaultWidth;
            height = DefaultHeight;
        }

        WebcamMode best = null;
        (double Size, double Rate, int Format) bestScore = default;
        foreach (WebcamMode mode in modes)
        {
            if (!mode.IsAvailable) continue;
            (double Size, double Rate, int Format) score = (SizeDistance(mode, width, height), RateDistance(mode, rate), mode.Format == WebcamPixelFormat.Mjpeg ? 1 : 0);
            if (best != null && score.CompareTo(bestScore) >= 0) continue;
            best = mode;
            bestScore = score;
        }

        return best;
    }

    private static double SizeDistance(WebcamMode mode, int width, int height)
    {
        double distance = 0;
        if (width > 0) distance += Math.Abs(Math.Log((double)mode.Width / width));
        if (height > 0) distance += Math.Abs(Math.Log((double)mode.Height / height));
        return Math.Round(distance, 6);
    }

    // Too slow is much worse than too fast, and 29.97 counts as 30.
    private static double RateDistance(WebcamMode mode, double rate)
    {
        double actual = mode.FrameRate.FramesPerSecond;
        if (actual >= rate * 0.99) return Math.Max(0, Math.Round(actual / rate - 1, 2));
        return 1000 * (1 - actual / rate);
    }
}
