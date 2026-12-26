using System;
using Android;
using Android.App;
using Android.Content.PM;
using Android.Hardware.Camera2;
using CodeBrix.WebcamV2.Android.Internal;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;

namespace CodeBrix.WebcamV2.Android;

/// <summary>
/// Makes the cameras of an Android device available to CodeBrix.WebcamV2. Call <see cref="Register"/> once when the app
/// starts; after that <see cref="WebcamDevices"/> and <see cref="Capture.WebcamSession"/> work as on every other system.
/// </summary>
/// <remarks>
/// The app has to declare <c>android.permission.CAMERA</c> in its manifest and ask the user for it before it opens a
/// camera; this library does neither. Listing the cameras works without the permission. Android takes the camera away
/// from an app that goes to the background. The session then reports a disconnection and, unless
/// <see cref="Capture.WebcamSessionOptions.AutoReconnect"/> is off, continues when the app is in front again.
/// </remarks>
public static class AndroidWebcam
{
    private static readonly AndroidWebcamPlatform Platform = new AndroidWebcamPlatform();

    /// <summary>
    /// True when the user has allowed this app to use the camera. Without that, opening a camera throws a
    /// <see cref="WebcamException"/>.
    /// </summary>
    public static bool HasCameraPermission =>
        Application.Context.CheckSelfPermission(Manifest.Permission.Camera) == Permission.Granted;

    /// <summary>Installs the Android cameras in CodeBrix.WebcamV2. Calling it again changes nothing.</summary>
    public static void Register() => WebcamPlatform.Register(Platform);

    /// <summary>
    /// How far a camera's pictures have to be turned clockwise to be upright on a device held in its natural orientation,
    /// which for a phone is portrait.
    /// </summary>
    /// <remarks>
    /// Sessions deliver pictures the way the sensor is built in, which on most phones is on its side (90 or 270 degrees);
    /// nothing is rotated. When the device itself is held differently, take the display's rotation into account (the
    /// degrees that <c>Display.Rotation</c> stands for): a camera on the back needs
    /// <c>(orientation - display + 360) % 360</c> degrees clockwise, one on the front <c>(orientation + display) % 360</c>.
    /// Front pictures are not mirrored either. An external camera always reports 0 and is not affected by how the device is
    /// held. Ask again after a foldable device was folded or unfolded, because the answer can change with it.
    /// </remarks>
    /// <param name="deviceId">The camera, from <see cref="WebcamDevice.Id"/>.</param>
    /// <returns>0, 90, 180 or 270.</returns>
    /// <exception cref="WebcamException">The camera is not connected or cannot be asked.</exception>
    public static int GetSensorOrientation(string deviceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(deviceId);
        return Camera2DeviceProvider.ReadSensorOrientation(deviceId);
    }

    /// <summary>Which way a camera looks: with the screen, away from it, or wherever an external camera is pointed.</summary>
    /// <param name="deviceId">The camera, from <see cref="WebcamDevice.Id"/>.</param>
    /// <returns>The direction, in Android's own terms.</returns>
    /// <exception cref="WebcamException">The camera is not connected or cannot be asked.</exception>
    public static LensFacing GetLensFacing(string deviceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(deviceId);
        return Camera2DeviceProvider.ReadLensFacing(deviceId);
    }
}
