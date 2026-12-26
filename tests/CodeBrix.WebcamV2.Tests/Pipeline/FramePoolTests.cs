using System;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.WebcamV2.Internal.Pipeline;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Pipeline;

public class FramePoolTests
{
    [Fact]
    public void Rent_uses_a_returned_buffer_again()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer first = pool.Rent(VideoPixelLayout.I420, 64, 48);

        //Act
        first.AddReference();
        first.Release();
        int idleWhileInUse = pool.IdleCount;
        first.Release();
        FrameBuffer otherSize = pool.Rent(VideoPixelLayout.I420, 48, 64);
        FrameBuffer same = pool.Rent(VideoPixelLayout.I420, 64, 48);

        //Assert
        idleWhileInUse.Should().Be(0);
        otherSize.Should().NotBeSameAs(first);
        same.Should().BeSameAs(first);
    }

    [Fact]
    public void Release_too_often_is_reported()
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer buffer = pool.Rent(VideoPixelLayout.I420, 16, 16);
        buffer.Release();

        //Act
        Action again = () => buffer.Release();

        //Assert
        again.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Dispose_lets_buffers_in_use_live_on()
    {
        //Arrange
        var pool = new FramePool();
        FrameBuffer buffer = TestPictures.Solid(pool, VideoPixelLayout.I420, 16, 16, 50, 60, 70);

        //Act
        pool.Dispose();
        VideoFrameData frame = buffer.ToFrameData(TimeSpan.Zero, 0);
        buffer.Release();

        //Assert
        frame.Y.GetRow(15)[15].Should().Be(50);
        pool.IdleCount.Should().Be(0);
    }

    [Theory]
    [InlineData(VideoPixelLayout.I420)]
    [InlineData(VideoPixelLayout.I422)]
    [InlineData(VideoPixelLayout.Nv12)]
    [InlineData(VideoPixelLayout.Rgba)]
    [InlineData(VideoPixelLayout.Bgra)]
    public void ToFrameData_describes_odd_sizes(VideoPixelLayout layout)
    {
        //Arrange
        using var pool = new FramePool();
        FrameBuffer buffer = pool.Rent(layout, 33, 17);

        //Act
        VideoFrameData frame = buffer.ToFrameData(TimeSpan.FromSeconds(2), 7);

        //Assert
        frame.Layout.Should().Be(layout);
        frame.Width.Should().Be(33);
        frame.Height.Should().Be(17);
        frame.Timestamp.Should().Be(TimeSpan.FromSeconds(2));
        frame.FrameIndex.Should().Be(7);
    }
}
