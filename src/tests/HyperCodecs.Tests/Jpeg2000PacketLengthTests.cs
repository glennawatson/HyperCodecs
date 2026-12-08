// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the bounds on code-block length fields in packet headers.</summary>
public sealed class Jpeg2000PacketLengthTests
{
    /// <summary>A length field wider than any source can hold.</summary>
    private const int WideField = 33;

    /// <summary>Rejects a length field whose width cannot be represented.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSegmentLength_UnrepresentableFieldWidth_Throws() =>
        await Assert.That(static () => ReadLength([0xFF], 0x2, int.MaxValue)).Throws<InvalidDataException>().WithMessageContaining("too wide");

    /// <summary>Rejects a length field whose leading bits are set beyond the supported value width.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSegmentLength_LeadingBitSet_Throws() =>
        await Assert.That(static () => ReadLength([0xFF, 0xFF], 1, WideField)).Throws<InvalidDataException>().WithMessageContaining("exceeds the source size");

    /// <summary>Accepts a wide field whose leading bits are clear.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSegmentLength_LeadingBitsClear_ReadsTheValue() =>
        await Assert.That(ReadLength([0, 0, 0, 0, 0, 0, 0, 0], 1, WideField)).IsEqualTo(0);

    /// <summary>Reads one segment length from a header made of the given bytes.</summary>
    /// <param name="header">The header bytes.</param>
    /// <param name="passes">The passes in the segment.</param>
    /// <param name="lengthBits">The Lblock state.</param>
    /// <returns>The segment length.</returns>
    private static int ReadLength(byte[] header, int passes, int lengthBits)
    {
        var reader = new Jpeg2000PacketHeaderBits(header);
        return Jpeg2000Packet.ReadSegmentLength(ref reader, passes, lengthBits);
    }
}
