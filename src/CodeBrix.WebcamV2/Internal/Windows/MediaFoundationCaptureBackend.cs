using System;
using System.Diagnostics;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;
using static CodeBrix.WebcamV2.Internal.Windows.MediaFoundation;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Captures through a Media Foundation source reader. Uncompressed YUV comes as the camera sends it; Motion JPEG goes
/// through the decoder of Windows, and RGB through its colour converter.
/// </summary>
internal sealed unsafe class MediaFoundationCaptureBackend : ICaptureBackend
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(5);
    // Some cameras need seconds to switch on, and only the first answer tells whether the camera is free.
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CancelLimit = TimeSpan.FromSeconds(2);

    private readonly CaptureRequest request;
    private readonly ICaptureSink sink;
    private readonly SampleClock clock = new SampleClock();
    private MediaFoundationSource source;
    private SourceReaderCallback callback;
    private MediaFoundationReader reader;
    private PictureType picture;
    private int? savedExposurePriority;
    private Thread thread;
    private volatile bool stopping;

    public MediaFoundationCaptureBackend(CaptureRequest request, ICaptureSink sink)
    {
        this.request = request;
        this.sink = sink;
    }

    public CaptureFormat Start()
    {
        try
        {
            MtaThread.Run(Open);
            thread = new Thread(Capture) { IsBackground = true, Name = "Webcam capture", Priority = ThreadPriority.AboveNormal };
            thread.Start();
            return new CaptureFormat(request.Mode.Width, request.Mode.Height, picture.FrameRate.IsSpecified ? picture.FrameRate : request.Mode.FrameRate, picture.Range, picture.Matrix);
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
        thread?.Join();
        thread = null;
        if (callback != null || source != null) MtaThread.Run(Close);
    }

    private void Open()
    {
        source = MediaFoundationSource.Open(request.DeviceId, request.DeviceName);
        callback = new SourceReaderCallback();
        reader = new MediaFoundationReader(source, request.DeviceName, callback, request.Mode.Format == WebcamPixelFormat.Rgb);
        Negotiate();
        if (request.HoldFrameRate) HoldFrameRate();
        source.Share();

        // The camera starts with the first request, and only its answer says whether that worked.
        WindowsErrors.Check(reader.RequestPicture(), request.DeviceName, "could not be started");
        if (!callback.WaitForAnswer(StartLimit, out SourceReaderCallback.Answer first))
        {
            throw new WebcamException($"The camera '{request.DeviceName}' was started but has sent no pictures for {StartLimit.TotalSeconds:0} seconds.");
        }

        WindowsErrors.Check(first.Status, request.DeviceName, "could not be started");
    }

    private void Close()
    {
        if (savedExposurePriority is { } saved)
        {
            CameraControlProperties.SetExposurePriority(source.Pointer, saved);
            savedExposurePriority = null;
        }

        if (reader != null)
        {
            // An unplugged camera answers with an error, and then there is nothing to wait for.
            if (reader.Cancel() >= 0) callback.WaitForFlush(CancelLimit);
            reader.Dispose();
            reader = null;
        }

        callback?.Close();
        callback = null;
        source?.Dispose();
        source = null;
    }

    private void Negotiate()
    {
        WebcamMode mode = request.Mode;
        reader.SelectMode(mode);
        if (mode.Format == WebcamPixelFormat.Mjpeg)
        {
            // Named colours first: they are what is in a JPEG picture. A decoder that does not know the attributes refuses
            // them, and one that has no NV12 has YUY2.
            int result = reader.TrySetOutput(MediaFoundationFormats.Nv12, RangeFull);
            if (result < 0) result = reader.TrySetOutput(MediaFoundationFormats.Nv12, 0);
            if (result < 0) result = reader.TrySetOutput(MediaFoundationFormats.Yuy2, 0);
            WindowsErrors.Check(result, request.DeviceName, "sends Motion JPEG, which this Windows cannot decode");
        }
        else if (mode.Format == WebcamPixelFormat.Rgb)
        {
            int result = reader.TrySetOutput(MediaFoundationFormats.Nv12, RangeLimited);
            if (result < 0) result = reader.TrySetOutput(MediaFoundationFormats.Nv12, 0);
            WindowsErrors.Check(result, request.DeviceName, $"sends {mode.FourCc}, which this Windows cannot convert");
        }

        ReadPictureType();
    }

    private void ReadPictureType()
    {
        PictureType type = reader.ReadPictureType(request.Mode.Format);
        int width = request.Mode.Width;
        int height = request.Mode.Height;
        // A decoder may round the size up to whole blocks of 16 pixels.
        bool fits = type.Width >= width && type.Width < width + 16 && type.Height >= height && type.Height < height + 16;
        bool isKnown = type.Format is WebcamPixelFormat.Nv12 or WebcamPixelFormat.Yuyv or WebcamPixelFormat.Uyvy or WebcamPixelFormat.I420 or WebcamPixelFormat.Gray;
        if (!fits || !isKnown) throw new WebcamException($"The camera '{request.DeviceName}' answered {type.FourCc} {type.Width}x{type.Height} when asked for {request.Mode}.");
        picture = type;
    }

    // In automatic exposure many cameras halve their frame rate in a dim room, unless this property is off.
    private void HoldFrameRate()
    {
        if (CameraControlProperties.GetExposurePriority(source.Pointer, out int before) < 0 || before == 0) return;
        if (CameraControlProperties.SetExposurePriority(source.Pointer, 0) >= 0) savedExposurePriority = before;
    }

    private void Capture()
    {
        WebcamException reason;
        try
        {
            reason = CaptureUntilStopped();
        }
        catch (WebcamException error)
        {
            reason = error;
        }
        catch (Exception error)
        {
            reason = new WebcamException($"Capturing from the camera '{request.DeviceName}' failed.", error);
        }

        if (reason != null && !stopping) sink.CaptureLost(reason);
    }

    // Returns null when asked to stop, otherwise why the camera is lost.
    private WebcamException CaptureUntilStopped()
    {
        long lastPicture = Stopwatch.GetTimestamp();
        while (!stopping)
        {
            if (callback.TryTake(PollInterval, out SourceReaderCallback.Answer answer))
            {
                using var sample = new ComPointer((void*)answer.Sample);
                if (answer.Status < 0) return WindowsErrors.Failure(request.DeviceName, "stopped", answer.Status);
                if ((answer.StreamFlags & (StreamError | StreamEnd)) != 0) return new WebcamException($"The camera '{request.DeviceName}' stopped sending pictures.");
                if ((answer.StreamFlags & StreamCurrentTypeChanged) != 0) ReadPictureType();

                // Asking for the next picture before converting this one lets Windows decode it in the meantime.
                int result = reader.RequestPicture();
                if (result < 0) return WindowsErrors.Failure(request.DeviceName, "stopped", result);
                if (!sample.IsNull)
                {
                    lastPicture = Stopwatch.GetTimestamp();
                    Process(sample.Value, answer.Timestamp);
                }
            }

            if (Stopwatch.GetElapsedTime(lastPicture) > StallLimit)
            {
                return new WebcamException($"The camera '{request.DeviceName}' has sent no pictures for {StallLimit.TotalSeconds:0} seconds.");
            }
        }

        return null;
    }

    private void Process(void* sample, long streamTime)
    {
        if (!sink.WantsFrames) return;
        ulong deviceTime = 0;
        GetUInt64(sample, SampleDeviceTimestamp, &deviceTime);
        TimeSpan captureTime = clock.Place(deviceTime, streamTime, WebcamClock.Now);
        FrameBuffer frame = ReadPicture(sample);
        if (frame != null) sink.Deliver(frame, captureTime);
    }

    private FrameBuffer ReadPicture(void* sample)
    {
        const string problem = "sent a picture that could not be read";
        uint count = 0;
        WindowsErrors.Check(GetBufferCount(sample, &count), request.DeviceName, problem);
        // An empty picture is damaged, not a reason to give up on the camera.
        if (count == 0) return null;
        void* pointer = null;
        WindowsErrors.Check(count == 1 ? GetBufferByIndex(sample, 0, &pointer) : ConvertToContiguousBuffer(sample, &pointer), request.DeviceName, problem);
        using var buffer = new ComPointer(pointer);
        using var locked = new LockedBuffer(buffer.Value, picture.BytesPerLine, PictureLayout.TightLine(picture.Format, picture.Width), request.DeviceName);
        return Convert(in locked);
    }

    // Returns null for a picture that is shorter than it should be, which happens when the USB connection drops data.
    private FrameBuffer Convert(in LockedBuffer locked)
    {
        int width = request.Mode.Width;
        int height = request.Mode.Height;
        int chromaWidth = (width + 1) / 2;
        int chromaRows = (height + 1) / 2;
        int line = locked.BytesPerLine;
        byte* luma = locked.Top;
        int tightLine = PictureLayout.TightLine(picture.Format, width);
        if (!locked.Contains(luma, line, tightLine, height)) return null;

        bool isPacked = picture.Format is WebcamPixelFormat.Yuyv or WebcamPixelFormat.Uyvy;
        int rows = PictureLayout.FindRows(picture.Height, locked.PictureLine, locked.PictureLength);
        byte* chroma = luma + (long)line * rows;
        int planarLine = line / 2;
        byte* secondChroma = chroma + (long)planarLine * ((rows + 1) / 2);
        switch (picture.Format)
        {
            case WebcamPixelFormat.Nv12 when !locked.Contains(chroma, line, 2 * chromaWidth, chromaRows):
            case WebcamPixelFormat.I420 when !locked.Contains(chroma, planarLine, chromaWidth, chromaRows) || !locked.Contains(secondChroma, planarLine, chromaWidth, chromaRows):
                return null;
        }

        FrameBuffer frame = sink.RentFrame(isPacked ? sink.PreferredLayout : VideoPixelLayout.I420, width, height);
        switch (picture.Format)
        {
            case WebcamPixelFormat.Yuyv:
            case WebcamPixelFormat.Uyvy:
                bool chromaFirst = picture.Format == WebcamPixelFormat.Uyvy;
                if (frame.Layout == VideoPixelLayout.I422) PlaneConverter.Packed422ToI422(luma, line, chromaFirst, frame);
                else PlaneConverter.Packed422ToI420(luma, line, chromaFirst, frame);
                break;

            case WebcamPixelFormat.Nv12:
                PlaneConverter.Nv12ToI420(luma, line, chroma, line, false, frame);
                break;

            case WebcamPixelFormat.I420:
                PlaneConverter.CopyPlane(luma, line, frame.Plane(0), frame.Stride(0), width, height);
                PlaneConverter.CopyPlane(chroma, planarLine, frame.Plane(1), frame.Stride(1), chromaWidth, chromaRows);
                PlaneConverter.CopyPlane(secondChroma, planarLine, frame.Plane(2), frame.Stride(2), chromaWidth, chromaRows);
                break;

            default:
                PlaneConverter.CopyPlane(luma, line, frame.Plane(0), frame.Stride(0), width, height);
                new Span<byte>(frame.Plane(1), frame.Stride(1) * chromaRows).Fill(128);
                new Span<byte>(frame.Plane(2), frame.Stride(2) * chromaRows).Fill(128);
                break;
        }

        frame.Range = picture.Range;
        frame.Matrix = picture.Matrix;
        return frame;
    }
}
