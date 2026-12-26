using Android.Hardware.Camera2;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Passes on what happens to the camera device.</summary>
internal sealed class DeviceStateCallback : CameraDevice.StateCallback
{
    private readonly Camera2CaptureBackend backend;

    public DeviceStateCallback(Camera2CaptureBackend backend)
    {
        this.backend = backend;
    }

    public override void OnOpened(CameraDevice camera) => backend.OnOpened(camera);

    public override void OnDisconnected(CameraDevice camera) => backend.OnDisconnected(camera);

    public override void OnError(CameraDevice camera, CameraError error) => backend.OnError(camera, error);
}
