using System;
using System.Runtime.InteropServices;
using static CodeBrix.WebcamV2.Internal.Windows.ComPointer;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>The Media Foundation interfaces used here: one function for each method, with the method's place in the table.</summary>
internal static unsafe class MediaFoundation
{
    internal const uint FirstVideoStream = 0xFFFFFFFC;
    internal const uint AllStreams = 0xFFFFFFFE;

    internal const uint StreamError = 0x01;
    internal const uint StreamEnd = 0x02;
    internal const uint StreamCurrentTypeChanged = 0x20;

    internal const uint RangeFull = 1;
    internal const uint RangeLimited = 2;
    internal const uint MatrixBt709 = 1;
    internal const uint MatrixBt601 = 2;

    internal static readonly Guid SourceType = new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
    internal static readonly Guid SourceTypeVideoCapture = new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
    internal static readonly Guid SourceFriendlyName = new Guid("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
    internal static readonly Guid SourceSymbolicLink = new Guid("58f0aad8-22bf-4f8a-bb3d-d2c4978c6e2f");

    internal static readonly Guid TypeMajor = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    internal static readonly Guid TypeSubtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    internal static readonly Guid TypeFrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
    internal static readonly Guid TypeFrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    internal static readonly Guid TypeDefaultStride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    internal static readonly Guid TypeNominalRange = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11");
    internal static readonly Guid TypeYuvMatrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327");
    internal static readonly Guid MajorVideo = new Guid("73646976-0000-0010-8000-00aa00389b71");

    internal static readonly Guid ReaderCallback = new Guid("1e3dbeac-bb43-4c35-b507-cd644464c965");
    internal static readonly Guid ReaderAdvancedProcessing = new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");
    internal static readonly Guid ReaderLeavesSourceOpen = new Guid("56b67165-219e-456d-a22e-2d3004c7fe56");
    internal static readonly Guid LowLatency = new Guid("9c27891a-ed7a-40e1-88e8-b22727a024ee");
    internal static readonly Guid SampleDeviceTimestamp = new Guid("8f3e35e7-2dcd-4887-8622-2a58baa652b0");

    internal static readonly Guid SourceReaderExId = new Guid("7b981cf0-560e-4116-9875-b099895f23d7");
    internal static readonly Guid Buffer2DId = new Guid("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb");
    internal static readonly Guid Buffer2D2Id = new Guid("33ae5ea6-4316-436f-8ddd-d73d22f829ec");

    private static readonly object StartGate = new object();
    private static bool isStarted;

    /// <summary>Starts Media Foundation, once for as long as the program runs.</summary>
    public static void EnsureStarted()
    {
        lock (StartGate)
        {
            if (isStarted) return;
            int result;
            try
            {
                // Keeps the multithreaded apartment in existence, so that every thread without one of its own belongs to it.
                result = CoIncrementMTAUsage(out _);
                if (result >= 0) result = MFStartup(MediaFoundationVersion, MediaFoundationFull);
            }
            catch (DllNotFoundException error)
            {
                throw new WebcamException("This Windows has no Media Foundation, which cameras need. On a Windows N edition, add the Media Feature Pack under Optional features in the Windows settings.", error);
            }

            if (result < 0) throw new WebcamException($"Windows could not start Media Foundation, which cameras need (error 0x{result:X8}).", Marshal.GetExceptionForHR(result, -1));
            isStarted = true;
        }
    }

    // IMFAttributes, the base of media types, samples and activation objects.

    public static int GetUInt32(void* attributes, Guid key, uint* value) =>
        ((delegate* unmanaged<void*, Guid*, uint*, int>)Method(attributes, 7))(attributes, &key, value);

    public static int GetUInt64(void* attributes, Guid key, ulong* value) =>
        ((delegate* unmanaged<void*, Guid*, ulong*, int>)Method(attributes, 8))(attributes, &key, value);

    public static int GetGuid(void* attributes, Guid key, Guid* value) =>
        ((delegate* unmanaged<void*, Guid*, Guid*, int>)Method(attributes, 10))(attributes, &key, value);

    /// <summary>Reads a text, or null when it is not there.</summary>
    public static string GetString(void* attributes, Guid key)
    {
        char* text = null;
        uint length;
        if (((delegate* unmanaged<void*, Guid*, char**, uint*, int>)Method(attributes, 13))(attributes, &key, &text, &length) < 0) return null;
        try
        {
            return text == null ? null : new string(text);
        }
        finally
        {
            CoTaskMemFree(text);
        }
    }

    public static int SetUInt32(void* attributes, Guid key, uint value) =>
        ((delegate* unmanaged<void*, Guid*, uint, int>)Method(attributes, 21))(attributes, &key, value);

    public static int SetGuid(void* attributes, Guid key, Guid value) =>
        ((delegate* unmanaged<void*, Guid*, Guid*, int>)Method(attributes, 24))(attributes, &key, &value);

    public static int SetString(void* attributes, Guid key, string value)
    {
        fixed (char* text = value) return ((delegate* unmanaged<void*, Guid*, char*, int>)Method(attributes, 25))(attributes, &key, text);
    }

    // The attributes take a reference of their own.
    public static int SetUnknown(void* attributes, Guid key, void* value) =>
        ((delegate* unmanaged<void*, Guid*, void*, int>)Method(attributes, 27))(attributes, &key, value);

    // IMFMediaSource

    public static int CreatePresentationDescriptor(void* source, void** descriptor) =>
        ((delegate* unmanaged<void*, void**, int>)Method(source, 8))(source, descriptor);

    public static int ShutdownSource(void* source) =>
        ((delegate* unmanaged<void*, int>)Method(source, 12))(source);

    // IMFPresentationDescriptor, which lists the streams of a source

    public static int GetStreamDescriptorCount(void* presentation, uint* count) =>
        ((delegate* unmanaged<void*, uint*, int>)Method(presentation, 33))(presentation, count);

    public static int GetStreamDescriptorByIndex(void* presentation, uint index, int* selected, void** descriptor) =>
        ((delegate* unmanaged<void*, uint, int*, void**, int>)Method(presentation, 34))(presentation, index, selected, descriptor);

    // IMFStreamDescriptor

    public static int GetMediaTypeHandler(void* stream, void** handler) =>
        ((delegate* unmanaged<void*, void**, int>)Method(stream, 34))(stream, handler);

    // IMFMediaTypeHandler

    public static int GetMediaTypeCount(void* handler, uint* count) =>
        ((delegate* unmanaged<void*, uint*, int>)Method(handler, 4))(handler, count);

    public static int GetMediaTypeByIndex(void* handler, uint index, void** mediaType) =>
        ((delegate* unmanaged<void*, uint, void**, int>)Method(handler, 5))(handler, index, mediaType);

    public static int GetMajorType(void* handler, Guid* majorType) =>
        ((delegate* unmanaged<void*, Guid*, int>)Method(handler, 8))(handler, majorType);

    // IMFSourceReader

    public static int SetStreamSelection(void* reader, uint stream, bool selected) =>
        ((delegate* unmanaged<void*, uint, int, int>)Method(reader, 4))(reader, stream, selected ? 1 : 0);

    public static int GetNativeMediaType(void* reader, uint stream, uint index, void** mediaType) =>
        ((delegate* unmanaged<void*, uint, uint, void**, int>)Method(reader, 5))(reader, stream, index, mediaType);

    public static int GetCurrentMediaType(void* reader, uint stream, void** mediaType) =>
        ((delegate* unmanaged<void*, uint, void**, int>)Method(reader, 6))(reader, stream, mediaType);

    public static int SetCurrentMediaType(void* reader, uint stream, void* mediaType) =>
        ((delegate* unmanaged<void*, uint, uint*, void*, int>)Method(reader, 7))(reader, stream, null, mediaType);

    /// <summary>Asks a reader with a callback for one picture. Such a reader wants null for everything it could return here.</summary>
    public static int RequestSample(void* reader, uint stream) =>
        ((delegate* unmanaged<void*, uint, uint, uint*, uint*, long*, void**, int>)Method(reader, 9))(reader, stream, 0, null, null, null, null);

    public static int Flush(void* reader, uint stream) =>
        ((delegate* unmanaged<void*, uint, int>)Method(reader, 10))(reader, stream);

    // IMFSourceReaderEx

    public static int SetNativeMediaType(void* readerEx, uint stream, void* mediaType, uint* streamFlags) =>
        ((delegate* unmanaged<void*, uint, void*, uint*, int>)Method(readerEx, 13))(readerEx, stream, mediaType, streamFlags);

    // IMFSample

    public static int GetBufferCount(void* sample, uint* count) =>
        ((delegate* unmanaged<void*, uint*, int>)Method(sample, 39))(sample, count);

    public static int GetBufferByIndex(void* sample, uint index, void** buffer) =>
        ((delegate* unmanaged<void*, uint, void**, int>)Method(sample, 40))(sample, index, buffer);

    public static int ConvertToContiguousBuffer(void* sample, void** buffer) =>
        ((delegate* unmanaged<void*, void**, int>)Method(sample, 41))(sample, buffer);

    // IMFMediaBuffer

    public static int Lock(void* buffer, byte** data, uint* maximumLength, uint* currentLength) =>
        ((delegate* unmanaged<void*, byte**, uint*, uint*, int>)Method(buffer, 3))(buffer, data, maximumLength, currentLength);

    public static int Unlock(void* buffer) =>
        ((delegate* unmanaged<void*, int>)Method(buffer, 4))(buffer);

    // IMF2DBuffer

    public static int Lock2D(void* buffer2D, byte** topRow, int* pitch) =>
        ((delegate* unmanaged<void*, byte**, int*, int>)Method(buffer2D, 3))(buffer2D, topRow, pitch);

    public static int Unlock2D(void* buffer2D) =>
        ((delegate* unmanaged<void*, int>)Method(buffer2D, 4))(buffer2D);

    public static int GetContiguousLength(void* buffer2D, uint* length) =>
        ((delegate* unmanaged<void*, uint*, int>)Method(buffer2D, 7))(buffer2D, length);

    // IMF2DBuffer2. The first argument is MF2DBuffer_LockFlags_Read.

    public static int Lock2DForReading(void* buffer2D2, byte** topRow, int* pitch, byte** start, uint* length) =>
        ((delegate* unmanaged<void*, int, byte**, int*, byte**, uint*, int>)Method(buffer2D2, 10))(buffer2D2, 1, topRow, pitch, start, length);
}
