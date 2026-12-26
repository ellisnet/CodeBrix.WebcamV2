using System;
using System.Collections.Generic;
using System.Diagnostics;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Windows.MediaFoundation;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Finds cameras and describes them. A camera's id is its symbolic link, which Windows makes from the serial number or, for
/// a camera without one, from the USB port.
/// </summary>
internal static unsafe class MediaFoundationDeviceProvider
{
    // The property numbers of IAMVideoProcAmp and IAMCameraControl. Number 13 is not in the documentation of the interface
    // but in that of the driver property set behind it; cameras or systems that do not take it answer with an error.
    private static readonly (bool IsCameraControl, int Property, WebcamControlKind Kind, string Name, WebcamControlType Type)[] KnownControls =
    [
        (false, 0, WebcamControlKind.Brightness, "Brightness", WebcamControlType.Integer),
        (false, 1, WebcamControlKind.Contrast, "Contrast", WebcamControlType.Integer),
        (false, 2, WebcamControlKind.Hue, "Hue", WebcamControlType.Integer),
        (false, 3, WebcamControlKind.Saturation, "Saturation", WebcamControlType.Integer),
        (false, 4, WebcamControlKind.Sharpness, "Sharpness", WebcamControlType.Integer),
        (false, 5, WebcamControlKind.Gamma, "Gamma", WebcamControlType.Integer),
        (false, 6, WebcamControlKind.Unknown, "Color Enable", WebcamControlType.Boolean),
        (false, 7, WebcamControlKind.WhiteBalanceTemperature, "White Balance", WebcamControlType.Integer),
        (false, 8, WebcamControlKind.BacklightCompensation, "Backlight Compensation", WebcamControlType.Integer),
        (false, 9, WebcamControlKind.Gain, "Gain", WebcamControlType.Integer),
        (false, 13, WebcamControlKind.PowerLineFrequency, "Power Line Frequency", WebcamControlType.Menu),
        (true, 0, WebcamControlKind.Pan, "Pan", WebcamControlType.Integer),
        (true, 1, WebcamControlKind.Tilt, "Tilt", WebcamControlType.Integer),
        (true, 2, WebcamControlKind.Unknown, "Roll", WebcamControlType.Integer),
        (true, 3, WebcamControlKind.Zoom, "Zoom", WebcamControlType.Integer),
        (true, 4, WebcamControlKind.ExposureTime, "Exposure", WebcamControlType.Integer),
        (true, 5, WebcamControlKind.Unknown, "Iris", WebcamControlType.Integer),
        (true, 6, WebcamControlKind.Focus, "Focus", WebcamControlType.Integer)
    ];

    /// <summary>Lists the connected cameras without opening them.</summary>
    public static IReadOnlyList<(string Id, string Name)> FindCameras() => MtaThread.Run<IReadOnlyList<(string, string)>>(() =>
    {
        EnsureStarted();
        void* pointer = null;
        Check(MFCreateAttributes(&pointer, 1));
        using var attributes = new ComPointer(pointer);
        Check(SetGuid(pointer, SourceType, SourceTypeVideoCapture));

        var cameras = new List<(string, string)>();
        void** activations = null;
        uint count = 0;
        Check(MFEnumDeviceSources(pointer, &activations, &count));
        for (uint index = 0; index < count; index++)
        {
            using var activation = new ComPointer(activations[index]);
            string id = GetString(activation.Value, SourceSymbolicLink);
            if (!string.IsNullOrEmpty(id)) cameras.Add((id, GetString(activation.Value, SourceFriendlyName) ?? "Camera"));
        }

        CoTaskMemFree(activations);
        return cameras;
    });

    public static IReadOnlyList<WebcamDevice> GetDevices() => MtaThread.Run<IReadOnlyList<WebcamDevice>>(() =>
    {
        IReadOnlyList<(string Id, string Name)> cameras = FindCameras();
        if (cameras.Count == 0) return [];
        IReadOnlyList<AudioEndpoints.Endpoint> microphones = AudioEndpoints.GetMicrophones();
        var devices = new List<WebcamDevice>();
        foreach ((string id, string name) in cameras)
        {
            try
            {
                devices.Add(Describe(id, name, microphones));
            }
            catch (Exception error)
            {
                // One broken camera must not hide the others.
                Trace.WriteLine($"CodeBrix.WebcamV2: leaving out '{name}': {error.Message}");
            }
        }

        return devices;
    });

    private static WebcamDevice Describe(string id, string name, IReadOnlyList<AudioEndpoints.Endpoint> microphones)
    {
        (WebcamHardwareInfo hardware, Guid containerId) = DeviceNode.Describe(id);
        WebcamMicrophone microphone = AudioEndpoints.Match(microphones, containerId, name);
        try
        {
            (List<WebcamMode> modes, List<WebcamControl> controls) = MediaFoundationSource.Use(id, name, source => (ReadModes((void*)source, name), ReadControls((void*)source, id, name)));
            return new WebcamDevice(id, name, hardware, modes, controls, microphone);
        }
        catch (WebcamException error) when (error.InnerException is UnauthorizedAccessException)
        {
            // The privacy settings block every camera alike. An empty list would look as if there were none; this way the
            // program can show the camera, and opening it explains what to do.
            WebcamMode[] blocked = [new WebcamMode(WebcamPixelFormat.Unknown, null, 0, 0, default, error.Message)];
            return new WebcamDevice(id, name, hardware, blocked, [], microphone);
        }
    }

    // Read from the source's description of itself, which is possible while it is streaming too. The capture reads the first
    // video stream, so the modes are those of that stream.
    private static List<WebcamMode> ReadModes(void* source, string name)
    {
        const string problem = "did not list its modes";
        void* pointer = null;
        WindowsErrors.Check(CreatePresentationDescriptor(source, &pointer), name, problem);
        using var presentation = new ComPointer(pointer);
        uint streams = 0;
        WindowsErrors.Check(GetStreamDescriptorCount(presentation.Value, &streams), name, problem);
        for (uint index = 0; index < streams; index++)
        {
            int selected;
            pointer = null;
            WindowsErrors.Check(GetStreamDescriptorByIndex(presentation.Value, index, &selected, &pointer), name, problem);
            using var stream = new ComPointer(pointer);
            pointer = null;
            WindowsErrors.Check(GetMediaTypeHandler(stream.Value, &pointer), name, problem);
            using var handler = new ComPointer(pointer);
            Guid majorType;
            if (GetMajorType(handler.Value, &majorType) >= 0 && majorType == MajorVideo) return ReadStreamModes(handler.Value, name);
        }

        throw new WebcamException($"The camera '{name}' has no video stream.");
    }

    // Windows lists many types twice, with an older and a newer format description.
    private static List<WebcamMode> ReadStreamModes(void* handler, string name)
    {
        uint count = 0;
        WindowsErrors.Check(GetMediaTypeCount(handler, &count), name, "did not list its modes");
        var modes = new List<WebcamMode>();
        for (uint index = 0; index < count; index++)
        {
            void* pointer = null;
            if (GetMediaTypeByIndex(handler, index, &pointer) < 0) continue;
            using var mediaType = new ComPointer(pointer);
            WebcamMode mode = MediaFoundationFormats.ReadMode(mediaType.Value);
            if (mode != null && !modes.Contains(mode)) modes.Add(mode);
        }

        return modes;
    }

    private static List<WebcamControl> ReadControls(void* source, string id, string name)
    {
        var controls = new List<WebcamControl>();
        foreach ((bool isCameraControl, int property, WebcamControlKind kind, string controlName, WebcamControlType type) in KnownControls)
        {
            if (CameraControlProperties.GetRange(source, isCameraControl, property, out CameraControlProperties.ControlRange range) < 0) continue;
            controls.Add(new MediaFoundationDeviceControl(id, name, isCameraControl, property, kind, controlName, type, range));
        }

        if (CameraControlProperties.GetExposurePriority(source, out _) >= 0) controls.Add(new ExposurePriorityControl(id, name));
        return controls;
    }

    private static void Check(int result)
    {
        if (result < 0) throw new WebcamException($"Windows could not list the cameras (error 0x{result:X8}).");
    }
}
