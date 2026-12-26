using System;
using System.Runtime.InteropServices;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal.Pipeline;

namespace CodeBrix.WebcamV2.Internal.Linux;

/// <summary>
/// Decodes Motion JPEG pictures to YUV planes with the system's TurboJPEG library, which is looked up when first needed.
/// Without it the camera's uncompressed modes still work. An instance belongs to one thread.
/// </summary>
internal sealed unsafe class TurboJpeg : IDisposable
{
    internal const string MissingReason = "Motion JPEG needs the system library TurboJPEG: sudo apt install libturbojpeg0";

    // The numbers TurboJPEG gives to chroma layouts.
    private const int Subsampling444 = 0;
    private const int Subsampling422 = 1;
    private const int Subsampling420 = 2;
    private const int SubsamplingGray = 3;
    private const int SubsamplingUnknown = -1;

    private const int ErrorIsWarning = 0;

    private static readonly Lazy<Functions> Library = new Lazy<Functions>(Functions.Load);

    private readonly Functions functions;
    private void* handle;
    private byte[] spare = [];

    public TurboJpeg()
    {
        functions = Library.Value ?? throw new WebcamException(MissingReason);
        handle = functions.InitDecompress();
        if (handle == null) throw new WebcamException("The TurboJPEG decoder could not be created.");
    }

    public static bool IsAvailable => Library.Value != null;

    /// <summary>
    /// Decodes one picture into a new buffer from the sink: I422 for a 4:2:2 picture, otherwise I420. Returns null for a
    /// picture that is damaged, has another size than expected, or uses a chroma layout cameras do not use.
    /// </summary>
    public FrameBuffer Decode(byte* data, int length, int width, int height, ICaptureSink sink)
    {
        int actualWidth, actualHeight, subsampling, colorspace;
        if (functions.DecompressHeader(handle, data, (nuint)length, &actualWidth, &actualHeight, &subsampling, &colorspace) != 0 && IsFatal()) return null;
        if (actualWidth != width || actualHeight != height || subsampling == SubsamplingUnknown) return null;

        return subsampling switch
        {
            Subsampling422 => DecodeDirect(data, length, width, height, VideoPixelLayout.I422, sink),
            Subsampling420 => DecodeDirect(data, length, width, height, VideoPixelLayout.I420, sink),
            SubsamplingGray => DecodeGray(data, length, width, height, sink),
            Subsampling444 => Decode444(data, length, width, height, sink),
            _ => null
        };
    }

    public void Dispose()
    {
        if (handle == null) return;
        functions.Destroy(handle);
        handle = null;
    }

    private FrameBuffer DecodeDirect(byte* data, int length, int width, int height, VideoPixelLayout layout, ICaptureSink sink)
    {
        FrameBuffer frame = sink.RentFrame(layout, width, height);
        byte** planes = stackalloc byte*[3] { frame.Plane(0), frame.Plane(1), frame.Plane(2) };
        int* strides = stackalloc int[3] { frame.Stride(0), frame.Stride(1), frame.Stride(2) };
        return Finish(frame, Decompress(data, length, width, height, planes, strides));
    }

    private FrameBuffer DecodeGray(byte* data, int length, int width, int height, ICaptureSink sink)
    {
        FrameBuffer frame = sink.RentFrame(VideoPixelLayout.I420, width, height);
        byte** planes = stackalloc byte*[3] { frame.Plane(0), null, null };
        int* strides = stackalloc int[3] { frame.Stride(0), 0, 0 };
        for (int plane = 1; plane <= 2; plane++)
        {
            new Span<byte>(frame.Plane(plane), frame.Stride(plane) * frame.ChromaHeight).Fill(128);
        }

        return Finish(frame, Decompress(data, length, width, height, planes, strides));
    }

    // Rare in cameras: full chroma, decoded aside and halved in width.
    private FrameBuffer Decode444(byte* data, int length, int width, int height, ICaptureSink sink)
    {
        FrameBuffer frame = sink.RentFrame(VideoPixelLayout.I422, width, height);
        int stride = frame.Stride(0);
        int planeSize = stride * (height + 16);
        if (spare.Length < 2 * planeSize) spare = new byte[2 * planeSize];
        fixed (byte* chroma = spare)
        {
            byte** planes = stackalloc byte*[3] { frame.Plane(0), chroma, chroma + planeSize };
            int* strides = stackalloc int[3] { stride, stride, stride };
            bool decoded = Decompress(data, length, width, height, planes, strides);
            for (int plane = 1; decoded && plane <= 2; plane++)
            {
                for (int row = 0; row < height; row++)
                {
                    byte* from = planes[plane] + (long)row * stride;
                    byte* to = frame.Plane(plane) + (long)row * frame.Stride(plane);
                    for (int x = 0; x < frame.ChromaWidth; x++)
                    {
                        to[x] = (byte)((from[2 * x] + from[Math.Min(2 * x + 1, width - 1)] + 1) >> 1);
                    }
                }
            }

            return Finish(frame, decoded);
        }
    }

    private bool Decompress(byte* data, int length, int width, int height, byte** planes, int* strides) =>
        functions.DecompressToPlanes(handle, data, (nuint)length, planes, width, strides, height, 0) == 0 || !IsFatal();

    // Some cameras add stray bytes to every picture. TurboJPEG warns about them, and the picture is still good.
    private bool IsFatal() => functions.GetErrorCode(handle) != ErrorIsWarning;

    // JPEG pictures always use the BT.601 matrix with the full range.
    private static FrameBuffer Finish(FrameBuffer frame, bool decoded)
    {
        if (!decoded)
        {
            frame.Release();
            return null;
        }

        frame.Range = VideoColorRange.Full;
        frame.Matrix = VideoColorMatrix.Bt601;
        return frame;
    }

    private sealed class Functions
    {
        private Functions(nint library)
        {
            InitDecompress = (delegate* unmanaged[Cdecl]<void*>)NativeLibrary.GetExport(library, "tjInitDecompress");
            Destroy = (delegate* unmanaged[Cdecl]<void*, int>)NativeLibrary.GetExport(library, "tjDestroy");
            DecompressHeader = (delegate* unmanaged[Cdecl]<void*, byte*, nuint, int*, int*, int*, int*, int>)NativeLibrary.GetExport(library, "tjDecompressHeader3");
            DecompressToPlanes = (delegate* unmanaged[Cdecl]<void*, byte*, nuint, byte**, int, int*, int, int, int>)NativeLibrary.GetExport(library, "tjDecompressToYUVPlanes");
            GetErrorCode = (delegate* unmanaged[Cdecl]<void*, int>)NativeLibrary.GetExport(library, "tjGetErrorCode");
        }

        public readonly delegate* unmanaged[Cdecl]<void*> InitDecompress;
        public readonly delegate* unmanaged[Cdecl]<void*, int> Destroy;
        public readonly delegate* unmanaged[Cdecl]<void*, byte*, nuint, int*, int*, int*, int*, int> DecompressHeader;
        public readonly delegate* unmanaged[Cdecl]<void*, byte*, nuint, byte**, int, int*, int, int, int> DecompressToPlanes;
        public readonly delegate* unmanaged[Cdecl]<void*, int> GetErrorCode;

        public static Functions Load()
        {
            foreach (string name in new[] { "libturbojpeg.so.0", "libturbojpeg.so" })
            {
                if (!NativeLibrary.TryLoad(name, out nint library)) continue;
                try
                {
                    return new Functions(library);
                }
                catch (EntryPointNotFoundException)
                {
                    NativeLibrary.Free(library);
                }
            }

            return null;
        }
    }
}
