using CodeBrix.WebcamV2.Internal.Pipeline;
using CodeBrix.WebcamV2.Internal.Pixels;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// Copies a YUV_420_888 picture into an I420 buffer. Android leaves the arrangement of the chroma samples to the device:
/// two separate planes, one interleaved plane in either order, or anything else that strides can describe.
/// </summary>
internal static unsafe class FlexibleYuvConverter
{
    public static void ToI420(in YuvPlane luma, in YuvPlane u, in YuvPlane v, FrameBuffer target)
    {
        bool isInterleaved = luma.PixelStride == 1 && u.PixelStride == 2 && v.PixelStride == 2 && u.RowStride == v.RowStride;
        if (isInterleaved && v.Address - u.Address is 1 or -1)
        {
            // Two views of the same memory, one byte apart; the lower address is where the interleaved plane starts.
            bool vFirst = v.Address < u.Address;
            byte* chroma = (byte*)(vFirst ? v.Address : u.Address);
            PlaneConverter.Nv12ToI420((byte*)luma.Address, luma.RowStride, chroma, u.RowStride, vFirst, target);
            return;
        }

        CopySamples(in luma, target, 0, target.Width, target.Height);
        CopySamples(in u, target, 1, target.ChromaWidth, target.ChromaHeight);
        CopySamples(in v, target, 2, target.ChromaWidth, target.ChromaHeight);
    }

    private static void CopySamples(in YuvPlane source, FrameBuffer target, int plane, int samplesPerRow, int rows)
    {
        if (source.PixelStride == 1)
        {
            PlaneConverter.CopyPlane((byte*)source.Address, source.RowStride, target.Plane(plane), target.Stride(plane), samplesPerRow, rows);
            return;
        }

        for (int row = 0; row < rows; row++)
        {
            byte* from = (byte*)source.Address + (long)row * source.RowStride;
            byte* to = target.Plane(plane) + (long)row * target.Stride(plane);
            for (int x = 0; x < samplesPerRow; x++) to[x] = from[(long)x * source.PixelStride];
        }
    }
}
