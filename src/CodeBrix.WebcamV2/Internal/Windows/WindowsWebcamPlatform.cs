using System.Collections.Generic;
using System.Linq;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>Cameras on Windows, through Media Foundation.</summary>
internal sealed class WindowsWebcamPlatform : WebcamPlatform
{
    public override IReadOnlyList<WebcamDevice> GetDevices() => MediaFoundationDeviceProvider.GetDevices();

    public override IReadOnlyList<string> GetDeviceIds() => MediaFoundationDeviceProvider.FindCameras().Select(camera => camera.Id).ToList();

    public override ICaptureBackend CreateBackend(CaptureRequest request, ICaptureSink sink) => new MediaFoundationCaptureBackend(request, sink);
}
