using System;
using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public class SampleClockTests
{
    private static readonly TimeSpan Now = TimeSpan.FromHours(5);

    [Fact]
    public void Place_prefers_the_time_of_the_driver()
    {
        TimeSpan taken = Now - TimeSpan.FromMilliseconds(40);
        new SampleClock().Place((ulong)taken.Ticks, 123, Now).Should().Be(taken);
    }

    [Fact]
    public void Place_ignores_a_driver_time_from_the_future_or_long_ago()
    {
        new SampleClock().Place((ulong)(Now.Ticks + 1), 0, Now).Should().Be(Now);
        new SampleClock().Place((ulong)(Now.Ticks / 2), 0, Now).Should().Be(Now);
    }

    [Fact]
    public void Place_keeps_the_distance_between_pictures_when_they_arrive_unevenly()
    {
        //Arrange
        var clock = new SampleClock();
        var random = new Random(1);
        TimeSpan frame = TimeSpan.FromTicks(333333);
        clock.Place(0, 0, Now);

        //Act
        double worst = 0;
        for (int i = 1; i <= 300; i++)
        {
            TimeSpan arrival = Now + i * frame + TimeSpan.FromMilliseconds(20 * random.NextDouble());
            TimeSpan placed = clock.Place(0, i * frame.Ticks, arrival);
            worst = Math.Max(worst, Math.Abs((placed - Now - i * frame).TotalMilliseconds));
        }

        //Assert
        worst.Should().BeLessThan(6);
    }

    [Fact]
    public void Place_starts_anew_when_the_stream_time_jumps()
    {
        //Arrange
        var clock = new SampleClock();
        clock.Place(0, TimeSpan.FromMinutes(10).Ticks, Now);

        //Act
        TimeSpan later = Now + TimeSpan.FromMilliseconds(33);
        TimeSpan placed = clock.Place(0, 0, later);

        //Assert
        placed.Should().Be(later);
    }
}
