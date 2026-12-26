namespace CodeBrix.WebcamV2.Devices;

/// <summary>
/// How a camera sends its pictures in one of its modes. The library converts all the available ones to the layout
/// a consumer asks for, so this matters only for choosing a mode.
/// </summary>
public enum WebcamPixelFormat
{
    /// <summary>A format this library has no name for; <see cref="WebcamMode.FourCc"/> still identifies it.</summary>
    Unknown = 0,

    /// <summary>Motion JPEG: each picture compressed on its own. Usually the only way to high resolutions at full speed over USB 2.</summary>
    Mjpeg = 1,

    /// <summary>Uncompressed packed 4:2:2 (YUYV, also called YUY2).</summary>
    Yuyv = 2,

    /// <summary>Uncompressed 4:2:0 with interleaved chroma.</summary>
    Nv12 = 3,

    /// <summary>H.264 video encoded by the camera. This library does not decode it.</summary>
    H264 = 4,

    /// <summary>Uncompressed packed 4:2:2 with the chroma byte first (UYVY).</summary>
    Uyvy = 5,

    /// <summary>Uncompressed 4:2:0 in three separate planes.</summary>
    I420 = 6,

    /// <summary>Uncompressed red, green and blue, in whatever order <see cref="WebcamMode.FourCc"/> names.</summary>
    Rgb = 7,

    /// <summary>Brightness only, 8 bits per pixel.</summary>
    Gray = 8
}
