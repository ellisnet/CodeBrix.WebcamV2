using System.Text;
using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public class DeviceNodeTests
{
    [Theory]
    [InlineData(@"\\?\usb#vid_046d&pid_085c&mi_00#7&10e98aea&0&0000#{e5323777-f976-4f5b-9b55-b94699c46e44}\global", "PID_", 0x085C)]
    [InlineData(@"USB\VID_046D&PID_085C\ABC", "VID_", 0x046D)]
    [InlineData(@"\\?\swd#vcamdevapi#abc", "VID_", 0)]
    [InlineData(@"USB\VID_04", "VID_", 0)]
    public void ReadHexAfter_finds_the_usb_ids(string text, string marker, int expected) =>
        DeviceNode.ReadHexAfter(text, marker).Should().Be((ushort)expected);

    [Theory]
    [InlineData(@"USB\VID_046D&PID_085C\ABCDEF12", "ABCDEF12")]
    [InlineData(@"USB\VID_046D&PID_085C\6&2a3b4c&0&3", null)]
    [InlineData(@"USB\VID_046D&PID_085C&MI_00\ABCDEF12", null)]
    [InlineData(@"SWD\VCAM\ABCDEF12", null)]
    public void FindSerialNumber_ignores_what_windows_made_up(string instanceId, string expected) =>
        DeviceNode.FindSerialNumber(instanceId).Should().Be(expected);

    [Fact]
    public void ToText_takes_the_first_text_of_a_list()
    {
        DeviceNode.ToText(Encoding.Unicode.GetBytes("one\0two\0\0"), WindowsNativeMethods.PropertyTypeStringList).Should().Be("one");
        DeviceNode.ToText(Encoding.Unicode.GetBytes("one\0"), WindowsNativeMethods.PropertyTypeString).Should().Be("one");
        DeviceNode.ToText(Encoding.Unicode.GetBytes("\0"), WindowsNativeMethods.PropertyTypeString).Should().BeNull();
        DeviceNode.ToText([1, 2], WindowsNativeMethods.PropertyTypeGuid).Should().BeNull();
    }
}
