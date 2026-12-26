using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using static CodeBrix.WebcamV2.Internal.Windows.MediaFoundation;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// An open camera as a Media Foundation media source. While this process streams from a camera, its controls go through
/// the source that is streaming, because opening the same camera a second time can be refused.
/// </summary>
internal sealed unsafe class MediaFoundationSource : IDisposable
{
    private static readonly ConcurrentDictionary<string, MediaFoundationSource> Streaming = new(StringComparer.OrdinalIgnoreCase);

    private readonly Lock gate = new Lock();
    private readonly string id;
    private void* pointer;

    private MediaFoundationSource(string id, void* pointer)
    {
        this.id = id;
        this.pointer = pointer;
    }

    /// <summary>The IMFMediaSource; null when closed. For whoever opened the source.</summary>
    public void* Pointer => pointer;

    /// <summary>Opens a camera by its symbolic link. It does not send pictures yet.</summary>
    public static MediaFoundationSource Open(string id, string name)
    {
        EnsureStarted();
        void* created = null;
        WindowsErrors.Check(MFCreateAttributes(&created, 2), name, "could not be opened");
        using var attributes = new ComPointer(created);
        WindowsErrors.Check(SetGuid(created, SourceType, SourceTypeVideoCapture), name, "could not be opened");
        WindowsErrors.Check(SetString(created, SourceSymbolicLink, id), name, "could not be opened");
        void* source = null;
        WindowsErrors.Check(MFCreateDeviceSource(created, &source), name, "could not be opened");
        return new MediaFoundationSource(id, source);
    }

    /// <summary>Calls the function with the IMFMediaSource of a camera, the streaming one if there is one, else one opened for the moment.</summary>
    public static T Use<T>(string id, string name, Func<nint, T> function) => MtaThread.Run(() =>
    {
        if (Streaming.TryGetValue(id, out MediaFoundationSource running))
        {
            lock (running.gate)
            {
                if (running.pointer != null) return function((nint)running.pointer);
            }
        }

        using MediaFoundationSource opened = Open(id, name);
        return function((nint)opened.pointer);
    });

    /// <summary>Lets the camera's controls use this source from now until it is disposed.</summary>
    public void Share() => Streaming[id] = this;

    public void Dispose()
    {
        Streaming.TryRemove(new KeyValuePair<string, MediaFoundationSource>(id, this));
        lock (gate)
        {
            if (pointer == null) return;
            // Releasing alone would leave the camera on.
            ShutdownSource(pointer);
            ComPointer.Release(pointer);
            pointer = null;
        }
    }
}
