using System.Collections.Generic;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>Cameras on macOS, through AVFoundation.</summary>
internal sealed class DarwinWebcamPlatform : WebcamPlatform
{
    public override IReadOnlyList<WebcamDevice> GetDevices() => DarwinDeviceProvider.GetDevices();

    public override IReadOnlyList<string> GetDeviceIds() => DarwinDeviceProvider.GetDeviceIds();

    public override ICaptureBackend CreateBackend(CaptureRequest request, ICaptureSink sink) => new AVFoundationCaptureBackend(request, sink);
}
