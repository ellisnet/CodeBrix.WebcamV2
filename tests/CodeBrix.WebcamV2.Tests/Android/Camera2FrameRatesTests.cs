using System.Linq;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Android.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Android;

public class Camera2FrameRatesTests
{
    private static readonly (int Lowest, int Highest)[] PhoneRanges = [(15, 15), (7, 30), (15, 30), (30, 30), (60, 60)];

    [Theory]
    [InlineData(16_666_666L, "60/1 30/1 15/1")]
    [InlineData(33_333_333L, "30/1 15/1")]
    [InlineData(33_333_334L, "30/1 15/1")]
    [InlineData(50_000_000L, "20/1 15/1")]
    [InlineData(58_000_000L, "17241/1000 15/1")]
    [InlineData(200_000_000L, "5/1")]
    [InlineData(0L, "60/1 30/1 15/1")]
    public void RatesFor_offers_what_a_size_can_reach(long shortestFrame, string expected) =>
        string.Join(' ', Camera2FrameRates.RatesFor(PhoneRanges, shortestFrame)).Should().Be(expected);

    [Fact]
    public void RatesFor_offers_30_when_nothing_is_known() =>
        Camera2FrameRates.RatesFor([], 0).Single().Should().Be(new FrameRate(30, 1));

    [Theory]
    [InlineData(30, true, 3)]
    [InlineData(30, false, 1)]
    [InlineData(15, true, 0)]
    [InlineData(20, true, 2)]
    [InlineData(20, false, 1)]
    [InlineData(60, false, 4)]
    [InlineData(5, true, 1)]
    public void ChooseRange_picks_the_range_for_the_rate(int rate, bool hold, int expected) =>
        Camera2FrameRates.ChooseRange(PhoneRanges, new FrameRate(rate, 1), hold).Should().Be(expected);

    [Fact]
    public void ChooseRange_holds_as_well_as_it_can_without_a_fixed_range() =>
        Camera2FrameRates.ChooseRange([(7, 30), (24, 30), (15, 30)], new FrameRate(30, 1), true).Should().Be(1);

    [Fact]
    public void ChooseRange_has_no_answer_without_ranges() =>
        Camera2FrameRates.ChooseRange([], new FrameRate(30, 1), true).Should().Be(-1);
}
