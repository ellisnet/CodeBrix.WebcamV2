using System.Collections.Generic;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// The control values the app has chosen for one camera. Camera2 has no settings outside a running capture, so they are
/// kept here, sent to the camera while it is open, and sent again whenever it is opened.
/// </summary>
internal sealed class Camera2Settings
{
    private readonly object gate = new object();
    private readonly Dictionary<WebcamControlKind, int> values = [];
    private Camera2CaptureBackend user;

    /// <summary>
    /// Makes a backend the one user of the camera. Returns false when there is another: Android would let the second one in
    /// and throw the first one out, and two sessions that reconnect would do that to each other forever.
    /// </summary>
    public bool TryAttach(Camera2CaptureBackend backend)
    {
        lock (gate)
        {
            if (user != null && user != backend) return false;
            user = backend;
            return true;
        }
    }

    public void Detach(Camera2CaptureBackend backend)
    {
        lock (gate)
        {
            if (user == backend) user = null;
        }
    }

    /// <summary>The value the app has set, or null when it has not.</summary>
    public int? Get(WebcamControlKind kind)
    {
        lock (gate) return values.TryGetValue(kind, out int value) ? value : null;
    }

    public void Set(WebcamControlKind kind, int value)
    {
        Camera2CaptureBackend open;
        lock (gate)
        {
            values[kind] = value;
            open = user;
        }

        // Outside the lock, because the backend reads the values under a lock of its own.
        open?.ApplySettings();
    }
}
