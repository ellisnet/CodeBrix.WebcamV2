using System;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Windows.MediaFoundation;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>A source reader on the first video stream of a camera. It leaves the camera open when it is disposed.</summary>
internal sealed unsafe class MediaFoundationReader : IDisposable
{
    private readonly string deviceName;
    private void* reader;

    /// <summary>Creates the reader.</summary>
    /// <param name="source">The open camera.</param>
    /// <param name="deviceName">The camera's name, for error messages.</param>
    /// <param name="callback">Receives the pictures.</param>
    /// <param name="convertsColors">
    /// Allows Windows to convert pictures from RGB. Without it the reader can add a decoder and nothing else, so that the
    /// colours of a decoded picture are certain to be the camera's.
    /// </param>
    public MediaFoundationReader(MediaFoundationSource source, string deviceName, SourceReaderCallback callback, bool convertsColors)
    {
        this.deviceName = deviceName;
        const string problem = "could not be opened for reading";
        void* created = null;
        WindowsErrors.Check(MFCreateAttributes(&created, 4), deviceName, problem);
        using var attributes = new ComPointer(created);
        WindowsErrors.Check(SetUInt32(created, ReaderLeavesSourceOpen, 1), deviceName, problem);
        WindowsErrors.Check(SetUInt32(created, LowLatency, 1), deviceName, problem);
        if (convertsColors) WindowsErrors.Check(SetUInt32(created, ReaderAdvancedProcessing, 1), deviceName, problem);
        using var unknown = new ComPointer((void*)callback.GetUnknown());
        WindowsErrors.Check(SetUnknown(created, ReaderCallback, unknown.Value), deviceName, problem);

        void* result = null;
        WindowsErrors.Check(MFCreateSourceReaderFromMediaSource(source.Pointer, created, &result), deviceName, problem);
        reader = result;
    }

    /// <summary>Sets the camera to a mode, and makes the reader deliver what the camera sends, unchanged.</summary>
    public void SelectMode(WebcamMode mode)
    {
        WindowsErrors.Check(SetStreamSelection(reader, AllStreams, false), deviceName, "refused the mode");
        WindowsErrors.Check(SetStreamSelection(reader, FirstVideoStream, true), deviceName, "refused the mode");
        using ComPointer mediaType = FindMediaType(mode);
        using ComPointer extended = ComPointer.As(reader, SourceReaderExId);
        if (!extended.IsNull)
        {
            uint flags;
            WindowsErrors.Check(SetNativeMediaType(extended.Value, FirstVideoStream, mediaType.Value, &flags), deviceName, "refused the mode");
        }

        // A compressed format is replaced by a decoded one afterwards.
        WindowsErrors.Check(SetCurrentMediaType(reader, FirstVideoStream, mediaType.Value), deviceName, "refused the mode");
    }

    /// <summary>Asks for pictures in another format than the camera's.</summary>
    /// <param name="subtype">The format.</param>
    /// <param name="range">The nominal range to ask for; 0 to leave the colours to Windows.</param>
    /// <returns>The error code.</returns>
    public int TrySetOutput(Guid subtype, uint range)
    {
        void* pointer = null;
        int result = MFCreateMediaType(&pointer);
        if (result < 0) return result;
        using var mediaType = new ComPointer(pointer);
        result = SetGuid(pointer, TypeMajor, MajorVideo);
        if (result >= 0) result = SetGuid(pointer, TypeSubtype, subtype);
        if (result >= 0 && range != 0) result = SetUInt32(pointer, TypeNominalRange, range);
        if (result >= 0 && range != 0) result = SetUInt32(pointer, TypeYuvMatrix, MatrixBt601);
        return result < 0 ? result : SetCurrentMediaType(reader, FirstVideoStream, pointer);
    }

    /// <summary>Tells what the pictures will look like.</summary>
    public PictureType ReadPictureType(WebcamPixelFormat cameraFormat)
    {
        void* pointer = null;
        WindowsErrors.Check(GetCurrentMediaType(reader, FirstVideoStream, &pointer), deviceName, "did not say what it sends");
        using var mediaType = new ComPointer(pointer);
        Guid subtype;
        ulong size;
        WindowsErrors.Check(GetGuid(pointer, TypeSubtype, &subtype), deviceName, "did not say what it sends");
        WindowsErrors.Check(GetUInt64(pointer, TypeFrameSize, &size), deviceName, "did not say what it sends");

        ulong rate = 0;
        uint stride = 0;
        uint range = 0;
        uint matrix = 0;
        GetUInt64(pointer, TypeFrameRate, &rate);
        GetUInt32(pointer, TypeDefaultStride, &stride);
        GetUInt32(pointer, TypeNominalRange, &range);
        GetUInt32(pointer, TypeYuvMatrix, &matrix);

        (WebcamPixelFormat format, string fourCc) = MediaFoundationFormats.MapSubtype(subtype);
        (int width, int height) = MediaFoundationFormats.ToSize(size);
        (var colorRange, var colorMatrix) = MediaFoundationFormats.MapColors(range, matrix, cameraFormat);
        // The stride is a signed number stored as an unsigned one. Negative means last row first, but that is for RGB; a
        // YUV picture always begins at the top, whatever a driver writes here.
        int bytesPerLine = (int)Math.Max(Math.Abs((long)(int)stride), PictureLayout.TightLine(format, width));
        return new PictureType(format, fourCc, width, height, bytesPerLine, MediaFoundationFormats.ToRate(rate), colorRange, colorMatrix);
    }

    public int RequestPicture() => RequestSample(reader, FirstVideoStream);

    /// <summary>Cancels the pictures asked for. The callback is told when that is done.</summary>
    public int Cancel() => Flush(reader, AllStreams);

    public void Dispose()
    {
        ComPointer.Release(reader);
        reader = null;
    }

    private ComPointer FindMediaType(WebcamMode mode)
    {
        for (uint index = 0; ; index++)
        {
            void* pointer = null;
            if (GetNativeMediaType(reader, FirstVideoStream, index, &pointer) < 0) throw new WebcamException($"The camera '{deviceName}' does not offer the mode {mode} any more.");
            if (mode.Equals(MediaFoundationFormats.ReadMode(pointer))) return new ComPointer(pointer);
            ComPointer.Release(pointer);
        }
    }
}
