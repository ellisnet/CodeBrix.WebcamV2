using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>Which camera to open and how.</summary>
internal sealed record CaptureRequest(string DeviceId, string DeviceName, WebcamMode Mode, bool HoldFrameRate);
