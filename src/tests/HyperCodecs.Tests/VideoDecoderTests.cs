// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how a decoder reuses the pictures that are handed back to it.</summary>
public sealed class VideoDecoderTests
{
    /// <summary>The width of the pictures.</summary>
    private const int Width = 8;

    /// <summary>The height of the pictures.</summary>
    private const int Height = 6;

    /// <summary>More pictures than a decoder keeps for reuse.</summary>
    private const int Surplus = 12;

    /// <summary>The precision of a picture that no spare has.</summary>
    private const int WideBits = 10;

    /// <summary>The time that a reused picture is given.</summary>
    private const double Later = 3.5;

    /// <summary>Checks that a picture of another size is not kept, and one of the right size is reused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Recycle_WrongAndRightSize_KeepsOnlyTheRightSize()
    {
        using var decoder = new RentingVideoDecoder(Width, Height);
        var wrong = new VideoFrame(Width + 1, Height, 0);
        var right = new VideoFrame(Width, Height, 0);
        decoder.Recycle(wrong);
        decoder.Recycle(right);
        var rented = decoder.Rent(Later);
        await Assert.That(rented).IsSameReferenceAs(right);
        await Assert.That(rented.Time).IsEqualTo(Later);
        await Assert.That(decoder.Rent(0)).IsNotSameReferenceAs(wrong);
    }

    /// <summary>Checks that only so many pictures are kept for reuse.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Recycle_MoreThanTheLimit_DropsTheSurplus()
    {
        using var decoder = new RentingVideoDecoder(Width, Height);
        var frames = Enumerable.Range(0, Surplus).Select(static _ => new VideoFrame(Width, Height, 0)).ToArray();
        foreach (var frame in frames)
        {
            decoder.Recycle(frame);
        }

        var reused = 0;
        for (var index = 0; index < Surplus; index++)
        {
            reused += frames.Contains(decoder.Rent(0)) ? 1 : 0;
        }

        await Assert.That(reused).IsLessThan(Surplus);
    }

    /// <summary>Checks that a picture of another precision is replaced when the spare pictures are full.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Rent_FullSparesOfAnotherPrecision_GivesANewPicture()
    {
        using var decoder = new RentingVideoDecoder(Width, Height);
        for (var index = 0; index < Surplus; index++)
        {
            decoder.Recycle(Frame());
        }

        var first = decoder.Rent(1, WideBits);
        await Assert.That(first.BitsPerSample).IsEqualTo(WideBits);
    }

    /// <summary>Makes a picture of the size the decoder makes.</summary>
    /// <returns>The picture.</returns>
    private static VideoFrame Frame() => new(Width, Height, 0);
}
