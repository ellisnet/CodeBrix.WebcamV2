using System;
using System.Collections.Generic;
using CodeBrix.VideoProcessing.Core.Frames;

namespace CodeBrix.WebcamV2.Internal.Pipeline;

/// <summary>
/// Reuses frame buffers, so that a camera running for days does not allocate a picture's worth of memory for every
/// frame. It keeps a limited number of idle buffers; the rest are left to the garbage collector.
/// </summary>
internal sealed class FramePool : IDisposable
{
    private const int MaxIdle = 16;

    private readonly object gate = new object();
    private readonly List<FrameBuffer> idle = [];
    private bool disposed;

    /// <summary>How many buffers are waiting to be used again.</summary>
    public int IdleCount
    {
        get { lock (gate) return idle.Count; }
    }

    /// <summary>Takes a buffer with one reference, owned by the caller. Its pixels are whatever was there before.</summary>
    public FrameBuffer Rent(VideoPixelLayout layout, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        FrameBuffer buffer = null;
        lock (gate)
        {
            for (int i = idle.Count - 1; i >= 0; i--)
            {
                FrameBuffer candidate = idle[i];
                if (candidate.Layout != layout || candidate.Width != width || candidate.Height != height) continue;
                idle.RemoveAt(i);
                buffer = candidate;
                break;
            }
        }

        buffer ??= new FrameBuffer(this, layout, width, height);
        buffer.MarkRented();
        return buffer;
    }

    internal void Return(FrameBuffer buffer)
    {
        lock (gate)
        {
            if (disposed) return;
            // The oldest idle buffer makes room: after a change of size or layout it is the one nobody asks for.
            if (idle.Count == MaxIdle) idle.RemoveAt(0);
            idle.Add(buffer);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            idle.Clear();
        }
    }
}
