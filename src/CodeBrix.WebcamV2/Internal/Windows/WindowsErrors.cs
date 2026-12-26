using System.Runtime.InteropServices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>Turns the error codes that Windows gives for cameras into messages that say what to do.</summary>
internal static class WindowsErrors
{
    internal const int AccessDenied = unchecked((int)0x80070005);
    internal const int FileNotFound = unchecked((int)0x80070002);
    internal const int PathNotFound = unchecked((int)0x80070003);
    internal const int SharingViolation = unchecked((int)0x80070020);
    internal const int DeviceNotFunctioning = unchecked((int)0x8007001F);
    internal const int Busy = unchecked((int)0x800700AA);
    internal const int NoSuchDevice = unchecked((int)0x800701B1);
    internal const int DeviceNotConnected = unchecked((int)0x8007048F);
    internal const int NoSystemResources = unchecked((int)0x800705AA);
    internal const int DeviceRemoved = unchecked((int)0x80070651);
    internal const int StartStreamingFailed = unchecked((int)0xC00D3704);
    internal const int DeviceInvalidated = unchecked((int)0xC00D3EA2);
    internal const int DevicePreempted = unchecked((int)0xC00D3EA3);

    /// <summary>
    /// Describes a failed call. <paramref name="problem"/> completes the sentence "The camera 'name' ..." for the errors
    /// that have no explanation of their own.
    /// </summary>
    public static WebcamException Failure(string deviceName, string problem, int result) => new WebcamException(result switch
    {
        AccessDenied => $"Windows does not let this program use the camera '{deviceName}'. Allow camera access, also for desktop apps, in the Windows settings under Privacy & security, Camera. If it is allowed, another program may have reserved the camera.",
        SharingViolation or Busy or DevicePreempted => $"The camera '{deviceName}' is in use by another program.",
        StartStreamingFailed => $"The camera '{deviceName}' could not start sending pictures. Most often another program is using it; close that program, or try a smaller mode.",
        NoSystemResources => $"The USB connection of the camera '{deviceName}' has too little bandwidth left. Choose a Motion JPEG or smaller mode, or another USB port.",
        FileNotFound or PathNotFound or NoSuchDevice or DeviceNotConnected or DeviceRemoved or DeviceInvalidated => $"The camera '{deviceName}' was unplugged.",
        DeviceNotFunctioning => $"The camera '{deviceName}' was unplugged or stopped working.",
        _ => $"The camera '{deviceName}' {problem} (error 0x{result:X8})."
    }, Marshal.GetExceptionForHR(result, -1));

    public static void Check(int result, string deviceName, string problem)
    {
        if (result < 0) throw Failure(deviceName, problem, result);
    }
}
