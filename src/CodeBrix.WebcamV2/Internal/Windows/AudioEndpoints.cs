using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CodeBrix.WebcamV2.Devices;
using static CodeBrix.WebcamV2.Internal.Windows.ComPointer;
using static CodeBrix.WebcamV2.Internal.Windows.WindowsNativeMethods;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>Finds the microphone of a camera among the recording endpoints of the Windows audio system.</summary>
internal static unsafe class AudioEndpoints
{
    private const int DataFlowCapture = 1;
    private const uint StateActive = 1;
    private const uint StorageRead = 0;

    private static readonly Guid DeviceEnumeratorClass = new Guid("bcde0395-e52f-467c-8e3d-c4579291692e");
    private static readonly Guid DeviceEnumeratorId = new Guid("a95664d2-9614-4f35-a746-de8db63617e6");

    /// <summary>Lists the active recording endpoints; an empty list when the audio system does not answer.</summary>
    public static IReadOnlyList<Endpoint> GetMicrophones()
    {
        var endpoints = new List<Endpoint>();
        try
        {
            void* pointer = null;
            Check(CoCreateInstance(in DeviceEnumeratorClass, null, ContextInProcess, in DeviceEnumeratorId, &pointer));
            using var enumerator = new ComPointer(pointer);
            pointer = null;
            Check(((delegate* unmanaged<void*, int, uint, void**, int>)Method(enumerator.Value, 3))(enumerator.Value, DataFlowCapture, StateActive, &pointer));
            using var collection = new ComPointer(pointer);
            uint count = 0;
            Check(((delegate* unmanaged<void*, uint*, int>)Method(collection.Value, 3))(collection.Value, &count));
            for (uint index = 0; index < count; index++)
            {
                pointer = null;
                if (((delegate* unmanaged<void*, uint, void**, int>)Method(collection.Value, 4))(collection.Value, index, &pointer) < 0) continue;
                using var device = new ComPointer(pointer);
                Endpoint endpoint = Describe(device.Value);
                if (endpoint != null) endpoints.Add(endpoint);
            }
        }
        catch (Exception error)
        {
            // A camera without its microphone is still useful.
            Trace.WriteLine($"CodeBrix.WebcamV2: the microphones could not be listed: {error.Message}");
        }

        return endpoints;
    }

    /// <summary>
    /// The endpoint in the same physical device as the camera, else the only one that Windows named after the camera, as in
    /// "Microphone (HD Webcam)".
    /// </summary>
    internal static WebcamMicrophone Match(IReadOnlyList<Endpoint> endpoints, Guid containerId, string cameraName)
    {
        Endpoint[] named = endpoints.Where(endpoint => IsNamedAfter(endpoint.Name, cameraName)).ToArray();
        Endpoint found = null;
        if (containerId != Guid.Empty)
        {
            found = named.FirstOrDefault(endpoint => endpoint.ContainerId == containerId) ?? endpoints.FirstOrDefault(endpoint => endpoint.ContainerId == containerId);
        }

        // With two cameras of one model the name does not say which is which, and no microphone is better than the wrong one.
        if (found == null && named.Length == 1 && (containerId == Guid.Empty || !DeviceNode.IsTelling(named[0].ContainerId))) found = named[0];
        return found == null ? null : new WebcamMicrophone(found.Name, found.Id, null);
    }

    // The word before the parenthesis is in the language of Windows. A second device of the same name becomes "2- HD Webcam".
    private static bool IsNamedAfter(string endpointName, string cameraName)
    {
        int open = endpointName.IndexOf('(');
        if (open < 0 || !endpointName.EndsWith(')') || cameraName.Length == 0) return false;
        ReadOnlySpan<char> device = endpointName.AsSpan(open + 1, endpointName.Length - open - 2);
        ReadOnlySpan<char> withoutNumber = device.TrimStart("0123456789");
        if (withoutNumber.Length < device.Length && withoutNumber.StartsWith("- ")) device = withoutNumber[2..];
        return device.Equals(cameraName, StringComparison.OrdinalIgnoreCase);
    }

    private static Endpoint Describe(void* device)
    {
        char* text = null;
        if (((delegate* unmanaged<void*, char**, int>)Method(device, 5))(device, &text) < 0) return null;
        string id = new string(text);
        CoTaskMemFree(text);

        void* pointer = null;
        if (((delegate* unmanaged<void*, uint, void**, int>)Method(device, 4))(device, StorageRead, &pointer) < 0) return null;
        using var properties = new ComPointer(pointer);

        string name = string.Empty;
        PropVariant value = default;
        if (GetProperty(properties.Value, DeviceFriendlyName, &value) >= 0 && value.Type == VariantUnicodeString) name = new string((char*)value.Pointer);
        PropVariantClear(&value);

        Guid container = Guid.Empty;
        value = default;
        if (GetProperty(properties.Value, DeviceContainerId, &value) >= 0 && value.Type == VariantClassId) container = *(Guid*)value.Pointer;
        PropVariantClear(&value);
        return new Endpoint(id, name, container);
    }

    private static int GetProperty(void* properties, PropertyKey key, PropVariant* value) =>
        ((delegate* unmanaged<void*, PropertyKey*, PropVariant*, int>)Method(properties, 5))(properties, &key, value);

    private static void Check(int result)
    {
        if (result < 0) throw new WebcamException($"The Windows audio system answered with error 0x{result:X8}.");
    }

    internal sealed record Endpoint(string Id, string Name, Guid ContainerId);
}
