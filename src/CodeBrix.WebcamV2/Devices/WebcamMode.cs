using System;
using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Devices;

/// <summary>
/// One way a camera can run: a picture size, a frame rate and the format it sends. Take one from
/// <see cref="WebcamDevice.Modes"/> and give it to <see cref="Capture.WebcamSessionOptions.Mode"/> to open the camera in
/// exactly that mode.
/// </summary>
public sealed class WebcamMode : IEquatable<WebcamMode>
{
    /// <summary>Creates a mode description.</summary>
    /// <param name="format">The format the camera sends.</param>
    /// <param name="fourCc">The format's four-character code.</param>
    /// <param name="width">The picture width in pixels.</param>
    /// <param name="height">The picture height in pixels.</param>
    /// <param name="frameRate">The nominal frame rate.</param>
    /// <param name="unavailableReason">Why this computer cannot use the mode, or null when it can.</param>
    internal WebcamMode(WebcamPixelFormat format, string fourCc, int width, int height, FrameRate frameRate, string unavailableReason = null)
    {
        Format = format;
        FourCc = fourCc ?? string.Empty;
        Width = width;
        Height = height;
        FrameRate = frameRate;
        UnavailableReason = unavailableReason;
    }

    /// <summary>The format the camera sends in this mode.</summary>
    public WebcamPixelFormat Format { get; }

    /// <summary>The four-character code of the format, for example <c>MJPG</c> or <c>YUYV</c>. Never null.</summary>
    public string FourCc { get; }

    /// <summary>The picture width in pixels.</summary>
    public int Width { get; }

    /// <summary>The picture height in pixels.</summary>
    public int Height { get; }

    /// <summary>
    /// The nominal frame rate. In low light many cameras deliver fewer frames than this, unless
    /// <see cref="Capture.WebcamSessionOptions.HoldFrameRate"/> prevents it.
    /// </summary>
    public FrameRate FrameRate { get; }

    /// <summary>True when a session can use this mode on this computer.</summary>
    public bool IsAvailable => UnavailableReason == null;

    /// <summary>
    /// Why the mode cannot be used here and what would change that, for example a system library to install; null when
    /// <see cref="IsAvailable"/> is true.
    /// </summary>
    public string UnavailableReason { get; }

    /// <summary>Whether another mode has the same format, size and frame rate.</summary>
    /// <param name="other">The mode to compare with.</param>
    /// <returns>True when they describe the same mode.</returns>
    public bool Equals(WebcamMode other) =>
        other != null && Format == other.Format && Width == other.Width && Height == other.Height &&
        FrameRate == other.FrameRate && string.Equals(FourCc, other.FourCc, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object obj) => Equals(obj as WebcamMode);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Format, FourCc, Width, Height, FrameRate);

    /// <summary>The mode as text, for example <c>MJPG 1280x720 @ 30 fps</c>.</summary>
    /// <returns>The description.</returns>
    public override string ToString() =>
        FormattableString.Invariant($"{FourCc} {Width}x{Height} @ {FrameRate.FramesPerSecond:0.###} fps{(IsAvailable ? string.Empty : " (unavailable)")}");
}
