using System;
using System.Runtime.CompilerServices;
using System.Threading;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Internal.Pipeline;

/// <summary>
/// One picture in pooled, pinned memory, shared by reference count. Whoever rents it owns one reference; it goes back
/// to its pool when the last reference is released. The pixels may be written only while there is a single owner.
/// </summary>
internal sealed unsafe class FrameBuffer
{
    private const int StrideAlignment = 32;
    private const int RowAlignment = 16;

    private readonly FramePool pool;
    private readonly byte[] data;
    private readonly byte* origin;
    private readonly int[] offsets = new int[3];
    private readonly int[] strides = new int[3];
    private int references;

    internal FrameBuffer(FramePool pool, VideoPixelLayout layout, int width, int height)
    {
        this.pool = pool;
        Layout = layout;
        Width = width;
        Height = height;

        int size = Measure(layout, width, height, offsets, strides);
        data = GC.AllocateUninitializedArray<byte>(size, pinned: true);
        origin = (byte*)Unsafe.AsPointer(ref data[0]);
    }

    public VideoPixelLayout Layout { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>The colour range of the pixels; whoever fills the buffer sets it.</summary>
    public VideoColorRange Range { get; set; }

    /// <summary>The YUV matrix of the pixels; whoever fills the buffer sets it.</summary>
    public VideoColorMatrix Matrix { get; set; }

    public int ChromaWidth => (Width + 1) / 2;

    public int ChromaHeight => Layout == VideoPixelLayout.I422 ? Height : (Height + 1) / 2;

    /// <summary>The first byte of a plane: Y, U, V; or Y, UV; or the only plane of a packed layout.</summary>
    public byte* Plane(int index) => origin + offsets[index];

    public int Stride(int index) => strides[index];

    public void AddReference() => Interlocked.Increment(ref references);

    public void Release()
    {
        int left = Interlocked.Decrement(ref references);
        if (left == 0) pool.Return(this);
        else if (left < 0) throw new InvalidOperationException("A frame buffer was released more often than it was taken.");
    }

    internal void MarkRented()
    {
        references = 1;
        Range = VideoColorRange.Unspecified;
        Matrix = VideoColorMatrix.Unspecified;
    }

    /// <summary>The picture as the frame type of CodeBrix.VideoProcessing.Core, looking at this buffer's memory.</summary>
    public VideoFrameData ToFrameData(TimeSpan timestamp, long frameIndex)
    {
        switch (Layout)
        {
            case VideoPixelLayout.I420:
                return VideoFrameData.CreateI420(Width, Height, PlaneOf(0, Width, Height), PlaneOf(1, ChromaWidth, ChromaHeight), PlaneOf(2, ChromaWidth, ChromaHeight), timestamp, frameIndex);
            case VideoPixelLayout.I422:
                return VideoFrameData.CreateI422(Width, Height, PlaneOf(0, Width, Height), PlaneOf(1, ChromaWidth, ChromaHeight), PlaneOf(2, ChromaWidth, ChromaHeight), timestamp, frameIndex);
            case VideoPixelLayout.Nv12:
                return VideoFrameData.CreateNv12(Width, Height, PlaneOf(0, Width, Height), PlaneOf(1, 2 * ChromaWidth, ChromaHeight), timestamp, frameIndex);
            case VideoPixelLayout.Rgba:
                return VideoFrameData.CreateRgba(Width, Height, PlaneOf(0, 4 * Width, Height), timestamp, frameIndex);
            case VideoPixelLayout.Bgra:
                return VideoFrameData.CreateBgra(Width, Height, PlaneOf(0, 4 * Width, Height), timestamp, frameIndex);
            default:
                throw new NotSupportedException($"Frames in the {Layout} layout are not supported.");
        }
    }

    private VideoPlane PlaneOf(int index, int rowLength, int rows) =>
        new VideoPlane(new ReadOnlyMemory<byte>(data, offsets[index], strides[index] * (rows - 1) + rowLength), strides[index], rowLength, rows);

    // Rows are padded to a multiple of 16 because a JPEG decoder may write whole blocks past an odd height.
    private static int Measure(VideoPixelLayout layout, int width, int height, int[] offsets, int[] strides)
    {
        int rows = Align(height, RowAlignment);
        checked
        {
            switch (layout)
            {
                case VideoPixelLayout.I420:
                case VideoPixelLayout.I422:
                {
                    int chromaRows = layout == VideoPixelLayout.I422 ? rows : rows / 2;
                    strides[0] = Align(width, 2 * StrideAlignment);
                    strides[1] = strides[2] = strides[0] / 2;
                    offsets[1] = strides[0] * rows;
                    offsets[2] = offsets[1] + strides[1] * chromaRows;
                    return offsets[2] + strides[2] * chromaRows;
                }

                case VideoPixelLayout.Nv12:
                    strides[0] = strides[1] = Align(width, 2 * StrideAlignment);
                    offsets[1] = strides[0] * rows;
                    return offsets[1] + strides[1] * (rows / 2);

                case VideoPixelLayout.Rgba:
                case VideoPixelLayout.Bgra:
                    strides[0] = 4 * width;
                    return strides[0] * height;

                default:
                    throw new NotSupportedException($"Frames in the {layout} layout are not supported.");
            }
        }
    }

    private static int Align(int value, int alignment) => checked(value + alignment - 1) / alignment * alignment;
}
