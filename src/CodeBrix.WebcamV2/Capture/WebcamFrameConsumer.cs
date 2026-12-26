using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Capture;

/// <summary>
/// One receiver of a session's frames, with its own layout and its own queue. Made by
/// <see cref="WebcamSession.AddConsumer"/>. Read frames with <see cref="TryRead"/>, <see cref="Read"/> or
/// <see cref="ReadAsync"/>, unless <see cref="WebcamConsumerOptions.OnFrame"/> is set. Dispose it to stop receiving.
/// </summary>
public sealed class WebcamFrameConsumer : IDisposable
{
    private readonly FramePipeline pipeline;
    private readonly Channel<WebcamFrame> queue;
    private readonly Action<WebcamFrame> onFrame;
    private readonly Thread worker;
    private long droppedFrames;
    private int disposed;

    internal WebcamFrameConsumer(FramePipeline pipeline, WebcamConsumerOptions options)
    {
        this.pipeline = pipeline;
        Options = options;
        onFrame = options.OnFrame;
        queue = Channel.CreateBounded<WebcamFrame>(
            new BoundedChannelOptions(options.QueueDepth) { FullMode = BoundedChannelFullMode.DropOldest, SingleWriter = true },
            frame =>
            {
                frame.Dispose();
                Interlocked.Increment(ref droppedFrames);
            });

        if (onFrame != null) worker = new Thread(DeliverToCallback) { IsBackground = true, Name = "Webcam consumer" };
    }

    /// <summary>What this consumer receives: size, nominal frame rate, layout and colour description.</summary>
    public VideoSourceInfo Info => pipeline.DescribeOutput(Options);

    /// <summary>How many frames were dropped because this consumer was still busy with earlier ones.</summary>
    public long DroppedFrames => Interlocked.Read(ref droppedFrames);

    /// <summary>
    /// The last exception that <see cref="WebcamConsumerOptions.OnFrame"/> threw, or null. Such an exception does not end
    /// the consumer: the next frame is delivered as usual.
    /// </summary>
    public Exception LastCallbackError { get; private set; }

    /// <summary>True once no more frames will come, because the consumer or the session was closed or the camera was lost for good.</summary>
    public bool IsCompleted => queue.Reader.Completion.IsCompleted;

    internal WebcamConsumerOptions Options { get; }

    /// <summary>Takes a frame if one is waiting.</summary>
    /// <param name="frame">The frame, to be disposed by the caller; null when none is waiting.</param>
    /// <returns>True when a frame was taken.</returns>
    /// <exception cref="InvalidOperationException">The consumer delivers to <see cref="WebcamConsumerOptions.OnFrame"/>.</exception>
    public bool TryRead(out WebcamFrame frame)
    {
        CheckPull();
        return queue.Reader.TryRead(out frame);
    }

    /// <summary>Waits for a frame, blocking the calling thread.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The frame, to be disposed by the caller, or null when no more frames will come.</returns>
    /// <exception cref="InvalidOperationException">The consumer delivers to <see cref="WebcamConsumerOptions.OnFrame"/>.</exception>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public WebcamFrame Read(CancellationToken cancellationToken = default)
    {
        CheckPull();
        return ReadBlocking(cancellationToken);
    }

    /// <summary>Waits for a frame without blocking a thread.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The frame, to be disposed by the caller, or null when no more frames will come.</returns>
    /// <exception cref="InvalidOperationException">The consumer delivers to <see cref="WebcamConsumerOptions.OnFrame"/>.</exception>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public async ValueTask<WebcamFrame> ReadAsync(CancellationToken cancellationToken = default)
    {
        CheckPull();
        while (await queue.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (queue.Reader.TryRead(out WebcamFrame frame)) return frame;
        }

        return null;
    }

    /// <summary>
    /// Stops receiving and gives back all waiting frames. When it returns, <see cref="WebcamConsumerOptions.OnFrame"/> is not
    /// running any more, unless it is called from inside that callback.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        pipeline.Remove(this);
        Complete();
        if (worker != null)
        {
            if (Thread.CurrentThread != worker) worker.Join();
            return;
        }

        while (queue.Reader.TryRead(out WebcamFrame frame)) frame.Dispose();
    }

    internal void Start() => worker?.Start();

    internal void Enqueue(WebcamFrame frame)
    {
        if (!queue.Writer.TryWrite(frame)) frame.Dispose();
    }

    // Frames already in the queue can still be read.
    internal void Complete() => queue.Writer.TryComplete();

    private WebcamFrame ReadBlocking(CancellationToken cancellationToken)
    {
        while (true)
        {
            if (queue.Reader.TryRead(out WebcamFrame frame)) return frame;
            ValueTask<bool> wait = queue.Reader.WaitToReadAsync(cancellationToken);
            bool more = wait.IsCompleted ? wait.Result : wait.AsTask().GetAwaiter().GetResult();
            if (!more) return null;
        }
    }

    private void DeliverToCallback()
    {
        while (ReadBlocking(CancellationToken.None) is { } frame)
        {
            using (frame)
            {
                if (Volatile.Read(ref disposed) != 0) continue;
                try
                {
                    onFrame(frame);
                }
                catch (Exception error)
                {
                    LastCallbackError = error;
                    Trace.WriteLine($"CodeBrix.WebcamV2: a frame callback failed: {error}");
                }
            }
        }
    }

    private void CheckPull()
    {
        if (onFrame != null) throw new InvalidOperationException("This consumer delivers its frames to the OnFrame callback; they cannot be read as well.");
    }
}
