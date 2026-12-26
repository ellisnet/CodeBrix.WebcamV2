using System;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>
/// One open camera on one platform. Creating it does nothing; <see cref="Start"/> opens the camera. Disposing it stops
/// the capture thread, waits for it, and closes the camera; it may be called more than once, also when Start failed,
/// and never from the capture thread.
/// </summary>
internal interface ICaptureBackend : IDisposable
{
    /// <summary>Opens the camera, sets the mode and begins delivering frames to the sink from a thread of its own.</summary>
    /// <returns>What the camera really agreed to.</returns>
    /// <exception cref="WebcamException">The camera cannot be opened or refuses the mode. Everything is closed again.</exception>
    CaptureFormat Start();
}
