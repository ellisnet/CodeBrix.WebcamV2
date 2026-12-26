using System;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Camera controls are whole numbers and Android's zoom is a ratio, so the control counts in percent.</summary>
internal static class Camera2Zoom
{
    /// <summary>The value for no zoom.</summary>
    public const int None = 100;

    /// <summary>The whole percentages inside a range of ratios.</summary>
    public static (int Lowest, int Highest) ToPercent(float lowest, float highest)
    {
        // A ratio such as 0.6 has no exact float and must not be rounded away from its own percentage.
        const double slack = 0.001;
        return ((int)Math.Ceiling(lowest * 100.0 - slack), (int)Math.Floor(highest * 100.0 + slack));
    }

    public static float ToRatio(int percent) => percent / 100f;
}
