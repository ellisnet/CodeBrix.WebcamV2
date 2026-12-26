using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using CodeBrix.Audio.Engine.Abstracts;
using CodeBrix.Audio.Engine.Abstracts.Devices;
using CodeBrix.Audio.Engine.Enums;
using CodeBrix.Audio.Engine.Structs;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Audio;

/// <summary>
/// Records from a microphone and stamps the sound on the clock of the video frames. Read blocks with
/// <see cref="TryRead"/>, <see cref="Read"/> or <see cref="ReadAsync"/>, unless
/// <see cref="WebcamMicrophoneOptions.OnAudio"/> is set. Dispose it to stop recording.
/// </summary>
/// <remarks>
/// The application creates the audio engine, from CodeBrix.Audio on a desktop or its Android counterpart, keeps it alive
/// as long as the recording, and disposes it afterwards. A recording does not come back by itself when the camera was
/// unplugged: when the camera session reports that it has reconnected, dispose the recording and open a new one.
/// </remarks>
public sealed class WebcamMicrophoneCapture : IDisposable
{
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(1);

    private readonly AudioCaptureDevice device;
    private readonly Channel<WebcamAudioBlock> queue;
    private readonly Action<WebcamAudioBlock> onAudio;
    private readonly Thread worker;
    private readonly long maxQueuedTicks;
    private long queuedTicks;
    private long droppedBlocks;
    private long lastArrival;
    private int lossPending;
    private int disposed;

    internal WebcamMicrophoneCapture(AudioCaptureDevice device, WebcamMicrophoneOptions options)
    {
        this.device = device;
        onAudio = options.OnAudio;
        maxQueuedTicks = options.MaxDelay.Ticks;
        queue = Channel.CreateUnbounded<WebcamAudioBlock>(new UnboundedChannelOptions { SingleWriter = true });
        device.OnAudioCaptured += OnCaptured;
        if (onAudio == null) return;
        worker = new Thread(DeliverToCallback) { IsBackground = true, Name = "Webcam microphone" };
        worker.Start();
    }

    /// <summary>The sample rate of the blocks.</summary>
    public int SampleRate => device.Format.SampleRate;

    /// <summary>The number of channels of the blocks.</summary>
    public int Channels => device.Format.Channels;

    /// <summary>How many blocks were dropped because this program was too slow.</summary>
    public long DroppedBlocks => Interlocked.Read(ref droppedBlocks);

    /// <summary>
    /// True while sound arrives. It turns false about a second after the microphone was unplugged or stopped working.
    /// Silence in the room still counts as sound.
    /// </summary>
    public bool IsReceiving
    {
        get
        {
            long last = Interlocked.Read(ref lastArrival);
            return last != 0 && Volatile.Read(ref disposed) == 0 && Stopwatch.GetElapsedTime(last) < SilenceLimit;
        }
    }

    /// <summary>
    /// The last exception that <see cref="WebcamMicrophoneOptions.OnAudio"/> threw, or null. Such an exception does not end
    /// the recording.
    /// </summary>
    public Exception LastCallbackError { get; private set; }

    /// <summary>Starts recording from the microphone built into a camera.</summary>
    /// <param name="engine">The application's audio engine.</param>
    /// <param name="camera">The camera, from <see cref="WebcamDevices"/>.</param>
    /// <param name="options">How to record; null for the defaults.</param>
    /// <returns>The running recording.</returns>
    /// <exception cref="WebcamException">The camera has no microphone that can be found, or it cannot be opened.</exception>
    public static WebcamMicrophoneCapture Open(AudioEngine engine, WebcamDevice camera, WebcamMicrophoneOptions options = null)
    {
        DeviceInfo? microphone = WebcamMicrophones.Find(engine, camera);
        if (microphone == null) throw new WebcamException($"No microphone was found that belongs to the camera '{camera.Name}'.");
        return Open(engine, microphone.Value, options);
    }

    /// <summary>Starts recording from any recording device, for example a separate microphone next to the camera.</summary>
    /// <param name="engine">The application's audio engine.</param>
    /// <param name="microphone">The device, from the engine's list of recording devices.</param>
    /// <param name="options">How to record; null for the defaults.</param>
    /// <returns>The running recording.</returns>
    /// <exception cref="WebcamException">The device cannot be opened.</exception>
    public static WebcamMicrophoneCapture Open(AudioEngine engine, DeviceInfo microphone, WebcamMicrophoneOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        options = options?.Clone() ?? new WebcamMicrophoneOptions();
        options.Validate();
        var format = new AudioFormat
        {
            Format = SampleFormat.F32,
            Channels = options.Channels,
            Layout = AudioFormat.GetLayoutFromChannels(options.Channels),
            SampleRate = options.SampleRate
        };

        AudioCaptureDevice device = null;
        WebcamMicrophoneCapture capture = null;
        try
        {
            device = engine.InitializeCaptureDevice(microphone, format);
            capture = new WebcamMicrophoneCapture(device, options);
            device.Start();
            return capture;
        }
        catch (Exception error)
        {
            if (capture != null) capture.Dispose();
            else device?.Dispose();
            throw new WebcamException($"The microphone '{microphone.Name}' could not be opened.", error);
        }
    }

    /// <summary>Takes a block if one is waiting.</summary>
    /// <param name="block">The block, to be disposed by the caller; null when none is waiting.</param>
    /// <returns>True when a block was taken.</returns>
    /// <exception cref="InvalidOperationException">The sound goes to <see cref="WebcamMicrophoneOptions.OnAudio"/>.</exception>
    public bool TryRead(out WebcamAudioBlock block)
    {
        CheckPull();
        return Take(out block);
    }

    /// <summary>Waits for a block, blocking the calling thread.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The block, to be disposed by the caller, or null when the recording has been disposed.</returns>
    /// <exception cref="InvalidOperationException">The sound goes to <see cref="WebcamMicrophoneOptions.OnAudio"/>.</exception>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public WebcamAudioBlock Read(CancellationToken cancellationToken = default)
    {
        CheckPull();
        return ReadBlocking(cancellationToken);
    }

    /// <summary>Waits for a block without blocking a thread.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The block, to be disposed by the caller, or null when the recording has been disposed.</returns>
    /// <exception cref="InvalidOperationException">The sound goes to <see cref="WebcamMicrophoneOptions.OnAudio"/>.</exception>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public async ValueTask<WebcamAudioBlock> ReadAsync(CancellationToken cancellationToken = default)
    {
        CheckPull();
        while (await queue.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Take(out WebcamAudioBlock block)) return block;
        }

        return null;
    }

    /// <summary>
    /// Stops recording and closes the microphone. When it returns, <see cref="WebcamMicrophoneOptions.OnAudio"/> is not
    /// running any more, unless it is called from inside that callback.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        device.OnAudioCaptured -= OnCaptured;
        device.Dispose();
        queue.Writer.TryComplete();
        if (worker != null && Thread.CurrentThread != worker) worker.Join();
        while (Take(out WebcamAudioBlock block)) block.Dispose();
    }

    // Runs on the audio system's own thread, which must never be held up: copy, queue, return.
    private void OnCaptured(Span<float> samples, Capability capability, AudioCaptureTimestamp timestamp)
    {
        if (samples.IsEmpty || Volatile.Read(ref disposed) != 0) return;
        Interlocked.Exchange(ref lastArrival, Stopwatch.GetTimestamp());

        TimeSpan start = WebcamClock.FromStopwatchTicks(timestamp.Timestamp);
        TimeSpan duration = WebcamClock.FromStopwatchTicks(timestamp.EndTimestamp) - start;
        var block = new WebcamAudioBlock(samples, Channels, start, duration, timestamp.IsDiscontinuity, timestamp.DriftPpm);

        long waiting = Interlocked.Add(ref queuedTicks, duration.Ticks);
        while (waiting > maxQueuedTicks && queue.Reader.TryRead(out WebcamAudioBlock oldest))
        {
            waiting = Interlocked.Add(ref queuedTicks, -oldest.Duration.Ticks);
            oldest.Dispose();
            Interlocked.Increment(ref droppedBlocks);
            Interlocked.Exchange(ref lossPending, 1);
        }

        if (queue.Writer.TryWrite(block)) return;
        Interlocked.Add(ref queuedTicks, -duration.Ticks);
        block.Dispose();
    }

    private bool Take(out WebcamAudioBlock block)
    {
        // Only the oldest blocks are ever dropped, so the first one taken after a loss is the one with a gap before it.
        // The flag is read first: a loss that happens after that is reported with the next block at the latest.
        bool afterLoss = Interlocked.Exchange(ref lossPending, 0) != 0;
        if (!queue.Reader.TryRead(out block))
        {
            if (afterLoss) Interlocked.Exchange(ref lossPending, 1);
            return false;
        }

        Interlocked.Add(ref queuedTicks, -block.Duration.Ticks);
        if (afterLoss) block.IsDiscontinuity = true;
        return true;
    }

    private WebcamAudioBlock ReadBlocking(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (Take(out WebcamAudioBlock block)) return block;
            ValueTask<bool> wait = queue.Reader.WaitToReadAsync(cancellationToken);
            bool more = wait.IsCompleted ? wait.Result : wait.AsTask().GetAwaiter().GetResult();
            if (!more) return null;
        }
    }

    private void DeliverToCallback()
    {
        while (ReadBlocking(CancellationToken.None) is { } block)
        {
            using (block)
            {
                if (Volatile.Read(ref disposed) != 0) continue;
                try
                {
                    onAudio(block);
                }
                catch (Exception error)
                {
                    LastCallbackError = error;
                    Trace.WriteLine($"CodeBrix.WebcamV2: an audio callback failed: {error}");
                }
            }
        }
    }

    private void CheckPull()
    {
        if (onAudio != null) throw new InvalidOperationException("This recording delivers its sound to the OnAudio callback; it cannot be read as well.");
    }
}
