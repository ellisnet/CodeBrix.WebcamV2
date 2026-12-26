using System;

namespace CodeBrix.WebcamV2.Internal.Windows;

/// <summary>
/// Owns one reference to a COM object, released by <see cref="Dispose"/>; null is fine. The methods of COM objects are
/// called through their method tables, which needs no runtime support and so survives trimming and AOT compilation.
/// </summary>
internal readonly unsafe struct ComPointer : IDisposable
{
    public ComPointer(void* value) => Value = value;

    public void* Value { get; }

    public bool IsNull => Value == null;

    public void Dispose() => Release(Value);

    /// <summary>The address of a method. The three methods of IUnknown come first, then those of the base interfaces.</summary>
    public static void* Method(void* instance, int slot) => (*(void***)instance)[slot];

    public static int QueryInterface(void* instance, Guid interfaceId, void** result) =>
        ((delegate* unmanaged<void*, Guid*, void**, int>)Method(instance, 0))(instance, &interfaceId, result);

    public static void AddReference(void* instance)
    {
        if (instance != null) ((delegate* unmanaged<void*, uint>)Method(instance, 1))(instance);
    }

    public static void Release(void* instance)
    {
        if (instance != null) ((delegate* unmanaged<void*, uint>)Method(instance, 2))(instance);
    }

    /// <summary>Asks for another interface of the object. The result is null when it has none, and is to be disposed.</summary>
    public static ComPointer As(void* instance, Guid interfaceId)
    {
        void* result = null;
        return QueryInterface(instance, interfaceId, &result) >= 0 ? new ComPointer(result) : default;
    }
}
