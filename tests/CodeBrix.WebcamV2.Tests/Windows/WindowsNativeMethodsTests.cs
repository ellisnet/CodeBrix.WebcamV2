using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public class WindowsNativeMethodsTests
{
    [Fact]
    public void structures_have_the_size_and_layout_of_their_definition()
    {
        Unsafe.SizeOf<WindowsNativeMethods.CameraControlProperty>().Should().Be(40);
        Marshal.OffsetOf<WindowsNativeMethods.CameraControlProperty>("Value").Should().Be(24);
        Unsafe.SizeOf<WindowsNativeMethods.PropertyKey>().Should().Be(20);
        Unsafe.SizeOf<WindowsNativeMethods.PropVariant>().Should().Be(8 + 2 * IntPtr.Size);
        Marshal.OffsetOf<WindowsNativeMethods.PropVariant>("Pointer").Should().Be(8);
    }

    [Theory]
    [InlineData(WindowsErrors.AccessDenied, "settings")]
    [InlineData(WindowsErrors.SharingViolation, "in use")]
    [InlineData(WindowsErrors.DevicePreempted, "in use")]
    [InlineData(WindowsErrors.DeviceInvalidated, "unplugged")]
    [InlineData(WindowsErrors.NoSystemResources, "bandwidth")]
    [InlineData(unchecked((int)0xC00D36B4), "did not work (error 0xC00D36B4)")]
    public void Failure_explains_the_error(int result, string expected) =>
        WindowsErrors.Failure("Test camera", "did not work", result).Message.Should().Contain("'Test camera'").And.Contain(expected);

    // The device list tells blocked cameras from broken ones by this.
    [Fact]
    public void Failure_keeps_a_denied_access_as_its_cause() =>
        WindowsErrors.Failure("Test camera", "did not work", WindowsErrors.AccessDenied).InnerException.Should().BeOfType<UnauthorizedAccessException>();
}
