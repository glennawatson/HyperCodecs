// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests how a change of the luma quantizer is written in an H.263 Annex T macroblock.</summary>
public sealed class H263QuantizerChangeTests
{
    /// <summary>The running quantizer before the change.</summary>
    private const int Previous = 8;

    /// <summary>The largest quantizer.</summary>
    private const int Largest = 31;

    /// <summary>The quantizers one step from the previous one.</summary>
    private const int NeighbourCount = 2;

    /// <summary>The bytes of room for the code.</summary>
    private const int Room = 4;

    /// <summary>The shift that moves the first bit of a byte to the lowest place.</summary>
    private const int FirstBitShift = 7;

    /// <summary>Checks that exactly the two neighbouring quantizers use the short code and every other quantizer the long code.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteChange_EveryQuantizer_UsesTheShortCodeForTwoOfThem()
    {
        var shortCodes = 0;
        for (var next = 1; next <= Largest; next++)
        {
            shortCodes += FirstBit(next);
        }

        await Assert.That(shortCodes).IsEqualTo(NeighbourCount);
    }

    /// <summary>Writes a change and reads the first bit of the code.</summary>
    /// <param name="next">The new quantizer.</param>
    /// <returns>One for a short code, zero for a long code.</returns>
    private static int FirstBit(int next)
    {
        Span<byte> buffer = stackalloc byte[Room];
        var writer = new MostSignificantBitWriter(buffer);
        H263ModifiedQuantization.WriteChange(ref writer, Previous, next);
        _ = writer.Complete();
        return buffer[0] >> FirstBitShift;
    }
}
