using System;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>
/// How to open a camera. Set <see cref="Mode"/> for one exact mode, or a size and frame rate to get the closest one.
/// With nothing set, the session aims for 1280x720 at 30 frames per second.
/// </summary>
public sealed class WebcamSessionOptions
{
    /// <summary>The exact mode, from <see cref="WebcamDevice.Modes"/>; null to choose by size and frame rate.</summary>
    public WebcamMode Mode { get; set; }

    /// <summary>The wanted width in pixels, or 0 for no preference. Not used when <see cref="Mode"/> is set.</summary>
    public int Width { get; set; }

    /// <summary>The wanted height in pixels, or 0 for no preference. Not used when <see cref="Mode"/> is set.</summary>
    public int Height { get; set; }

    /// <summary>The wanted frame rate, or unspecified for no preference. Not used when <see cref="Mode"/> is set.</summary>
    public FrameRate FrameRate { get; set; }

    /// <summary>
    /// Whether to stop the camera from lowering its frame rate in low light, where it can be told to. True by default:
    /// the picture is then darker or noisier in a dim room, but motion stays smooth.
    /// </summary>
    public bool HoldFrameRate { get; set; } = true;

    /// <summary>
    /// When specified, frames are repeated or left out so that they come at exactly this rate, with evenly spaced times.
    /// For consumers that cannot handle uneven timing; leave it unspecified (the default) for live viewing and streaming.
    /// </summary>
    public FrameRate ConstantFrameRate { get; set; }

    /// <summary>
    /// Whether to open the camera again by itself when it comes back after being unplugged or failing. True by default.
    /// Consumers stay attached meanwhile and simply receive nothing.
    /// </summary>
    public bool AutoReconnect { get; set; } = true;

    internal WebcamSessionOptions Clone() => (WebcamSessionOptions)MemberwiseClone();

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Width);
        ArgumentOutOfRangeException.ThrowIfNegative(Height);
        if (Mode != null && !Mode.IsAvailable)
            throw new WebcamException($"The mode {Mode} cannot be used on this computer: {Mode.UnavailableReason}");
    }
}
