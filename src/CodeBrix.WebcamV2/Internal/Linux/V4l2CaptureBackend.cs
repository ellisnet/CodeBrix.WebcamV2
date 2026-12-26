using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;
using static CodeBrix.WebcamV2.Internal.Linux.LinuxNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Linux;

/// <summary>Captures from a Video4Linux camera through memory-mapped buffers.</summary>
internal sealed unsafe class V4l2CaptureBackend : ICaptureBackend
{
    private const int BufferCount = 4;
    private const int PollMilliseconds = 100;
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OldestPlausibleFrame = TimeSpan.FromSeconds(1);

    private readonly CaptureRequest request;
    private readonly ICaptureSink sink;
    private readonly nint[] buffers = new nint[BufferCount];
    private readonly nuint[] bufferLengths = new nuint[BufferCount];
    private int descriptor = -1;
    private int mappedBuffers;
    private bool isStreaming;
    private int? savedExposurePriority;
    private int width;
    private int height;
    private int bytesPerLine;
    private VideoColorRange range;
    private VideoColorMatrix matrix;
    private TurboJpeg jpeg;
    private Thread thread;
    private volatile bool stopping;

    public V4l2CaptureBackend(CaptureRequest request, ICaptureSink sink)
    {
        this.request = request;
        this.sink = sink;
    }

    public CaptureFormat Start()
    {
        try
        {
            descriptor = Open(request.DeviceId, OpenReadWrite | OpenNonBlocking | OpenCloseOnExec);
            if (descriptor < 0) throw Failure("could not be opened", Marshal.GetLastPInvokeError());

            Negotiate();
            FrameRate rate = SetRate();
            if (request.Mode.Format == WebcamPixelFormat.Mjpeg) jpeg = new TurboJpeg();
            if (request.HoldFrameRate) HoldFrameRate();
            MapBuffers();

            uint type = BufferTypeVideoCapture;
            Check(Ioctl(descriptor, StreamOn, &type), "could not be started");
            isStreaming = true;

            thread = new Thread(Capture) { IsBackground = true, Name = "Webcam capture", Priority = ThreadPriority.AboveNormal };
            thread.Start();
            return new CaptureFormat(width, height, rate, range, matrix);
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

        if (isStreaming)
        {
            uint type = BufferTypeVideoCapture;
            Ioctl(descriptor, StreamOff, &type);
            isStreaming = false;
        }

        for (; mappedBuffers > 0; mappedBuffers--)
        {
            UnmapMemory((void*)buffers[mappedBuffers - 1], bufferLengths[mappedBuffers - 1]);
        }

        if (descriptor >= 0)
        {
            if (savedExposurePriority is { } saved)
            {
                var control = new ControlValue { Id = ControlExposureAutoPriority, Value = saved };
                Ioctl(descriptor, SetControl, &control);
                savedExposurePriority = null;
            }

            Close(descriptor);
            descriptor = -1;
        }

        jpeg?.Dispose();
        jpeg = null;
    }

    private void Negotiate()
    {
        WebcamMode mode = request.Mode;
        uint fourCc = ToFourCc(mode.FourCc);
        var format = new Format
        {
            Type = BufferTypeVideoCapture,
            Width = (uint)mode.Width,
            Height = (uint)mode.Height,
            PixelFormat = fourCc,
            Field = FieldNone
        };
        Check(Ioctl(descriptor, SetFormat, &format), "refused the mode");
        if (format.Width != mode.Width || format.Height != mode.Height || format.PixelFormat != fourCc)
        {
            throw new WebcamException($"The camera '{request.DeviceName}' answered {ToText(format.PixelFormat)} {format.Width}x{format.Height} when asked for {mode}.");
        }

        width = mode.Width;
        height = mode.Height;
        int tightLine = mode.Format is WebcamPixelFormat.Yuyv or WebcamPixelFormat.Uyvy ? 2 * width : width;
        bytesPerLine = Math.Max((int)format.BytesPerLine, tightLine);
        (range, matrix) = mode.Format == WebcamPixelFormat.Mjpeg
            ? (VideoColorRange.Full, VideoColorMatrix.Bt601)
            : ReadColors(in format);
    }

    // Uncompressed video is limited-range BT.601 unless the driver says otherwise.
    internal static (VideoColorRange Range, VideoColorMatrix Matrix) ReadColors(in Format format)
    {
        bool is709 = format.YcbcrEncoding == Encoding709 || (format.YcbcrEncoding == EncodingDefault && format.Colorspace == ColorspaceRec709);
        bool isFull = format.Quantization == QuantizationFull || (format.Quantization == 0 && format.Colorspace == ColorspaceJpeg);
        return (isFull ? VideoColorRange.Full : VideoColorRange.Limited, is709 ? VideoColorMatrix.Bt709 : VideoColorMatrix.Bt601);
    }

    private FrameRate SetRate()
    {
        FrameRate wanted = request.Mode.FrameRate;
        var parameters = new StreamParameters
        {
            Type = BufferTypeVideoCapture,
            Numerator = (uint)wanted.Denominator,
            Denominator = (uint)wanted.Numerator
        };

        // Virtual cameras often have no adjustable rate, which is no reason to refuse them.
        if (Ioctl(descriptor, SetParameters, &parameters) != 0 || (parameters.Capability & ParameterTimePerFrame) == 0) return wanted;
        FrameRate agreed = V4l2DeviceProvider.ToRate(parameters.Numerator, parameters.Denominator);
        return agreed.IsSpecified ? agreed : wanted;
    }

    // In automatic exposure many cameras halve their frame rate in a dim room, unless this control is off.
    private void HoldFrameRate()
    {
        var control = new ControlValue { Id = ControlExposureAutoPriority };
        if (Ioctl(descriptor, GetControl, &control) != 0 || control.Value == 0) return;
        int before = control.Value;
        control.Value = 0;
        if (Ioctl(descriptor, SetControl, &control) == 0) savedExposurePriority = before;
    }

    private void MapBuffers()
    {
        var bufferRequest = new BufferRequest { Count = BufferCount, Type = BufferTypeVideoCapture, Memory = MemoryMapped };
        Check(Ioctl(descriptor, RequestBuffers, &bufferRequest), "gave no buffers");
        if (bufferRequest.Count < 2) throw new WebcamException($"The camera '{request.DeviceName}' gave too few buffers.");

        for (uint index = 0; index < Math.Min(bufferRequest.Count, BufferCount); index++)
        {
            LinuxNativeMethods.Buffer buffer = NewBuffer(index);
            Check(Ioctl(descriptor, QueryBuffer, &buffer), "did not describe its buffers");
            void* address = MapMemory(null, buffer.Length, ProtectReadWrite, MapShared, descriptor, (nint)buffer.Offset);
            if (address == (void*)-1) throw Failure("could not share its memory", Marshal.GetLastPInvokeError());
            buffers[index] = (nint)address;
            bufferLengths[index] = buffer.Length;
            mappedBuffers++;
            Check(Ioctl(descriptor, QueueBuffer, &buffer), "did not take a buffer");
        }
    }

    private static LinuxNativeMethods.Buffer NewBuffer(uint index) =>
        new LinuxNativeMethods.Buffer { Index = index, Type = BufferTypeVideoCapture, Memory = MemoryMapped };

    private void Capture()
    {
        WebcamException reason;
        try
        {
            reason = CaptureUntilStopped();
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
            var poll = new PollDescriptor { Descriptor = descriptor, Events = PollIn };
            int ready = Poll(&poll, 1, PollMilliseconds);
            if (ready > 0)
            {
                LinuxNativeMethods.Buffer buffer = NewBuffer(0);
                int error = Ioctl(descriptor, DequeueBuffer, &buffer);
                if (error == 0)
                {
                    // Damaged pictures count as a sign of life too: the camera is still there.
                    lastPicture = Stopwatch.GetTimestamp();
                    Process(in buffer);
                    error = Ioctl(descriptor, QueueBuffer, &buffer);
                    if (error != 0) return Failure("stopped", error);
                    continue;
                }

                if (error == ErrorNoDevice) return new WebcamException($"The camera '{request.DeviceName}' was unplugged.");
                if (error != ErrorTryAgain && error != ErrorIo) return Failure("stopped", error);
                if ((poll.ReturnedEvents & (PollError | PollHangUp | PollInvalid)) != 0)
                {
                    return new WebcamException($"The camera '{request.DeviceName}' was unplugged or stopped working.");
                }
            }

            if (Stopwatch.GetElapsedTime(lastPicture) > StallLimit)
            {
                return new WebcamException($"The camera '{request.DeviceName}' has sent no pictures for {StallLimit.TotalSeconds:0} seconds.");
            }
        }

        return null;
    }

    private void Process(in LinuxNativeMethods.Buffer buffer)
    {
        if (!sink.WantsFrames || (buffer.Flags & BufferFlagError) != 0 || buffer.BytesUsed == 0) return;
        FrameBuffer frame = ReadPicture((byte*)buffers[buffer.Index], (int)Math.Min(buffer.BytesUsed, bufferLengths[buffer.Index]));
        if (frame != null) sink.Deliver(frame, ReadTime(in buffer));
    }

    // The driver's monotonic clock is the one WebcamClock uses. Anything implausible is replaced by the time now.
    private static TimeSpan ReadTime(in LinuxNativeMethods.Buffer buffer)
    {
        TimeSpan now = WebcamClock.Now;
        if ((buffer.Flags & BufferFlagTimestampMask) != BufferFlagTimestampMonotonic) return now;
        var time = new TimeSpan(buffer.Seconds * TimeSpan.TicksPerSecond + buffer.Microseconds * TimeSpan.TicksPerMicrosecond);
        return time > now || now - time > OldestPlausibleFrame ? now : time;
    }

    private FrameBuffer ReadPicture(byte* data, int length)
    {
        WebcamPixelFormat pixelFormat = request.Mode.Format;
        if (pixelFormat == WebcamPixelFormat.Mjpeg) return jpeg.Decode(data, length, width, height, sink);

        int chromaRows = (height + 1) / 2;
        long needed = pixelFormat switch
        {
            WebcamPixelFormat.Nv12 => (long)bytesPerLine * (height + chromaRows),
            WebcamPixelFormat.I420 => (long)bytesPerLine * height + 2L * (bytesPerLine / 2) * chromaRows,
            _ => (long)bytesPerLine * height
        };
        if (length < needed) return null;

        bool packed = pixelFormat is WebcamPixelFormat.Yuyv or WebcamPixelFormat.Uyvy;
        FrameBuffer frame = sink.RentFrame(packed ? sink.PreferredLayout : VideoPixelLayout.I420, width, height);
        byte* chroma = data + (long)bytesPerLine * height;
        switch (pixelFormat)
        {
            case WebcamPixelFormat.Yuyv:
            case WebcamPixelFormat.Uyvy:
                bool chromaFirst = pixelFormat == WebcamPixelFormat.Uyvy;
                if (frame.Layout == VideoPixelLayout.I422) PlaneConverter.Packed422ToI422(data, bytesPerLine, chromaFirst, frame);
                else PlaneConverter.Packed422ToI420(data, bytesPerLine, chromaFirst, frame);
                break;

            case WebcamPixelFormat.Nv12:
                PlaneConverter.Nv12ToI420(data, bytesPerLine, chroma, bytesPerLine, false, frame);
                break;

            case WebcamPixelFormat.I420:
                int chromaLine = bytesPerLine / 2;
                PlaneConverter.CopyPlane(data, bytesPerLine, frame.Plane(0), frame.Stride(0), width, height);
                PlaneConverter.CopyPlane(chroma, chromaLine, frame.Plane(1), frame.Stride(1), frame.ChromaWidth, chromaRows);
                PlaneConverter.CopyPlane(chroma + (long)chromaLine * chromaRows, chromaLine, frame.Plane(2), frame.Stride(2), frame.ChromaWidth, chromaRows);
                break;

            default:
                PlaneConverter.CopyPlane(data, bytesPerLine, frame.Plane(0), frame.Stride(0), width, height);
                new Span<byte>(frame.Plane(1), frame.Stride(1) * chromaRows).Fill(128);
                new Span<byte>(frame.Plane(2), frame.Stride(2) * chromaRows).Fill(128);
                break;
        }

        frame.Range = range;
        frame.Matrix = matrix;
        return frame;
    }

    private void Check(int error, string problem)
    {
        if (error != 0) throw Failure(problem, error);
    }

    private WebcamException Failure(string problem, int error) => error switch
    {
        ErrorBusy => new WebcamException($"The camera '{request.DeviceName}' is in use by another program."),
        ErrorAccess => new WebcamException($"There is no permission to use the camera '{request.DeviceName}'. On most systems the user must be in the group 'video'."),
        ErrorNoSpace => new WebcamException($"The USB connection of the camera '{request.DeviceName}' has too little bandwidth left. Choose a Motion JPEG or smaller mode, or another USB port."),
        _ => new WebcamException($"The camera '{request.DeviceName}' {problem}: {LinuxNativeMethods.Describe(error)}.")
    };
}
