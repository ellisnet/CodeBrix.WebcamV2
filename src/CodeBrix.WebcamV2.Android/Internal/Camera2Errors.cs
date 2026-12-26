using System;
using Android.Hardware.Camera2;
using Java.Lang;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>Turns what the camera service reports into exceptions that say what happened and what helps.</summary>
internal static class Camera2Errors
{
    public static WebcamException MissingPermission(string name) => new WebcamException(
        $"This app has no permission to use the camera '{name}'. Declare android.permission.CAMERA in the app's manifest and ask the user for it (Activity.RequestPermissions) before opening a camera.");

    public static WebcamException Disconnected(string name, System.Exception cause = null) => new WebcamException(
        $"Android took the camera '{name}' away. This happens when the app goes to the background, when another app with a higher priority opens the camera, and when a removable camera is unplugged.", cause);

    /// <summary>An error that the open camera, or the attempt to open it, reported to its callback.</summary>
    public static WebcamException FromDevice(string name, CameraError error) => error switch
    {
        CameraError.CameraInUse => InUse(name, null),
        CameraError.MaxCamerasInUse => TooManyOpen(name, null),
        CameraError.CameraDisabled => Disabled(name, null),
        CameraError.CameraService => new WebcamException($"The camera '{name}' stopped because Android's camera service failed. If it does not recover, restart the device."),
        _ => new WebcamException($"The camera '{name}' reported a fatal error (code {(int)error}) and has to be opened again.")
    };

    /// <summary>An exception from a call into the camera service.</summary>
    public static WebcamException FromException(string name, System.Exception error) => error switch
    {
        WebcamException known => known,
        CameraAccessException access => access.Reason switch
        {
            CameraAccessErrorType.InUse => InUse(name, access),
            CameraAccessErrorType.MaxCamerasInUse => TooManyOpen(name, access),
            CameraAccessErrorType.Disabled => Disabled(name, access),
            CameraAccessErrorType.Disconnected => Disconnected(name, access),
            _ => new WebcamException($"The camera '{name}' failed: {access.Message}", access)
        },
        SecurityException => new WebcamException($"Android does not allow this app to use the camera '{name}' now: {error.Message}", error),
        IllegalArgumentException => new WebcamException($"The camera '{name}' is not connected or refused the settings: {error.Message}", error),
        _ => new WebcamException($"The camera '{name}' failed: {error.Message}", error)
    };

    private static WebcamException InUse(string name, System.Exception cause) =>
        new WebcamException($"The camera '{name}' is in use by another app with a higher priority.", cause);

    private static WebcamException TooManyOpen(string name, System.Exception cause) =>
        new WebcamException($"The camera '{name}' cannot be opened while so many other cameras are open. Close one of them first.", cause);

    private static WebcamException Disabled(string name, System.Exception cause) =>
        new WebcamException($"Android has disabled the camera '{name}' for this app. Either the app is in the background, or a policy on this device forbids the camera.", cause);
}
