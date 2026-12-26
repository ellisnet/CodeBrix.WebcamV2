using System;
using System.Globalization;
using System.Runtime.InteropServices;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>What the Windows device tree knows about a camera, found from its symbolic link.</summary>
internal static unsafe class DeviceNode
{
    // Everything built into the computer itself shares this container, so it says nothing about what belongs together.
    private static readonly Guid ComputerContainer = new Guid("00000000-0000-0000-ffff-ffffffffffff");

    /// <summary>
    /// Describes the camera's hardware, and the container id: the same for all functions of one physical device, and
    /// empty when there is none that would tell devices apart.
    /// </summary>
    public static (WebcamHardwareInfo Hardware, Guid ContainerId) Describe(string symbolicLink)
    {
        string instanceId = ReadInterfaceText(symbolicLink, DeviceInstanceId);
        if (instanceId == null || LocateDeviceNode(out uint node, instanceId, 0) != ConfigurationSuccess)
        {
            return (new WebcamHardwareInfo(ReadHexAfter(symbolicLink, "VID_"), ReadHexAfter(symbolicLink, "PID_"), null, null, null), Guid.Empty);
        }

        // A camera with a microphone is one function of a USB device; the serial number and the port are the device's.
        uint device = node;
        string deviceId = instanceId;
        if (instanceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase) && GetParentNode(out uint parent, node, 0) == ConfigurationSuccess)
        {
            device = parent;
            deviceId = ReadText(parent, DeviceInstanceId) ?? instanceId;
        }

        var hardware = new WebcamHardwareInfo(
            ReadHexAfter(deviceId, "VID_"),
            ReadHexAfter(deviceId, "PID_"),
            FindSerialNumber(deviceId),
            ReadText(device, DeviceLocationPaths),
            ReadText(node, DeviceService));
        Guid container = ReadGuid(node, DeviceContainerId);
        return (hardware, IsTelling(container) ? container : Guid.Empty);
    }

    internal static bool IsTelling(Guid container) => container != Guid.Empty && container != ComputerContainer;

    /// <summary>The number of four hexadecimal digits after a marker, or 0.</summary>
    internal static ushort ReadHexAfter(string text, string marker)
    {
        int start = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0 || start + marker.Length + 4 > text.Length) return 0;
        return ushort.TryParse(text.AsSpan(start + marker.Length, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort value) ? value : (ushort)0;
    }

    /// <summary>
    /// The last part of a USB device's instance id is its serial number, or, when it has none, a number that Windows made up
    /// from the port; that one contains an ampersand.
    /// </summary>
    internal static string FindSerialNumber(string instanceId)
    {
        if (!instanceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) || instanceId.Contains("&MI_", StringComparison.OrdinalIgnoreCase)) return null;
        string last = instanceId[(instanceId.LastIndexOf('\\') + 1)..];
        return last.Contains('&') ? null : last;
    }

    private static string ReadInterfaceText(string symbolicLink, PropertyKey key)
    {
        uint size = 0;
        if (GetDeviceInterfaceProperty(symbolicLink, in key, out _, null, ref size, 0) != ConfigurationBufferSmall) return null;
        byte[] value = new byte[size];
        fixed (byte* buffer = value)
        {
            return GetDeviceInterfaceProperty(symbolicLink, in key, out uint type, buffer, ref size, 0) == ConfigurationSuccess ? ToText(value, type) : null;
        }
    }

    private static string ReadText(uint node, PropertyKey key)
    {
        uint size = 0;
        if (GetDeviceNodeProperty(node, in key, out _, null, ref size, 0) != ConfigurationBufferSmall) return null;
        byte[] value = new byte[size];
        fixed (byte* buffer = value)
        {
            return GetDeviceNodeProperty(node, in key, out uint type, buffer, ref size, 0) == ConfigurationSuccess ? ToText(value, type) : null;
        }
    }

    private static Guid ReadGuid(uint node, PropertyKey key)
    {
        Guid value;
        uint size = (uint)sizeof(Guid);
        return GetDeviceNodeProperty(node, in key, out uint type, (byte*)&value, ref size, 0) == ConfigurationSuccess && type == PropertyTypeGuid ? value : Guid.Empty;
    }

    // A list of texts has a zero after each one; the first is enough here.
    internal static string ToText(byte[] value, uint type)
    {
        if (type != PropertyTypeString && type != PropertyTypeStringList) return null;
        ReadOnlySpan<char> text = MemoryMarshal.Cast<byte, char>(value.AsSpan());
        int end = text.IndexOf('\0');
        if (end >= 0) text = text[..end];
        return text.IsEmpty ? null : text.ToString();
    }
}
