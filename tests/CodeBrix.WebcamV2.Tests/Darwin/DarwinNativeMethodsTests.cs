using SilverAssertions;
using Xunit;
using static CodeBrix.WebcamV2.Internal.Darwin.DarwinNativeMethods;

namespace CodeBrix.WebcamV2.Tests.Darwin;

public unsafe class DarwinNativeMethodsTests
{
    [Fact]
    public void Structures_have_the_sizes_macOS_expects()
    {
        sizeof(MediaTime).Should().Be(24);
        sizeof(VideoDimensions).Should().Be(8);
        sizeof(BlockLiteral).Should().Be(32);
        sizeof(BlockDescriptor).Should().Be(16);
    }
}
