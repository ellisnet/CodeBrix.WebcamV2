using System.Runtime.InteropServices;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// The system calls used on macOS: the Objective-C runtime, Core Foundation, Core Media, Core Video and Grand Central
/// Dispatch. <c>objc_msgSend</c> is declared once for each native signature, because it has to be called exactly like the
/// method it ends up in. No method that returns more than 16 bytes may be called this way: on x64 that takes another
/// entry point.
/// </summary>
internal static unsafe partial class DarwinNativeMethods
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";
    private const string SystemLibrary = "/usr/lib/libSystem.B.dylib";
    internal const string CoreFoundationLibrary = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    internal const string CoreMediaLibrary = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";
    internal const string CoreVideoLibrary = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    internal const string AVFoundationLibrary = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";

    internal const uint TimeFlagValid = 0x1;
    internal const uint TimeFlagsNotNumeric = 0x4 | 0x8 | 0x10;

    internal const ulong LockReadOnly = 1;

    internal const uint QualityUserInitiated = 0x19;

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint GetClass(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_getProtocol", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint GetProtocol(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint RegisterSelector(string name);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_allocateClassPair", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint AllocateClassPair(nint superclass, string name, nuint extraBytes);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_registerClassPair")]
    internal static partial void RegisterClassPair(nint newClass);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "class_addMethod", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial byte AddMethod(nint targetClass, nint selector, nint implementation, string types);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "class_addProtocol")]
    internal static partial byte AddProtocol(nint targetClass, nint protocol);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPush")]
    internal static partial nint PushAutoreleasePool();

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_autoreleasePoolPop")]
    internal static partial void PopAutoreleasePool(nint pool);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_retain")]
    internal static partial nint Retain(nint instance);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_release")]
    internal static partial void Release(nint instance);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector, nint first);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector, nint first, nint second);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint receiver, nint selector, nint first, nint second, nint third);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial int SendForInt32(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial byte SendForBoolean(nint receiver, nint selector);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial byte SendForBoolean(nint receiver, nint selector, nint first);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial void SendBoolean(nint receiver, nint selector, byte first);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial nint SendUInt32(nint receiver, nint selector, uint first);

    [LibraryImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    internal static partial void SendTime(nint receiver, nint selector, MediaTime first);

    [LibraryImport(CoreFoundationLibrary, EntryPoint = "CFRetain")]
    internal static partial nint RetainCore(nint instance);

    [LibraryImport(CoreFoundationLibrary, EntryPoint = "CFRelease")]
    internal static partial void ReleaseCore(nint instance);

    [LibraryImport(CoreFoundationLibrary, EntryPoint = "CFEqual")]
    internal static partial byte AreEqual(nint first, nint second);

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMVideoFormatDescriptionGetDimensions")]
    internal static partial VideoDimensions GetDimensions(nint formatDescription);

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMFormatDescriptionGetMediaSubType")]
    internal static partial uint GetMediaSubType(nint formatDescription);

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMFormatDescriptionGetExtension")]
    internal static partial nint GetExtension(nint formatDescription, nint key);

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMSampleBufferGetImageBuffer")]
    internal static partial nint GetImageBuffer(nint sampleBuffer);

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMSampleBufferGetPresentationTimeStamp")]
    internal static partial MediaTime GetPresentationTime(nint sampleBuffer);

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMClockGetHostTimeClock")]
    internal static partial nint GetHostClock();

    [LibraryImport(CoreMediaLibrary, EntryPoint = "CMSyncConvertTime")]
    internal static partial MediaTime ConvertTime(MediaTime time, nint fromClock, nint toClock);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVBufferCopyAttachment")]
    internal static partial nint CopyAttachment(nint buffer, nint key, uint* mode);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferLockBaseAddress")]
    internal static partial int LockPixels(nint pixelBuffer, ulong flags);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferUnlockBaseAddress")]
    internal static partial int UnlockPixels(nint pixelBuffer, ulong flags);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferGetPixelFormatType")]
    internal static partial uint GetPixelFormat(nint pixelBuffer);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferGetWidth")]
    internal static partial nuint GetWidth(nint pixelBuffer);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferGetHeight")]
    internal static partial nuint GetHeight(nint pixelBuffer);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferGetBaseAddressOfPlane")]
    internal static partial byte* GetPlane(nint pixelBuffer, nuint plane);

    [LibraryImport(CoreVideoLibrary, EntryPoint = "CVPixelBufferGetBytesPerRowOfPlane")]
    internal static partial nuint GetStride(nint pixelBuffer, nuint plane);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_queue_attr_make_with_qos_class")]
    internal static partial nint MakeQueueAttribute(nint attribute, uint quality, int relativePriority);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_queue_create", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint CreateQueue(string label, nint attribute);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_sync_f")]
    internal static partial void RunOnQueue(nint queue, nint context, delegate* unmanaged<nint, void> work);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_source_create")]
    internal static partial nint CreateSource(nint type, nuint handle, nuint mask, nint queue);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_source_set_event_handler_f")]
    internal static partial void SetSourceHandler(nint source, delegate* unmanaged<nint, void> handler);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_source_set_timer")]
    internal static partial void SetSourceTimer(nint source, ulong start, ulong intervalNanoseconds, ulong leewayNanoseconds);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_source_cancel")]
    internal static partial void CancelSource(nint source);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_time")]
    internal static partial ulong MakeDispatchTime(ulong when, long nanoseconds);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_set_context")]
    internal static partial void SetDispatchContext(nint dispatchObject, nint context);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_resume")]
    internal static partial void ResumeDispatch(nint dispatchObject);

    [LibraryImport(SystemLibrary, EntryPoint = "dispatch_release")]
    internal static partial void ReleaseDispatch(nint dispatchObject);

    /// <summary>CMTime: <see cref="Value"/> / <see cref="Timescale"/> seconds.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct MediaTime
    {
        public long Value;
        public int Timescale;
        public uint Flags;
        public long Epoch;
    }

    /// <summary>CMVideoDimensions.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct VideoDimensions
    {
        public int Width;
        public int Height;
    }

    /// <summary>The part of an Objective-C block that every block has.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BlockLiteral
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public nint Invoke;
        public nint Descriptor;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
    }
}
