using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>Where the parts of an uncompressed picture are in memory.</summary>
internal static class PictureLayout
{
    private const int BlockSize = 16;

    /// <summary>The bytes in one row of the first plane, without padding.</summary>
    public static int TightLine(WebcamPixelFormat format, int width) =>
        format is WebcamPixelFormat.Yuyv or WebcamPixelFormat.Uyvy ? 2 * ((width + 1) / 2 * 2) : width;

    /// <summary>
    /// How many rows the brightness plane of a 4:2:0 picture has in memory, which is where the colour begins. A decoder works
    /// in blocks of 16 rows and does not always admit the extra ones in the media type; the length of the whole
    /// picture gives them away.
    /// </summary>
    /// <param name="height">The height that the media type states.</param>
    /// <param name="line">The bytes per row that the length was computed with.</param>
    /// <param name="length">The length of the picture, or 0 when unknown.</param>
    public static int FindRows(int height, int line, long length)
    {
        int padded = (height + BlockSize - 1) / BlockSize * BlockSize;
        return padded != height && length == (long)line * padded * 3 / 2 ? padded : height;
    }
}
