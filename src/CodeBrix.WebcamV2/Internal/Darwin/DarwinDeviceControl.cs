using System.Collections.Generic;
using System.Linq;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Internal.Darwin;

/// <summary>
/// How a camera sets its focus, exposure or white balance: 0 = locked at the present value, 1 = once automatically and
/// then locked, 2 = always automatically. The three settings of AVFoundation share these numbers. Each access looks the
/// camera up again, which works while it is streaming and after it was plugged in again.
/// </summary>
internal sealed unsafe class DarwinDeviceControl : WebcamControl
{
    internal const int Locked = 0;
    internal const int AutomaticOnce = 1;
    internal const int ContinuousAutomatic = 2;

    private readonly string deviceId;
    private readonly IReadOnlyList<int> values;
    private readonly string getter;
    private readonly string setter;

    public DarwinDeviceControl(string deviceId, WebcamControlKind kind, string name, IReadOnlyList<int> values, string getter, string setter)
        : base(kind, name, WebcamControlType.Menu, values.Min(), values.Max(), 1, values.Max())
    {
        this.deviceId = deviceId;
        this.values = values;
        this.getter = getter;
        this.setter = setter;
    }

    public override bool SupportsAuto => Minimum == Locked && Maximum > Locked;

    public override int GetValue()
    {
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        return (int)ObjectiveC.Get(FindCamera(), getter);
    }

    public override void SetValue(int value)
    {
        // AVFoundation ends the process over a value the camera does not have.
        if (!values.Contains(value)) throw new WebcamException($"The control '{Name}' does not have the value {value} on this camera.");
        using ObjectiveC.Pool pool = ObjectiveC.Pool.Open();
        nint camera = FindCamera();
        nint error = 0;
        if (!ObjectiveC.Is(camera, "lockForConfiguration:", (nint)(&error)))
        {
            throw new WebcamException($"The control '{Name}' could not be set to {value}: {ObjectiveC.Describe(error) ?? "another program is adjusting the camera."}");
        }

        ObjectiveC.Get(camera, setter, value);
        ObjectiveC.Get(camera, "unlockForConfiguration");
    }

    public override bool GetAuto() => SupportsAuto && GetValue() != Locked;

    public override void SetAuto(bool enabled)
    {
        if (!SupportsAuto) throw new WebcamException($"The control '{Name}' has no automatic mode on this camera.");
        SetValue(enabled ? Maximum : Locked);
    }

    private nint FindCamera()
    {
        nint camera = DarwinDeviceProvider.FindCamera(deviceId);
        return camera != 0 ? camera : throw new WebcamException($"The camera of the control '{Name}' is not connected.");
    }
}
