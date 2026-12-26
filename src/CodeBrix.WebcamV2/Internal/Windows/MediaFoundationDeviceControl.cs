using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>One setting of IAMVideoProcAmp or IAMCameraControl.</summary>
internal sealed unsafe class MediaFoundationDeviceControl : WebcamControl
{
    private readonly string deviceId;
    private readonly string deviceName;
    private readonly bool isCameraControl;
    private readonly int property;

    public MediaFoundationDeviceControl(string deviceId, string deviceName, bool isCameraControl, int property,
        WebcamControlKind kind, string name, WebcamControlType type, CameraControlProperties.ControlRange range)
        : base(kind, name, type, range.Minimum, range.Maximum, range.Step, range.DefaultValue)
    {
        this.deviceId = deviceId;
        this.deviceName = deviceName;
        this.isCameraControl = isCameraControl;
        this.property = property;
        SupportsAuto = (range.Flags & CameraControlProperties.FlagAuto) != 0;
    }

    public override bool SupportsAuto { get; }

    public override int GetValue() => Read().Value;

    public override void SetValue(int value) => Write(value, CameraControlProperties.FlagManual);

    public override bool GetAuto() => SupportsAuto && (Read().Flags & CameraControlProperties.FlagAuto) != 0;

    public override void SetAuto(bool enabled)
    {
        if (!SupportsAuto) throw new WebcamException($"The control '{Name}' has no automatic mode on this camera.");
        // Value and mode are always set together. Leaving the automatic mode keeps the value it arrived at.
        Write(Read().Value, enabled ? CameraControlProperties.FlagAuto : CameraControlProperties.FlagManual);
    }

    private (int Value, int Flags) Read() => MediaFoundationSource.Use(deviceId, deviceName, source =>
    {
        int result = CameraControlProperties.Get((void*)source, isCameraControl, property, out int value, out int flags);
        WindowsErrors.Check(result, deviceName, $"did not tell the value of the control '{Name}'");
        return (value, flags);
    });

    private void Write(int value, int flags) => MediaFoundationSource.Use(deviceId, deviceName, source =>
    {
        int result = CameraControlProperties.Set((void*)source, isCameraControl, property, value, flags);
        WindowsErrors.Check(result, deviceName, $"refused the value {value} for the control '{Name}'");
        return true;
    });
}
