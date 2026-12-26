using System;
using System.Runtime.InteropServices;
using System.Text;

namespace CodeBrix.WebcamV2.Internal.Linux;

/// <summary>
/// The C library calls and Video4Linux structures used here. The request codes contain the structure sizes, which are
/// the same on every 64-bit Linux (x64, ARM64 and RISC-V 64).
/// </summary>
internal static unsafe partial class LinuxNativeMethods
{
    internal const int OpenReadWrite = 0x2;
    internal const int OpenNonBlocking = 0x800;
    internal const int OpenCloseOnExec = 0x80000;

    internal const int ProtectReadWrite = 0x3;
    internal const int MapShared = 0x1;

    internal const short PollIn = 0x1;
    internal const short PollError = 0x8;
    internal const short PollHangUp = 0x10;
    internal const short PollInvalid = 0x20;

    internal const int ErrorInterrupted = 4;
    internal const int ErrorIo = 5;
    internal const int ErrorTryAgain = 11;
    internal const int ErrorAccess = 13;
    internal const int ErrorBusy = 16;
    internal const int ErrorNoDevice = 19;
    internal const int ErrorInvalid = 22;
    internal const int ErrorNoSpace = 28;

    internal const uint BufferTypeVideoCapture = 1;
    internal const uint MemoryMapped = 1;
    internal const uint FieldNone = 1;

    internal const uint CapabilityVideoCapture = 0x00000001;
    internal const uint CapabilityStreaming = 0x04000000;

    internal const uint FrameSizeDiscrete = 1;
    internal const uint FrameIntervalDiscrete = 1;

    internal const uint BufferFlagError = 0x00000040;
    internal const uint BufferFlagTimestampMask = 0x0000E000;
    internal const uint BufferFlagTimestampMonotonic = 0x00002000;

    internal const uint ParameterTimePerFrame = 0x1000;

    internal const uint ColorspaceSmpte170M = 1;
    internal const uint ColorspaceRec709 = 3;
    internal const uint ColorspaceJpeg = 7;
    internal const uint ColorspaceSrgb = 8;
    internal const uint EncodingDefault = 0;
    internal const uint Encoding601 = 1;
    internal const uint Encoding709 = 2;
    internal const uint QuantizationFull = 1;

    internal const uint ControlFlagDisabled = 0x00000001;
    internal const uint ControlFlagReadOnly = 0x00000004;
    internal const uint ControlFlagNext = 0x80000000;
    internal const uint ControlTypeInteger = 1;
    internal const uint ControlTypeBoolean = 2;
    internal const uint ControlTypeMenu = 3;

    internal const uint ControlBrightness = 0x00980900;
    internal const uint ControlContrast = 0x00980901;
    internal const uint ControlSaturation = 0x00980902;
    internal const uint ControlHue = 0x00980903;
    internal const uint ControlAutoWhiteBalance = 0x0098090C;
    internal const uint ControlGamma = 0x00980910;
    internal const uint ControlGain = 0x00980913;
    internal const uint ControlPowerLineFrequency = 0x00980918;
    internal const uint ControlWhiteBalanceTemperature = 0x0098091A;
    internal const uint ControlSharpness = 0x0098091B;
    internal const uint ControlBacklightCompensation = 0x0098091C;
    internal const uint ControlExposureAuto = 0x009A0901;
    internal const uint ControlExposureAbsolute = 0x009A0902;
    internal const uint ControlExposureAutoPriority = 0x009A0903;
    internal const uint ControlPanAbsolute = 0x009A0908;
    internal const uint ControlTiltAbsolute = 0x009A0909;
    internal const uint ControlFocusAbsolute = 0x009A090A;
    internal const uint ControlFocusAuto = 0x009A090C;
    internal const uint ControlZoomAbsolute = 0x009A090D;

    internal const int ExposureManual = 1;
    internal const int ExposureAperturePriority = 3;

    // (direction << 30) | (size << 16) | ('V' << 8) | number; direction: 1 = write, 2 = read, 3 = both.
    internal const uint QueryCapability = 0x80685600;
    internal const uint EnumerateFormats = 0xC0405602;
    internal const uint SetFormat = 0xC0D05605;
    internal const uint RequestBuffers = 0xC0145608;
    internal const uint QueryBuffer = 0xC0585609;
    internal const uint QueueBuffer = 0xC058560F;
    internal const uint DequeueBuffer = 0xC0585611;
    internal const uint StreamOn = 0x40045612;
    internal const uint StreamOff = 0x40045613;
    internal const uint SetParameters = 0xC0CC5616;
    internal const uint GetControl = 0xC008561B;
    internal const uint SetControl = 0xC008561C;
    internal const uint QueryControl = 0xC0445624;
    internal const uint EnumerateFrameSizes = 0xC02C564A;
    internal const uint EnumerateFrameIntervals = 0xC034564B;

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "close", SetLastError = true)]
    internal static partial int Close(int descriptor);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int IoctlOnce(int descriptor, nuint request, void* argument);

    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    internal static partial int Poll(PollDescriptor* descriptors, nuint count, int timeoutMilliseconds);

    [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
    internal static partial void* MapMemory(void* address, nuint length, int protection, int flags, int descriptor, nint offset);

    [LibraryImport("libc", EntryPoint = "munmap", SetLastError = true)]
    internal static partial int UnmapMemory(void* address, nuint length);

    /// <summary>Calls ioctl, again if a signal interrupted it. Returns 0 or an error number.</summary>
    internal static int Ioctl(int descriptor, uint request, void* argument)
    {
        while (true)
        {
            if (IoctlOnce(descriptor, request, argument) >= 0) return 0;
            int error = Marshal.GetLastPInvokeError();
            if (error != ErrorInterrupted) return error;
        }
    }

    internal static string Describe(int error) => $"{Marshal.GetPInvokeErrorMessage(error)} (error {error})";

    internal static string ToText(byte* bytes, int capacity)
    {
        ReadOnlySpan<byte> field = new ReadOnlySpan<byte>(bytes, capacity);
        int end = field.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? field : field[..end]);
    }

    internal static uint ToFourCc(string text) => (uint)(text[0] | (text[1] << 8) | (text[2] << 16) | (text[3] << 24));

    internal static string ToText(uint fourCc) =>
        string.Create(4, fourCc, static (characters, code) =>
        {
            for (int i = 0; i < 4; i++) characters[i] = (char)((code >> (8 * i)) & 0x7F);
        });

    [StructLayout(LayoutKind.Sequential)]
    internal struct PollDescriptor
    {
        public int Descriptor;
        public short Events;
        public short ReturnedEvents;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Capability
    {
        public fixed byte Driver[16];
        public fixed byte Card[32];
        public fixed byte BusInfo[32];
        public uint Version;
        public uint Capabilities;
        public uint DeviceCapabilities;
        public fixed uint Reserved[3];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FormatDescription
    {
        public uint Index;
        public uint Type;
        public uint Flags;
        public fixed byte Description[32];
        public uint PixelFormat;
        public fixed uint Reserved[4];
    }

    // Discrete: First = width, Second = height. Stepwise: width min, max, step, then height min, max, step.
    [StructLayout(LayoutKind.Sequential)]
    internal struct FrameSize
    {
        public uint Index;
        public uint PixelFormat;
        public uint Type;
        public uint First;
        public uint Second;
        public uint WidthStep;
        public uint HeightMinimum;
        public uint HeightMaximum;
        public uint HeightStep;
        public fixed uint Reserved[2];
    }

    // Discrete: one fraction. Stepwise: shortest interval, longest interval, step.
    [StructLayout(LayoutKind.Sequential)]
    internal struct FrameInterval
    {
        public uint Index;
        public uint PixelFormat;
        public uint Width;
        public uint Height;
        public uint Type;
        public uint Numerator;
        public uint Denominator;
        public uint LongestNumerator;
        public uint LongestDenominator;
        public uint StepNumerator;
        public uint StepDenominator;
        public fixed uint Reserved[2];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ControlDescription
    {
        public uint Id;
        public uint Type;
        public fixed byte Name[32];
        public int Minimum;
        public int Maximum;
        public int Step;
        public int DefaultValue;
        public uint Flags;
        public fixed uint Reserved[2];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ControlValue
    {
        public uint Id;
        public int Value;
    }

    // The union behind Type holds pointers in some variants, which is why it starts at offset 8.
    [StructLayout(LayoutKind.Explicit, Size = 208)]
    internal struct Format
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public uint Width;
        [FieldOffset(12)] public uint Height;
        [FieldOffset(16)] public uint PixelFormat;
        [FieldOffset(20)] public uint Field;
        [FieldOffset(24)] public uint BytesPerLine;
        [FieldOffset(28)] public uint SizeImage;
        [FieldOffset(32)] public uint Colorspace;
        [FieldOffset(36)] public uint Private;
        [FieldOffset(40)] public uint Flags;
        [FieldOffset(44)] public uint YcbcrEncoding;
        [FieldOffset(48)] public uint Quantization;
        [FieldOffset(52)] public uint TransferFunction;
    }

    [StructLayout(LayoutKind.Explicit, Size = 204)]
    internal struct StreamParameters
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(4)] public uint Capability;
        [FieldOffset(8)] public uint CaptureMode;
        [FieldOffset(12)] public uint Numerator;
        [FieldOffset(16)] public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BufferRequest
    {
        public uint Count;
        public uint Type;
        public uint Memory;
        public uint Capabilities;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Explicit, Size = 88)]
    internal struct Buffer
    {
        [FieldOffset(0)] public uint Index;
        [FieldOffset(4)] public uint Type;
        [FieldOffset(8)] public uint BytesUsed;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(16)] public uint Field;
        [FieldOffset(24)] public long Seconds;
        [FieldOffset(32)] public long Microseconds;
        [FieldOffset(56)] public uint Sequence;
        [FieldOffset(60)] public uint Memory;
        [FieldOffset(64)] public uint Offset;
        [FieldOffset(72)] public uint Length;
    }
}
