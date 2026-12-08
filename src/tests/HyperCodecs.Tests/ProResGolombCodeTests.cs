// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.ProRes;

namespace HyperCodecs.Tests;

/// <summary>Tests the Golomb codebooks that ProRes writes its coefficients with.</summary>
public sealed class ProResGolombCodeTests
{
    /// <summary>The exponential order of the book.</summary>
    private const int Order = 0;

    /// <summary>The bytes of room for one symbol.</summary>
    private const int Room = 32;

    /// <summary>The bits that the longest code is cut down to, and the zero bits that make up the rest.</summary>
    private const int WordBits = 32;

    /// <summary>Checks that the largest symbol is written as a run of zeros, a one and the value bits, which is more than one word.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_LargestSymbol_WritesMoreThanAWordOfBits()
    {
        var storage = new byte[Room];
        var writer = new MostSignificantBitWriter(storage);
        ProResGolombCode.Exponential(Order).Write(ref writer, uint.MaxValue - 1);
        await Assert.That(writer.Complete()).IsGreaterThan(sizeof(uint));
    }

    /// <summary>Checks that a small symbol of an exponential book is written in a single word.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_SmallSymbol_FitsInAWord()
    {
        var storage = new byte[Room];
        var writer = new MostSignificantBitWriter(storage);
        ProResGolombCode.Exponential(Order).Write(ref writer, 1);
        var written = writer.Complete();
        await Assert.That(written).IsLessThanOrEqualTo(sizeof(uint));
    }
}
