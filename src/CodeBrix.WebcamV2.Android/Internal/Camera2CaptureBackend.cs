using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.OS;
using Android.Views;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;
using CodeBrix.WebcamV2.Internal.Pipeline;
using Java.Nio;
using CaptureRequest = CodeBrix.WebcamV2.Internal.CaptureRequest;
using CaptureRequestKeys = Android.Hardware.Camera2.CaptureRequest;
using Range = Android.Util.Range;
using ThreadPriority = Android.OS.ThreadPriority;
using Trace = System.Diagnostics.Trace;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// Captures from a Camera2 camera through an image reader. Opening goes from callback to callback on the capture thread:
/// the camera opens, then its session is configured, then the first picture arrives, and with that Start returns.
/// </summary>
internal sealed class Camera2CaptureBackend : ICaptureBackend
{
    private const int ImageCount = 4;
    private const int StallCheckMilliseconds = 1000;
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OldestPlausibleFrame = TimeSpan.FromSeconds(1);

    private readonly CaptureRequest request;
    private readonly ICaptureSink sink;
    private readonly Camera2Settings settings;
    private readonly int width;
    private readonly int height;
    private readonly object gate = new object();
    private readonly TaskCompletionSource<CaptureFormat> started = new TaskCompletionSource<CaptureFormat>(TaskCreationOptions.RunContinuationsAsynchronously);

    private HandlerThread thread;
    private Handler handler;
    private ImageReader reader;
    private Surface surface;
    private CameraDevice camera;
    private CameraCaptureSession session;
    private CaptureRequestKeys.Builder requestBuilder;
    private (int Lowest, int Highest)? rateRange;
    private bool usesBootClock;
    private TimeSpan bootClockOffset;
    private volatile bool stopping;

    // Used on the capture thread only.
    private bool isDelivering;
    private bool isLost;
    private long lastPicture;
    private VideoColorRange range;
    private VideoColorMatrix matrix;

    public Camera2CaptureBackend(CaptureRequest request, ICaptureSink sink, Camera2Settings settings)
    {
        this.request = request;
        this.sink = sink;
        this.settings = settings;
        width = request.Mode.Width;
        height = request.Mode.Height;
    }

    public CaptureFormat Start()
    {
        try
        {
            if (!settings.TryAttach(this)) throw new WebcamException($"The camera '{request.DeviceName}' is already open in this app.");
            if (!AndroidWebcam.HasCameraPermission) throw Camera2Errors.MissingPermission(request.DeviceName);
            Open();
            return WaitForFirstPicture();
        }
        catch (Exception error)
        {
            Dispose();
            // The camera may have reported the failure to its callback as well; looking at it here marks it as handled.
            _ = started.Task.Exception;
            if (error is WebcamException) throw;
            throw Camera2Errors.FromException(request.DeviceName, error);
        }
    }

    public void Dispose()
    {
        stopping = true;
        lock (gate)
        {
            if (camera != null) CloseCamera(camera);
        }

        // Callbacks that are already waiting still run, so a camera that has just opened is closed again by OnOpened.
        thread?.QuitSafely();
        thread?.Join();

        lock (gate)
        {
            session?.Dispose();
            session = null;
            requestBuilder?.Dispose();
            requestBuilder = null;
            camera?.Dispose();
            camera = null;
        }

        surface?.Dispose();
        surface = null;
        reader?.Close();
        reader?.Dispose();
        reader = null;
        thread?.Dispose();
        thread = null;

        // The handler and the callback objects are left to the garbage collector: the camera service keeps references to
        // them and may still use them for a moment, which a disposed object would answer by crashing the app.
        handler = null;
        settings.Detach(this);
    }

    /// <summary>Sends the current control values to the camera if it is running.</summary>
    public void ApplySettings()
    {
        lock (gate)
        {
            if (!stopping && session != null) SendRequest();
        }
    }

    public void OnOpened(CameraDevice opened) => Guard(() =>
    {
        lock (gate)
        {
            if (stopping)
            {
                CloseCamera(opened);
                return;
            }

            camera = opened;
            requestBuilder = camera.CreateCaptureRequest(CameraTemplate.Record);
            requestBuilder.AddTarget(surface);
            if (rateRange is { } rates)
            {
                using var target = new Range(Java.Lang.Integer.ValueOf(rates.Lowest), Java.Lang.Integer.ValueOf(rates.Highest));
                requestBuilder.Set(CaptureRequestKeys.ControlAeTargetFpsRange, target);
            }

            // The rate is given at configuration time too, because changing it afterwards can make the camera start again.
            using CaptureRequestKeys parameters = requestBuilder.Build();
            using var output = new OutputConfiguration(surface) { TimestampBase = (int)TimestampBase.Sensor };
            using var configuration = new SessionConfiguration((int)SessionType.Regular, [output], new HandlerExecutor(handler), new SessionStateCallback(this));
            configuration.SessionParameters = parameters;
            camera.CreateCaptureSession(configuration);
        }
    });

    public void OnConfigured(CameraCaptureSession configured) => Guard(() =>
    {
        lock (gate)
        {
            if (stopping) return;
            session = configured;
            SendRequest();
        }
    });

    public void OnConfigureFailed() =>
        Fail(new WebcamException($"The camera '{request.DeviceName}' refused the mode {request.Mode}."));

    public void OnDisconnected(CameraDevice device) => Guard(() =>
    {
        KeepForClosing(device);
        Fail(Camera2Errors.Disconnected(request.DeviceName));
    });

    public void OnError(CameraDevice device, CameraError error) => Guard(() =>
    {
        KeepForClosing(device);
        Fail(Camera2Errors.FromDevice(request.DeviceName, error));
    });

    public void OnImageAvailable(ImageReader source)
    {
        if (stopping || isLost) return;
        try
        {
            using Image image = source.AcquireNextImage();
            if (image == null) return;
            try
            {
                Process(image);
            }
            finally
            {
                image.Close();
            }

            lastPicture = Stopwatch.GetTimestamp();
        }
        catch (Exception error)
        {
            Fail(new WebcamException($"Capturing from the camera '{request.DeviceName}' failed.", error));
        }
    }

    private void Open()
    {
        string cameraId = Camera2Naming.ToCameraId(request.DeviceId);
        CameraManager manager = Camera2DeviceProvider.Manager;
        using (CameraCharacteristics characteristics = manager.GetCameraCharacteristics(cameraId))
        {
            if (!Camera2DeviceProvider.ReadSizes(characteristics).Any(size => size.Width == width && size.Height == height))
            {
                throw new WebcamException($"The camera '{request.DeviceName}' does not have the mode {request.Mode}.");
            }

            IReadOnlyList<(int Lowest, int Highest)> ranges = Camera2DeviceProvider.ReadRateRanges(characteristics);
            int chosen = Camera2FrameRates.ChooseRange(ranges, request.Mode.FrameRate, request.HoldFrameRate);
            if (chosen >= 0) rateRange = ranges[chosen];
            usesBootClock = (int)characteristics.Get(CameraCharacteristics.SensorInfoTimestampSource) == (int)SensorInfoTimestampSource.Realtime;
        }

        if (usesBootClock) bootClockOffset = MeasureBootClockOffset();

        thread = new HandlerThread("Webcam capture", (int)ThreadPriority.Video);
        thread.Start();
        handler = new Handler(thread.Looper);
        reader = ImageReader.NewInstance(width, height, ImageFormatType.Yuv420888, ImageCount);
        reader.SetOnImageAvailableListener(new ImageListener(this), handler);
        surface = reader.Surface;
        manager.OpenCamera(cameraId, new DeviceStateCallback(this), handler);
    }

    private CaptureFormat WaitForFirstPicture()
    {
        try
        {
            return started.Task.WaitAsync(StartLimit).GetAwaiter().GetResult();
        }
        catch (TimeoutException)
        {
            // If a picture or an error came in this very moment, that is the result instead.
            started.TrySetException(new WebcamException($"The camera '{request.DeviceName}' has sent no picture within {StartLimit.TotalSeconds:0} seconds."));
            return started.Task.GetAwaiter().GetResult();
        }
    }

    // Called with the lock held.
    private void SendRequest()
    {
        if (settings.Get(WebcamControlKind.ExposureCompensation) is { } steps)
        {
            requestBuilder.Set(CaptureRequestKeys.ControlAeExposureCompensation, Java.Lang.Integer.ValueOf(steps));
        }

        if (settings.Get(WebcamControlKind.Zoom) is { } percent)
        {
            requestBuilder.Set(CaptureRequestKeys.ControlZoomRatio, Java.Lang.Float.ValueOf(Camera2Zoom.ToRatio(percent)));
        }

        using CaptureRequestKeys built = requestBuilder.Build();
        session.SetRepeatingRequest(built, null, null);
    }

    private void Process(Image image)
    {
        if (!isDelivering)
        {
            isDelivering = true;
            (range, matrix) = Camera2Colors.Read((int)image.DataSpace);
            lastPicture = Stopwatch.GetTimestamp();
            handler.PostDelayed(CheckStalled, StallCheckMilliseconds);
            started.TrySetResult(new CaptureFormat(width, height, request.Mode.FrameRate, range, matrix));
        }

        if (!sink.WantsFrames) return;

        Image.Plane[] planes = image.GetPlanes();
        YuvPlane luma = ReadPlane(planes[0]);
        YuvPlane u = ReadPlane(planes[1]);
        YuvPlane v = ReadPlane(planes[2]);
        int chromaWidth = (width + 1) / 2;
        int chromaHeight = (height + 1) / 2;
        if (!luma.Holds(width, height) || !u.Holds(chromaWidth, chromaHeight) || !v.Holds(chromaWidth, chromaHeight)) return;

        TimeSpan time = ReadTime(image.Timestamp);
        FrameBuffer frame = sink.RentFrame(VideoPixelLayout.I420, width, height);
        FlexibleYuvConverter.ToI420(in luma, in u, in v, frame);
        frame.Range = range;
        frame.Matrix = matrix;
        sink.Deliver(frame, time);
    }

    // The memory belongs to the image and stays valid until that is closed, also when the objects describing it are gone.
    private static YuvPlane ReadPlane(Image.Plane plane)
    {
        using (plane)
        using (ByteBuffer buffer = plane.Buffer)
        {
            return new YuvPlane(buffer.GetDirectBufferAddress(), buffer.Capacity(), plane.RowStride, plane.PixelStride);
        }
    }

    // Camera time is either the monotonic clock, which WebcamClock uses as well, or the time since the device was
    // started. The two drift apart only while the device sleeps. Anything implausible is replaced by the time now.
    private TimeSpan ReadTime(long nanoseconds)
    {
        TimeSpan sensorTime = TimeSpan.FromTicks(nanoseconds / TimeSpan.NanosecondsPerTick);
        TimeSpan now = WebcamClock.Now;
        if (!usesBootClock) return IsPlausible(sensorTime, now) ? sensorTime : now;
        if (!IsPlausible(sensorTime + bootClockOffset, now)) bootClockOffset = MeasureBootClockOffset();
        TimeSpan time = sensorTime + bootClockOffset;
        return IsPlausible(time, now) ? time : now;
    }

    private static bool IsPlausible(TimeSpan time, TimeSpan now) => time <= now && now - time <= OldestPlausibleFrame;

    // What to add to boot time to get WebcamClock time. The thread can be interrupted between reading the two clocks, so
    // the closest of a few readings counts.
    private static TimeSpan MeasureBootClockOffset()
    {
        TimeSpan offset = default;
        TimeSpan closest = TimeSpan.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            TimeSpan before = WebcamClock.Now;
            TimeSpan boot = TimeSpan.FromTicks(SystemClock.ElapsedRealtimeNanos() / TimeSpan.NanosecondsPerTick);
            TimeSpan duration = WebcamClock.Now - before;
            if (duration >= closest) continue;
            closest = duration;
            offset = before + duration / 2 - boot;
        }

        return offset;
    }

    private void CheckStalled()
    {
        if (stopping || isLost) return;
        if (Stopwatch.GetElapsedTime(lastPicture) > StallLimit)
        {
            Fail(new WebcamException($"The camera '{request.DeviceName}' has sent no pictures for {StallLimit.TotalSeconds:0} seconds."));
            return;
        }

        handler.PostDelayed(CheckStalled, StallCheckMilliseconds);
    }

    private void KeepForClosing(CameraDevice device)
    {
        lock (gate)
        {
            if (stopping) CloseCamera(device);
            else camera ??= device;
        }
    }

    private void CloseCamera(CameraDevice device)
    {
        try
        {
            device.Close();
        }
        catch (Exception error)
        {
            Trace.WriteLine($"CodeBrix.WebcamV2: closing '{request.DeviceName}' failed: {error.Message}");
        }
    }

    // An exception must not leave a callback, because there it would end the app.
    private void Guard(Action callback)
    {
        try
        {
            callback();
        }
        catch (Exception error)
        {
            Fail(Camera2Errors.FromException(request.DeviceName, error));
        }
    }

    // Before Start has returned, the reason is what Start throws; after that the camera is lost.
    private void Fail(WebcamException reason)
    {
        if (stopping || isLost) return;
        isLost = true;
        if (!started.TrySetException(reason) && started.Task.IsCompletedSuccessfully) sink.CaptureLost(reason);
    }
}
