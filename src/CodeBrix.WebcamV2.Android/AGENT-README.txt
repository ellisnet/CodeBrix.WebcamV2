================================================================================
AGENT-README: CodeBrix.WebcamV2.Android
A Guide for AI Coding Agents — CONSUMING the CodeBrix.WebcamV2.Android.MitLicenseForever NuGet package
================================================================================

OVERVIEW
========
CodeBrix.WebcamV2.Android makes the cameras of Android phones and tablets
available to CodeBrix.WebcamV2. One call registers them; after that the device
list, sessions, consumers, overlays and photos of CodeBrix.WebcamV2 work as they
do on a desktop computer. The AGENT-README of
CodeBrix.WebcamV2.MitLicenseForever describes that API.

Target framework: net11.0-android37.1 or later, on Android API level 33 or
later. License: MIT.


INSTALLATION
============
    dotnet add package CodeBrix.WebcamV2.Android.MitLicenseForever

It brings CodeBrix.WebcamV2.MitLicenseForever in exactly the version it was built
with. Always update the two together.

The application's AndroidManifest.xml needs the first line, and should have the
second if the application is useful without a camera:

    <uses-permission android:name="android.permission.CAMERA" />
    <uses-feature android:name="android.hardware.camera.any" android:required="false" />


KEY NAMESPACES / USINGS
=======================
    using CodeBrix.WebcamV2;            // WebcamDevices
    using CodeBrix.WebcamV2.Android;    // AndroidWebcam
    using CodeBrix.WebcamV2.Capture;    // WebcamSession
    using CodeBrix.WebcamV2.Devices;    // WebcamDevice


CORE API REFERENCE
==================
static class AndroidWebcam
    void Register()
        Call it once when the application starts. More calls change nothing.
    bool HasCameraPermission
        Whether the user has allowed this application to use the camera.
    int GetSensorOrientation(string deviceId)
        0, 90, 180 or 270: how far to turn a picture clockwise so that it is
        upright on a device held in its natural orientation.
    LensFacing GetLensFacing(string deviceId)
        Android.Hardware.Camera2.LensFacing: Front, Back or External.

What is particular to Android:

    Controls     ExposureCompensation and Zoom, where the camera has them. Zoom
                 is in percent, 100 being none. The values stay in effect while
                 the application runs, also for the next session.
    Permission   Listing cameras works without it. Opening one without it throws
                 a WebcamException.
    Background   Android takes the camera away from an application that leaves
                 the foreground. The session raises Disconnected, and with
                 AutoReconnect it continues when the application is back.
    Sessions     One session per camera in an application. A second one is
                 refused; add a consumer to the first instead.


COMPLETE EXAMPLES
=================
Ask for permission and open the camera on the back:

    [Activity(Label = "Camera", MainLauncher = true)]
    public class MainActivity : Activity
    {
        private const int CameraRequest = 1;
        private WebcamSession session;
        private WebcamFrameConsumer consumer;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            AndroidWebcam.Register();
            if (AndroidWebcam.HasCameraPermission) _ = OpenCameraAsync();
            else RequestPermissions([Manifest.Permission.Camera], CameraRequest);
        }

        public override void OnRequestPermissionsResult(
            int requestCode, string[] permissions, Permission[] grantResults)
        {
            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
            if (AndroidWebcam.HasCameraPermission) _ = OpenCameraAsync();
        }

        protected override void OnDestroy()
        {
            _ = session?.DisposeAsync().AsTask();
            base.OnDestroy();
        }

        private async Task OpenCameraAsync()
        {
            try
            {
                var cameras = await WebcamDevices.GetDevicesAsync();
                WebcamDevice back = cameras.First(
                    camera => AndroidWebcam.GetLensFacing(camera.Id) == LensFacing.Back);
                session = await WebcamSession.OpenAsync(back);
                consumer = session.AddConsumer(new WebcamConsumerOptions
                {
                    OnFrame = frame => Log.Info("Camera", $"{frame.CaptureTime}")
                });
            }
            catch (WebcamException error)
            {
                Log.Error("Camera", error.Message);
            }
        }
    }


MINIMUM VIABLE PROJECT TEMPLATE
===============================
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <OutputType>Exe</OutputType>
        <TargetFramework>net11.0-android37.1</TargetFramework>
        <SupportedOSPlatformVersion>33</SupportedOSPlatformVersion>
        <ApplicationId>com.example.camera</ApplicationId>
      </PropertyGroup>
    </Project>

then: dotnet add package CodeBrix.WebcamV2.Android.MitLicenseForever


PERFORMANCE TIPS
================
- Ask for the size you need. Phone cameras offer very large ones, and each frame
  is copied.
- Close the session in OnStop when nothing is shown or sent in the background; an
  open camera uses a lot of power.


COMMON PITFALLS TO AVOID
========================
- Using WebcamDevices before AndroidWebcam.Register(): it throws a
  PlatformNotSupportedException.
- Forgetting the permission in the manifest. Android then refuses it without
  asking the user.
- Pictures lying on their side. Most phone sensors are built in sideways, and
  frames arrive as the sensor sees them. Turn them by GetSensorOrientation, and
  take the rotation of the display into account; the documentation comment of
  that method has the formulas.
- Expecting front camera pictures to be mirrored like in camera applications.
  They are not.


WHAT THIS PACKAGE DOES NOT DO
=============================
- It does not ask the user for permission and adds nothing to the manifest.
- It does not rotate or mirror frames.
- It does not control the torch, or offer slow motion modes.


WORKING EXAMPLES ON GITHUB
==========================
Everything after AndroidWebcam.Register() is the API of CodeBrix.WebcamV2:
https://github.com/ellisnet/CodeBrix.WebcamV2/tree/main/tests/CodeBrix.WebcamV2.Tests
    Capture/WebcamSessionTests.cs     opening, reading, photos, reconnecting
    Pipeline/FramePipelineTests.cs    several consumers, layouts, overlay, drops


QUICK REFERENCE CARD
====================
    at application start      AndroidWebcam.Register()
    allowed?                  AndroidWebcam.HasCameraPermission
    front or back             AndroidWebcam.GetLensFacing(device.Id)
    turn upright by           AndroidWebcam.GetSensorOrientation(device.Id)
    everything else           see CodeBrix.WebcamV2
