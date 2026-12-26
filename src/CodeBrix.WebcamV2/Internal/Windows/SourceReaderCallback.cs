using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Receives a source reader's answers on Windows' worker threads and keeps them for the capture thread. Reading this way
/// leaves the capture thread free to notice that it should stop or that the camera has gone silent; a direct read
/// would block it until the next picture.
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class SourceReaderCallback : ISourceReaderCallback
{
    private static readonly StrategyBasedComWrappers Wrappers = new StrategyBasedComWrappers();

    private readonly object gate = new object();
    private readonly Queue<Answer> answers = new Queue<Answer>();
    private readonly Func<bool> hasAnswer;
    private readonly Func<bool> hasFlushed;
    private bool isFlushed;
    private bool isClosed;

    public SourceReaderCallback()
    {
        hasAnswer = () => answers.Count > 0;
        hasFlushed = () => isFlushed;
    }

    /// <summary>This object's IUnknown for native code, with a reference that the caller has to release.</summary>
    public nint GetUnknown() => Wrappers.GetOrCreateComInterfaceForObject(this, CreateComInterfaceFlags.None);

    public int OnReadSample(int status, uint streamIndex, uint streamFlags, long timestamp, nint sample)
    {
        lock (gate)
        {
            if (isClosed) return 0;
            ComPointer.AddReference((void*)sample);
            answers.Enqueue(new Answer(status, streamFlags, timestamp, sample));
            Monitor.PulseAll(gate);
        }

        return 0;
    }

    public int OnFlush(uint streamIndex)
    {
        lock (gate)
        {
            isFlushed = true;
            Monitor.PulseAll(gate);
        }

        return 0;
    }

    public int OnEvent(uint streamIndex, nint mediaEvent) => 0;

    /// <summary>Waits for an answer without taking it.</summary>
    public bool WaitForAnswer(TimeSpan timeout, out Answer answer)
    {
        lock (gate)
        {
            WaitUntil(hasAnswer, timeout);
            return answers.TryPeek(out answer);
        }
    }

    /// <summary>Waits for an answer and takes it. The caller then owns the reference to its sample.</summary>
    public bool TryTake(TimeSpan timeout, out Answer answer)
    {
        lock (gate)
        {
            WaitUntil(hasAnswer, timeout);
            return answers.TryDequeue(out answer);
        }
    }

    public void WaitForFlush(TimeSpan timeout)
    {
        lock (gate) WaitUntil(hasFlushed, timeout);
    }

    /// <summary>Drops what was not taken and ignores anything that still comes.</summary>
    public void Close()
    {
        lock (gate)
        {
            isClosed = true;
            while (answers.TryDequeue(out Answer answer)) ComPointer.Release((void*)answer.Sample);
        }
    }

    private void WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        long end = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (!condition())
        {
            long left = end - Environment.TickCount64;
            if (left <= 0 || !Monitor.Wait(gate, (int)left)) return;
        }
    }

    /// <summary>One answer: an error code, or stream flags and possibly a picture, an IMFSample with one reference.</summary>
    internal readonly record struct Answer(int Status, uint StreamFlags, long Timestamp, nint Sample);
}
