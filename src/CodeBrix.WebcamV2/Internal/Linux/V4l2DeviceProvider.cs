using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Linux.LinuxNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Linux;

/// <summary>
/// Finds cameras and describes them: identity from sysfs, modes and controls from the driver, and the microphone by
/// looking for a sound card on the same USB device.
/// </summary>
internal static unsafe class V4l2DeviceProvider
{
    private const string ClassFolder = "/sys/class/video4linux";

    private const string NotDecodedReason = "This library does not decode this format.";

    // What to offer from a driver that accepts any size within limits.
    private static readonly (int Width, int Height)[] CommonSizes =
        [(320, 240), (640, 360), (640, 480), (800, 600), (960, 540), (1280, 720), (1280, 960), (1920, 1080), (2560, 1440), (3840, 2160)];

    private static readonly int[] CommonRates = [60, 30, 25, 15, 10, 5];

    /// <summary>
    /// Lists the video nodes with the id each one keeps when it is unplugged and plugged in again. The id is a path that
    /// can be opened: the link udev makes from the serial number, else the one for the USB port, else the node itself.
    /// </summary>
    public static IReadOnlyList<(string Node, string Id)> FindNodes()
    {
        if (!Directory.Exists(ClassFolder)) return [];
        Dictionary<string, string> bySerial = ReadLinks("/dev/v4l/by-id");
        Dictionary<string, string> byPort = ReadLinks("/dev/v4l/by-path");
        return Directory.EnumerateFileSystemEntries(ClassFolder)
            .Select(Path.GetFileName)
            .Where(node => node.StartsWith("video", StringComparison.Ordinal))
            .OrderBy(node => int.TryParse(node.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue)
            .Select(node => (node, bySerial.GetValueOrDefault(node) ?? byPort.GetValueOrDefault(node) ?? "/dev/" + node))
            .ToList();
    }

    public static IReadOnlyList<WebcamDevice> GetDevices()
    {
        var devices = new List<WebcamDevice>();
        foreach ((string node, string id) in FindNodes())
        {
            try
            {
                WebcamDevice device = Describe(node, id);
                if (device != null) devices.Add(device);
            }
            catch (Exception error)
            {
                // One broken camera must not hide the others.
                Trace.WriteLine($"CodeBrix.WebcamV2: leaving out {node}: {error.Message}");
            }
        }

        return devices;
    }

    private static Dictionary<string, string> ReadLinks(string folder)
    {
        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return links;
        foreach (string path in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal))
        {
            string target = new FileInfo(path).LinkTarget;
            if (target != null) links.TryAdd(Path.GetFileName(target), path);
        }

        return links;
    }

    private static WebcamDevice Describe(string node, string id)
    {
        int descriptor = Open(id, OpenReadWrite | OpenNonBlocking | OpenCloseOnExec);
        if (descriptor < 0) return null;
        try
        {
            Capability capability;
            if (Ioctl(descriptor, QueryCapability, &capability) != 0) return null;
            // USB cameras have a second node for metadata, which cannot capture pictures.
            const uint needed = CapabilityVideoCapture | CapabilityStreaming;
            if ((capability.DeviceCapabilities & needed) != needed) return null;

            string usbFolder = FindUsbFolder(node);
            string card = ToText(capability.Card, 32);
            string name = ReadAttribute(usbFolder, "product") ?? (card.Length > 0 ? card : node);
            var hardware = new WebcamHardwareInfo(
                ReadHexAttribute(usbFolder, "idVendor"),
                ReadHexAttribute(usbFolder, "idProduct"),
                ReadAttribute(usbFolder, "serial"),
                ToText(capability.BusInfo, 32),
                ToText(capability.Driver, 16));
            return new WebcamDevice(id, name, hardware, ReadModes(descriptor), ReadControls(descriptor, id), FindMicrophone(usbFolder, name));
        }
        finally
        {
            Close(descriptor);
        }
    }

    private static List<WebcamMode> ReadModes(int descriptor)
    {
        var modes = new List<WebcamMode>();
        for (uint index = 0; ; index++)
        {
            var format = new FormatDescription { Index = index, Type = BufferTypeVideoCapture };
            if (Ioctl(descriptor, EnumerateFormats, &format) != 0) return modes;

            WebcamPixelFormat pixelFormat = MapFormat(ToText(format.PixelFormat));
            string reason = UnavailableReason(pixelFormat);
            foreach ((int width, int height) in ReadSizes(descriptor, format.PixelFormat))
            {
                foreach (FrameRate rate in ReadRates(descriptor, format.PixelFormat, width, height))
                {
                    var mode = new WebcamMode(pixelFormat, ToText(format.PixelFormat), width, height, rate, reason);
                    if (!modes.Contains(mode)) modes.Add(mode);
                }
            }
        }
    }

    private static List<(int Width, int Height)> ReadSizes(int descriptor, uint pixelFormat)
    {
        var sizes = new List<(int Width, int Height)>();
        for (uint index = 0; ; index++)
        {
            var size = new FrameSize { Index = index, PixelFormat = pixelFormat };
            if (Ioctl(descriptor, EnumerateFrameSizes, &size) != 0) return sizes;
            if (size.Type == FrameSizeDiscrete)
            {
                sizes.Add(((int)size.First, (int)size.Second));
                continue;
            }

            (uint minWidth, uint maxWidth, uint stepWidth) = (size.First, size.Second, Math.Max(1, size.WidthStep));
            (uint minHeight, uint maxHeight, uint stepHeight) = (size.HeightMinimum, size.HeightMaximum, Math.Max(1, size.HeightStep));
            foreach ((int width, int height) in CommonSizes)
            {
                if (width >= minWidth && width <= maxWidth && (width - minWidth) % stepWidth == 0 &&
                    height >= minHeight && height <= maxHeight && (height - minHeight) % stepHeight == 0)
                {
                    sizes.Add((width, height));
                }
            }

            // One entry describes the whole range.
            if (sizes.Count == 0) sizes.Add(((int)maxWidth, (int)maxHeight));
            return sizes;
        }
    }

    private static List<FrameRate> ReadRates(int descriptor, uint pixelFormat, int width, int height)
    {
        var rates = new List<FrameRate>();
        for (uint index = 0; ; index++)
        {
            var interval = new FrameInterval { Index = index, PixelFormat = pixelFormat, Width = (uint)width, Height = (uint)height };
            if (Ioctl(descriptor, EnumerateFrameIntervals, &interval) != 0) break;
            if (interval.Type == FrameIntervalDiscrete)
            {
                FrameRate rate = ToRate(interval.Numerator, interval.Denominator);
                if (rate.IsSpecified) rates.Add(rate);
                continue;
            }

            FrameRate fastest = ToRate(interval.Numerator, interval.Denominator);
            FrameRate slowest = ToRate(interval.LongestNumerator, interval.LongestDenominator);
            foreach (int common in CommonRates)
            {
                if (fastest.IsSpecified && common <= fastest.FramesPerSecond && (!slowest.IsSpecified || common >= slowest.FramesPerSecond))
                {
                    rates.Add(new FrameRate(common, 1));
                }
            }

            if (rates.Count == 0 && fastest.IsSpecified) rates.Add(fastest);
            break;
        }

        // Some drivers list sizes but no rates; the camera then runs at whatever it runs at.
        if (rates.Count == 0) rates.Add(new FrameRate(30, 1));
        return rates;
    }

    /// <summary>Turns the time per frame that Video4Linux uses into a rate; unspecified when it makes no sense.</summary>
    public static FrameRate ToRate(uint numerator, uint denominator) =>
        numerator == 0 || denominator == 0 || numerator > int.MaxValue || denominator > int.MaxValue
            ? default
            : new FrameRate((int)denominator, (int)numerator);

    private static List<WebcamControl> ReadControls(int descriptor, string id)
    {
        var found = new List<ControlDescription>();
        var query = new ControlDescription { Id = ControlFlagNext };
        while (Ioctl(descriptor, QueryControl, &query) == 0)
        {
            bool usable = (query.Flags & (ControlFlagDisabled | ControlFlagReadOnly)) == 0;
            if (usable && query.Type is (ControlTypeInteger or ControlTypeBoolean or ControlTypeMenu)) found.Add(query);
            query.Id |= ControlFlagNext;
        }

        var controls = new List<WebcamControl>();
        foreach (ControlDescription description in found)
        {
            ControlDescription item = description;
            (uint autoId, int on, int off) = item.Id switch
            {
                ControlFocusAbsolute => (ControlFocusAuto, 1, 0),
                ControlWhiteBalanceTemperature => (ControlAutoWhiteBalance, 1, 0),
                ControlExposureAbsolute => (ControlExposureAuto, ExposureAperturePriority, ExposureManual),
                _ => (0u, 0, 0)
            };
            if (!found.Exists(other => other.Id == autoId)) autoId = 0;

            WebcamControlType type = item.Type switch
            {
                ControlTypeBoolean => WebcamControlType.Boolean,
                ControlTypeMenu => WebcamControlType.Menu,
                _ => WebcamControlType.Integer
            };
            controls.Add(new V4l2DeviceControl(id, item.Id, MapControl(item.Id), ToText(item.Name, 32), type,
                item.Minimum, item.Maximum, item.Step, item.DefaultValue, autoId, on, off));
        }

        return controls;
    }

    // /sys/class/video4linux/videoN links into the device tree; the USB device is a few folders above the target.
    private static string FindUsbFolder(string node)
    {
        string target = new DirectoryInfo(Path.Combine(ClassFolder, node)).LinkTarget;
        if (target == null) return null;
        var folder = new DirectoryInfo(Path.GetFullPath(target, ClassFolder));
        for (int depth = 0; folder != null && depth < 8; depth++, folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "idVendor"))) return folder.FullName;
        }

        return null;
    }

    // A camera's microphone is another interface of the same USB device: <device>/<interface>/sound/cardN.
    private static WebcamMicrophone FindMicrophone(string usbFolder, string cameraName)
    {
        if (usbFolder == null) return null;
        foreach (string usbInterface in Directory.EnumerateDirectories(usbFolder))
        {
            string soundFolder = Path.Combine(usbInterface, "sound");
            if (!Path.GetFileName(usbInterface).Contains(':') || !Directory.Exists(soundFolder)) continue;
            foreach (string card in Directory.EnumerateDirectories(soundFolder, "card*"))
            {
                if (int.TryParse(Path.GetFileName(card).AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                {
                    return new WebcamMicrophone($"{cameraName} Microphone", string.Create(CultureInfo.InvariantCulture, $"hw:{number},0"), usbFolder);
                }
            }
        }

        return null;
    }

    private static string ReadAttribute(string folder, string name)
    {
        if (folder == null) return null;
        try
        {
            string path = Path.Combine(folder, name);
            string text = File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
            return text.Length > 0 ? text : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static ushort ReadHexAttribute(string folder, string name) =>
        ushort.TryParse(ReadAttribute(folder, name), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort value) ? value : (ushort)0;

    internal static WebcamPixelFormat MapFormat(string fourCc) => fourCc switch
    {
        "MJPG" or "JPEG" => WebcamPixelFormat.Mjpeg,
        "YUYV" => WebcamPixelFormat.Yuyv,
        "UYVY" => WebcamPixelFormat.Uyvy,
        "NV12" => WebcamPixelFormat.Nv12,
        "YU12" => WebcamPixelFormat.I420,
        "H264" => WebcamPixelFormat.H264,
        "RGB3" or "BGR3" or "RGB4" or "BGR4" or "AR24" or "XR24" or "BA24" => WebcamPixelFormat.Rgb,
        "GREY" => WebcamPixelFormat.Gray,
        _ => WebcamPixelFormat.Unknown
    };

    private static string UnavailableReason(WebcamPixelFormat format) => format switch
    {
        WebcamPixelFormat.Mjpeg => TurboJpeg.IsAvailable ? null : TurboJpeg.MissingReason,
        WebcamPixelFormat.Yuyv or WebcamPixelFormat.Uyvy or WebcamPixelFormat.Nv12 or WebcamPixelFormat.I420 or WebcamPixelFormat.Gray => null,
        _ => NotDecodedReason
    };

    internal static WebcamControlKind MapControl(uint id) => id switch
    {
        ControlBrightness => WebcamControlKind.Brightness,
        ControlContrast => WebcamControlKind.Contrast,
        ControlSaturation => WebcamControlKind.Saturation,
        ControlHue => WebcamControlKind.Hue,
        ControlGamma => WebcamControlKind.Gamma,
        ControlSharpness => WebcamControlKind.Sharpness,
        ControlGain => WebcamControlKind.Gain,
        ControlWhiteBalanceTemperature => WebcamControlKind.WhiteBalanceTemperature,
        ControlAutoWhiteBalance => WebcamControlKind.AutoWhiteBalance,
        ControlExposureAbsolute => WebcamControlKind.ExposureTime,
        ControlExposureAuto => WebcamControlKind.AutoExposure,
        ControlExposureAutoPriority => WebcamControlKind.ExposureMayLowerFrameRate,
        ControlFocusAbsolute => WebcamControlKind.Focus,
        ControlFocusAuto => WebcamControlKind.AutoFocus,
        ControlZoomAbsolute => WebcamControlKind.Zoom,
        ControlPanAbsolute => WebcamControlKind.Pan,
        ControlTiltAbsolute => WebcamControlKind.Tilt,
        ControlBacklightCompensation => WebcamControlKind.BacklightCompensation,
        ControlPowerLineFrequency => WebcamControlKind.PowerLineFrequency,
        _ => WebcamControlKind.Unknown
    };
}
