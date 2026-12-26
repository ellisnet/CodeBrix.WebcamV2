using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>
/// Where a capture backend puts its pictures. For each picture the backend rents a buffer, writes I420 or I422 into
/// it, states its colour range and matrix, and delivers it. All calls come from the backend's one capture thread.
/// </summary>
internal interface ICaptureSink
{
    /// <summary>False while nobody wants frames; a backend may then skip decoding, but must keep the camera running.</summary>
    bool WantsFrames { get; }

    /// <summary>
    /// The cheapest layout for the current consumers, I420 or I422. A backend that can produce both follows it; one that
    /// has only one of them (a JPEG picture is what it is) delivers that.
    /// </summary>
    VideoPixelLayout PreferredLayout { get; }

    /// <summary>Takes a buffer, I420 or I422. The backend must then deliver it or release it.</summary>
    FrameBuffer RentFrame(VideoPixelLayout layout, int width, int height);

    /// <summary>Hands over a finished picture, and with it the backend's reference to the buffer.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="captureTime">When it was taken, on <see cref="WebcamClock"/>.</param>
    void Deliver(FrameBuffer frame, TimeSpan captureTime);

    /// <summary>
    /// Reports that the camera is gone or has failed, and that no more frames will come. The session disposes the backend
    /// afterwards, from another thread. Not to be called because of <see cref="IDisposable.Dispose"/>.
    /// </summary>
    void CaptureLost(WebcamException reason);
}
