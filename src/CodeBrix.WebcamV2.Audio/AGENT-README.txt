================================================================================
AGENT-README: CodeBrix.WebcamV2.Audio
A Guide for AI Coding Agents — CONSUMING the CodeBrix.WebcamV2.Audio.MitLicenseForever NuGet package
================================================================================

OVERVIEW
========
CodeBrix.WebcamV2.Audio records from the microphone that belongs to a webcam. It
finds the matching recording device and delivers interleaved float samples whose
capture times are on WebcamClock, the clock that also stamps the video frames of
CodeBrix.WebcamV2, so that sound and picture can be kept together.

Target framework: .NET 10 or later. License: MIT.


INSTALLATION
============
    dotnet add package CodeBrix.WebcamV2.Audio.MitLicenseForever

It depends on CodeBrix.WebcamV2.MitLicenseForever and on
CodeBrix.Audio.Core.MitLicenseForever. The APPLICATION also adds the audio engine
for its platform:

    CodeBrix.Audio.MitLicenseForever                  Windows, macOS, Linux
    CodeBrix.Audio.Android.ApacheLicenseForever       Android

Android applications and macOS bundles need permission to use the microphone as
well as the camera.


KEY NAMESPACES / USINGS
=======================
    using CodeBrix.WebcamV2;                          // WebcamDevices, WebcamClock
    using CodeBrix.WebcamV2.Audio;                    // everything in this package
    using CodeBrix.WebcamV2.Devices;                  // WebcamDevice
    using CodeBrix.Audio.Engine.Backends.MiniAudio;   // MiniAudioEngine (desktop)


CORE API REFERENCE
==================
WebcamMicrophoneCapture : IDisposable
    static WebcamMicrophoneCapture Open(AudioEngine engine, WebcamDevice camera,
                                        WebcamMicrophoneOptions options = null)
    static WebcamMicrophoneCapture Open(AudioEngine engine, DeviceInfo microphone,
                                        WebcamMicrophoneOptions options = null)
        Starts recording. Throws WebcamException when the camera has no
        microphone that can be found, or it cannot be opened.
    bool TryRead(out WebcamAudioBlock block)
    WebcamAudioBlock Read(CancellationToken cancellationToken = default)
    ValueTask<WebcamAudioBlock> ReadAsync(CancellationToken cancellationToken = default)
        Not allowed when OnAudio is set. Read and ReadAsync return null once the
        recording has been disposed.
    int SampleRate, int Channels
    long DroppedBlocks           blocks lost because the program was too slow
    bool IsReceiving             false about a second after sound stops arriving
    Exception LastCallbackError  the last exception thrown by OnAudio, or null

WebcamMicrophoneOptions
    int SampleRate = 48000       8000 to 192000; the engine converts
    int Channels = 1             1 or 2; the engine mixes
    TimeSpan MaxDelay = 1 s      how much sound may wait before the oldest is lost
    Action<WebcamAudioBlock> OnAudio
                                 called on a thread of its own, one block at a time

WebcamAudioBlock : IDisposable
    ReadOnlyMemory<float> Samples   -1 to 1, channels interleaved
    int Channels
    TimeSpan CaptureTime            of the first sample, on WebcamClock
    TimeSpan Duration
    bool IsDiscontinuity            the first block, or sound was lost before it
    double? DriftPpm                how much the microphone's clock runs fast, in
                                    millionths; null for about the first minute

WebcamMicrophones
    static DeviceInfo? Find(AudioEngine engine, WebcamDevice device)
        The recording device built into a camera, or null.


COMPLETE EXAMPLES
=================
Record ten seconds and print the level:

    using var engine = new MiniAudioEngine();
    WebcamDevice camera = (await WebcamDevices.GetDevicesAsync())[0];
    using WebcamMicrophoneCapture microphone = WebcamMicrophoneCapture.Open(engine, camera);
    TimeSpan end = WebcamClock.Now + TimeSpan.FromSeconds(10);
    while (WebcamClock.Now < end)
    {
        using WebcamAudioBlock block = await microphone.ReadAsync();
        float peak = 0;
        foreach (float sample in block.Samples.Span) peak = Math.Max(peak, Math.Abs(sample));
        Console.WriteLine($"{block.CaptureTime}: {peak:0.000}");
    }

Open the recording again after the camera was unplugged:

    session.Reconnected += (_, _) =>
    {
        microphone.Dispose();
        microphone = WebcamMicrophoneCapture.Open(engine, camera, options);
    };


MINIMUM VIABLE PROJECT TEMPLATE
===============================
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <OutputType>Exe</OutputType>
        <TargetFramework>net10.0</TargetFramework>
      </PropertyGroup>
    </Project>

then: dotnet add package CodeBrix.WebcamV2.Audio.MitLicenseForever
      dotnet add package CodeBrix.Audio.MitLicenseForever


PERFORMANCE TIPS
================
- Mono at 48000 samples per second is what speech encoders want; leave the
  defaults unless there is a reason.
- Encoding inside OnAudio is fine. The callback has its own thread, and up to
  MaxDelay of sound waits while it is busy.


COMMON PITFALLS TO AVOID
========================
- Forgetting to dispose blocks. Their memory is pooled. OnAudio disposes its
  block by itself; the read methods leave it to you.
- Keeping Samples after the block was disposed. Copy what you need.
- Disposing the audio engine before the recording. Dispose the recording first.
- Expecting the recording to come back by itself after unplugging. The camera
  session does; the recording has to be opened again (see the example).
- Ignoring DriftPpm in long recordings. A microphone's clock is off by some tens
  of millionths, which adds up to seconds per day. Place sound by CaptureTime,
  and correct for the drift where sound and picture are combined.


WHAT THIS PACKAGE DOES NOT DO
=============================
- It does not encode, write files, play sound or change the volume.
- It does not correct clock drift; it measures and reports it.
- It contains no audio engine; the application chooses one.


WORKING EXAMPLES ON GITHUB
==========================
https://github.com/ellisnet/CodeBrix.WebcamV2/tree/main/tests/CodeBrix.WebcamV2.Audio.Tests
    WebcamMicrophoneCaptureTests.cs    reading, callbacks, lost sound, closing
    WebcamMicrophonesTests.cs          how a camera's microphone is found


QUICK REFERENCE CARD
====================
    find the microphone     WebcamMicrophones.Find(engine, camera)
    record from it          WebcamMicrophoneCapture.Open(engine, camera, options)
    get sound               options.OnAudio, or Read / ReadAsync / TryRead
    line up with video      block.CaptureTime and frame.CaptureTime, same clock
    still working?          microphone.IsReceiving
