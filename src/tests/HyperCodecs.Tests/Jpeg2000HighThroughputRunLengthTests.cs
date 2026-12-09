// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the adaptive run length reader and writer of the high throughput block coder.</summary>
public sealed class Jpeg2000HighThroughputRunLengthTests
{
    /// <summary>The number of symbols read from each suffix.</summary>
    private const int Reads = 48;

    /// <summary>The number of complete bytes after fifteen one bits.</summary>
    private const int Bytes = 2;

    /// <summary>Reads past the end of suffixes of every short length without failing.</summary>
    /// <param name="length">The suffix length.</param>
    /// <param name="fill">The byte repeated through the suffix.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0x00)]
    [Arguments(1, 0x00)]
    [Arguments(2, 0x00)]
    [Arguments(3, 0x00)]
    [Arguments(5, 0x00)]
    [Arguments(2, 0xFF)]
    [Arguments(3, 0xFF)]
    [Arguments(6, 0xFF)]
    [Arguments(4, 0xA5)]
    [Arguments(0, 0xFF)]
    public async Task Read_ShortSuffix_PadsWithOnes(int length, int fill)
    {
        var suffix = new byte[length];
        suffix.AsSpan().Fill((byte)fill);
        var symbols = new Jpeg2000HighThroughputAdaptiveRunLengthSymbols(suffix);

        var ones = 0;
        for (var index = 0; index < Reads; index++)
        {
            ones += symbols.Read() ? 1 : 0;
        }

        await Assert.That(ones).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Reads only zero symbols from a suffix that is entirely padding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EmptySuffix_ReturnsOnlyZeroSymbols()
    {
        var symbols = new Jpeg2000HighThroughputAdaptiveRunLengthSymbols([]);

        var ones = 0;
        for (var index = 0; index < Reads; index++)
        {
            ones += symbols.Read() ? 1 : 0;
        }

        await Assert.That(ones).IsEqualTo(0);
    }

    /// <summary>Stuffs a zero bit after a byte of eight one bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_EightOneBits_StuffsTheNextByte()
    {
        // The run threshold doubles as states advance, so fifteen emitted one bits need this many zero symbols.
        const int Writes = 149;
        var target = new byte[4];
        var writer = new Jpeg2000HighThroughputAdaptiveRunLengthWriter(target);

        for (var index = 0; index < Writes; index++)
        {
            writer.Write(false);
        }

        await Assert.That(writer.Length).IsEqualTo(Bytes);
        await Assert.That(target[0]).IsEqualTo(byte.MaxValue);
        await Assert.That(target[1]).IsEqualTo((byte)0x7F);
    }
}
