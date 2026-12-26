using System;
using System.Collections.Generic;
using System.Linq;
using CodeBrix.Audio.Engine.Abstracts;
using CodeBrix.Audio.Engine.Structs;
using CodeBrix.WebcamV2.Devices;

namespace CodeBrix.WebcamV2.Audio;

/// <summary>Finds the audio device that belongs to a camera.</summary>
public static class WebcamMicrophones
{
    /// <summary>Looks for the microphone built into a camera among the recording devices of an audio engine.</summary>
    /// <param name="engine">The audio engine. Its device list is refreshed first.</param>
    /// <param name="device">The camera.</param>
    /// <returns>The recording device, or null when the camera has no microphone or the engine does not list it.</returns>
    public static DeviceInfo? Find(AudioEngine engine, WebcamDevice device)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(device);
        engine.UpdateAudioDevicesInfo();
        return Find(engine.CaptureDevices, device);
    }

    internal static DeviceInfo? Find(IReadOnlyList<DeviceInfo> candidates, WebcamDevice device)
    {
        WebcamMicrophone microphone = device.PairedMicrophone;
        if (microphone == null) return null;

        // The same piece of hardware is the surest sign. One device can be listed several times, under other names;
        // the one with the expected id is then the plain one.
        DeviceInfo[] sameHardware = candidates.Where(candidate => microphone.HardwarePath.Length > 0 && candidate.HardwarePath == microphone.HardwarePath).ToArray();
        DeviceInfo[] sameId = (sameHardware.Length > 0 ? sameHardware : candidates).Where(candidate => HasId(candidate, microphone.DeviceId)).ToArray();
        if (sameId.Length > 0) return sameId[0];
        if (sameHardware.Length > 0) return sameHardware[0];

        // Two cameras of one model differ only in the serial number, and not every camera has one.
        WebcamHardwareInfo hardware = device.Hardware;
        if (hardware.VendorId == 0) return null;
        DeviceInfo[] sameProduct = candidates.Where(candidate => candidate.IsUsbDevice(hardware.VendorId, hardware.ProductId)).ToArray();
        DeviceInfo[] sameSerial = sameProduct.Where(candidate => hardware.SerialNumber.Length > 0 && candidate.UsbSerialNumber == hardware.SerialNumber).ToArray();
        if (sameSerial.Length > 0) return sameSerial[0];
        return sameProduct.Length == 1 ? sameProduct[0] : null;
    }

    private static bool HasId(DeviceInfo candidate, string id) =>
        id.Length > 0 && string.Equals(candidate.OsDeviceId, id, StringComparison.OrdinalIgnoreCase);
}
