using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// What a source reader's pictures look like. A decoder may make them a little larger than the mode, up to whole blocks;
/// the real picture is then in the top left corner.
/// </summary>
internal sealed record PictureType(WebcamPixelFormat Format, string FourCc, int Width, int Height, int BytesPerLine, FrameRate FrameRate, VideoColorRange Range, VideoColorMatrix Matrix);
