using System;
using System.Collections.Generic;
using CodeBrix.VideoProcessing.Core.Frames;
using CodeBrix.VideoProcessing.Core.Media;
using CodeBrix.WebcamV2.Internal;
using CodeBrix.WebcamV2.Internal.Linux;
using CodeBrix.WebcamV2.Internal.Pipeline;
using SilverAssertions;
using Xunit;

namespace CodeBrix.WebcamV2.Tests.Linux;

public unsafe class TurboJpegTests
{
    // 48x32 pixels, 4:2:2: the left half red, the right half blue.
    private static readonly byte[] Picture = Convert.FromBase64String(
        """
        /9j/4AAQSkZJRgABAgAAAQABAAD//gAQTGF2YzYxLjE5LjEwMQD/2wBDAAgGBgcGBwgICAgICAkJCQoKCgkJCQkKCgoKCgoMDAwKCgoKCgoKDA
        wMDA0ODQ0NDA0ODg8PDxISEREVFRUZGR//xAGiAAABBQEBAQEBAQAAAAAAAAAAAQIDBAUGBwgJCgsBAAMBAQEBAQEBAQEAAAAAAAABAgMEBQYH
        CAkKCxAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRk
        dISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi
        4+Tl5ufo6erx8vP09fb3+Pn6EQACAQIEBAMEBwUEBAABAncAAQIDEQQFITEGEkFRB2FxEyIygQgUQpGhscEJIzNS8BVictEKFiQ04SXxFxgZGi
        YnKCkqNTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqCg4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TF
        xsfIycrS09TV1tfY2dri4+Tl5ufo6ery8/T19vf4+fr/wAARCAAgADADASIAAhIAAxIA/9oADAMBAAIRAxEAPwDi6KKK+UA/fwCuQrr65Cv1Xw
        Y/5nf/AHI/+7QeDH/M7/7kf/do/NfFn/mUf9zn/usHiz/zKP8Auc/91gooor9VA/NQOvooor+VQP6UAK5CuvrkK/VfBj/md/8Acj/7tB4Mf8zv
        /uR/92j818Wf+ZR/3Of+6weLP/Mo/wC5z/3WCiiiv1UD81A//9k=
        """);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decode_gives_full_range_i422_planes(bool withoutHuffmanTables)
    {
        //Arrange
        SkipWithoutLibrary();
        using var sink = new FramePipeline(FrameRate.Unspecified, _ => { });
        using var decoder = new TurboJpeg();
        byte[] picture = withoutHuffmanTables ? RemoveHuffmanTables(Picture) : Picture;

        //Act
        FrameBuffer frame = Decode(decoder, picture, 48, 32, sink);

        //Assert
        frame.Should().NotBeNull();
        frame.Layout.Should().Be(VideoPixelLayout.I422);
        frame.Range.Should().Be(VideoColorRange.Full);
        frame.Matrix.Should().Be(VideoColorMatrix.Bt601);
        ((int)TestPictures.At(frame, 0, 4, 31)).Should().BeInRange(72, 80);
        ((int)TestPictures.At(frame, 2, 2, 31)).Should().BeInRange(250, 255);
        ((int)TestPictures.At(frame, 0, 44, 0)).Should().BeInRange(25, 33);
        ((int)TestPictures.At(frame, 1, 22, 0)).Should().BeInRange(250, 255);
    }

    [Fact]
    public void Decode_skips_damaged_and_unexpected_pictures()
    {
        //Arrange
        SkipWithoutLibrary();
        using var sink = new FramePipeline(FrameRate.Unspecified, _ => { });
        using var decoder = new TurboJpeg();

        //Act
        FrameBuffer noise = Decode(decoder, new byte[500], 48, 32, sink);
        FrameBuffer otherSize = Decode(decoder, Picture, 64, 32, sink);
        FrameBuffer afterwards = Decode(decoder, Picture, 48, 32, sink);

        //Assert
        noise.Should().BeNull();
        otherSize.Should().BeNull();
        afterwards.Should().NotBeNull();
    }

    private static void SkipWithoutLibrary() =>
        Assert.SkipUnless(OperatingSystem.IsLinux() && TurboJpeg.IsAvailable, "Needs Linux with libturbojpeg.");

    private static FrameBuffer Decode(TurboJpeg decoder, byte[] data, int width, int height, ICaptureSink sink)
    {
        fixed (byte* pointer = data) return decoder.Decode(pointer, data.Length, width, height, sink);
    }

    // Many cameras leave the standard Huffman tables (marker FF C4) out of their pictures.
    private static byte[] RemoveHuffmanTables(byte[] jpeg)
    {
        var result = new List<byte>(jpeg.Length) { 0xFF, 0xD8 };
        int position = 2;
        while (jpeg[position + 1] != 0xDA)
        {
            int length = 2 + (jpeg[position + 2] << 8) + jpeg[position + 3];
            if (jpeg[position + 1] != 0xC4) result.AddRange(jpeg.AsSpan(position, length));
            position += length;
        }

        result.AddRange(jpeg.AsSpan(position));
        return result.ToArray();
    }
}
