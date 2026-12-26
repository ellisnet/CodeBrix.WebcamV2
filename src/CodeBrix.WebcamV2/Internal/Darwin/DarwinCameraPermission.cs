using System;
using System.Runtime.InteropServices;
using System.Threading;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// Asks the user for permission to use cameras. Without it macOS lets a program open a camera but sends only black
/// pictures, so this has to be settled first.
/// </summary>
internal static unsafe class DarwinCameraPermission
{
    private const nint StatusNotDetermined = 0;
    private const nint StatusAuthorized = 3;
    private const int BlockIsGlobal = 1 << 28;

    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(60);
    private static readonly object Gate = new object();
    private static readonly AutoResetEvent Answered = new AutoResetEvent(false);
    private static nint answerBlock;

    /// <summary>Returns when cameras may be used; shows the system's question and waits when it was never answered.</summary>
    /// <exception cref="WebcamException">The permission is refused, or nobody answered in time.</exception>
    public static void Ensure()
    {
        nint mediaType = ObjectiveC.Constant("AVMediaTypeVideo");
        nint deviceClass = ObjectiveC.Class("AVCaptureDevice");
        if (mediaType == 0 || deviceClass == 0) throw new WebcamException("The macOS framework AVFoundation could not be loaded.");

        lock (Gate)
        {
            nint status = ObjectiveC.Get(deviceClass, "authorizationStatusForMediaType:", mediaType);
            if (status == StatusNotDetermined)
            {
                CheckUsageDescription();
                Answered.Reset();
                Send(deviceClass, RegisterSelector("requestAccessForMediaType:completionHandler:"), mediaType, GetAnswerBlock());
                Answered.WaitOne(AnswerLimit);
                status = ObjectiveC.Get(deviceClass, "authorizationStatusForMediaType:", mediaType);
            }

            if (status == StatusAuthorized) return;
            throw new WebcamException(status == StatusNotDetermined
                ? "macOS asked for permission to use the camera, but nobody answered. Try again and allow it."
                : "macOS does not allow this program to use the camera. Allow it in System Settings > Privacy & Security > Camera, then start the program again.");
        }
    }

    // macOS ends an app that asks without having explained why. A program that is not in an app bundle has no
    // identifier; for it the question comes in the name of the program that started it, such as Terminal.
    private static void CheckUsageDescription()
    {
        nint bundle = ObjectiveC.Get(ObjectiveC.Class("NSBundle"), "mainBundle");
        if (ObjectiveC.Get(bundle, "bundleIdentifier") == 0) return;
        if (ObjectiveC.Get(bundle, "objectForInfoDictionaryKey:", ObjectiveC.ToNative("NSCameraUsageDescription")) != 0) return;
        throw new WebcamException("The app's Info.plist has no NSCameraUsageDescription. macOS requires that text, which it shows to the user, before an app may use a camera.");
    }

    // The question may be answered long after the wait is over, so the block stays in memory for good. It captures
    // nothing, which makes it a "global" block that nobody copies or frees.
    private static nint GetAnswerBlock()
    {
        if (answerBlock != 0) return answerBlock;
        var descriptor = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
        descriptor->Size = (nuint)sizeof(BlockLiteral);
        var block = (BlockLiteral*)NativeMemory.AllocZeroed((nuint)sizeof(BlockLiteral));
        block->Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock");
        block->Flags = BlockIsGlobal;
        block->Invoke = (nint)(delegate* unmanaged<nint, byte, void>)&OnAnswer;
        block->Descriptor = (nint)descriptor;
        answerBlock = (nint)block;
        return answerBlock;
    }

    [UnmanagedCallersOnly]
    private static void OnAnswer(nint block, byte granted) => Answered.Set();
}
