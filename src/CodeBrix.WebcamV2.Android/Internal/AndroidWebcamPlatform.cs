using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Cameras on Android, through the Camera2 API.</summary>
internal sealed class AndroidWebcamPlatform : WebcamPlatform
{
    private readonly ConcurrentDictionary<string, Camera2Settings> settings = new ConcurrentDictionary<string, Camera2Settings>(StringComparer.Ordinal);

    public override IReadOnlyList<WebcamDevice> GetDevices() => Camera2DeviceProvider.GetDevices(SettingsOf);

    // This includes any depth cameras; telling them apart would mean reading every camera's description.
    public override IReadOnlyList<string> GetDeviceIds() => Camera2DeviceProvider.GetDeviceIds();

    public override ICaptureBackend CreateBackend(CaptureRequest request, ICaptureSink sink) =>
        new Camera2CaptureBackend(request, sink, SettingsOf(request.DeviceId));

    private Camera2Settings SettingsOf(string deviceId) => settings.GetOrAdd(deviceId, _ => new Camera2Settings());
}
