using System;
using System.Diagnostics;
using CodeBrix.Audio.Engine.Abstracts.Devices;
using CodeBrix.Audio.Engine.Enums;
using CodeBrix.Audio.Engine.Structs;

namespace CodeBrix.WebcamV2.Audio.Tests;

/// <summary>A recording device whose sound comes from the test.</summary>
internal sealed class FakeCaptureDevice(int channels = 1) : AudioCaptureDevice(null, Describe(channels), null)
{
    private readonly long start = Stopwatch.GetTimestamp();
    private long frames;

    public override void Start() => IsRunning = true;

    public override void Stop() => IsRunning = false;

    public override void Dispose() => IsDisposed = true;

    /// <summary>Delivers 10 ms of sound with a constant value, on time.</summary>
    public void Send(float value)
    {
        var samples = new float[480 * Format.Channels];
        Array.Fill(samples, value);
        frames += 480;
        InvokeOnAudioProcessed(samples, start + frames * Stopwatch.Frequency / Format.SampleRate);
    }

    private static AudioFormat Describe(int channels) => new AudioFormat
    {
        Format = SampleFormat.F32,
        Channels = channels,
        Layout = AudioFormat.GetLayoutFromChannels(channels),
        SampleRate = 48000
    };
}
