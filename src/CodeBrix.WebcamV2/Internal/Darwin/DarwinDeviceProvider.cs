using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinDeviceInfo;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// Finds cameras and describes them, all from AVFoundation: identity, formats, the few controls macOS has, and the
/// microphone in the same device. None of this starts a camera or needs the user's permission.
/// </summary>
internal static class DarwinDeviceProvider
{
    private const string NotDecodedReason = "This library does not decode this format.";

    public static IReadOnlyList<string> GetDeviceIds()
    {
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        return FindCameras().Select(camera => ObjectiveC.GetText(camera, "uniqueID")).Where(id => !string.IsNullOrEmpty(id)).ToList();
    }

    public static IReadOnlyList<WebcamDevice> GetDevices()
    {
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        List<nint> cameras = FindCameras();
        List<string> names = cameras.Select(camera => ObjectiveC.GetText(camera, "localizedName") ?? string.Empty).ToList();
        List<AudioInput> inputs = FindAudioInputs();
        var devices = new List<WebcamDevice>();
        for (int i = 0; i < cameras.Count; i++)
        {
            string name = names[i];
            try
            {
                bool isOnlyOneOfItsKind = names.Count(other => other == name) == 1;
                WebcamDevice device = Describe(cameras[i], name, isOnlyOneOfItsKind, inputs);
                if (device != null) devices.Add(device);
            }
            catch (Exception error)
            {
                // One broken camera must not hide the others.
                Trace.WriteLine($"CodeBrix.WebcamV2: leaving out '{name}': {error.Message}");
            }
        }

        return devices;
    }

    /// <summary>The camera with this id, not retained, or 0 when it is not connected.</summary>
    public static nint FindCamera(string id) =>
        ObjectiveC.Get(ObjectiveC.Class("AVCaptureDevice"), "deviceWithUniqueID:", ObjectiveC.ToNative(id));

    /// <summary>The code and size of an AVCaptureDeviceFormat.</summary>
    public static (uint Code, int Width, int Height) ReadFormat(nint format)
    {
        nint description = ObjectiveC.Get(format, "formatDescription");
        if (description == 0) return default;
        VideoDimensions size = GetDimensions(description);
        return (GetMediaSubType(description), size.Width, size.Height);
    }

    public static List<DurationRange> ReadDurations(nint format)
    {
        var ranges = new List<DurationRange>();
        foreach (nint range in ObjectiveC.ToList(ObjectiveC.Get(format, "videoSupportedFrameRateRanges")))
        {
            MediaTime shortest = ObjectiveC.GetTime(range, "minFrameDuration");
            MediaTime longest = ObjectiveC.GetTime(range, "maxFrameDuration");
            if (!IsPositive(in shortest)) continue;
            ranges.Add(new DurationRange(shortest, IsPositive(in longest) ? longest : shortest));
        }

        return ranges;
    }

    private static WebcamDevice Describe(nint camera, string name, bool isOnlyOneOfItsKind, List<AudioInput> inputs)
    {
        string id = ObjectiveC.GetText(camera, "uniqueID");
        if (string.IsNullOrEmpty(id)) return null;

        (uint location, ushort vendorId, ushort productId) = ParseUniqueId(id);
        if (vendorId == 0) (vendorId, productId) = ParseModelId(ObjectiveC.GetText(camera, "modelID"));
        string attachedTo = location != 0
            ? "0x" + location.ToString("x8", CultureInfo.InvariantCulture)
            : ReadTransport(camera);
        var hardware = new WebcamHardwareInfo(vendorId, productId, null, attachedTo, "AVFoundation");

        AudioInput microphone = FindLinkedMicrophone(camera) ?? FindMicrophone(id, (vendorId, productId), name, isOnlyOneOfItsKind, inputs);
        return new WebcamDevice(id, name, hardware, ReadModes(camera), ReadControls(camera, id),
            microphone == null ? null : new WebcamMicrophone(microphone.Name, microphone.Id, null));
    }

    private static string ReadTransport(nint camera)
    {
        int transport = SendForInt32(camera, RegisterSelector("transportType"));
        return transport == 0 ? null : ToFourCc((uint)transport).Trim();
    }

    private static List<WebcamMode> ReadModes(nint camera)
    {
        var modes = new List<WebcamMode>();
        foreach (nint format in ObjectiveC.ToList(ObjectiveC.Get(camera, "formats")))
        {
            (uint code, int width, int height) = ReadFormat(format);
            if (width <= 0 || height <= 0) continue;
            WebcamPixelFormat pixelFormat = MapFormat(code);
            // macOS itself turns whatever else a camera sends into NV12, Motion JPEG included.
            string reason = pixelFormat == WebcamPixelFormat.H264 ? NotDecodedReason : null;
            foreach (FrameRate rate in ToRates(ReadDurations(format)))
            {
                var mode = new WebcamMode(pixelFormat, ToFourCc(code), width, height, rate, reason);
                if (!modes.Contains(mode)) modes.Add(mode);
            }
        }

        return modes;
    }

    // macOS offers no brightness, contrast or similar for cameras; only how focus, exposure and white balance are set,
    // and for many USB cameras not even that.
    private static List<WebcamControl> ReadControls(nint camera, string id)
    {
        var controls = new List<WebcamControl>();
        AddControl(WebcamControlKind.AutoFocus, "Focus Mode", "focusMode", "setFocusMode:", "isFocusModeSupported:");
        AddControl(WebcamControlKind.AutoExposure, "Exposure Mode", "exposureMode", "setExposureMode:", "isExposureModeSupported:");
        AddControl(WebcamControlKind.AutoWhiteBalance, "White Balance Mode", "whiteBalanceMode", "setWhiteBalanceMode:", "isWhiteBalanceModeSupported:");
        return controls;

        void AddControl(WebcamControlKind kind, string name, string getter, string setter, string supportCheck)
        {
            var values = new List<int>();
            for (int value = DarwinDeviceControl.Locked; value <= DarwinDeviceControl.ContinuousAutomatic; value++)
            {
                if (ObjectiveC.Is(camera, supportCheck, value)) values.Add(value);
            }

            // With a single choice there is nothing to adjust.
            if (values.Count > 1) controls.Add(new DarwinDeviceControl(id, kind, name, values, getter, setter));
        }
    }

    private static AudioInput FindLinkedMicrophone(nint camera)
    {
        nint audio = ObjectiveC.Constant("AVMediaTypeAudio");
        foreach (nint linked in ObjectiveC.ToList(ObjectiveC.Get(camera, "linkedDevices")))
        {
            if (audio == 0 || !ObjectiveC.Is(linked, "hasMediaType:", audio)) continue;
            AudioInput input = ReadAudioInput(linked);
            if (input.Id.Length > 0) return input;
        }

        return null;
    }

    private static List<AudioInput> FindAudioInputs() =>
        Discover("AVMediaTypeAudio", FirstOf("AVCaptureDeviceTypeMicrophone", "AVCaptureDeviceTypeBuiltInMicrophone"), FirstOf("AVCaptureDeviceTypeExternal", "AVCaptureDeviceTypeExternalUnknown"))
            .Select(ReadAudioInput)
            .Where(input => input.Id.Length > 0)
            .ToList();

    private static AudioInput ReadAudioInput(nint device) => new AudioInput(
        ObjectiveC.GetText(device, "uniqueID") ?? string.Empty,
        ObjectiveC.GetText(device, "modelID") ?? string.Empty,
        ObjectiveC.GetText(device, "localizedName") ?? string.Empty);

    private static List<nint> FindCameras() =>
        Discover("AVMediaTypeVideo",
            ObjectiveC.Constant("AVCaptureDeviceTypeBuiltInWideAngleCamera"),
            FirstOf("AVCaptureDeviceTypeExternal", "AVCaptureDeviceTypeExternalUnknown"),
            ObjectiveC.Constant("AVCaptureDeviceTypeContinuityCamera"));

    // macOS 14 renamed some device types. The names are looked up when the program runs, so both generations work.
    private static nint FirstOf(string currentName, string earlierName)
    {
        nint current = ObjectiveC.Constant(currentName);
        return current != 0 ? current : ObjectiveC.Constant(earlierName);
    }

    private static List<nint> Discover(string mediaTypeName, params ReadOnlySpan<nint> deviceTypes)
    {
        nint mediaType = ObjectiveC.Constant(mediaTypeName);
        if (mediaType == 0) return [];
        nint types = ObjectiveC.Get(ObjectiveC.Class("NSMutableArray"), "array");
        foreach (nint type in deviceTypes)
        {
            if (type != 0) ObjectiveC.Get(types, "addObject:", type);
        }

        const nint anyPosition = 0;
        nint search = Send(ObjectiveC.Class("AVCaptureDeviceDiscoverySession"), RegisterSelector("discoverySessionWithDeviceTypes:mediaType:position:"), types, mediaType, anyPosition);
        return ObjectiveC.ToList(ObjectiveC.Get(search, "devices"));
    }
}
