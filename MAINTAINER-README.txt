================================================================================
MAINTAINER-README: CodeBrix.WebcamV2
Notes for people and agents MAINTAINING this repository - not for package
consumers
================================================================================

If you are CONSUMING a NuGet package, stop reading and open the AGENT-README file
that README-INDEX.txt names for it. Everything below is about the repository
itself.

PURPOSE AND SCOPE
=================
Three packages, all under the MIT License:

    CodeBrix.WebcamV2.MitLicenseForever           src/CodeBrix.WebcamV2
    CodeBrix.WebcamV2.Audio.MitLicenseForever     src/CodeBrix.WebcamV2.Audio
    CodeBrix.WebcamV2.Android.MitLicenseForever   src/CodeBrix.WebcamV2.Android

Encoding, recording and streaming are out of scope; other packages consume the
frames.


REPOSITORY LAYOUT
=================
    src/CodeBrix.WebcamV2/
        WebcamDevices, WebcamClock, WebcamException
        Capture/              sessions, consumers, frames, overlays, options
        Devices/              what a camera is and can do
        Internal/             the seam between the platforms and the rest:
                              WebcamPlatform, ICaptureBackend, ICaptureSink
        Internal/Pipeline/    pooled frame buffers and the distribution of frames
        Internal/Pixels/      conversions and the overlay
        Internal/Linux/       Video4Linux and TurboJPEG
        Internal/Windows/     Media Foundation, called through COM method tables
        Internal/Darwin/      AVFoundation
    src/CodeBrix.WebcamV2.Audio/      the camera's microphone, over CodeBrix.Audio
    src/CodeBrix.WebcamV2.Android/    Camera2; targets net11.0-android37.1
    tests/                            one test project per net10.0 package
    CodeBrix.WebcamV2.slnx            Solution Items: .gitignore, AGENT-README.txt,
                                      EXTRAS-README.txt, global.json,
                                      icon-codebrix-128.png, LICENSE,
                                      MAINTAINER-README.txt, README-INDEX.txt,
                                      README.md, THIRD-PARTY-NOTICES.txt
    global.json                       selects the Microsoft.Testing.Platform test
                                      runner; pins no SDK, because the Android
                                      project needs a newer one than .NET 10


BUILDING
========
    dotnet build --configuration Release CodeBrix.WebcamV2.slnx

The build must be free of warnings. GenerateDocumentationFile is on, so CS1591 is
fixed by writing the doc comment, never with NoWarn.

One build of the solution produces all three packages. The Android project targets
net11.0-android37.1, so the build needs the .NET 11 SDK with the android workload,
an Android SDK and a JDK 21; the same SDK builds the net10.0 projects. Never pin
the .NET 10 SDK in global.json: the Android project could not be built any more.


TESTING
=======
xUnit v3 + SilverAssertions. The test runner IS Microsoft.Testing.Platform,
selected by global.json - do not delete it; without it `dotnet test` falls back to
the VSTest bridge, which fails on the .NET 10 SDK.

    dotnet test --solution CodeBrix.WebcamV2.slnx

If it reports zero tests, run a test assembly directly:

    dotnet tests/CodeBrix.WebcamV2.Tests/bin/Debug/net10.0/CodeBrix.WebcamV2.Tests.dll

Tests use a simulated camera (FakeWebcamPlatform.cs) and generated pictures. The
conversions are compared with exact arithmetic, for sizes that reach both the
vector code and the code for the rest of a row. The parts of the Android package
that do not use Android types are compiled into the test project as linked files.

Tests with a real camera switch it on, so they run only when CODEBRIX_WEBCAM_TEST
is set to (a part of) its name:

    CODEBRIX_WEBCAM_TEST=C922 dotnet test --solution CodeBrix.WebcamV2.slnx

No coverage collector is referenced.


PACKAGING / PUBLISHING
======================
Every build writes the packages. Versions come from the date-stamped block in each
csproj. A package contains the assembly, its XML documentation, the icon,
README.md, its AGENT-README.txt and THIRD-PARTY-NOTICES.txt.

All packages of this repository are published together, from one build of the
solution. The Android package uses the internals of the main one and therefore
depends on exactly the version it was built with (target PinWebcamV2ToExactVersion
in its csproj). Before publishing, check that the version it asks for is the
version of the CodeBrix.WebcamV2 package beside it. Jeremy publishes.


CODING CONVENTIONS
==================
- File layout: usings at the top (System.* first, alphabetical), one blank line,
  file-scoped namespace, one blank line, the type. No global usings, no
  ImplicitUsings, no #nullable, no `?` on reference types, no `!`.
- Folder = namespace. Nothing under Internal/ is public; a test checks it.
- XML doc comments on every public member; no NoWarn.
- Native calls use LibraryImport or function pointers with blittable types.
- Platforms are tested by name (OperatingSystem.IsLinux() is false on Android).
- Tests: <Class>Tests.cs, snake_case descriptions, //Arrange //Act //Assert,
  expression-bodied single-statement tests, SilverAssertions fluent style.


PROVENANCE / VENDORED SOURCES
=============================
None.


NOTES
=====
THE SEAM. A platform implements WebcamPlatform and ICaptureBackend; everything
else is shared. A backend owns one capture thread. It rents an I420 or I422 buffer
from the sink, writes the picture straight into it, states range and matrix, and
delivers it. It must keep the camera running, but may skip decoding, while
WantsFrames is false.

BUFFERS. FrameBuffer is reference counted: whoever holds a reference releases it
exactly once. The pipeline draws the overlay into the camera's own buffer when
nobody else has it yet, and makes a clean copy only when both kinds of consumer
exist. Versions of a picture (layout, overlay, colours) are made once per frame,
on the capture thread.

COLOURS. Motion JPEG is full-range BT.601. Uncompressed USB video is limited-range
BT.601 unless the driver says otherwise. The overlay is converted to the camera's
colours once, and blended in YUV.

WINDOWS. COM objects are called through their method tables, which survives
trimming and AOT; only the reader's callback is a generated COM interface. The
source reader runs asynchronously, so that stopping and the limit on silence work
when a camera hangs. Everything that touches COM runs in the multithreaded
apartment (MtaThread). While a camera streams, its controls go through the
streaming source, because a second opening can be refused. Motion JPEG is decoded
by the reader before the library sees the picture. When the privacy settings block
cameras, they are still listed, with one unavailable mode that says why.

MACOS. The device's configuration lock is held from choosing the format until the
session runs, or the session picks a format of its own. Frame durations must be
the camera's own values: any other raises an Objective-C exception, which ends the
process. Loss and silence are checked on the capture queue twice a second.

LINUX. Capture times are the driver's monotonic timestamps, which is the clock
Stopwatch uses. HoldFrameRate switches off the control "exposure, auto priority"
and restores it when the camera is closed. Camera ids are the udev links under
/dev/v4l/by-id, or by-path for cameras without a serial number. Many cameras leave
the Huffman tables out of their JPEG pictures; TurboJPEG fills in the standard
ones, and a test makes sure of it.
