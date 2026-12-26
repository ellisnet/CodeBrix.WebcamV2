using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// A serial dispatch queue with an Objective-C object that receives a camera's sample buffers on it, and a timer that
/// runs on it as well. So everything a capture does happens one after the other, although not always on the same
/// thread. After <see cref="Dispose"/> neither of the two handlers is running or will run again.
/// </summary>
internal sealed unsafe class CaptureQueue : IDisposable
{
    private const long NanosecondsPerTick = 100;

    private static readonly ConcurrentDictionary<nint, CaptureQueue> Active = new ConcurrentDictionary<nint, CaptureQueue>();
    private static readonly Lazy<nint> ReceiverClass = new Lazy<nint>(RegisterReceiverClass);

    private readonly Action<nint> sampleArrived;
    private readonly Action timerElapsed;
    private nint timer;

    /// <summary>Creates the queue. Neither handler may throw.</summary>
    /// <param name="sampleArrived">Receives each CMSampleBuffer, which is valid only during the call.</param>
    /// <param name="timerElapsed">Runs at the interval given to <see cref="StartTimer"/>.</param>
    public CaptureQueue(Action<nint> sampleArrived, Action timerElapsed)
    {
        this.sampleArrived = sampleArrived;
        this.timerElapsed = timerElapsed;
        Queue = CreateQueue("CodeBrix.WebcamV2 capture", MakeQueueAttribute(0, QualityUserInitiated, 0));
        Receiver = ObjectiveC.Get(ObjectiveC.Get(ReceiverClass.Value, "alloc"), "init");
        Active[Receiver] = this;
    }

    /// <summary>The dispatch_queue_t.</summary>
    public nint Queue { get; private set; }

    /// <summary>The object to give to the output as its sample buffer delegate.</summary>
    public nint Receiver { get; private set; }

    public void StartTimer(TimeSpan interval)
    {
        nint timerType = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_dispatch_source_type_timer");
        long nanoseconds = interval.Ticks * NanosecondsPerTick;
        timer = CreateSource(timerType, 0, 0, Queue);
        SetDispatchContext(timer, Receiver);
        SetSourceHandler(timer, &OnTimer);
        SetSourceTimer(timer, MakeDispatchTime(0, nanoseconds), (ulong)nanoseconds, (ulong)nanoseconds / 10);
        ResumeDispatch(timer);
    }

    /// <summary>
    /// Stops the timer and waits for a running handler. The output must have let go of the receiver before. Not to be
    /// called from a handler, which would wait for itself.
    /// </summary>
    public void Dispose()
    {
        if (Queue == 0) return;
        Active.TryRemove(Receiver, out _);
        if (timer != 0) CancelSource(timer);
        RunOnQueue(Queue, 0, &DoNothing);

        if (timer != 0) ReleaseDispatch(timer);
        Release(Receiver);
        ReleaseDispatch(Queue);
        timer = 0;
        Receiver = 0;
        Queue = 0;
    }

    private static nint RegisterReceiverClass()
    {
        // The name has to be unique in the process, and this library may have been loaded into it twice.
        nint receiverClass = AllocateClassPair(ObjectiveC.Class("NSObject"), $"CodeBrixWebcamReceiver_{Guid.NewGuid():N}", 0);
        if (receiverClass == 0) throw new WebcamException("The macOS framework AVFoundation could not be used.");
        delegate* unmanaged<nint, nint, nint, nint, nint, void> handler = &OnSample;
        AddMethod(receiverClass, RegisterSelector("captureOutput:didOutputSampleBuffer:fromConnection:"), (nint)handler, "v@:@^{opaqueCMSampleBuffer=}@");
        nint protocol = GetProtocol("AVCaptureVideoDataOutputSampleBufferDelegate");
        if (protocol != 0) AddProtocol(receiverClass, protocol);
        RegisterClassPair(receiverClass);
        return receiverClass;
    }

    // The table, and not a pointer to the managed object, leads back to the queue: a call that comes too late finds
    // nothing there and does no harm.
    [UnmanagedCallersOnly]
    private static void OnSample(nint receiver, nint selector, nint output, nint sampleBuffer, nint connection)
    {
        if (!Active.TryGetValue(receiver, out CaptureQueue queue)) return;
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        queue.sampleArrived(sampleBuffer);
    }

    [UnmanagedCallersOnly]
    private static void OnTimer(nint receiver)
    {
        if (!Active.TryGetValue(receiver, out CaptureQueue queue)) return;
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        queue.timerElapsed();
    }

    [UnmanagedCallersOnly]
    private static void DoNothing(nint context)
    {
    }
}
