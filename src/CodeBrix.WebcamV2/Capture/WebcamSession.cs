using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>
/// An open camera. Any number of consumers can receive its frames at the same time, each in its own layout, and none of
/// them can hold up the camera or the others. All members may be used from any thread.
/// </summary>
public sealed class WebcamSession : IDisposable, IAsyncDisposable
{
    private static readonly TimeSpan ReconnectInterval = TimeSpan.FromSeconds(1);

    private readonly WebcamPlatform platform;
    private readonly WebcamSessionOptions options;
    private readonly FramePipeline pipeline;
    private readonly CancellationTokenSource closing = new CancellationTokenSource();
    private readonly object gate = new object();
    private ICaptureBackend backend;
    private Task recovery = Task.CompletedTask;
    private bool isConnected;
    private int losses;
    private bool disposed;

    private WebcamSession(WebcamPlatform platform, WebcamDevice device, WebcamMode mode, WebcamSessionOptions options)
    {
        this.platform = platform;
        this.options = options;
        Device = device;
        Mode = mode;
        pipeline = new FramePipeline(options.ConstantFrameRate, OnCaptureLost);
    }

    /// <summary>
    /// Raised when the camera was unplugged or failed. Handlers run on a background thread; the event argument says
    /// whether the session waits for the camera to come back.
    /// </summary>
    public event EventHandler<WebcamDisconnectedEventArgs> Disconnected;

    /// <summary>Raised on a background thread when the camera is back and frames arrive again.</summary>
    public event EventHandler Reconnected;

    /// <summary>The camera, as it was described when the session was opened.</summary>
    public WebcamDevice Device { get; }

    /// <summary>The mode the camera was opened in.</summary>
    public WebcamMode Mode { get; }

    /// <summary>
    /// The size, frame rate and colour description of the camera's pictures. What a particular consumer gets is in
    /// <see cref="WebcamFrameConsumer.Info"/>.
    /// </summary>
    public VideoSourceInfo SourceInfo => pipeline.DescribeOutput(new WebcamConsumerOptions());

    /// <summary>False while the camera is unplugged or has failed, and after the session is closed.</summary>
    public bool IsConnected
    {
        get { lock (gate) return isConnected; }
    }

    /// <summary>Opens a camera and starts it. The camera then runs until the session is disposed.</summary>
    /// <param name="device">The camera, from <see cref="WebcamDevices"/>.</param>
    /// <param name="options">How to open it; null for the defaults.</param>
    /// <param name="cancellationToken">Gives up opening.</param>
    /// <returns>The open session.</returns>
    /// <exception cref="WebcamException">The camera cannot be opened, or has no mode this computer can use.</exception>
    /// <exception cref="PlatformNotSupportedException">There is no camera support for this operating system.</exception>
    public static Task<WebcamSession> OpenAsync(WebcamDevice device, WebcamSessionOptions options = null, CancellationToken cancellationToken = default) =>
        OpenAsync(null, device, options, cancellationToken);

    internal static async Task<WebcamSession> OpenAsync(WebcamPlatform platform, WebcamDevice device, WebcamSessionOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        options = options?.Clone() ?? new WebcamSessionOptions();
        options.Validate();
        WebcamMode mode = options.Mode ?? WebcamModeSelector.Choose(device.Modes, options);
        if (mode == null)
        {
            string reason = device.Modes.FirstOrDefault()?.UnavailableReason;
            throw new WebcamException($"The camera '{device.Name}' has no mode this computer can use.{(reason == null ? string.Empty : " " + reason)}");
        }

        var session = new WebcamSession(platform ?? WebcamPlatform.Current, device, mode, options);
        try
        {
            await Task.Run(session.Connect, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Adds a receiver of frames, starting with the next one.</summary>
    /// <param name="consumerOptions">What it wants to receive; null for I420 with the overlay, read from the returned object.</param>
    /// <returns>The consumer. Dispose it to stop; disposing the session ends it too.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An option is out of range.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    public WebcamFrameConsumer AddConsumer(WebcamConsumerOptions consumerOptions = null)
    {
        consumerOptions = consumerOptions?.Clone() ?? new WebcamConsumerOptions();
        consumerOptions.Validate();
        CheckOpen();
        return pipeline.Add(consumerOptions);
    }

    /// <summary>
    /// Adds a receiver in the form of a frame source, for code that pulls frames from an
    /// <see cref="IVideoFrameSource"/>. Reading waits for the camera; each frame is valid until the next is read; it cannot
    /// seek.
    /// </summary>
    /// <param name="consumerOptions">What it wants to receive; <see cref="WebcamConsumerOptions.OnFrame"/> must be null.</param>
    /// <returns>The source. Dispose it to stop.</returns>
    /// <exception cref="ArgumentException"><see cref="WebcamConsumerOptions.OnFrame"/> is set.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    public IVideoFrameSource CreateFrameSource(WebcamConsumerOptions consumerOptions = null)
    {
        if (consumerOptions?.OnFrame != null) throw new ArgumentException("A frame source is read from; it cannot have a callback as well.", nameof(consumerOptions));
        return new ConsumerFrameSource(AddConsumer(consumerOptions));
    }

    /// <summary>
    /// Draws a picture over every following frame, for all consumers that include the overlay. It replaces an earlier
    /// overlay between two frames, so no frame shows half of each. The conversion happens in this call.
    /// </summary>
    /// <param name="overlay">The overlay, as large as the session's frames.</param>
    /// <exception cref="ArgumentException">The overlay has another size than the frames.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    public void SetOverlay(WebcamOverlay overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        CheckOpen();
        pipeline.SetOverlay(overlay);
    }

    /// <summary>Removes the overlay from the following frames.</summary>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    public void ClearOverlay()
    {
        CheckOpen();
        pipeline.SetOverlay(null);
    }

    /// <summary>Takes one picture: the next frame, copied into memory of its own.</summary>
    /// <param name="layout">The pixel layout wanted.</param>
    /// <param name="includeOverlay">Whether the overlay is drawn in.</param>
    /// <param name="cancellationToken">Gives up waiting, for example while the camera is unplugged.</param>
    /// <returns>The picture, which belongs to the caller and does not need disposing.</returns>
    /// <exception cref="WebcamException">The session ended before a frame came.</exception>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    public async Task<VideoFrameData> CapturePhotoAsync(VideoPixelLayout layout = VideoPixelLayout.Bgra, bool includeOverlay = true, CancellationToken cancellationToken = default)
    {
        using WebcamFrameConsumer consumer = AddConsumer(new WebcamConsumerOptions { Layout = layout, IncludeOverlay = includeOverlay });
        using WebcamFrame frame = await consumer.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (frame == null) throw new WebcamException("The camera session ended before a picture was taken.");
        return frame.Frame.Copy();
    }

    /// <summary>
    /// Closes the camera and ends all consumers. It waits for the camera to stop; do not call it from a frame callback
    /// or an event handler of this session, use <see cref="DisposeAsync"/> there without waiting for it.
    /// </summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    /// <summary>Closes the camera and ends all consumers.</summary>
    /// <returns>A task that ends when the camera is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        Task pending;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            isConnected = false;
            pending = recovery;
        }

        await closing.CancelAsync().ConfigureAwait(false);
        await pending.ConfigureAwait(false);
        await Task.Run(CloseBackend).ConfigureAwait(false);
        pipeline.Dispose();
        closing.Dispose();
    }

    private void Connect()
    {
        ICaptureBackend opened = platform.CreateBackend(new CaptureRequest(Device.Id, Device.Name, Mode, options.HoldFrameRate), pipeline);
        int lossesBefore;
        lock (gate)
        {
            backend = opened;
            lossesBefore = losses;
        }

        try
        {
            CaptureFormat format = opened.Start();
            pipeline.SetFormat(format);
        }
        catch
        {
            CloseBackend();
            throw;
        }

        // The camera may already have failed again while Start was returning.
        lock (gate) isConnected = !disposed && losses == lossesBefore;
    }

    private void CloseBackend()
    {
        ICaptureBackend open;
        lock (gate)
        {
            open = backend;
            backend = null;
        }

        open?.Dispose();
    }

    // Called on the capture thread, which must not wait for itself to end; the rest happens on another one.
    private void OnCaptureLost(WebcamException reason)
    {
        lock (gate)
        {
            if (disposed) return;
            isConnected = false;
            losses++;
            Task earlier = recovery;
            recovery = Task.Run(async () =>
            {
                await earlier.ConfigureAwait(false);
                await RecoverAsync(reason).ConfigureAwait(false);
            });
        }
    }

    private async Task RecoverAsync(WebcamException reason)
    {
        CloseBackend();
        bool reconnect = options.AutoReconnect;
        if (!reconnect) pipeline.Complete();
        Raise(() => Disconnected?.Invoke(this, new WebcamDisconnectedEventArgs(reason, reconnect)));

        while (reconnect && !closing.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(ReconnectInterval, closing.Token).ConfigureAwait(false);
                if (!platform.GetDeviceIds().Contains(Device.Id, StringComparer.Ordinal)) continue;
                Connect();
                Raise(() => Reconnected?.Invoke(this, EventArgs.Empty));
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception error)
            {
                // A camera that was just plugged in often refuses for a moment, so this is not final.
                Trace.WriteLine($"CodeBrix.WebcamV2: could not reopen '{Device.Name}' yet: {error.Message}");
            }
        }
    }

    private static void Raise(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception error)
        {
            Trace.WriteLine($"CodeBrix.WebcamV2: an event handler failed: {error}");
        }
    }

    private void CheckOpen()
    {
        lock (gate) ObjectDisposedException.ThrowIf(disposed, this);
    }
}
