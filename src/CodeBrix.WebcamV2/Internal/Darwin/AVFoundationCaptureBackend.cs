using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinDeviceInfo;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// Captures from a camera with an AVCaptureSession. macOS decodes and unpacks what the camera sends and hands over
/// NV12.
/// </summary>
internal sealed unsafe class AVFoundationCaptureBackend : ICaptureBackend
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan FirstPictureLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(5);
    private static readonly nint MatrixKey = ObjectiveC.VideoConstant("kCVImageBufferYCbCrMatrixKey");
    private static readonly nint MatrixBt709 = ObjectiveC.VideoConstant("kCVImageBufferYCbCrMatrix_ITU_R_709_2");

    private readonly CaptureRequest request;
    private readonly ICaptureSink sink;
    private readonly int width;
    private readonly int height;
    private readonly ManualResetEventSlim firstPicture = new ManualResetEventSlim(false);
    private nint camera;
    private nint input;
    private nint output;
    private nint session;
    private nint sessionClock;
    private CaptureQueue queue;
    private VideoColorRange range;
    private VideoColorMatrix matrix;
    private long lastPicture;
    private volatile bool delivering;
    private volatile bool stopping;

    public AVFoundationCaptureBackend(CaptureRequest request, ICaptureSink sink)
    {
        this.request = request;
        this.sink = sink;
        width = request.Mode.Width;
        height = request.Mode.Height;
    }

    public CaptureFormat Start()
    {
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        try
        {
            DarwinCameraPermission.Ensure();
            queue = new CaptureQueue(OnSample, OnTimer);
            Connect();
            Configure();

            sessionClock = ObjectiveC.Get(session, "synchronizationClock");
            if (sessionClock != 0) RetainCore(sessionClock);

            // Only a picture says which colour matrix it has. A camera that takes longer gets the benefit of the doubt.
            VideoColorRange agreedRange = range;
            VideoColorMatrix agreedMatrix = matrix;
            if (firstPicture.Wait(FirstPictureLimit)) (agreedRange, agreedMatrix) = (range, matrix);
            delivering = true;
            queue.StartTimer(CheckInterval);
            return new CaptureFormat(width, height, request.Mode.FrameRate, agreedRange, agreedMatrix);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        stopping = true;
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        if (session != 0)
        {
            Send(output, RegisterSelector("setSampleBufferDelegate:queue:"), 0, 0);
            ObjectiveC.Get(session, "stopRunning");
        }

        // Waits for a picture that is still being worked on.
        queue?.Dispose();
        queue = null;
        firstPicture.Dispose();

        FreeObject(ref session);
        FreeObject(ref output);
        FreeObject(ref input);
        FreeObject(ref camera);
        if (sessionClock != 0) ReleaseCore(sessionClock);
        sessionClock = 0;
    }

    private void Connect()
    {
        camera = Retain(DarwinDeviceProvider.FindCamera(request.DeviceId));
        if (camera == 0) throw new WebcamException($"The camera '{request.DeviceName}' is not connected.");

        nint error = 0;
        input = Send(ObjectiveC.Get(ObjectiveC.Class("AVCaptureDeviceInput"), "alloc"), RegisterSelector("initWithDevice:error:"), camera, (nint)(&error));
        if (input == 0) throw Failure("could not be opened", error);
        output = ObjectiveC.New("AVCaptureVideoDataOutput");
        session = ObjectiveC.New("AVCaptureSession");

        if (!ObjectiveC.Is(session, "canAddInput:", input)) throw Failure("cannot be used for capturing", 0);
        ObjectiveC.Get(session, "addInput:", input);
        if (!ObjectiveC.Is(session, "canAddOutput:", output)) throw Failure("cannot be used for capturing", 0);
        ObjectiveC.Get(session, "addOutput:", output);
    }

    // On macOS a session sets the camera's format by itself when it starts, except while the program holds the camera's
    // configuration lock. So the lock is kept from choosing the format until the session runs.
    private void Configure()
    {
        nint error = 0;
        if (!ObjectiveC.Is(camera, "lockForConfiguration:", (nint)(&error))) throw Failure("could not be configured", error);
        try
        {
            nint format = FindFormat(out List<DurationRange> durations);
            ObjectiveC.Get(camera, "setActiveFormat:", format);
            if (TryFindDurations(durations, request.Mode.FrameRate, request.HoldFrameRate, out MediaTime shortest, out MediaTime longest))
            {
                // The longest first, so that it is never below the shortest in between.
                SendTime(camera, RegisterSelector("setActiveVideoMaxFrameDuration:"), longest);
                SendTime(camera, RegisterSelector("setActiveVideoMinFrameDuration:"), shortest);
            }

            // What the output offers depends on the active format, so it comes after it.
            ConfigureOutput(format);
            Volatile.Write(ref lastPicture, Stopwatch.GetTimestamp());
            ObjectiveC.Get(session, "startRunning");
            if (!ObjectiveC.Is(session, "isRunning")) throw Failure("could not be started", 0);

            (uint code, int activeWidth, int activeHeight) = DarwinDeviceProvider.ReadFormat(ObjectiveC.Get(camera, "activeFormat"));
            if (activeWidth != width || activeHeight != height || ToFourCc(code) != request.Mode.FourCc)
            {
                throw new WebcamException($"The camera '{request.DeviceName}' answered {ToFourCc(code)} {activeWidth}x{activeHeight} when asked for {request.Mode}.");
            }
        }
        finally
        {
            ObjectiveC.Get(camera, "unlockForConfiguration");
        }
    }

    private nint FindFormat(out List<DurationRange> durations)
    {
        foreach (nint format in ObjectiveC.ToList(ObjectiveC.Get(camera, "formats")))
        {
            (uint code, int formatWidth, int formatHeight) = DarwinDeviceProvider.ReadFormat(format);
            if (formatWidth != width || formatHeight != height || ToFourCc(code) != request.Mode.FourCc) continue;
            durations = DarwinDeviceProvider.ReadDurations(format);
            if (durations.Count == 0 || TryFindDurations(durations, request.Mode.FrameRate, true, out _, out _)) return format;
        }

        throw new WebcamException($"The camera '{request.DeviceName}' does not have the mode {request.Mode}.");
    }

    private void ConfigureOutput(nint format)
    {
        uint pixelFormat = ChoosePixelFormat(DarwinDeviceProvider.ReadFormat(format).Code);
        range = RangeOf(pixelFormat);
        nint description = ObjectiveC.Get(format, "formatDescription");
        matrix = MatrixOf(description == 0 ? 0 : GetExtension(description, MatrixKey));

        // The size is the camera's own, so nothing is scaled. Stating it keeps the pictures at this size even when
        // another program that uses the camera too changes its format.
        nint settings = ObjectiveC.Get(ObjectiveC.Class("NSMutableDictionary"), "dictionary");
        AddSetting(settings, "kCVPixelBufferPixelFormatTypeKey", pixelFormat);
        AddSetting(settings, "kCVPixelBufferWidthKey", (uint)width);
        AddSetting(settings, "kCVPixelBufferHeightKey", (uint)height);
        ObjectiveC.Get(output, "setVideoSettings:", settings);
        SendBoolean(output, RegisterSelector("setAlwaysDiscardsLateVideoFrames:"), 1);
        Send(output, RegisterSelector("setSampleBufferDelegate:queue:"), queue.Receiver, queue.Queue);
    }

    // NV12 in the range the camera itself uses if it sends NV12; otherwise limited range, which is what cameras use.
    private uint ChoosePixelFormat(uint cameraFormat)
    {
        bool hasLimited = false;
        bool hasFull = false;
        foreach (nint number in ObjectiveC.ToList(ObjectiveC.Get(output, "availableVideoCVPixelFormatTypes")))
        {
            uint offered = (uint)SendForInt32(number, RegisterSelector("unsignedIntValue"));
            if (offered == Nv12Limited) hasLimited = true;
            else if (offered == Nv12Full) hasFull = true;
        }

        if (hasFull && (cameraFormat == Nv12Full || !hasLimited)) return Nv12Full;
        return hasLimited ? Nv12Limited : throw Failure("offers no picture format this library can read", 0);
    }

    private static void AddSetting(nint settings, string keyName, uint value)
    {
        nint number = SendUInt32(ObjectiveC.Class("NSNumber"), RegisterSelector("numberWithUnsignedInt:"), value);
        Send(settings, RegisterSelector("setObject:forKey:"), number, ObjectiveC.VideoConstant(keyName));
    }

    private void OnTimer()
    {
        if (!delivering) return;
        try
        {
            if (!ObjectiveC.Is(camera, "isConnected")) Lose(new WebcamException($"The camera '{request.DeviceName}' was unplugged."));
            else if (!ObjectiveC.Is(session, "isRunning")) Lose(new WebcamException($"The camera '{request.DeviceName}' stopped working."));
            else if (Stopwatch.GetElapsedTime(Volatile.Read(ref lastPicture)) > StallLimit)
            {
                Lose(new WebcamException($"The camera '{request.DeviceName}' has sent no pictures for {StallLimit.TotalSeconds:0} seconds."));
            }
        }
        catch (Exception error)
        {
            Trace.WriteLine($"CodeBrix.WebcamV2: checking the camera failed: {error}");
        }
    }

    private void OnSample(nint sampleBuffer)
    {
        try
        {
            Process(sampleBuffer);
        }
        catch (Exception error)
        {
            try
            {
                Lose(new WebcamException($"Capturing from the camera '{request.DeviceName}' failed.", error));
            }
            catch (Exception second)
            {
                // An exception must not leave this method: there is only Objective-C code above it.
                Trace.WriteLine($"CodeBrix.WebcamV2: reporting a lost camera failed: {second}");
            }
        }
    }

    // Both callers run on the capture queue, one after the other, so this happens once at most. Closing the camera also
    // makes the session stop running, which is no loss.
    private void Lose(WebcamException reason)
    {
        if (!delivering || stopping) return;
        delivering = false;
        sink.CaptureLost(reason);
    }

    private void Process(nint sampleBuffer)
    {
        nint image = GetImageBuffer(sampleBuffer);
        if (image == 0 || GetWidth(image) != (nuint)width || GetHeight(image) != (nuint)height) return;
        uint pixelFormat = GetPixelFormat(image);
        if (pixelFormat is not (Nv12Limited or Nv12Full)) return;
        Volatile.Write(ref lastPicture, Stopwatch.GetTimestamp());

        if (!delivering)
        {
            if (firstPicture.IsSet) return;
            range = RangeOf(pixelFormat);
            matrix = ReadMatrix(image);
            firstPicture.Set();
            return;
        }

        if (stopping || !sink.WantsFrames || LockPixels(image, LockReadOnly) != 0) return;
        FrameBuffer frame;
        try
        {
            byte* luma = GetPlane(image, 0);
            byte* chroma = GetPlane(image, 1);
            if (luma == null || chroma == null) return;
            frame = sink.RentFrame(VideoPixelLayout.I420, width, height);
            PlaneConverter.Nv12ToI420(luma, (int)GetStride(image, 0), chroma, (int)GetStride(image, 1), false, frame);
        }
        finally
        {
            UnlockPixels(image, LockReadOnly);
        }

        frame.Range = RangeOf(pixelFormat);
        frame.Matrix = ReadMatrix(image);
        sink.Deliver(frame, ReadTime(sampleBuffer));
    }

    // Times are on the session's clock, which can be the camera's own.
    private TimeSpan ReadTime(nint sampleBuffer)
    {
        TimeSpan now = WebcamClock.Now;
        MediaTime time = GetPresentationTime(sampleBuffer);
        if (sessionClock != 0 && IsNumeric(in time)) time = ConvertTime(time, sessionClock, GetHostClock());
        return ToCaptureTime(in time, now);
    }

    private static VideoColorRange RangeOf(uint pixelFormat) => pixelFormat == Nv12Full ? VideoColorRange.Full : VideoColorRange.Limited;

    private static VideoColorMatrix ReadMatrix(nint image)
    {
        nint value = CopyAttachment(image, MatrixKey, null);
        VideoColorMatrix result = MatrixOf(value);
        if (value != 0) ReleaseCore(value);
        return result;
    }

    // As on the other systems, BT.601 unless the camera says otherwise.
    private static VideoColorMatrix MatrixOf(nint value) =>
        value != 0 && AreEqual(value, MatrixBt709) != 0 ? VideoColorMatrix.Bt709 : VideoColorMatrix.Bt601;

    private static void FreeObject(ref nint instance)
    {
        if (instance != 0) Release(instance);
        instance = 0;
    }

    private WebcamException Failure(string problem, nint error)
    {
        string reason = ObjectiveC.Describe(error);
        return new WebcamException($"The camera '{request.DeviceName}' {problem}{(reason == null ? "." : ": " + reason)}");
    }
}
