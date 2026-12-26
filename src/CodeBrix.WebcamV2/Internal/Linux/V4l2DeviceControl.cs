using System.Runtime.InteropServices;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Linux.LinuxNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Linux;

/// <summary>
/// One Video4Linux control. Each access opens the camera for a moment on a descriptor of its own, which works while the
/// camera is streaming.
/// </summary>
internal sealed unsafe class V4l2DeviceControl : WebcamControl
{
    private readonly string path;
    private readonly uint id;
    private readonly uint autoId;
    private readonly int autoOn;
    private readonly int autoOff;

    // path is the device node or a link to it. autoId is the control that switches automatic mode, 0 when there is none;
    // autoOn and autoOff are its values for automatic and manual.
    public V4l2DeviceControl(string path, uint id, WebcamControlKind kind, string name, WebcamControlType type,
        int minimum, int maximum, int step, int defaultValue, uint autoId, int autoOn, int autoOff)
        : base(kind, name, type, minimum, maximum, step, defaultValue)
    {
        this.path = path;
        this.id = id;
        this.autoId = autoId;
        this.autoOn = autoOn;
        this.autoOff = autoOff;
    }

    public override bool SupportsAuto => autoId != 0;

    public override int GetValue() => Access(id, GetControl, 0);

    public override void SetValue(int value) => Access(id, SetControl, value);

    public override bool GetAuto() => SupportsAuto && Access(autoId, GetControl, 0) == autoOn;

    public override void SetAuto(bool enabled)
    {
        if (!SupportsAuto) throw new WebcamException($"The control '{Name}' has no automatic mode on this camera.");
        Access(autoId, SetControl, enabled ? autoOn : autoOff);
    }

    private int Access(uint controlId, uint request, int value)
    {
        int descriptor = Open(path, OpenReadWrite | OpenNonBlocking | OpenCloseOnExec);
        if (descriptor < 0) throw new WebcamException($"The camera could not be opened for the control '{Name}': {Describe(Marshal.GetLastPInvokeError())}.");
        try
        {
            var control = new ControlValue { Id = controlId, Value = value };
            int error = Ioctl(descriptor, request, &control);
            if (error != 0)
            {
                string action = request == SetControl ? $"set to {value}" : "read";
                throw new WebcamException($"The control '{Name}' could not be {action}: {Describe(error)}.");
            }

            return control.Value;
        }
        finally
        {
            Close(descriptor);
        }
    }
}
