using System;

namespace CodeBrix.WebcamV2.Audio;

/// <summary>How to record from a microphone. The defaults suit speech and live streaming.</summary>
public sealed class WebcamMicrophoneOptions
{
    /// <summary>The number of samples per second, 48000 by default. The audio engine converts when the microphone runs at another rate.</summary>
    public int SampleRate { get; set; } = 48000;

    /// <summary>The number of channels: 1 (the default) or 2. The audio engine mixes when the microphone has another number.</summary>
    public int Channels { get; set; } = 1;

    /// <summary>
    /// How much sound may wait for this program, one second by default. When it is exceeded the oldest blocks are dropped
    /// and the next one is marked with <see cref="WebcamAudioBlock.IsDiscontinuity"/>.
    /// </summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Called with every block, one at a time, on a thread of its own, so it may take a moment. The block is disposed when
    /// the call returns. Leave it null to read blocks from the <see cref="WebcamMicrophoneCapture"/> instead.
    /// </summary>
    public Action<WebcamAudioBlock> OnAudio { get; set; }

    internal WebcamMicrophoneOptions Clone() => (WebcamMicrophoneOptions)MemberwiseClone();

    internal void Validate()
    {
        if (SampleRate < 8000 || SampleRate > 192000) throw new ArgumentOutOfRangeException(nameof(SampleRate), SampleRate, "The sample rate is 8000 to 192000.");
        if (Channels is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(Channels), Channels, "The number of channels is 1 or 2.");
        if (MaxDelay <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(MaxDelay), MaxDelay, "The delay must be positive.");
    }
}
