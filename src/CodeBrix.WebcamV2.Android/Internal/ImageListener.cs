using Android.Media;
using Java.Lang;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Passes on that a picture is waiting.</summary>
internal sealed class ImageListener : Object, ImageReader.IOnImageAvailableListener
{
    private readonly Camera2CaptureBackend backend;

    public ImageListener(Camera2CaptureBackend backend)
    {
        this.backend = backend;
    }

    public void OnImageAvailable(ImageReader reader) => backend.OnImageAvailable(reader);
}
