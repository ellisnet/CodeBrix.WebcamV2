using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public unsafe class LockedBufferTests
{
    [Fact]
    public void A_plain_buffer_uses_the_line_length_of_the_media_type_and_is_given_back()
    {
        //Arrange
        byte* data = stackalloc byte[96];
        using var buffer = new FakeComObject(data, 96);

        //Act
        bool startsAtData;
        int line;
        int locksWhileOpen;
        using (var locked = new LockedBuffer(buffer.Pointer, 16, 12, "Test camera"))
        {
            startsAtData = locked.Top == data;
            line = locked.BytesPerLine;
            locksWhileOpen = buffer.Locks;
        }

        //Assert
        startsAtData.Should().BeTrue();
        line.Should().Be(16);
        locksWhileOpen.Should().Be(1);
        buffer.Locks.Should().Be(0);
        buffer.References.Should().Be(1);
    }

    [Fact]
    public void Contains_refuses_a_plane_that_ends_outside()
    {
        //Arrange
        byte* data = stackalloc byte[96];
        using var buffer = new FakeComObject(data, 96);
        using var locked = new LockedBuffer(buffer.Pointer, 16, 12, "Test camera");

        //Act
        bool whole = locked.Contains(locked.Top, 16, 16, 6);
        bool tooManyRows = locked.Contains(locked.Top, 16, 12, 7);
        bool bottomUp = locked.Contains(locked.Top + 80, -16, 16, 6);
        bool belowStart = locked.Contains(locked.Top + 64, -16, 16, 6);

        //Assert
        whole.Should().BeTrue();
        tooManyRows.Should().BeFalse();
        bottomUp.Should().BeTrue();
        belowStart.Should().BeFalse();
    }
}
