using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// Small helpers for calling Objective-C objects. A message to nil does nothing and answers 0, so a missing object ends
/// in an empty result and not in a crash. An Objective-C exception, in contrast, ends the process: whatever can raise
/// one has to be checked before the call.
/// </summary>
internal static unsafe class ObjectiveC
{
    // Loading AVFoundation registers its classes; without it GetClass finds none of them.
    private static readonly nint AVFoundation = Load(AVFoundationLibrary);
    private static readonly nint CoreVideo = Load(CoreVideoLibrary);

    public static nint Class(string name) => AVFoundation == 0 ? 0 : GetClass(name);

    public static nint Get(nint receiver, string selector) => Send(receiver, RegisterSelector(selector));

    public static nint Get(nint receiver, string selector, nint argument) => Send(receiver, RegisterSelector(selector), argument);

    public static bool Is(nint receiver, string selector) => SendForBoolean(receiver, RegisterSelector(selector)) != 0;

    public static bool Is(nint receiver, string selector, nint argument) => SendForBoolean(receiver, RegisterSelector(selector), argument) != 0;

    /// <summary>Creates an object that the caller owns and has to release.</summary>
    public static nint New(string className) => Get(Get(Class(className), "alloc"), "init");

    /// <summary>The value of a string constant of AVFoundation, or 0 when this macOS version does not have it.</summary>
    public static nint Constant(string symbol) => ReadConstant(AVFoundation, symbol);

    /// <summary>The value of a string constant of Core Video, or 0 when this macOS version does not have it.</summary>
    public static nint VideoConstant(string symbol) => ReadConstant(CoreVideo, symbol);

    /// <summary>Makes an NSString that lives until the current autorelease pool ends.</summary>
    public static nint ToNative(string text)
    {
        nint utf8 = Marshal.StringToCoTaskMemUTF8(text);
        try
        {
            return Get(Class("NSString"), "stringWithUTF8String:", utf8);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    /// <summary>Reads an NSString; null for nil.</summary>
    public static string ToText(nint text) => text == 0 ? null : Marshal.PtrToStringUTF8(Get(text, "UTF8String"));

    public static string GetText(nint receiver, string selector) => ToText(Get(receiver, selector));

    /// <summary>The elements of an NSArray, not retained: they live as long as the array.</summary>
    public static List<nint> ToList(nint array)
    {
        int count = (int)Get(array, "count");
        var items = new List<nint>(count);
        for (int i = 0; i < count; i++) items.Add(Get(array, "objectAtIndex:", i));
        return items;
    }

    /// <summary>
    /// Reads a CMTime property. It goes through key-value coding, which wraps the time in an object, because a method
    /// that returns so large a structure needs another way of calling on x64.
    /// </summary>
    public static MediaTime GetTime(nint receiver, string property)
    {
        MediaTime time = default;
        nint value = Get(receiver, "valueForKey:", ToNative(property));
        Send(value, RegisterSelector("getValue:size:"), (nint)(&time), sizeof(MediaTime));
        return time;
    }

    /// <summary>What an NSError says, or null for nil.</summary>
    public static string Describe(nint error) => GetText(error, "localizedDescription");

    private static nint Load(string path) => NativeLibrary.TryLoad(path, out nint library) ? library : 0;

    private static nint ReadConstant(nint library, string symbol) =>
        library != 0 && NativeLibrary.TryGetExport(library, symbol, out nint address) ? Marshal.ReadIntPtr(address) : 0;

    /// <summary>
    /// Collects the temporary objects that system calls hand out and frees them when it is disposed, on the same thread.
    /// Threads that are not macOS's own have no such pool, and without one those objects would never be freed.
    /// </summary>
    public readonly ref struct Pool
    {
        private readonly nint pool;

        private Pool(nint pool) => this.pool = pool;

        public static Pool Open() => new Pool(PushAutoreleasePool());

        public void Dispose() => PopAutoreleasePool(pool);
    }
}
