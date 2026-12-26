using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public class PictureLayoutTests
{
    [Theory]
    [InlineData(1080, 1920, 1920L * 1080 * 3 / 2, 1080)]
    [InlineData(1080, 1920, 1920L * 1088 * 3 / 2, 1088)]
    [InlineData(1088, 1920, 1920L * 1088 * 3 / 2, 1088)]
    [InlineData(720, 1280, 1280L * 720 * 3 / 2, 720)]
    [InlineData(1080, 1920, 0L, 1080)]
    public void FindRows_notices_padding_from_the_length(int height, int line, long length, int expected) =>
        PictureLayout.FindRows(height, line, length).Should().Be(expected);
}
