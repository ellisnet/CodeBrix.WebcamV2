using System;
using System.Collections.Generic;

namespace CodeBrix.WebcamV2.Devices;

/// <summary>
/// A connected camera: who it is, which modes it has, what can be adjusted, and the microphone built into it. It is a
/// snapshot taken by <see cref="WebcamDevices.GetDevicesAsync"/>; the controls are live.
/// </summary>
public sealed class WebcamDevice
{
    internal WebcamDevice(string id, string name, WebcamHardwareInfo hardware, IReadOnlyList<WebcamMode> modes,
        IReadOnlyList<WebcamControl> controls, WebcamMicrophone pairedMicrophone)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        Id = id;
        Name = string.IsNullOrEmpty(name) ? id : name;
        Hardware = hardware ?? new WebcamHardwareInfo(0, 0, null, null, null);
        Modes = modes ?? [];
        Controls = controls ?? [];
        PairedMicrophone = pairedMicrophone;
    }

    /// <summary>
    /// The camera's lasting identity, suitable for saving in settings. It stays the same when the camera is unplugged and
    /// plugged in again and when the computer restarts; for a camera without a usable serial number it can change with
    /// the port. It is never a number that depends on the order in which cameras were found.
    /// </summary>
    public string Id { get; }

    /// <summary>The camera's name for display.</summary>
    public string Name { get; }

    /// <summary>The camera's USB ids, serial number, location and driver, where known.</summary>
    public WebcamHardwareInfo Hardware { get; }

    /// <summary>Every mode the camera offers, including any this computer cannot use (see <see cref="WebcamMode.IsAvailable"/>).</summary>
    public IReadOnlyList<WebcamMode> Modes { get; }

    /// <summary>The camera's adjustable settings.</summary>
    public IReadOnlyList<WebcamControl> Controls { get; }

    /// <summary>The microphone built into the camera, or null when it has none or it could not be matched.</summary>
    public WebcamMicrophone PairedMicrophone { get; }

    /// <summary>Finds a control by what it adjusts.</summary>
    /// <param name="kind">The kind to look for.</param>
    /// <returns>The first matching control, or null when the camera has none.</returns>
    public WebcamControl FindControl(WebcamControlKind kind)
    {
        foreach (WebcamControl control in Controls)
        {
            if (control.Kind == kind) return control;
        }

        return null;
    }

    /// <summary>The camera's name and id.</summary>
    /// <returns>The description.</returns>
    public override string ToString() => $"{Name} ({Id})";
}
