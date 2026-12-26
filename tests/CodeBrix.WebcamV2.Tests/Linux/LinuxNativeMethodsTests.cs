using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CodeBrix.WebcamV2.Internal.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Linux;

public class LinuxNativeMethodsTests
{
    [Fact]
    public void structures_have_the_size_their_request_code_states()
    {
        //Arrange
        (uint Request, int Size)[] pairs =
        [
            (LinuxNativeMethods.QueryCapability, Unsafe.SizeOf<LinuxNativeMethods.Capability>()),
            (LinuxNativeMethods.EnumerateFormats, Unsafe.SizeOf<LinuxNativeMethods.FormatDescription>()),
            (LinuxNativeMethods.SetFormat, Unsafe.SizeOf<LinuxNativeMethods.Format>()),
            (LinuxNativeMethods.RequestBuffers, Unsafe.SizeOf<LinuxNativeMethods.BufferRequest>()),
            (LinuxNativeMethods.QueryBuffer, Unsafe.SizeOf<LinuxNativeMethods.Buffer>()),
            (LinuxNativeMethods.QueueBuffer, Unsafe.SizeOf<LinuxNativeMethods.Buffer>()),
            (LinuxNativeMethods.DequeueBuffer, Unsafe.SizeOf<LinuxNativeMethods.Buffer>()),
            (LinuxNativeMethods.StreamOn, sizeof(int)),
            (LinuxNativeMethods.StreamOff, sizeof(int)),
            (LinuxNativeMethods.SetParameters, Unsafe.SizeOf<LinuxNativeMethods.StreamParameters>()),
            (LinuxNativeMethods.GetControl, Unsafe.SizeOf<LinuxNativeMethods.ControlValue>()),
            (LinuxNativeMethods.SetControl, Unsafe.SizeOf<LinuxNativeMethods.ControlValue>()),
            (LinuxNativeMethods.QueryControl, Unsafe.SizeOf<LinuxNativeMethods.ControlDescription>()),
            (LinuxNativeMethods.EnumerateFrameSizes, Unsafe.SizeOf<LinuxNativeMethods.FrameSize>()),
            (LinuxNativeMethods.EnumerateFrameIntervals, Unsafe.SizeOf<LinuxNativeMethods.FrameInterval>())
        ];

        //Act
        var wrong = new List<string>();
        foreach ((uint request, int size) in pairs)
        {
            if (((request >> 16) & 0x3FFF) != size) wrong.Add($"{request:X8}: {size}");
        }

        //Assert
        wrong.Should().BeEmpty();
    }
}
