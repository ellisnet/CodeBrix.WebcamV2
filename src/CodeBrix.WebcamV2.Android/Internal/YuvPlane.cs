namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// Where one plane of a camera picture lies in memory. The distance between neighbouring samples can be more than one
/// byte, which is how Android describes interleaved chroma.
/// </summary>
internal readonly record struct YuvPlane(nint Address, long Length, int RowStride, int PixelStride)
{
    /// <summary>Whether the plane has all its samples; its last row may end right after the last one.</summary>
    public bool Holds(int samplesPerRow, int rows) =>
        Address != 0 && PixelStride > 0 && (long)RowStride * (rows - 1) + (long)PixelStride * (samplesPerRow - 1) + 1 <= Length;
}
