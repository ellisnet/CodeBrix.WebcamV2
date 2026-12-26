# CodeBrix.WebcamV2

A fully managed, cross-platform webcam library for .NET: it lists cameras, their modes and controls, and delivers live video frames to any number of consumers at once, each in the pixel layout it asks for. CodeBrix.WebcamV2 is provided as a .NET 10 library and associated `CodeBrix.WebcamV2.MitLicenseForever` NuGet package.

CodeBrix.WebcamV2 supports applications and assemblies that target Microsoft .NET version 10.0 and later.
Microsoft .NET version 10.0 is a Long-Term Supported (LTS) version of .NET, and was released on Nov 11, 2025; and will be actively supported by Microsoft until Nov 14, 2028.
Please update your C#/.NET code and projects to the latest LTS version of Microsoft .NET.

## Installation

```
dotnet add package CodeBrix.WebcamV2.MitLicenseForever
```

Note that the NuGet package ID and the namespace are different - there is no package named plain `CodeBrix.WebcamV2`:

* NuGet package ID: `CodeBrix.WebcamV2.MitLicenseForever`
* Assembly and primary namespace: `CodeBrix.WebcamV2` - i.e. `using CodeBrix.WebcamV2;`

Two companion packages add to it, and are published together with it:

* `CodeBrix.WebcamV2.Audio.MitLicenseForever` records from the microphone that belongs to a camera, stamped on the same clock as the pictures.
* `CodeBrix.WebcamV2.Android.MitLicenseForever` adds the cameras of Android devices. Android applications need it.

XML documentation (IntelliSense) ships alongside the assemblies.

The package depends on `CodeBrix.VideoProcessing.Core.MitLicenseForever`, which defines the frame types, and contains no native binaries.

## CodeBrix.WebcamV2 supports:

* Windows, macOS and Linux with one package, and Android with a companion package
* Listing cameras with their sizes, frame rates, controls, USB identity and built-in microphone
* An id for each camera that stays the same when it is unplugged and plugged in again
* Any number of consumers per camera, by callback, blocking read, `await`, or as an `IVideoFrameSource`
* I420, NV12, I422, RGBA and BGRA frames, with conversion between BT.601 and BT.709 and between full and limited range
* Consumers that cannot hold up the camera or each other: a slow one gets fewer frames, never old ones
* A transparent overlay drawn over the frames, with a choice per consumer
* Photos, capture times on one common clock, an optional constant frame rate, and a steady frame rate in low light
* Automatic reconnection when a camera comes back after being unplugged

## Requirements

Most cameras send their larger sizes as Motion JPEG. Windows, macOS and Android decode it themselves. On Linux the library uses the system's TurboJPEG library, which many desktops already have:

```
sudo apt install libturbojpeg0
```

Without it, a camera's uncompressed modes still work, and the other modes are listed with the reason why they are not available. The user also needs access to the camera, which on most Linux systems means belonging to the group `video`.

On macOS and Android the user must allow the application to use the camera. A macOS application bundle needs an `NSCameraUsageDescription` entry; an Android application needs the `CAMERA` permission.

## Sample Code

### Open a camera and read frames

```csharp
using CodeBrix.WebcamV2;
using CodeBrix.WebcamV2.Capture;

var cameras = await WebcamDevices.GetDevicesAsync();
await using WebcamSession session = await WebcamSession.OpenAsync(cameras[0]);
using WebcamFrameConsumer consumer = session.AddConsumer();

for (int i = 0; i < 100; i++)
{
    using WebcamFrame frame = await consumer.ReadAsync();
    if (frame == null) break;
    Console.WriteLine($"{frame.CaptureTime}: {frame.Frame.Width}x{frame.Frame.Height}");
}
```

### Show a preview and feed an encoder at the same time

```csharp
using WebcamFrameConsumer preview = session.AddConsumer(new WebcamConsumerOptions
{
    Layout = VideoPixelLayout.Bgra,
    OnFrame = frame => Draw(frame.Frame.Bgra)
});

using WebcamFrameConsumer forEncoder = session.AddConsumer(new WebcamConsumerOptions
{
    Layout = VideoPixelLayout.I420,
    ColorMatrix = VideoColorMatrix.Bt601,        // what VP8 expects; Bt709 is usual for HD in other codecs
    ColorRange = VideoColorRange.Limited
});
```

### Take a photo

```csharp
VideoFrameData photo = await session.CapturePhotoAsync(VideoPixelLayout.Rgba);
```

## Documentation

The NuGet package includes `AGENT-README.txt`, a complete API reference and usage guide written for AI coding agents - point your agent at that file when it is writing code against this library.

Additional sample code and usage examples are available in the `CodeBrix.WebcamV2.Tests` project:
https://github.com/ellisnet/CodeBrix.WebcamV2/tree/main/tests/CodeBrix.WebcamV2.Tests

## License

CodeBrix.WebcamV2 is licensed under the MIT License - see the
[LICENSE](https://github.com/ellisnet/CodeBrix.WebcamV2/blob/main/LICENSE) file.

For licensing and provenance information about the open source code included in
this package, see [THIRD-PARTY-NOTICES.txt](https://github.com/ellisnet/CodeBrix.WebcamV2/blob/main/THIRD-PARTY-NOTICES.txt).
