using System;
using System.Collections.Generic;
using System.Linq;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal.Pipeline;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Pipeline;

public class FrameRateNormalizerTests
{
    [Fact]
    public void jitter_does_not_drop_or_repeat_frames()
    {
        //Arrange
        var normalizer = new FrameRateNormalizer(new FrameRate(25, 1));
        int[] milliseconds = [1000, 1055, 1075, 1130, 1160];

        //Act
        List<TimeSpan> times = Run(normalizer, milliseconds);

        //Assert
        times.Select(time => time.TotalMilliseconds).Should().Equal(1000, 1040, 1080, 1120, 1160);
    }

    [Fact]
    public void slow_frames_are_repeated_and_fast_ones_left_out()
    {
        //Arrange
        var normalizer = new FrameRateNormalizer(new FrameRate(25, 1));

        //Act
        int[] counts = new[] { 0, 80, 90, 120 }.Select(time => Deliver(normalizer, time).Count).ToArray();

        //Assert
        counts.Should().Equal(1, 2, 0, 1);
    }

    [Fact]
    public void a_long_break_is_not_filled()
    {
        //Arrange
        var normalizer = new FrameRateNormalizer(new FrameRate(25, 1));
        Deliver(normalizer, 0);

        //Act
        List<TimeSpan> after = Deliver(normalizer, 60000);

        //Assert
        after.Should().Equal(TimeSpan.FromMinutes(1));
    }

    private static List<TimeSpan> Run(FrameRateNormalizer normalizer, int[] milliseconds) =>
        milliseconds.SelectMany(time => Deliver(normalizer, time)).ToList();

    private static List<TimeSpan> Deliver(FrameRateNormalizer normalizer, int milliseconds)
    {
        var times = new List<TimeSpan>();
        int count = normalizer.Next(TimeSpan.FromMilliseconds(milliseconds));
        for (int i = 0; i < count; i++) times.Add(normalizer.TakeSlotTime());
        return times;
    }
}
