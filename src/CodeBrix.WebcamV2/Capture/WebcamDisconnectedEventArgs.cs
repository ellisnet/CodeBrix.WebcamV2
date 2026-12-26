using System;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>Describes why a session lost its camera.</summary>
public sealed class WebcamDisconnectedEventArgs : EventArgs
{
    internal WebcamDisconnectedEventArgs(WebcamException reason, bool willReconnect)
    {
        Reason = reason;
        WillReconnect = willReconnect;
    }

    /// <summary>What happened, for example that the camera was unplugged.</summary>
    public WebcamException Reason { get; }

    /// <summary>
    /// True when the session now waits for the camera and opens it again by itself; false when the session is over and
    /// its consumers have ended.
    /// </summary>
    public bool WillReconnect { get; }
}
