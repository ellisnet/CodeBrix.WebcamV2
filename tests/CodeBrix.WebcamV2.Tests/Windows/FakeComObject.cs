using System;
using System.Runtime.InteropServices;

namespace CodeBrix.WebcamV2.Tests.Windows;

/// <summary>A COM object in native memory, as the Windows code sees it, with a memory buffer's methods. It counts its references.</summary>
internal sealed unsafe class FakeComObject : IDisposable
{
    private const int NoInterface = unchecked((int)0x80004002);

    private readonly State* state;
    private readonly void** methods;

    public FakeComObject(byte* data = null, uint length = 0)
    {
        methods = (void**)NativeMemory.Alloc(5, (nuint)sizeof(void*));
        methods[0] = (delegate* unmanaged<State*, Guid*, void**, int>)&QueryInterface;
        methods[1] = (delegate* unmanaged<State*, uint>)&AddReference;
        methods[2] = (delegate* unmanaged<State*, uint>)&Release;
        methods[3] = (delegate* unmanaged<State*, byte**, uint*, uint*, int>)&Lock;
        methods[4] = (delegate* unmanaged<State*, int>)&Unlock;
        state = (State*)NativeMemory.AllocZeroed((nuint)sizeof(State));
        state->Methods = methods;
        state->References = 1;
        state->Data = data;
        state->Length = length;
    }

    public void* Pointer => state;

    public int References => state->References;

    public int Locks => state->Locks;

    public void Dispose()
    {
        NativeMemory.Free(methods);
        NativeMemory.Free(state);
    }

    [UnmanagedCallersOnly]
    private static int QueryInterface(State* self, Guid* id, void** result)
    {
        *result = null;
        return NoInterface;
    }

    [UnmanagedCallersOnly]
    private static uint AddReference(State* self) => (uint)++self->References;

    [UnmanagedCallersOnly]
    private static uint Release(State* self) => (uint)--self->References;

    [UnmanagedCallersOnly]
    private static int Lock(State* self, byte** data, uint* maximumLength, uint* currentLength)
    {
        self->Locks++;
        *data = self->Data;
        *maximumLength = self->Length;
        *currentLength = self->Length;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int Unlock(State* self)
    {
        self->Locks--;
        return 0;
    }

    private struct State
    {
        public void** Methods;
        public int References;
        public int Locks;
        public byte* Data;
        public uint Length;
    }
}
