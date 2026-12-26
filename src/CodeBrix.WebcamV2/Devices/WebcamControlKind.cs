namespace CodeBrix.WebcamV2.Devices;

/// <summary>What a camera control adjusts.</summary>
public enum WebcamControlKind
{
    /// <summary>A control this library has no name for; its <see cref="WebcamControl.Name"/> comes from the driver.</summary>
    Unknown = 0,

    /// <summary>Picture brightness.</summary>
    Brightness = 1,

    /// <summary>Picture contrast.</summary>
    Contrast = 2,

    /// <summary>Colour strength.</summary>
    Saturation = 3,

    /// <summary>Colour shift.</summary>
    Hue = 4,

    /// <summary>Gamma curve.</summary>
    Gamma = 5,

    /// <summary>Edge sharpness.</summary>
    Sharpness = 6,

    /// <summary>Sensor gain: a brighter picture with more noise.</summary>
    Gain = 7,

    /// <summary>White balance as a colour temperature, in kelvin on most cameras.</summary>
    WhiteBalanceTemperature = 8,

    /// <summary>Whether the camera sets the white balance itself.</summary>
    AutoWhiteBalance = 9,

    /// <summary>How long each frame is exposed, in the platform's own unit.</summary>
    ExposureTime = 10,

    /// <summary>How the camera sets the exposure itself.</summary>
    AutoExposure = 11,

    /// <summary>Focus distance.</summary>
    Focus = 12,

    /// <summary>Whether the camera focuses by itself.</summary>
    AutoFocus = 13,

    /// <summary>Optical or digital zoom.</summary>
    Zoom = 14,

    /// <summary>Horizontal aim.</summary>
    Pan = 15,

    /// <summary>Vertical aim.</summary>
    Tilt = 16,

    /// <summary>Correction for a bright background.</summary>
    BacklightCompensation = 17,

    /// <summary>The mains frequency whose flicker the camera avoids: 0 = off, 1 = 50 Hz, 2 = 60 Hz on most cameras.</summary>
    PowerLineFrequency = 18,

    /// <summary>Brightness target of the automatic exposure.</summary>
    ExposureCompensation = 19,

    /// <summary>Whether automatic exposure may lower the frame rate in low light.</summary>
    ExposureMayLowerFrameRate = 20
}
