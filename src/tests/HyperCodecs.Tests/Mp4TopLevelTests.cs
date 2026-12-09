// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp4;

namespace HyperCodecs.Tests;

/// <summary>Tests how the top level boxes of a file are listed from their headers.</summary>
public sealed class Mp4TopLevelTests
{
    /// <summary>The size field value that says a 64 bit size follows.</summary>
    private const uint LargeMarker = 1;

    /// <summary>The bytes of a box header.</summary>
    private const int HeaderSize = 8;

    /// <summary>The length written in the box with a 64 bit size.</summary>
    private const int LargeLength = 24;

    /// <summary>The bytes of content after the header.</summary>
    private const int Content = 8;

    /// <summary>A size smaller than any header.</summary>
    private const uint TinySize = 4;

    /// <summary>A size larger than the bytes of the file.</summary>
    private const uint HugeSize = 1000;

    /// <summary>The length a stream claims beyond the bytes it holds.</summary>
    private const int Claimed = 100;

    /// <summary>Checks that a box with a 64 bit size is listed with that size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_LargeSize_UsesTheEightByteLength()
    {
        var file = Mp4TestBoxes.Join(Mp4TestBoxes.Number(LargeMarker), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Long(LargeLength), Mp4TestBoxes.Zeros(Content));
        var boxes = Mp4TopLevel.List(new MemoryStream(file));
        await Assert.That(boxes.Count).IsEqualTo(1);
        await Assert.That(boxes[0].Size).IsEqualTo(LargeLength);
        await Assert.That(boxes[0].IsComplete).IsTrue();
    }

    /// <summary>Checks that a 64 bit size marker without the length is an incomplete box that ends the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_LargeSizeWithoutItsLength_EndsTheListWithAnIncompleteBox()
    {
        var file = Mp4TestBoxes.Join(Mp4TestBoxes.Number(LargeMarker), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Zeros(sizeof(uint)));
        var boxes = Mp4TopLevel.List(new MemoryStream(file));
        await Assert.That(boxes.Count).IsEqualTo(1);
        await Assert.That(boxes[0].IsComplete).IsFalse();
    }

    /// <summary>Checks that a box with size zero takes the rest of the file.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_SizeZero_TakesTheRestOfTheFile()
    {
        var file = Mp4TestBoxes.Join(Mp4TestBoxes.Number(0), Mp4TestBoxes.Text("mdat"), Mp4TestBoxes.Zeros(Content));
        var boxes = Mp4TopLevel.List(new MemoryStream(file));
        await Assert.That(boxes.Count).IsEqualTo(1);
        await Assert.That(boxes[0].Size).IsEqualTo(file.Length);
        await Assert.That(boxes[0].IsComplete).IsTrue();
    }

    /// <summary>Checks that a size that is too small or runs past the end of the file gives an incomplete box.</summary>
    /// <param name="size">The size field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TinySize)]
    [Arguments(HugeSize)]
    public async Task List_ImpossibleSize_GivesAnIncompleteBox(uint size)
    {
        var file = Mp4TestBoxes.Join(Mp4TestBoxes.Number(size), Mp4TestBoxes.Text("moov"), Mp4TestBoxes.Zeros(Content));
        var boxes = Mp4TopLevel.List(new MemoryStream(file));
        await Assert.That(boxes.Count).IsEqualTo(1);
        await Assert.That(boxes[0].IsComplete).IsFalse();
        await Assert.That(boxes[0].Size).IsGreaterThanOrEqualTo(HeaderSize);
    }

    /// <summary>Checks that a stream that holds fewer bytes than it claims ends the list.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task List_StreamShorterThanItsLength_EndsTheList()
    {
        var file = Mp4TestBoxes.Join(Mp4TestBoxes.Number(HeaderSize + HeaderSize), Mp4TestBoxes.Text("free"), Mp4TestBoxes.Zeros(Content));
        var boxes = Mp4TopLevel.List(new AsfTestLyingStream(file, file.Length + Claimed));
        await Assert.That(boxes.Count).IsEqualTo(1);
        await Assert.That(boxes[0].IsComplete).IsTrue();
    }
}
