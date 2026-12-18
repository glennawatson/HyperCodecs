// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>Defines the shared JPEG-LS run-length code.</summary>
internal static class JpegLsRun
{
    /// <summary>Gets the run-length remainder bit widths from T.87 A.2.</summary>
    internal static ReadOnlySpan<byte> Exponents =>
    [
        0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x01, 0x02, 0x02, 0x02, 0x02, 0x03, 0x03, 0x03, 0x03,
        0x04, 0x04, 0x05, 0x05, 0x06, 0x06, 0x07, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F,
    ];

    /// <summary>Writes the complete run segments and any remainder before the interruption code.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="length">The length of this run.</param>
    /// <param name="endOfLine">Whether the run reached the end of the row.</param>
    /// <param name="index">The shared or component-specific adaptive run index.</param>
    internal static void Write(scoped ref JpegLsEntropyWriter entropy, int length, bool endOfLine, scoped ref int index)
    {
        var exponents = Exponents;
        var block = 1 << exponents[index];
        while (length >= block)
        {
            entropy.WriteBits(1, 1);
            length -= block;
            index = Math.Min(index + 1, exponents.Length - 1);
            block = 1 << exponents[index];
        }

        if (!endOfLine)
        {
            entropy.WriteBits((uint)length, exponents[index] + 1);
        }
        else if (length != 0)
        {
            entropy.WriteBits(1, 1);
        }
    }
}
