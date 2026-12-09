// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests the dual-prime differential of MPEG-2 motion.</summary>
public sealed class MpegVideoMotionStateTests
{
    /// <summary>The bits to skip so that one bit of the byte remains.</summary>
    private const int BitsBeforeTheLast = 7;

    /// <summary>Checks that a differential that is cut off after its first bit is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadDifferential_CutOffAfterTheFirstBit_ThrowsInvalidData() =>
        await Assert.That(static () => ReadFromTheLastBit()).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks the three differential codes.</summary>
    /// <param name="data">The byte that holds the code at its start.</param>
    /// <param name="expected">The differential.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x00, 0)]
    [Arguments((byte)0xC0, -1)]
    [Arguments((byte)0x80, 1)]
    public async Task ReadDifferential_Code_GivesTheDifferential(byte data, int expected) =>
        await Assert.That(Read(data)).IsEqualTo(expected);

    /// <summary>Reads a differential from the start of a byte.</summary>
    /// <param name="data">The byte.</param>
    /// <returns>The differential.</returns>
    private static int Read(byte data)
    {
        var bits = new MostSignificantBitReader([data]);
        return MpegVideoMotionState.ReadDifferential(ref bits);
    }

    /// <summary>Reads a differential whose first bit is the last bit of the data.</summary>
    /// <returns>The differential.</returns>
    private static int ReadFromTheLastBit()
    {
        var bits = new MostSignificantBitReader([1]);
        _ = bits.Read(BitsBeforeTheLast);
        return MpegVideoMotionState.ReadDifferential(ref bits);
    }
}
