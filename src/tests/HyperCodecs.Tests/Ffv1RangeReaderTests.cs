// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Tests the range decoder at the start of a Golomb-Rice slice.</summary>
public sealed class Ffv1RangeReaderTests
{
    /// <summary>Checks that a block whose code is outside its range is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRiceTail_CodeOutsideTheRange_ThrowsInvalidData() => await Assert.That(static () => ReadTail([byte.MaxValue, byte.MaxValue, 0, 0])).Throws<InvalidDataException>();

    /// <summary>Checks that a block with nothing after its range header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRiceTail_NoPayloadAfterTheHeader_ThrowsInvalidData() => await Assert.That(static () => ReadTail([0])).Throws<InvalidDataException>();

    /// <summary>Starts a range reader on bytes and takes the Golomb-Rice tail.</summary>
    /// <param name="block">The bytes.</param>
    private static void ReadTail(byte[] block)
    {
        var reader = new Ffv1RangeReader(block, Ffv1RangeStates.DefaultPairs);
        _ = reader.ReadRiceTail();
    }
}
