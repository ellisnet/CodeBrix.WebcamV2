using System;
using static CodeBrix.WebcamV2.Internal.Windows.MediaFoundation;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Read access to the memory of an IMFMediaBuffer, given back by <see cref="Dispose"/>. Buffers that know about rows are
/// asked for their real row length; for the others the media type has to be believed.
/// </summary>
internal readonly unsafe ref struct LockedBuffer : IDisposable
{
    private readonly void* locked;
    private readonly bool is2D;
    private readonly byte* start;
    private readonly long size;

    /// <summary>Locks the buffer.</summary>
    /// <param name="buffer">The buffer, which has to stay alive.</param>
    /// <param name="defaultLine">The bytes per row according to the media type.</param>
    /// <param name="tightLine">The bytes per row without padding.</param>
    /// <param name="deviceName">The camera's name, for error messages.</param>
    public LockedBuffer(void* buffer, int defaultLine, int tightLine, string deviceName)
    {
        const string problem = "sent a picture that could not be read";
        byte* top = null;
        byte* first = null;
        int line = 0;
        uint length = 0;

        void* rowBuffer = null;
        if (ComPointer.QueryInterface(buffer, Buffer2D2Id, &rowBuffer) >= 0)
        {
            int result = Lock2DForReading(rowBuffer, &top, &line, &first, &length);
            if (result < 0) ComPointer.Release(rowBuffer);
            WindowsErrors.Check(result, deviceName, problem);
            size = length;
        }
        else if (ComPointer.QueryInterface(buffer, Buffer2DId, &rowBuffer) >= 0)
        {
            int result = Lock2D(rowBuffer, &top, &line);
            if (result < 0) ComPointer.Release(rowBuffer);
            WindowsErrors.Check(result, deviceName, problem);
            // This older interface does not tell where the memory ends.
            size = -1;
        }

        if (rowBuffer != null)
        {
            locked = rowBuffer;
            is2D = true;
            start = first;
            Top = top;
            BytesPerLine = line;
            uint contiguous = 0;
            if (GetContiguousLength(rowBuffer, &contiguous) >= 0) PictureLength = contiguous;
            PictureLine = tightLine;
            return;
        }

        uint maximum;
        WindowsErrors.Check(MediaFoundation.Lock(buffer, &first, &maximum, &length), deviceName, problem);
        ComPointer.AddReference(buffer);
        locked = buffer;
        start = first;
        size = length;
        BytesPerLine = defaultLine;
        Top = first;
        PictureLength = length;
        PictureLine = defaultLine;
    }

    /// <summary>The first byte of the top row.</summary>
    public byte* Top { get; }

    /// <summary>The distance from one row to the next; negative when they are stored last row first.</summary>
    public int BytesPerLine { get; }

    /// <summary>The length of the whole picture when its rows are <see cref="PictureLine"/> bytes long; 0 when unknown.</summary>
    public long PictureLength { get; }

    public int PictureLine { get; }

    /// <summary>Whether a plane lies entirely inside the buffer.</summary>
    public bool Contains(byte* plane, int line, int rowLength, int rows)
    {
        if (size < 0) return true;
        byte* last = plane + (long)line * (rows - 1);
        byte* lowest = line < 0 ? last : plane;
        byte* highest = line < 0 ? plane : last;
        return lowest >= start && highest + rowLength <= start + size;
    }

    public void Dispose()
    {
        if (locked == null) return;
        if (is2D) Unlock2D(locked);
        else Unlock(locked);
        ComPointer.Release(locked);
    }
}
