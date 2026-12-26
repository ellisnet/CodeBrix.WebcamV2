namespace CodeBrix.WebcamV2.Devices;

/// <summary>
/// The microphone built into a camera, described well enough to find it in an audio library's device list. This
/// package does not record sound; the companion package CodeBrix.WebcamV2.Audio does, starting from this description.
/// </summary>
public sealed class WebcamMicrophone
{
    internal WebcamMicrophone(string name, string deviceId, string hardwarePath)
    {
        Name = name ?? string.Empty;
        DeviceId = deviceId ?? string.Empty;
        HardwarePath = hardwarePath ?? string.Empty;
    }

    /// <summary>The microphone's name for display. Never null.</summary>
    public string Name { get; }

    /// <summary>
    /// The operating system's id for the microphone: an ALSA device such as <c>hw:2,0</c> on Linux, a WASAPI endpoint id
    /// on Windows, a Core Audio device UID on macOS. An empty string when it is not known.
    /// </summary>
    public string DeviceId { get; }

    /// <summary>
    /// On Linux, the sysfs folder of the USB device that holds both the camera and the microphone; it stays the same when
    /// card numbers change. An empty string elsewhere.
    /// </summary>
    public string HardwarePath { get; }

    /// <summary>The microphone's name and id.</summary>
    /// <returns>The description.</returns>
    public override string ToString() => DeviceId.Length == 0 ? Name : $"{Name} ({DeviceId})";
}
