using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// Makes sense of what AVFoundation says about cameras: codes, ids, frame durations and times. Nothing here calls the
/// system.
/// </summary>
internal static partial class DarwinDeviceInfo
{
    /// <summary>The Core Video code of NV12 in limited range.</summary>
    public const uint Nv12Limited = 0x34323076; // 420v

    /// <summary>The Core Video code of NV12 in full range.</summary>
    public const uint Nv12Full = 0x34323066; // 420f

    // Cameras count time in units of 100 ns, so they say 30.00003 for 30. The difference between 29.97 and 30 is five
    // times as large as this.
    private const double RateTolerance = 0.0002;

    private static readonly TimeSpan OldestPlausibleFrame = TimeSpan.FromSeconds(1);

    private static readonly FrameRate[] UsualRates =
    [
        new FrameRate(5, 1), new FrameRate(10, 1), new FrameRate(15, 1), new FrameRate(20, 1), new FrameRate(24000, 1001),
        new FrameRate(24, 1), new FrameRate(25, 1), new FrameRate(30000, 1001), new FrameRate(30, 1), new FrameRate(50, 1),
        new FrameRate(60000, 1001), new FrameRate(60, 1), new FrameRate(90, 1), new FrameRate(100, 1), new FrameRate(120, 1),
        new FrameRate(240, 1)
    ];

    // What to offer from a camera that accepts any rate within limits.
    private static readonly int[] OfferedRates = [60, 30, 25, 15, 10, 5];

    /// <summary>A four-character code as text, or as a hexadecimal number when it is not printable.</summary>
    public static string ToFourCc(uint code)
    {
        Span<char> text = [(char)(code >> 24), (char)((code >> 16) & 0xFF), (char)((code >> 8) & 0xFF), (char)(code & 0xFF)];
        foreach (char character in text)
        {
            if (character is < ' ' or > '~') return "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
        }

        return new string(text);
    }

    public static WebcamPixelFormat MapFormat(uint code) => ToFourCc(code) switch
    {
        "dmb1" or "jpeg" or "mjpg" or "MJPG" => WebcamPixelFormat.Mjpeg,
        "yuvs" or "yuv2" or "YUY2" => WebcamPixelFormat.Yuyv,
        "2vuy" => WebcamPixelFormat.Uyvy,
        "420v" or "420f" => WebcamPixelFormat.Nv12,
        "y420" or "f420" => WebcamPixelFormat.I420,
        "avc1" or "h264" or "H264" => WebcamPixelFormat.H264,
        // The oldest codes of Core Video are plain numbers: 24 is RGB, 32 is ARGB.
        "BGRA" or "RGBA" or "ABGR" or "24BG" or "0x00000018" or "0x00000020" => WebcamPixelFormat.Rgb,
        "L008" => WebcamPixelFormat.Gray,
        _ => WebcamPixelFormat.Unknown
    };

    /// <summary>
    /// Takes the USB location, vendor id and product id out of a camera's unique id, where macOS puts them for USB
    /// cameras: <c>0x</c>, the location, four digits each for the ids, all hexadecimal. All 0 for any other camera.
    /// </summary>
    public static (uint Location, ushort VendorId, ushort ProductId) ParseUniqueId(string uniqueId)
    {
        Match match = UsbUniqueId().Match(uniqueId ?? string.Empty);
        return match.Success
            ? (ParseHex(match.Groups[1].Value), (ushort)ParseHex(match.Groups[2].Value), (ushort)ParseHex(match.Groups[3].Value))
            : default;
    }

    /// <summary>Takes the USB ids out of a camera's model id, where they are decimal; 0 when they are not there.</summary>
    public static (ushort VendorId, ushort ProductId) ParseModelId(string modelId)
    {
        Match match = CameraModelId().Match(modelId ?? string.Empty);
        return match.Success &&
               ushort.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort vendorId) &&
               ushort.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort productId)
            ? (vendorId, productId)
            : default;
    }

    /// <summary>
    /// Finds the microphone in the same USB device as a camera, or null. Core Audio puts the USB location into a
    /// microphone's id when it has no serial number, and the USB ids at the end of its model id. The ids and the name
    /// count only if they fit a single microphone and no second camera of the same kind is connected.
    /// </summary>
    public static AudioInput FindMicrophone(string cameraId, (ushort VendorId, ushort ProductId) usbIds, string cameraName, bool isOnlyOneOfItsKind, IReadOnlyList<AudioInput> inputs)
    {
        uint location = ParseUniqueId(cameraId).Location;
        if (location != 0)
        {
            AudioInput atLocation = inputs.FirstOrDefault(input => input.Id.Split(':').Any(part => IsHex(part, location)));
            if (atLocation != null) return atLocation;
        }

        if (!isOnlyOneOfItsKind) return null;
        if (usbIds.VendorId != 0)
        {
            string ending = string.Create(CultureInfo.InvariantCulture, $":{usbIds.VendorId:X4}:{usbIds.ProductId:X4}");
            List<AudioInput> ofModel = inputs.Where(input => input.ModelId.EndsWith(ending, StringComparison.OrdinalIgnoreCase)).ToList();
            if (ofModel.Count == 1) return ofModel[0];
        }

        if (string.IsNullOrEmpty(cameraName)) return null;
        List<AudioInput> named = inputs.Where(input => input.Name.Contains(cameraName, StringComparison.OrdinalIgnoreCase)).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>Whether a time is a number of seconds above 0, and not invalid or infinite.</summary>
    public static bool IsPositive(in MediaTime time) => IsNumeric(in time) && time.Value > 0;

    /// <summary>The frame rates to offer for a format, fastest first.</summary>
    public static List<FrameRate> ToRates(IReadOnlyList<DurationRange> ranges)
    {
        var rates = new List<FrameRate>();
        foreach (DurationRange range in ranges)
        {
            FrameRate fastest = ToRate(in range.Shortest);
            FrameRate slowest = ToRate(in range.Longest);
            Add(rates, fastest);
            if (IsSame(fastest, slowest.FramesPerSecond)) continue;
            foreach (int rate in OfferedRates)
            {
                if (rate <= fastest.FramesPerSecond && rate >= slowest.FramesPerSecond) Add(rates, new FrameRate(rate, 1));
            }
        }

        // A camera that names no rates runs at whatever it runs at.
        if (rates.Count == 0) rates.Add(new FrameRate(30, 1));
        rates.Sort((first, second) => second.FramesPerSecond.CompareTo(first.FramesPerSecond));
        return rates;
    }

    /// <summary>
    /// Finds the frame durations to set for a rate. AVFoundation ends the process over a duration that is even slightly
    /// outside the format's ranges, so the ends of a range are used exactly as the camera gave them. With
    /// <paramref name="hold"/> the longest duration is the same as the shortest; otherwise it is the longest the format
    /// has, which lets the camera slow down in low light. False when the format does not have the rate.
    /// </summary>
    public static bool TryFindDurations(IReadOnlyList<DurationRange> ranges, FrameRate rate, bool hold, out MediaTime shortest, out MediaTime longest)
    {
        shortest = default;
        longest = default;
        bool isFound = false;
        double wanted = rate.FramesPerSecond;
        foreach (DurationRange range in ranges)
        {
            if (IsSame(rate, ToFramesPerSecond(in range.Shortest))) shortest = range.Shortest;
            else if (IsSame(rate, ToFramesPerSecond(in range.Longest))) shortest = range.Longest;
            else if (wanted < ToFramesPerSecond(in range.Shortest) && wanted > ToFramesPerSecond(in range.Longest))
            {
                shortest = new MediaTime { Value = rate.Denominator, Timescale = rate.Numerator, Flags = TimeFlagValid };
            }
            else continue;

            isFound = true;
            break;
        }

        if (!isFound) return false;
        longest = shortest;
        if (hold) return true;
        foreach (DurationRange range in ranges)
        {
            if (ToFramesPerSecond(in range.Longest) < ToFramesPerSecond(in longest)) longest = range.Longest;
        }

        return true;
    }

    /// <summary>
    /// Converts a time on the host clock to <see cref="WebcamClock"/>. Both count from the same zero and stand still while
    /// the computer sleeps. Anything implausible is replaced by the time now.
    /// </summary>
    public static TimeSpan ToCaptureTime(in MediaTime hostTime, TimeSpan now)
    {
        if (!IsPositive(in hostTime)) return now;
        Int128 ticks = (Int128)hostTime.Value * TimeSpan.TicksPerSecond / hostTime.Timescale;
        return ticks > now.Ticks || now.Ticks - ticks > OldestPlausibleFrame.Ticks ? now : new TimeSpan((long)ticks);
    }

    public static bool IsNumeric(in MediaTime time) =>
        (time.Flags & (TimeFlagValid | TimeFlagsNotNumeric)) == TimeFlagValid && time.Timescale > 0;

    private static FrameRate ToRate(in MediaTime duration)
    {
        double framesPerSecond = ToFramesPerSecond(in duration);
        foreach (FrameRate usual in UsualRates)
        {
            if (IsSame(usual, framesPerSecond)) return usual;
        }

        return duration.Value <= int.MaxValue
            ? new FrameRate(duration.Timescale, (int)duration.Value)
            : new FrameRate(Math.Max(1, (int)Math.Min(int.MaxValue, Math.Round(framesPerSecond * 1000))), 1000);
    }

    private static double ToFramesPerSecond(in MediaTime duration) => (double)duration.Timescale / duration.Value;

    private static bool IsSame(FrameRate rate, double framesPerSecond) =>
        Math.Abs(rate.FramesPerSecond - framesPerSecond) <= RateTolerance * framesPerSecond;

    private static void Add(List<FrameRate> rates, FrameRate rate)
    {
        if (!rates.Exists(other => IsSame(other, rate.FramesPerSecond))) rates.Add(rate);
    }

    private static uint ParseHex(string digits) => uint.Parse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    private static bool IsHex(string text, uint value) =>
        uint.TryParse(text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.AsSpan(2) : text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint number) && number == value;

    [GeneratedRegex("^0x([0-9a-f]{1,8})([0-9a-f]{4})([0-9a-f]{4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UsbUniqueId();

    [GeneratedRegex(@"VendorID_(\d+)\s+ProductID_(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex CameraModelId();

    /// <summary>One AVFrameRateRange, as the time per frame at its fast and its slow end.</summary>
    internal readonly struct DurationRange(MediaTime shortest, MediaTime longest)
    {
        public readonly MediaTime Shortest = shortest;

        public readonly MediaTime Longest = longest;
    }

    /// <summary>A sound input as AVFoundation describes it. No text is null.</summary>
    internal sealed record AudioInput(string Id, string ModelId, string Name);
}
