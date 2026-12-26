using System;
using System.Linq;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests;

public class PublicApiTests
{
    [Fact]
    public void nothing_internal_is_public()
    {
        //Arrange
        Type[] types = typeof(WebcamDevices).Assembly.GetExportedTypes();

        //Act
        string[] unexpected = types
            .Where(type => type.Namespace is not ("CodeBrix.WebcamV2" or "CodeBrix.WebcamV2.Capture" or "CodeBrix.WebcamV2.Devices"))
            .Select(type => type.FullName)
            .ToArray();

        //Assert
        unexpected.Should().BeEmpty();
    }
}
