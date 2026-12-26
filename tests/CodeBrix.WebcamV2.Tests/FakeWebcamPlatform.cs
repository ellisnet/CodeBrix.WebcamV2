using System;
using System.Collections.Generic;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Tests;

/// <summary>A simulated camera that sends small grey pictures and can be unplugged.</summary>
internal sealed class FakeWebcamPlatform : WebcamPlatform
{
    public const string CameraId = "fake:1";

    private readonly object gate = new object();
    private Backend open;
    private int opened;

    public static readonly WebcamMode Mode = new WebcamMode(WebcamPixelFormat.Yuyv, "YUYV", 32, 16, new FrameRate(30, 1));

    public volatile bool IsPlugged = true;

    public volatile bool RefuseToOpen;

    public int TimesOpened => Volatile.Read(ref opened);

    public bool IsOpen
    {
        get { lock (gate) return open != null; }
    }

    public static WebcamDevice Device { get; } = new WebcamDevice(CameraId, "Fake camera", null, [Mode], null, null);

    public override IReadOnlyList<WebcamDevice> GetDevices() => IsPlugged ? [Device] : [];

    public override IReadOnlyList<string> GetDeviceIds() => IsPlugged ? [CameraId] : [];

    public override ICaptureBackend CreateBackend(CaptureRequest request, ICaptureSink sink) => new Backend(this, sink);

    public void Unplug()
    {
        IsPlugged = false;
        Backend camera;
        lock (gate) camera = open;
        camera?.Lose();
    }

    private sealed class Backend(FakeWebcamPlatform platform, ICaptureSink sink) : ICaptureBackend
    {
        private Thread thread;
        private volatile bool stopping;
        private volatile bool lost;

        public CaptureFormat Start()
        {
            if (platform.RefuseToOpen || !platform.IsPlugged) throw new WebcamException("The fake camera refuses to open.");
            lock (platform.gate) platform.open = this;
            Interlocked.Increment(ref platform.opened);
            thread = new Thread(Run) { IsBackground = true };
            thread.Start();
            return new CaptureFormat(Mode.Width, Mode.Height, Mode.FrameRate, VideoColorRange.Limited, VideoColorMatrix.Bt601);
        }

        public void Lose() => lost = true;

        public void Dispose()
        {
            stopping = true;
            thread?.Join();
            lock (platform.gate)
            {
                if (platform.open == this) platform.open = null;
            }
        }

        private void Run()
        {
            while (!stopping)
            {
                if (lost)
                {
                    sink.CaptureLost(new WebcamException("The fake camera was unplugged."));
                    return;
                }

                if (sink.WantsFrames) Send();
                Thread.Sleep(2);
            }
        }

        private unsafe void Send()
        {
            FrameBuffer frame = sink.RentFrame(VideoPixelLayout.I420, Mode.Width, Mode.Height);
            new Span<byte>(frame.Plane(0), frame.Stride(0) * frame.Height).Fill(100);
            new Span<byte>(frame.Plane(1), frame.Stride(1) * frame.ChromaHeight).Fill(128);
            new Span<byte>(frame.Plane(2), frame.Stride(2) * frame.ChromaHeight).Fill(128);
            frame.Range = VideoColorRange.Limited;
            frame.Matrix = VideoColorMatrix.Bt601;
            sink.Deliver(frame, WebcamClock.Now);
        }
    }
}
