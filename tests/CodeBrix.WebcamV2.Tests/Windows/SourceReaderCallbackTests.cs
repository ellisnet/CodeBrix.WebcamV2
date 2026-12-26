using System;
using CodeBrix.WebcamV2.Internal.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Windows;

public unsafe class SourceReaderCallbackTests
{
    private static readonly Guid CallbackId = new Guid("deec8d99-fa1d-4d82-84c2-2c8969944867");

    [Fact]
    public void Native_calls_arrive_as_answers_and_keep_the_sample()
    {
        //Arrange
        using var sample = new FakeComObject();
        var callback = new SourceReaderCallback();
        using var unknown = new ComPointer((void*)callback.GetUnknown());
        using ComPointer native = ComPointer.As(unknown.Value, CallbackId);
        native.IsNull.Should().BeFalse();

        //Act
        int result = ((delegate* unmanaged<void*, int, uint, uint, long, void*, int>)ComPointer.Method(native.Value, 3))(native.Value, 0, 1, 0x20, 123456789012, sample.Pointer);
        bool taken = callback.TryTake(TimeSpan.Zero, out SourceReaderCallback.Answer answer);

        //Assert
        result.Should().Be(0);
        taken.Should().BeTrue();
        answer.Should().Be(new SourceReaderCallback.Answer(0, 0x20, 123456789012, (nint)sample.Pointer));
        sample.References.Should().Be(2);
    }

    [Fact]
    public void A_native_flush_notice_ends_the_wait()
    {
        //Arrange
        var callback = new SourceReaderCallback();
        using var unknown = new ComPointer((void*)callback.GetUnknown());
        using ComPointer native = ComPointer.As(unknown.Value, CallbackId);
        long start = Environment.TickCount64;

        //Act
        ((delegate* unmanaged<void*, uint, int>)ComPointer.Method(native.Value, 4))(native.Value, 0);
        callback.WaitForFlush(TimeSpan.FromSeconds(30));

        //Assert
        (Environment.TickCount64 - start).Should().BeLessThan(20000);
    }

    [Fact]
    public void WaitForAnswer_leaves_the_answer_in_place()
    {
        //Arrange
        var callback = new SourceReaderCallback();
        callback.OnReadSample(-5, 0, 0, 0, 0);

        //Act
        bool seen = callback.WaitForAnswer(TimeSpan.Zero, out SourceReaderCallback.Answer first);
        bool taken = callback.TryTake(TimeSpan.Zero, out SourceReaderCallback.Answer second);

        //Assert
        seen.Should().BeTrue();
        taken.Should().BeTrue();
        first.Status.Should().Be(-5);
        second.Should().Be(first);
        callback.TryTake(TimeSpan.Zero, out _).Should().BeFalse();
    }

    [Fact]
    public void Close_releases_what_was_not_taken_and_ignores_the_rest()
    {
        //Arrange
        using var sample = new FakeComObject();
        var callback = new SourceReaderCallback();
        callback.OnReadSample(0, 0, 0, 0, (nint)sample.Pointer);

        //Act
        callback.Close();
        callback.OnReadSample(0, 0, 0, 0, (nint)sample.Pointer);

        //Assert
        sample.References.Should().Be(1);
        callback.TryTake(TimeSpan.Zero, out _).Should().BeFalse();
    }
}
