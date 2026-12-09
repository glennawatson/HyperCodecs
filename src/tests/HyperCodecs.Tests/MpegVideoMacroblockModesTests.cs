// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests the macroblock types that an MPEG-1 D-picture allows.</summary>
public sealed class MpegVideoMacroblockModesTests
{
    /// <summary>The bits of a D-picture macroblock that says it is intra.</summary>
    private const byte IntraBit = 0x80;

    /// <summary>Checks that a D-picture macroblock is intra when its one bit is set and is refused when it is not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ConstantCoefficientPicture_AcceptsOnlyTheIntraBit()
    {
        await Assert.That(ModeOf(IntraBit)).IsEqualTo(MpegVideoMacroblockMode.Intra);
        await Assert.That(static () => ModeOf(0)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Reads the macroblock type of a D-picture.</summary>
    /// <param name="data">The first byte of the slice data.</param>
    /// <returns>The mode.</returns>
    private static MpegVideoMacroblockMode ModeOf(byte data)
    {
        var bits = new MostSignificantBitReader([data]);
        return MpegVideoMacroblockModes.Read(ref bits, MpegVideoPictureType.ConstantCoefficientsOnly);
    }
}
