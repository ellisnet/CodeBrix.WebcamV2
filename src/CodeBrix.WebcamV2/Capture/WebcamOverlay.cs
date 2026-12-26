using System;
using CodeBrix.VideoProcessing.Core.Frames;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>
/// A picture with transparency that is drawn over every frame of a session, for example a logo, a caption or a clock.
/// It must be exactly as large as the session's frames. Give it to <see cref="WebcamSession.SetOverlay"/>; to change what
/// it shows, make a new one.
/// </summary>
/// <remarks>
/// The colours must be STRAIGHT: not already multiplied by alpha. Many drawing libraries produce multiplied
/// (premultiplied) pixels by default, and those give dark edges here. The pixels are copied, so the caller's memory
/// can be reused at once, and an instance never changes afterwards.
/// </remarks>
public sealed class WebcamOverlay
{
    private readonly byte[] pixels;

    /// <summary>Creates an overlay by copying pixels.</summary>
    /// <param name="pixels">The pixels: four bytes each, 8 bits per channel, straight alpha, top row first.</param>
    /// <param name="width">The width in pixels; must equal the width of the session's frames.</param>
    /// <param name="height">The height in pixels; must equal the height of the session's frames.</param>
    /// <param name="layout">The channel order: <see cref="VideoPixelLayout.Bgra"/> or <see cref="VideoPixelLayout.Rgba"/>.</param>
    /// <param name="stride">The distance in bytes from one row to the next; 0 when the rows follow each other without padding.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size or the stride is out of range, or the layout is not one of the two.</exception>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> is too short for the size and stride.</exception>
    public WebcamOverlay(ReadOnlySpan<byte> pixels, int width, int height, VideoPixelLayout layout = VideoPixelLayout.Bgra, int stride = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (layout != VideoPixelLayout.Bgra && layout != VideoPixelLayout.Rgba)
            throw new ArgumentOutOfRangeException(nameof(layout), layout, "An overlay is either Bgra or Rgba.");

        int rowLength = checked(4 * width);
        if (stride == 0) stride = rowLength;
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, rowLength);
        if (pixels.Length < (long)stride * (height - 1) + rowLength)
            throw new ArgumentException("There are fewer pixels than the size and stride need.", nameof(pixels));

        Width = width;
        Height = height;
        Layout = layout;
        this.pixels = new byte[checked(rowLength * height)];
        for (int row = 0; row < height; row++)
        {
            pixels.Slice(row * stride, rowLength).CopyTo(this.pixels.AsSpan(row * rowLength));
        }
    }

    /// <summary>The width in pixels.</summary>
    public int Width { get; }

    /// <summary>The height in pixels.</summary>
    public int Height { get; }

    /// <summary>The channel order of the pixels it was made from.</summary>
    public VideoPixelLayout Layout { get; }

    internal ReadOnlySpan<byte> Pixels => pixels;
}
