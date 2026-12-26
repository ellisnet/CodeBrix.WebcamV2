using System.Collections.Generic;
using System.Linq;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Linux;

/// <summary>Cameras on Linux, through Video4Linux.</summary>
internal sealed class LinuxWebcamPlatform : WebcamPlatform
{
    public override IReadOnlyList<WebcamDevice> GetDevices() => V4l2DeviceProvider.GetDevices();

    // This includes the metadata nodes that belong to cameras; telling them apart would mean opening every node.
    public override IReadOnlyList<string> GetDeviceIds() => V4l2DeviceProvider.FindNodes().Select(node => node.Id).ToList();

    public override ICaptureBackend CreateBackend(CaptureRequest request, ICaptureSink sink) => new V4l2CaptureBackend(request, sink);
}
