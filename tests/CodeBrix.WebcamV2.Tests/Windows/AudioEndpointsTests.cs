using System;
using System.Collections.Generic;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public class AudioEndpointsTests
{
    private static readonly Guid First = new Guid("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Second = new Guid("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid Computer = new Guid("00000000-0000-0000-ffff-ffffffffffff");

    [Fact]
    public void Match_uses_the_container_to_tell_equal_cameras_apart()
    {
        //Arrange
        AudioEndpoints.Endpoint[] endpoints = [Endpoint("a", "Microphone (HD Webcam)", First), Endpoint("b", "Microphone (2- HD Webcam)", Second)];

        //Act
        WebcamMicrophone microphone = AudioEndpoints.Match(endpoints, Second, "HD Webcam");

        //Assert
        microphone.DeviceId.Should().Be("b");
        microphone.Name.Should().Be("Microphone (2- HD Webcam)");
        microphone.HardwarePath.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Microphone (HD Webcam)")]
    [InlineData("Mikrofon (hd webcam)")]
    [InlineData("Microphone (3- HD Webcam)")]
    public void Match_falls_back_to_the_name(string name) =>
        AudioEndpoints.Match([Endpoint("x", "Line (Sound Card)", Computer), Endpoint("a", name, Computer)], Guid.Empty, "HD Webcam").DeviceId.Should().Be("a");

    [Fact]
    public void Match_gives_nothing_rather_than_the_wrong_one()
    {
        IReadOnlyList<AudioEndpoints.Endpoint> twins = [Endpoint("a", "Microphone (HD Webcam)", Computer), Endpoint("b", "Microphone (2- HD Webcam)", Computer)];
        AudioEndpoints.Match(twins, Guid.Empty, "HD Webcam").Should().BeNull();
        AudioEndpoints.Match([Endpoint("a", "Microphone (HD Webcam)", First)], Second, "HD Webcam").Should().BeNull();
        AudioEndpoints.Match([Endpoint("a", "Microphone (HD Webcam Pro)", Computer)], Guid.Empty, "HD Webcam").Should().BeNull();
    }

    private static AudioEndpoints.Endpoint Endpoint(string id, string name, Guid container) => new AudioEndpoints.Endpoint(id, name, container);
}
