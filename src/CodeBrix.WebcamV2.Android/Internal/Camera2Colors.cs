using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Android.Internal;

/// <summary>
/// Reads the colour description that Android attaches to a picture: one number with separate groups of bits for the
/// matrix ("standard"), the transfer curve and the range. The values are the constants of android.hardware.DataSpace.
/// </summary>
internal static class Camera2Colors
{
    private const int StandardMask = 63 << 16;
    private const int StandardBt709 = 1 << 16;
    private const int StandardBt2020 = 6 << 16;
    private const int StandardBt2020ConstantLuminance = 7 << 16;
    private const int RangeMask = 7 << 27;
    private const int RangeLimited = 2 << 27;

    /// <summary>
    /// The range and matrix of a picture. What is not stated is full-range BT.601, the JFIF colours that Camera2 uses for
    /// YUV_420_888.
    /// </summary>
    public static (VideoColorRange Range, VideoColorMatrix Matrix) Read(int dataSpace)
    {
        VideoColorMatrix matrix = (dataSpace & StandardMask) switch
        {
            StandardBt709 => VideoColorMatrix.Bt709,
            StandardBt2020 => VideoColorMatrix.Bt2020NonConstant,
            StandardBt2020ConstantLuminance => VideoColorMatrix.Bt2020Constant,
            _ => VideoColorMatrix.Bt601
        };
        return ((dataSpace & RangeMask) == RangeLimited ? VideoColorRange.Limited : VideoColorRange.Full, matrix);
    }
}
