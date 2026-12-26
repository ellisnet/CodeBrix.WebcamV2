using Android.Hardware.Camera2;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Passes on whether the camera accepted the size and format.</summary>
internal sealed class SessionStateCallback : CameraCaptureSession.StateCallback
{
    private readonly Camera2CaptureBackend backend;

    public SessionStateCallback(Camera2CaptureBackend backend)
    {
        this.backend = backend;
    }

    public override void OnConfigured(CameraCaptureSession session) => backend.OnConfigured(session);

    public override void OnConfigureFailed(CameraCaptureSession session) => backend.OnConfigureFailed();
}
