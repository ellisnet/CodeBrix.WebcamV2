using System;
using static CodeBrix.WebcamV2.Internal.Windows.ComPointer;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// The camera settings of an IMFMediaSource: IAMVideoProcAmp for the picture, IAMCameraControl for the lens and the
/// exposure, and IKsControl for the one property that neither of them covers.
/// </summary>
internal static unsafe class CameraControlProperties
{
    internal const int FlagAuto = 1;
    internal const int FlagManual = 2;

    private const int NoInterface = unchecked((int)0x80004002);
    private const uint AutoExposurePriority = 19;
    private const uint OperationGet = 1;
    private const uint OperationSet = 2;

    private static readonly Guid VideoProcAmpId = new Guid("c6e13360-30ac-11d0-a18c-00a0c9118956");

    // Also the id of the kernel streaming property set that the interface stands for.
    private static readonly Guid CameraControlId = new Guid("c6e13370-30ac-11d0-a18c-00a0c9118956");
    private static readonly Guid KsControlId = new Guid("28f54685-06fd-11d2-b27a-00a0c9223196");

    public static int GetRange(void* source, bool isCameraControl, int property, out ControlRange range)
    {
        range = default;
        using ComPointer controls = As(source, InterfaceOf(isCameraControl));
        if (controls.IsNull) return NoInterface;
        int minimum, maximum, step, defaultValue, flags;
        int result = ((delegate* unmanaged<void*, int, int*, int*, int*, int*, int*, int>)Method(controls.Value, 3))(
            controls.Value, property, &minimum, &maximum, &step, &defaultValue, &flags);
        if (result >= 0) range = new ControlRange(minimum, maximum, step, defaultValue, flags);
        return result;
    }

    public static int Set(void* source, bool isCameraControl, int property, int value, int flags)
    {
        using ComPointer controls = As(source, InterfaceOf(isCameraControl));
        return controls.IsNull
            ? NoInterface
            : ((delegate* unmanaged<void*, int, int, int, int>)Method(controls.Value, 4))(controls.Value, property, value, flags);
    }

    public static int Get(void* source, bool isCameraControl, int property, out int value, out int flags)
    {
        value = 0;
        flags = 0;
        using ComPointer controls = As(source, InterfaceOf(isCameraControl));
        if (controls.IsNull) return NoInterface;
        int readValue, readFlags;
        int result = ((delegate* unmanaged<void*, int, int*, int*, int>)Method(controls.Value, 5))(controls.Value, property, &readValue, &readFlags);
        if (result < 0) return result;
        value = readValue;
        flags = readFlags;
        return result;
    }

    /// <summary>
    /// Reads KSPROPERTY_CAMERACONTROL_AUTO_EXPOSURE_PRIORITY: 1 when the camera may lower its frame rate in low light, 0
    /// when it must hold it.
    /// </summary>
    public static int GetExposurePriority(void* source, out int value)
    {
        CameraControlProperty property = NewExposurePriority(OperationGet);
        int result = Access(source, &property);
        value = property.Value;
        return result;
    }

    public static int SetExposurePriority(void* source, int value)
    {
        CameraControlProperty property = NewExposurePriority(OperationSet);
        property.Value = value;
        property.Flags = FlagManual;
        return Access(source, &property);
    }

    private static Guid InterfaceOf(bool isCameraControl) => isCameraControl ? CameraControlId : VideoProcAmpId;

    private static CameraControlProperty NewExposurePriority(uint operation) =>
        new CameraControlProperty { Set = CameraControlId, Id = AutoExposurePriority, Operation = operation };

    // The structure is both the question and the place for the answer.
    private static int Access(void* source, CameraControlProperty* property)
    {
        using ComPointer control = As(source, KsControlId);
        if (control.IsNull) return NoInterface;
        uint size = (uint)sizeof(CameraControlProperty);
        uint returned = 0;
        return ((delegate* unmanaged<void*, void*, uint, void*, uint, uint*, int>)Method(control.Value, 3))(
            control.Value, property, size, property, size, &returned);
    }

    internal readonly record struct ControlRange(int Minimum, int Maximum, int Step, int DefaultValue, int Flags);
}
