// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp4;

namespace HyperCodecs.Tests;

/// <summary>Tests how box headers are read from a run of bytes.</summary>
public sealed class Mp4BoxesTests
{
    /// <summary>The bytes of a box header.</summary>
    private const int HeaderSize = 8;

    /// <summary>The bytes of a header with a 64 bit size.</summary>
    private const int LargeHeaderSize = 16;

    /// <summary>The size field value that says a 64 bit size follows.</summary>
    private const uint LargeMarker = 1;

    /// <summary>The length written in a box with a 64 bit size.</summary>
    private const int LargeLength = 24;

    /// <summary>A size that is smaller than a 64 bit header.</summary>
    private const int TinyLargeLength = 10;

    /// <summary>The bytes of content after the header.</summary>
    private const int Content = 8;

    /// <summary>A size smaller than any header.</summary>
    private const uint TinySize = 4;

    /// <summary>A size larger than the bytes there are.</summary>
    private const uint HugeSize = 1000;

    /// <summary>Checks a box with a 64 bit size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Next_LargeSize_ReadsTheEightByteLength()
    {
        var data = Mp4TestBoxes.Join(Mp4TestBoxes.Number(LargeMarker), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Long(LargeLength), Mp4TestBoxes.Zeros(Content));
        var result = Read(data);
        await Assert.That(result.Found).IsTrue();
        await Assert.That(result.Box.Start).IsEqualTo(LargeHeaderSize);
        await Assert.That(result.Box.End).IsEqualTo(LargeLength);
        await Assert.That(result.Position).IsEqualTo(LargeLength);
    }

    /// <summary>Checks that a 64 bit size field is refused when the bytes of the header are not there.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Next_LargeSizeWithoutRoomForTheLength_IsRefused()
    {
        var data = Mp4TestBoxes.Join(Mp4TestBoxes.Number(LargeMarker), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Zeros(sizeof(uint)));
        await Assert.That(Read(data).Found).IsFalse();
    }

    /// <summary>Checks that a box with size zero runs to the end of the bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Next_SizeZero_RunsToTheEnd()
    {
        var data = Mp4TestBoxes.Join(Mp4TestBoxes.Number(0), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Zeros(Content));
        var result = Read(data);
        await Assert.That(result.Found).IsTrue();
        await Assert.That(result.Box.End).IsEqualTo(data.Length);
    }

    /// <summary>Checks that sizes that cannot be right are refused.</summary>
    /// <param name="size">The size field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TinySize)]
    [Arguments(HugeSize)]
    public async Task Next_ImpossibleSize_IsRefused(uint size)
    {
        var data = Mp4TestBoxes.Join(Mp4TestBoxes.Number(size), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Zeros(Content));
        await Assert.That(Read(data).Found).IsFalse();
    }

    /// <summary>Checks that a 64 bit size smaller than its own header is refused, and that too few bytes for a header are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Next_LargeSizeSmallerThanItsHeader_IsRefused()
    {
        var data = Mp4TestBoxes.Join(Mp4TestBoxes.Number(LargeMarker), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Long(TinyLargeLength));
        await Assert.That(Read(data).Found).IsFalse();
        await Assert.That(Read(Mp4TestBoxes.Zeros(HeaderSize - 1)).Found).IsFalse();
    }

    /// <summary>Reads the first box of some bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>Whether a box was found, the box and the position after it.</returns>
    private static BoxRead Read(byte[] data)
    {
        var position = 0;
        var found = Mp4Boxes.Next(data, ref position, data.Length, out var box);
        return new(found, box, position);
    }

    /// <summary>The result of reading a box.</summary>
    /// <param name="Found">Whether a whole box starts at the position.</param>
    /// <param name="Box">The box.</param>
    /// <param name="Position">The position after the box.</param>
    private readonly record struct BoxRead(bool Found, Mp4Box Box, int Position);
}
