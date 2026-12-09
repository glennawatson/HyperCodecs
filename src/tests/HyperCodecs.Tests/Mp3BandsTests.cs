// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks that the scale factor bands of every sample rate and block type cover all 576 coefficients of a granule.</summary>
public sealed class Mp3BandsTests
{
    /// <summary>The coefficients of a granule.</summary>
    private const int GranuleCoefficients = 576;

    /// <summary>The block type of short windows.</summary>
    private const int ShortBlock = 2;

    /// <summary>The bitrate index of the headers.</summary>
    private const int Bitrate = 9;

    /// <summary>Checks that the widths of the bands of each block type add up to a whole granule.</summary>
    /// <param name="version">The version bits.</param>
    /// <param name="rate">The sample rate index.</param>
    /// <param name="shortWindows">Whether the block is of short windows.</param>
    /// <param name="mixed">Whether the short block is mixed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3, 0, false, false)]
    [Arguments(3, 1, false, false)]
    [Arguments(3, 2, false, false)]
    [Arguments(3, 0, true, false)]
    [Arguments(3, 1, true, false)]
    [Arguments(3, 2, true, false)]
    [Arguments(3, 0, true, true)]
    [Arguments(3, 1, true, true)]
    [Arguments(3, 2, true, true)]
    [Arguments(2, 0, false, false)]
    [Arguments(2, 1, false, false)]
    [Arguments(2, 2, false, false)]
    [Arguments(2, 0, true, false)]
    [Arguments(2, 1, true, false)]
    [Arguments(2, 2, true, false)]
    [Arguments(2, 0, true, true)]
    [Arguments(2, 1, true, true)]
    [Arguments(2, 2, true, true)]
    [Arguments(0, 0, false, false)]
    [Arguments(0, 1, false, false)]
    [Arguments(0, 2, false, false)]
    [Arguments(0, 0, true, false)]
    [Arguments(0, 1, true, false)]
    [Arguments(0, 2, true, false)]
    [Arguments(0, 0, true, true)]
    [Arguments(0, 1, true, true)]
    [Arguments(0, 2, true, true)]
    public async Task Widths_AddUpToAGranule(int version, int rate, bool shortWindows, bool mixed)
    {
        byte[] header = [0xFF, (byte)(0xE0 | (version << 0x03) | 0x03), (byte)((Bitrate << 0x04) | (rate << 0x02)), 0x00];
        await Assert.That(Mp3FrameHeader.TryParse(header, out var parsed)).IsTrue();
        var information = new Mp3GranuleChannel { WindowSwitching = shortWindows, BlockType = shortWindows ? ShortBlock : 0, MixedBlock = mixed };

        var total = 0;
        foreach (var width in Mp3Bands.Widths(parsed, information))
        {
            total += width;
        }

        await Assert.That(total).IsEqualTo(GranuleCoefficients);
    }
}
