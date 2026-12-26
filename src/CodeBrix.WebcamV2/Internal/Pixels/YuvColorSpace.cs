using System;
using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Internal.Pixels;

/// <summary>
/// The numbers that relate YUV samples to colours for one matrix and range. Cameras use BT.601 or BT.709; anything
/// else counts as BT.601, the camera default, and an unspecified range counts as limited.
/// </summary>
internal readonly struct YuvColorSpace : IEquatable<YuvColorSpace>
{
    public YuvColorSpace(VideoColorMatrix matrix, VideoColorRange range)
    {
        IsBt709 = matrix == VideoColorMatrix.Bt709;
        IsFullRange = range == VideoColorRange.Full;
    }

    public bool IsBt709 { get; }

    public bool IsFullRange { get; }

    public VideoColorMatrix Matrix => IsBt709 ? VideoColorMatrix.Bt709 : VideoColorMatrix.Bt601;

    public VideoColorRange Range => IsFullRange ? VideoColorRange.Full : VideoColorRange.Limited;

    /// <summary>The weight of red in brightness.</summary>
    public double RedWeight => IsBt709 ? 0.2126 : 0.299;

    /// <summary>The weight of blue in brightness.</summary>
    public double BlueWeight => IsBt709 ? 0.0722 : 0.114;

    public double GreenWeight => 1 - RedWeight - BlueWeight;

    /// <summary>The sample value of black.</summary>
    public int LumaOffset => IsFullRange ? 0 : 16;

    /// <summary>The distance in sample values from black to white.</summary>
    public double LumaScale => IsFullRange ? 255 : 219;

    /// <summary>The distance in sample values between the two ends of a chroma channel.</summary>
    public double ChromaScale => IsFullRange ? 255 : 224;

    /// <summary>Converts a colour with channels from 0 to 1 to unrounded YUV sample values.</summary>
    public (double Y, double U, double V) FromRgb(double red, double green, double blue)
    {
        double luma = RedWeight * red + GreenWeight * green + BlueWeight * blue;
        double u = (blue - luma) / (2 * (1 - BlueWeight));
        double v = (red - luma) / (2 * (1 - RedWeight));
        return (LumaOffset + luma * LumaScale, 128 + u * ChromaScale, 128 + v * ChromaScale);
    }

    /// <summary>Converts YUV sample values to a colour with channels from 0 to 1, not clamped.</summary>
    public (double Red, double Green, double Blue) ToRgb(double y, double u, double v)
    {
        double luma = (y - LumaOffset) / LumaScale;
        double cb = (u - 128) / ChromaScale;
        double cr = (v - 128) / ChromaScale;
        double red = luma + 2 * (1 - RedWeight) * cr;
        double blue = luma + 2 * (1 - BlueWeight) * cb;
        double green = (luma - RedWeight * red - BlueWeight * blue) / GreenWeight;
        return (red, green, blue);
    }

    public bool Equals(YuvColorSpace other) => IsBt709 == other.IsBt709 && IsFullRange == other.IsFullRange;

    public override bool Equals(object obj) => obj is YuvColorSpace other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(IsBt709, IsFullRange);
}
