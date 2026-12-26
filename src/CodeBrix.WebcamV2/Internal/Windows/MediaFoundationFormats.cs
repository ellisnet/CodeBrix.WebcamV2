using System;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Windows.MediaFoundation;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>What a Media Foundation media type says, in this library's terms.</summary>
internal static unsafe class MediaFoundationFormats
{
    internal static readonly Guid Mjpg = FromFourCc("MJPG");
    internal static readonly Guid Nv12 = FromFourCc("NV12");
    internal static readonly Guid Yuy2 = FromFourCc("YUY2");

    private const string NotDecodedReason = "This library does not decode this format.";

    // An H.264 stream without start codes at fixed places has a subtype that is not made from a four-character code.
    private static readonly Guid H264ElementaryStream = new Guid("3f40f4f0-5622-4ff8-b6d8-a17a584bee5e");

    /// <summary>Describes one of a camera's own media types, or returns null when it is not a usable description.</summary>
    public static WebcamMode ReadMode(void* mediaType)
    {
        Guid subtype;
        ulong size;
        ulong rate = 0;
        if (GetGuid(mediaType, TypeSubtype, &subtype) < 0 || GetUInt64(mediaType, TypeFrameSize, &size) < 0) return null;
        GetUInt64(mediaType, TypeFrameRate, &rate);
        (int width, int height) = ToSize(size);
        if (width <= 0 || height <= 0) return null;

        (WebcamPixelFormat format, string fourCc) = MapSubtype(subtype);
        FrameRate frameRate = ToRate(rate);
        // Some virtual cameras state no rate; they run at whatever they run at.
        return new WebcamMode(format, fourCc, width, height, frameRate.IsSpecified ? frameRate : new FrameRate(30, 1), UnavailableReason(format));
    }

    // Width and height share one 64-bit value, width first; so do the two parts of a frame rate.
    internal static (int Width, int Height) ToSize(ulong packed) => ((int)(packed >> 32), (int)(uint)packed);

    internal static FrameRate ToRate(ulong packed)
    {
        uint numerator = (uint)(packed >> 32);
        uint denominator = (uint)packed;
        return numerator is 0 or > int.MaxValue || denominator is 0 or > int.MaxValue ? default : new FrameRate((int)numerator, (int)denominator);
    }

    internal static (WebcamPixelFormat Format, string FourCc) MapSubtype(Guid subtype)
    {
        if (subtype == H264ElementaryStream) return (WebcamPixelFormat.H264, "H264");
        Span<byte> bytes = stackalloc byte[16];
        subtype.TryWriteBytes(bytes);
        uint code = BitConverter.ToUInt32(bytes);
        if (subtype != FromCode(code)) return (WebcamPixelFormat.Unknown, subtype.ToString());

        // Below the four-character codes are the numbers of Direct3D surface formats.
        string text = code switch
        {
            20 => "RGB24",
            21 => "ARGB32",
            22 => "RGB32",
            23 => "RGB565",
            24 => "RGB555",
            50 => "L8",
            81 => "L16",
            _ => ToText(bytes[..4])
        };
        WebcamPixelFormat format = text switch
        {
            "MJPG" => WebcamPixelFormat.Mjpeg,
            "YUY2" => WebcamPixelFormat.Yuyv,
            "UYVY" => WebcamPixelFormat.Uyvy,
            "NV12" => WebcamPixelFormat.Nv12,
            "I420" or "IYUV" => WebcamPixelFormat.I420,
            "H264" => WebcamPixelFormat.H264,
            "RGB24" or "RGB32" or "ARGB32" or "RGB565" or "RGB555" => WebcamPixelFormat.Rgb,
            "L8" => WebcamPixelFormat.Gray,
            _ => WebcamPixelFormat.Unknown
        };
        return (format, text);
    }

    internal static string UnavailableReason(WebcamPixelFormat format) =>
        format is WebcamPixelFormat.H264 or WebcamPixelFormat.Unknown ? NotDecodedReason : null;

    /// <summary>
    /// Reads the two colour attributes. A JPEG picture is full-range BT.601 by definition and stays so when it is only
    /// decompressed; uncompressed video is limited-range BT.601 unless the type says otherwise.
    /// </summary>
    internal static (VideoColorRange Range, VideoColorMatrix Matrix) MapColors(uint range, uint matrix, WebcamPixelFormat cameraFormat)
    {
        bool isFull = range == RangeFull || (range != RangeLimited && cameraFormat == WebcamPixelFormat.Mjpeg);
        return (isFull ? VideoColorRange.Full : VideoColorRange.Limited, matrix == MatrixBt709 ? VideoColorMatrix.Bt709 : VideoColorMatrix.Bt601);
    }

    internal static Guid FromFourCc(string text) =>
        FromCode(text[0] | ((uint)text[1] << 8) | ((uint)text[2] << 16) | ((uint)text[3] << 24));

    private static Guid FromCode(uint code) => new Guid(code, 0x0000, 0x0010, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71);

    private static string ToText(ReadOnlySpan<byte> code)
    {
        Span<char> text = stackalloc char[4];
        for (int i = 0; i < 4; i++) text[i] = code[i] is >= 0x20 and < 0x7F ? (char)code[i] : '?';
        return new string(text).TrimEnd();
    }
}
