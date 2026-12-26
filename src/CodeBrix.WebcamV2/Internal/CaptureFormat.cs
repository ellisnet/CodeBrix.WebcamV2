using CodeBrix.VideoProcessing.Core.Media;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>What a camera agreed to deliver.</summary>
internal readonly record struct CaptureFormat(int Width, int Height, FrameRate FrameRate, VideoColorRange Range, VideoColorMatrix Matrix);
