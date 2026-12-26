using CodeBrix.Audio.Engine.Structs;
using CodeBrix.WebcamV2.Devices;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Audio.Tests;

public class WebcamMicrophonesTests
{
    private const string Path = "/sys/devices/pci0000:00/0000:00:14.0/usb1/1-12";

    [Fact]
    public void Find_matches_the_same_hardware()
    {
        //Arrange
        DeviceInfo[] candidates = [Info("Built-in", "alsa_input.pci"), Info("Webcam", "alsa_input.usb") with { HardwarePath = Path }];

        //Act
        DeviceInfo? found = WebcamMicrophones.Find(candidates, Camera("hw:2,0", Path));

        //Assert
        found.Value.Name.Should().Be("Webcam");
    }

    [Fact]
    public void Find_prefers_the_expected_id_on_the_same_hardware()
    {
        //Arrange
        DeviceInfo[] candidates =
        [
            Info("Other card", "hw:2,0"),
            Info("Converted", "sysdefault:CARD=Webcam") with { HardwarePath = Path },
            Info("Plain", "hw:2,0") with { HardwarePath = Path }
        ];

        //Act
        DeviceInfo? found = WebcamMicrophones.Find(candidates, Camera("hw:2,0", Path));

        //Assert
        found.Value.Name.Should().Be("Plain");
    }

    [Fact]
    public void Find_uses_the_id_when_there_is_no_hardware_path()
    {
        //Arrange
        DeviceInfo[] candidates = [Info("A", "{0.0.1.00000000}.{aaaa}"), Info("B", "{0.0.1.00000000}.{BBBB}")];

        //Act
        DeviceInfo? found = WebcamMicrophones.Find(candidates, Camera("{0.0.1.00000000}.{bbbb}", null));

        //Assert
        found.Value.Name.Should().Be("B");
    }

    [Fact]
    public void Find_does_not_guess_between_two_cameras_of_one_model()
    {
        //Arrange
        DeviceInfo first = Info("First", "x") with { UsbVendorId = 0x046d, UsbProductId = 0x085c };
        DeviceInfo second = Info("Second", "y") with { UsbVendorId = 0x046d, UsbProductId = 0x085c };
        DeviceInfo secondWithSerial = second with { UsbSerialNumber = "SERIAL" };

        //Act
        DeviceInfo? only = WebcamMicrophones.Find([first], Camera("unknown", null));
        DeviceInfo? ambiguous = WebcamMicrophones.Find([first, second], Camera("unknown", null));
        DeviceInfo? bySerial = WebcamMicrophones.Find([first, secondWithSerial], Camera("unknown", null));

        //Assert
        only.Value.Name.Should().Be("First");
        ambiguous.HasValue.Should().BeFalse();
        bySerial.Value.Name.Should().Be("Second");
    }

    [Fact]
    public void Find_returns_null_for_a_camera_without_microphone()
    {
        //Arrange
        var camera = new WebcamDevice("id", "Camera", null, null, null, null);

        //Act
        DeviceInfo? found = WebcamMicrophones.Find([Info("A", "a")], camera);

        //Assert
        found.HasValue.Should().BeFalse();
    }

    private static DeviceInfo Info(string name, string id) => new DeviceInfo { Name = name, OsDeviceId = id };

    private static WebcamDevice Camera(string microphoneId, string hardwarePath) =>
        new WebcamDevice("id", "Camera", new WebcamHardwareInfo(0x046d, 0x085c, "SERIAL", null, null), null, null, new WebcamMicrophone("Microphone", microphoneId, hardwarePath));
}
