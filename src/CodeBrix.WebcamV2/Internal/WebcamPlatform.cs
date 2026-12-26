using System;
using System.Collections.Generic;
using System.Threading;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Darwin;
using CodeBrix.WebcamV2.Internal.Linux;
using CodeBrix.WebcamV2.Internal.Windows;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>What each operating system provides: finding cameras and opening them.</summary>
internal abstract class WebcamPlatform
{
    private static WebcamPlatform current;

    /// <summary>
    /// The platform for this operating system. Windows, macOS and Linux are built in; on Android the package
    /// CodeBrix.WebcamV2.Android has to register itself first.
    /// </summary>
    public static WebcamPlatform Current
    {
        get
        {
            WebcamPlatform platform = Volatile.Read(ref current);
            if (platform != null) return platform;
            Interlocked.CompareExchange(ref current, CreateBuiltIn(), null);
            return Volatile.Read(ref current);
        }
    }

    /// <summary>Installs the platform to use from now on.</summary>
    public static void Register(WebcamPlatform platform) => Volatile.Write(ref current, platform);

    /// <summary>Describes every connected camera. A camera that cannot be read is left out, never fatal.</summary>
    public abstract IReadOnlyList<WebcamDevice> GetDevices();

    /// <summary>The ids of the connected cameras, without opening any of them; cheap enough to ask every second.</summary>
    public abstract IReadOnlyList<string> GetDeviceIds();

    public abstract ICaptureBackend CreateBackend(CaptureRequest request, ICaptureSink sink);

    private static WebcamPlatform CreateBuiltIn()
    {
        if (OperatingSystem.IsMacOS()) return new DarwinWebcamPlatform();
        if (OperatingSystem.IsLinux()) return new LinuxWebcamPlatform();
        if (OperatingSystem.IsWindows()) return new WindowsWebcamPlatform();
        if (OperatingSystem.IsAndroid())
        {
            throw new PlatformNotSupportedException(
                "On Android, add the package CodeBrix.WebcamV2.Android.MitLicenseForever and call AndroidWebcam.Register() before using a camera.");
        }

        throw new PlatformNotSupportedException("CodeBrix.WebcamV2 supports Windows, macOS, Linux and Android.");
    }
}
