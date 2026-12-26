using System;
using System.Runtime.InteropServices;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>The functions of the Windows system libraries used here, with their constants and structures.</summary>
internal static unsafe partial class WindowsNativeMethods
{
    internal const uint MediaFoundationVersion = 0x00020070;
    internal const uint MediaFoundationFull = 0;

    internal const uint ContextInProcess = 1;

    internal const uint ConfigurationSuccess = 0;
    internal const uint ConfigurationBufferSmall = 26;
    internal const uint PropertyTypeGuid = 0x0D;
    internal const uint PropertyTypeString = 0x12;
    internal const uint PropertyTypeStringList = 0x2012;

    internal const ushort VariantUnicodeString = 31;
    internal const ushort VariantClassId = 72;

    private static readonly Guid DeviceKeys = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");

    internal static readonly PropertyKey DeviceService = new PropertyKey(DeviceKeys, 6);
    internal static readonly PropertyKey DeviceFriendlyName = new PropertyKey(DeviceKeys, 14);
    internal static readonly PropertyKey DeviceLocationPaths = new PropertyKey(DeviceKeys, 37);
    internal static readonly PropertyKey DeviceInstanceId = new PropertyKey(new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), 256);
    internal static readonly PropertyKey DeviceContainerId = new PropertyKey(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    [LibraryImport("ole32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int CoIncrementMTAUsage(out nint cookie);

    [LibraryImport("ole32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int CoCreateInstance(in Guid classId, void* outer, uint context, in Guid interfaceId, void** instance);

    [LibraryImport("ole32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial void CoTaskMemFree(void* memory);

    [LibraryImport("ole32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int PropVariantClear(PropVariant* variant);

    [LibraryImport("mfplat.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int MFStartup(uint version, uint flags);

    [LibraryImport("mfplat.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int MFCreateAttributes(void** attributes, uint initialSize);

    [LibraryImport("mfplat.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int MFCreateMediaType(void** mediaType);

    // The array and each object in it belong to the caller.
    [LibraryImport("mf.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int MFEnumDeviceSources(void* attributes, void*** activations, uint* count);

    [LibraryImport("mf.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int MFCreateDeviceSource(void* attributes, void** source);

    [LibraryImport("mfreadwrite.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int MFCreateSourceReaderFromMediaSource(void* source, void* attributes, void** reader);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_Interface_PropertyW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetDeviceInterfaceProperty(string deviceInterface, in PropertyKey key, out uint type, byte* buffer, ref uint size, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetDeviceNodeProperty(uint node, in PropertyKey key, out uint type, byte* buffer, ref uint size, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint LocateDeviceNode(out uint node, string instanceId, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Parent")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial uint GetParentNode(out uint parent, uint node, uint flags);

    /// <summary>DEVPROPKEY and PROPERTYKEY, which are the same.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct PropertyKey
    {
        public readonly Guid Category;
        public readonly uint Id;

        public PropertyKey(Guid category, uint id)
        {
            Category = category;
            Id = id;
        }
    }

    /// <summary>PROPVARIANT, as far as strings and GUIDs need it: both are a pointer. The second field completes its size.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PropVariant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public void* Pointer;
        public nint Second;
    }

    /// <summary>
    /// KSPROPERTY_CAMERACONTROL_S: which property, what to do with it, and its value. KSPROPERTY contains a 64-bit
    /// integer for its alignment, which makes the structure four bytes longer than its fields.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    internal struct CameraControlProperty
    {
        [FieldOffset(0)] public long Alignment;
        [FieldOffset(0)] public Guid Set;
        [FieldOffset(16)] public uint Id;
        [FieldOffset(20)] public uint Operation;
        [FieldOffset(24)] public int Value;
        [FieldOffset(28)] public uint Flags;
        [FieldOffset(32)] public uint Capabilities;
    }
}
