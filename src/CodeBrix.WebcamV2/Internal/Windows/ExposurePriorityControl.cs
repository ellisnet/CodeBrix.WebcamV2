using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Whether automatic exposure may lower the frame rate, which Windows calls low-light compensation. It is off by default
/// according to the property's definition.
/// </summary>
internal sealed unsafe class ExposurePriorityControl : WebcamControl
{
    private readonly string deviceId;
    private readonly string deviceName;

    public ExposurePriorityControl(string deviceId, string deviceName)
        : base(WebcamControlKind.ExposureMayLowerFrameRate, "Low-Light Compensation", WebcamControlType.Boolean, 0, 1, 1, 0)
    {
        this.deviceId = deviceId;
        this.deviceName = deviceName;
    }

    public override bool SupportsAuto => false;

    public override int GetValue() => MediaFoundationSource.Use(deviceId, deviceName, source =>
    {
        int result = CameraControlProperties.GetExposurePriority((void*)source, out int value);
        WindowsErrors.Check(result, deviceName, $"did not tell the value of the control '{Name}'");
        return value;
    });

    public override void SetValue(int value) => MediaFoundationSource.Use(deviceId, deviceName, source =>
    {
        int result = CameraControlProperties.SetExposurePriority((void*)source, value);
        WindowsErrors.Check(result, deviceName, $"refused the value {value} for the control '{Name}'");
        return true;
    });

    public override bool GetAuto() => false;

    public override void SetAuto(bool enabled) => throw new WebcamException($"The control '{Name}' has no automatic mode on this camera.");
}
