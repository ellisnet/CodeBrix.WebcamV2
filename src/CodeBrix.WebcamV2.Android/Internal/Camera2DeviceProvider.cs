using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using Range = Android.Util.Range;
using Size = Android.Util.Size;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// Finds the cameras and describes them from their Camera2 characteristics. This opens no camera and needs no
/// permission.
/// </summary>
internal static class Camera2DeviceProvider
{
    // YUV_420_888 leaves the arrangement of the chroma samples open. It is listed as what the backend makes of it: I420,
    // whose four-character code is YU12.
    private const string FourCc = "YU12";

    /// <summary>The camera service. It is shared with the rest of the app and must not be disposed.</summary>
    public static CameraManager Manager => (CameraManager)Application.Context.GetSystemService(Context.CameraService);

    public static IReadOnlyList<string> GetDeviceIds() => ReadCameraIds().Select(Camera2Naming.ToDeviceId).ToList();

    /// <summary>Describes every camera that delivers ordinary pictures.</summary>
    /// <param name="settingsOf">Gives the control values kept for a device id.</param>
    public static IReadOnlyList<WebcamDevice> GetDevices(Func<string, Camera2Settings> settingsOf)
    {
        CameraManager manager = Manager;
        var found = new List<(string CameraId, string Name, List<WebcamMode> Modes, List<WebcamControl> Controls)>();
        foreach (string cameraId in ReadCameraIds())
        {
            try
            {
                using CameraCharacteristics characteristics = manager.GetCameraCharacteristics(cameraId);
                List<WebcamMode> modes = ReadModes(characteristics);
                // A depth camera has no YUV pictures.
                if (modes.Count == 0) continue;
                List<WebcamControl> controls = ReadControls(characteristics, settingsOf(Camera2Naming.ToDeviceId(cameraId)));
                found.Add((cameraId, NameOf(ReadFacing(characteristics)), modes, controls));
            }
            catch (Exception error)
            {
                // One broken camera must not hide the others.
                Trace.WriteLine($"CodeBrix.WebcamV2: leaving out camera {cameraId}: {error.Message}");
            }
        }

        IReadOnlyList<string> names = Camera2Naming.MakeUnique(found.Select(camera => camera.Name).ToList());
        return found
            .Select((camera, index) => new WebcamDevice(
                Camera2Naming.ToDeviceId(camera.CameraId),
                names[index],
                new WebcamHardwareInfo(0, 0, null, camera.CameraId, "camera2"),
                camera.Modes,
                camera.Controls,
                null))
            .ToList();
    }

    public static int ReadSensorOrientation(string deviceId) =>
        Ask(deviceId, characteristics => (int)characteristics.Get(CameraCharacteristics.SensorOrientation));

    public static LensFacing ReadLensFacing(string deviceId) => Ask(deviceId, ReadFacing);

    /// <summary>The sizes in which a camera delivers YUV_420_888; an empty list when it does not.</summary>
    public static IReadOnlyList<(int Width, int Height, long ShortestFrame)> ReadSizes(CameraCharacteristics characteristics)
    {
        using var map = (StreamConfigurationMap)characteristics.Get(CameraCharacteristics.ScalerStreamConfigurationMap);
        var sizes = new List<(int Width, int Height, long ShortestFrame)>();
        foreach (Size size in map?.GetOutputSizes((int)ImageFormatType.Yuv420888) ?? [])
        {
            sizes.Add((size.Width, size.Height, map.GetOutputMinFrameDuration((int)ImageFormatType.Yuv420888, size)));
            size.Dispose();
        }

        return sizes;
    }

    /// <summary>The frame rate ranges of a camera's automatic exposure.</summary>
    public static IReadOnlyList<(int Lowest, int Highest)> ReadRateRanges(CameraCharacteristics characteristics)
    {
        Range[] ranges = characteristics.Get(CameraCharacteristics.ControlAeAvailableTargetFpsRanges)?.ToArray<Range>() ?? [];
        return ranges.Select(range => ((int)range.Lower, (int)range.Upper)).ToList();
    }

    private static string[] ReadCameraIds()
    {
        try
        {
            return Manager.GetCameraIdList();
        }
        catch (Exception error)
        {
            throw new WebcamException($"Android's camera service did not list the cameras: {error.Message}", error);
        }
    }

    private static T Ask<T>(string deviceId, Func<CameraCharacteristics, T> read)
    {
        string cameraId = Camera2Naming.ToCameraId(deviceId);
        try
        {
            using CameraCharacteristics characteristics = Manager.GetCameraCharacteristics(cameraId);
            return read(characteristics);
        }
        catch (Exception error)
        {
            throw Camera2Errors.FromException(deviceId, error);
        }
    }

    private static LensFacing ReadFacing(CameraCharacteristics characteristics) =>
        (LensFacing)(int)characteristics.Get(CameraCharacteristics.LensFacing);

    private static string NameOf(LensFacing facing) => facing switch
    {
        LensFacing.Back => "Back camera",
        LensFacing.Front => "Front camera",
        LensFacing.External => "External camera",
        _ => "Camera"
    };

    private static List<WebcamMode> ReadModes(CameraCharacteristics characteristics)
    {
        IReadOnlyList<(int Lowest, int Highest)> ranges = ReadRateRanges(characteristics);
        var modes = new List<WebcamMode>();
        foreach ((int width, int height, long shortestFrame) in ReadSizes(characteristics))
        {
            foreach (FrameRate rate in Camera2FrameRates.RatesFor(ranges, shortestFrame))
            {
                modes.Add(new WebcamMode(WebcamPixelFormat.I420, FourCc, width, height, rate));
            }
        }

        return modes;
    }

    private static List<WebcamControl> ReadControls(CameraCharacteristics characteristics, Camera2Settings settings)
    {
        var controls = new List<WebcamControl>();
        if (characteristics.Get(CameraCharacteristics.ControlAeCompensationRange) is Range steps)
        {
            (int lowest, int highest) = ((int)steps.Lower, (int)steps.Upper);
            if (lowest < highest)
            {
                controls.Add(new Camera2Control(settings, WebcamControlKind.ExposureCompensation, "Exposure compensation", lowest, highest, 0));
            }
        }

        if (characteristics.Get(CameraCharacteristics.ControlZoomRatioRange) is Range ratios)
        {
            (int lowest, int highest) = Camera2Zoom.ToPercent((float)ratios.Lower, (float)ratios.Upper);
            if (lowest < highest)
            {
                controls.Add(new Camera2Control(settings, WebcamControlKind.Zoom, "Zoom (percent)", lowest, highest, Camera2Zoom.None));
            }
        }

        return controls;
    }
}
