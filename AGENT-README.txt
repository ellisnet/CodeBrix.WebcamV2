================================================================================
AGENT-README: CodeBrix.WebcamV2
A Guide for AI Coding Agents — CONSUMING the CodeBrix.WebcamV2.MitLicenseForever NuGet package
================================================================================

OVERVIEW
========
CodeBrix.WebcamV2 lists webcams and delivers their live video frames. One open
camera (a WebcamSession) serves any number of consumers at once: a preview, an
encoder, a photo, an image analysis. Each gets its own pixel layout and its own
queue, and none can hold up the camera or the others.

    WebcamDevices ─► WebcamDevice ─► WebcamSession ─┬─► WebcamFrameConsumer
      (find)          (describe)       (open)       ├─► WebcamFrameConsumer
                                                    └─► IVideoFrameSource

It runs on Windows, macOS and Linux. Android needs a companion package.

Target framework: .NET 10 or later. License: MIT.


INSTALLATION
============
    dotnet add package CodeBrix.WebcamV2.MitLicenseForever

Dependency: CodeBrix.VideoProcessing.Core.MitLicenseForever, for the frame types.
The package contains no native binaries.

Companion packages, always used in the same version as this one:

    CodeBrix.WebcamV2.Audio.MitLicenseForever      the camera's microphone
    CodeBrix.WebcamV2.Android.MitLicenseForever    cameras on Android; required
                                                   there, see its AGENT-README

Requirements by operating system:

    Linux     Motion JPEG modes need the system library TurboJPEG
              (sudo apt install libturbojpeg0). Without it those modes have
              IsAvailable = false. The user needs access to /dev/video*, on most
              systems through the group "video".
    macOS     The user must allow camera access. An application bundle needs
              NSCameraUsageDescription in its Info.plist.
    Windows   Camera access for desktop apps must be on in the privacy settings.
              While it is off, a camera has a single mode, which is not
              available and says why.
    Android   The application asks for the CAMERA permission.


KEY NAMESPACES / USINGS
=======================
    using CodeBrix.WebcamV2;                     // WebcamDevices, WebcamClock,
                                                 // WebcamException
    using CodeBrix.WebcamV2.Capture;             // WebcamSession, consumers, frames
    using CodeBrix.WebcamV2.Devices;             // WebcamDevice, modes, controls
    using CodeBrix.VideoProcessing.Core.Frames;  // VideoFrameData, VideoPixelLayout
    using CodeBrix.VideoProcessing.Core.Media;   // FrameRate, colour enums


CORE API REFERENCE
==================
FINDING CAMERAS
---------------
static class WebcamDevices
    Task<IReadOnlyList<WebcamDevice>> GetDevicesAsync(CancellationToken = default)
    Task<WebcamDevice> FindDeviceAsync(string id, CancellationToken = default)
        null when no camera with that id is connected.
    event EventHandler DevicesChanged
        Raised on a background thread a few seconds after a camera was plugged in
        or removed. The computer is watched only while there are handlers.

class WebcamDevice
    string Id                    stays the same after unplugging; save this one
    string Name
    WebcamHardwareInfo Hardware  VendorId, ProductId, SerialNumber, Location,
                                 DriverName; zero or empty when unknown
    IReadOnlyList<WebcamMode> Modes
    IReadOnlyList<WebcamControl> Controls
    WebcamMicrophone PairedMicrophone      null when there is none
    WebcamControl FindControl(WebcamControlKind kind)      or null

class WebcamMode
    WebcamPixelFormat Format, string FourCc, int Width, int Height,
    FrameRate FrameRate
    bool IsAvailable, string UnavailableReason
        A mode this computer cannot use is listed too, with the reason.

abstract class WebcamControl
    WebcamControlKind Kind, string Name, WebcamControlType Type
    int Minimum, Maximum, Step, DefaultValue
    int GetValue()          void SetValue(int value)
    bool SupportsAuto       bool GetAuto()       void SetAuto(bool enabled)
        Works before and while the camera is open. Failures throw
        WebcamException. Switch automatic mode off before setting a value.

OPENING A CAMERA
----------------
class WebcamSession : IDisposable, IAsyncDisposable
    static Task<WebcamSession> OpenAsync(WebcamDevice device,
        WebcamSessionOptions options = null, CancellationToken = default)
    WebcamDevice Device, WebcamMode Mode
    VideoSourceInfo SourceInfo
    bool IsConnected
    WebcamFrameConsumer AddConsumer(WebcamConsumerOptions options = null)
    IVideoFrameSource CreateFrameSource(WebcamConsumerOptions options = null)
    void SetOverlay(WebcamOverlay overlay)      void ClearOverlay()
    Task<VideoFrameData> CapturePhotoAsync(
        VideoPixelLayout layout = VideoPixelLayout.Bgra,
        bool includeOverlay = true, CancellationToken = default)
    event EventHandler<WebcamDisconnectedEventArgs> Disconnected
        Reason (a WebcamException) and WillReconnect
    event EventHandler Reconnected

class WebcamSessionOptions
    WebcamMode Mode              one exact mode; null = choose by the next three
    int Width, int Height, FrameRate FrameRate      0 / unspecified = no preference
    bool HoldFrameRate = true    keep the rate in low light instead of slowing down
    FrameRate ConstantFrameRate  repeat or drop frames to an exact rate; unspecified
                                 (default) = deliver frames as they come
    bool AutoReconnect = true

    With nothing set the session aims for 1280x720 at 30 frames per second. The
    nearest size wins, then a sufficient frame rate, then uncompressed over
    Motion JPEG.

RECEIVING FRAMES
----------------
class WebcamConsumerOptions
    VideoPixelLayout Layout = I420      I420, Nv12, I422, Rgba or Bgra
    VideoColorRange ColorRange          unspecified = as the camera sends it
    VideoColorMatrix ColorMatrix        Bt601, Bt709, or unspecified = as sent
    bool IncludeOverlay = true
    int QueueDepth = 1                  1 to MaxQueueDepth; oldest dropped first
    Action<WebcamFrame> OnFrame         null = read from the consumer

class WebcamFrameConsumer : IDisposable
    bool TryRead(out WebcamFrame frame)
    WebcamFrame Read(CancellationToken = default)
    ValueTask<WebcamFrame> ReadAsync(CancellationToken = default)
        null = no more frames will come. Not allowed when OnFrame is set.
    VideoSourceInfo Info, long DroppedFrames, bool IsCompleted
    Exception LastCallbackError

class WebcamFrame : IDisposable
    VideoFrameData Frame         Y, U, V, UV, Rgba or Bgra planes; each has Data,
                                 Stride, RowLength, Rows and GetRow(int)
    TimeSpan CaptureTime         on WebcamClock, always increasing
    long Sequence                gaps are frames this consumer was too slow for
    Frame.Timestamp counts from the session's first frame.

class WebcamOverlay
    WebcamOverlay(ReadOnlySpan<byte> pixels, int width, int height,
                  VideoPixelLayout layout = VideoPixelLayout.Bgra, int stride = 0)
        Bgra or Rgba with STRAIGHT alpha, exactly as large as the frames. The
        pixels are copied.

static class WebcamClock
    TimeSpan Now
    TimeSpan FromStopwatchTicks(long stopwatchTicks)
        The clock of all capture times: Stopwatch time as a TimeSpan.

ERRORS. Everything that goes wrong with a camera is a WebcamException with a
message fit for a user: in use by another program, no permission, unplugged.
Wrong arguments throw the usual argument exceptions, and members of a closed
session ObjectDisposedException. A camera on an unsupported system, or on Android
without the companion package, throws PlatformNotSupportedException.

THREADS. All members may be used from any thread. OnFrame runs on a thread of its
own per consumer; the events run on background threads.


COMPLETE EXAMPLES
=================
Read frames:

    IReadOnlyList<WebcamDevice> cameras = await WebcamDevices.GetDevicesAsync();
    await using WebcamSession session = await WebcamSession.OpenAsync(
        cameras[0], new WebcamSessionOptions { Width = 1920, Height = 1080 });
    using WebcamFrameConsumer consumer = session.AddConsumer();
    for (int i = 0; i < 300; i++)
    {
        using WebcamFrame frame = await consumer.ReadAsync();
        if (frame == null) break;
        ReadOnlySpan<byte> firstRow = frame.Frame.Y.GetRow(0);
    }

Preview by callback:

    using WebcamFrameConsumer preview = session.AddConsumer(new WebcamConsumerOptions
    {
        Layout = VideoPixelLayout.Bgra,
        OnFrame = frame => frame.Frame.Bgra.CopyTo(previewPixels)
    });

Frames for a video encoder. Many cameras send full range, while players expect
limited range. The matrix depends on the codec: VP8 always means BT.601; for
others BT.709 is usual for HD, and the encoder has to be told the same:

    using WebcamFrameConsumer forEncoder = session.AddConsumer(new WebcamConsumerOptions
    {
        ColorMatrix = VideoColorMatrix.Bt601,
        ColorRange = VideoColorRange.Limited,
        QueueDepth = 3
    });

A half transparent red bar over the picture:

    int width = session.SourceInfo.Width, height = session.SourceInfo.Height;
    var pixels = new byte[4 * width * height];          // fully transparent
    for (int i = 0; i < 4 * width * 40; i += 4)
    {
        pixels[i + 2] = 255;                            // B, G, R, A
        pixels[i + 3] = 128;
    }

    session.SetOverlay(new WebcamOverlay(pixels, width, height));

Set the focus by hand:

    WebcamControl focus = session.Device.FindControl(WebcamControlKind.Focus);
    if (focus != null)
    {
        if (focus.SupportsAuto) focus.SetAuto(false);
        focus.SetValue(focus.Minimum);
    }


MINIMUM VIABLE PROJECT TEMPLATE
===============================
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <OutputType>Exe</OutputType>
        <TargetFramework>net10.0</TargetFramework>
      </PropertyGroup>
    </Project>

then: dotnet add package CodeBrix.WebcamV2.MitLicenseForever


PERFORMANCE TIPS
================
- Ask for the layout you need instead of converting yourself. Consumers with the
  same wishes share one conversion.
- I420 is the cheapest layout, and the one most encoders want.
- Leave QueueDepth at 1 for a preview. Give an encoder 2 to 4, so that a short
  delay does not cost a frame.
- While there are no consumers, frames are not converted, and except for Motion
  JPEG on Windows not even decoded.
- Replacing an overlay costs one conversion of its visible pixels in the call to
  SetOverlay; drawing it costs little when most of it is transparent.


COMMON PITFALLS TO AVOID
========================
- Not disposing frames. Each holds pooled memory; without Dispose new memory is
  allocated for every picture. OnFrame disposes its frame by itself.
- Using a frame after disposing it, or after OnFrame returned. Its memory already
  holds another picture. Use frame.Frame.Copy() to keep one.
- Assuming that rows follow each other without gaps. Use Stride or GetRow.
- An overlay with premultiplied alpha: its edges come out dark. Convert to
  straight alpha first.
- An overlay of another size than the frames throws. Take the size from
  session.SourceInfo.
- Calling session.Dispose() from OnFrame or an event handler: it waits for the
  very thread that calls it. Call DisposeAsync() there without waiting.
- Using the frame count as time. Cameras do not keep their nominal rate exactly;
  use CaptureTime, or set ConstantFrameRate.
- Opening a camera twice. Most systems refuse; add a consumer instead.


WHAT THIS PACKAGE DOES NOT DO
=============================
- It does not encode, record files or stream; it hands frames to code that does.
- It does not scale, crop or rotate.
- It does not decode H.264 camera modes; they are listed as unavailable.
- It does not ask the user for permission on Android; the application does.


WORKING EXAMPLES ON GITHUB
==========================
https://github.com/ellisnet/CodeBrix.WebcamV2/tree/main/tests/CodeBrix.WebcamV2.Tests
    Capture/WebcamSessionTests.cs     opening, reading, photos, reconnecting
    Pipeline/FramePipelineTests.cs    several consumers, layouts, overlay, drops
    Capture/OptionsTests.cs           what the options refuse
    LiveCameraTests.cs                a real camera from start to end


QUICK REFERENCE CARD
====================
    list cameras            await WebcamDevices.GetDevicesAsync()
    remember a camera       device.Id, later WebcamDevices.FindDeviceAsync(id)
    open                    await WebcamSession.OpenAsync(device, options)
    frames by callback      session.AddConsumer(new() { OnFrame = ... })
    frames by reading       session.AddConsumer().ReadAsync()
    frames for an encoder   Layout I420, Limited, and Bt601 (VP8) or Bt709
    frame source            session.CreateFrameSource()
    draw over the picture   session.SetOverlay(new WebcamOverlay(...))
    photo                   await session.CapturePhotoAsync()
    brightness, focus ...   device.FindControl(WebcamControlKind.Focus)
    time now                WebcamClock.Now
    unplugged / back        session.Disconnected / session.Reconnected
