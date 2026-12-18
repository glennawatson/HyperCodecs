// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes T.81 H.1.2.2 modulo differences with one original canonical average table.</summary>
internal static class JpegLosslessEncoderDifferences
{
    /// <summary>The Huffman symbol for a residual of magnitude 32768.</summary>
    private const int WrapCategory = 16;

    /// <summary>The codes packed by category, including the symbol for the modulo half-range.</summary>
    private static readonly uint[] Codes = MakeCodes();

    /// <summary>Gets the table selector, length counts, and symbols for the DHT segment.</summary>
    internal static ReadOnlySpan<byte> Definition =>
    [
        0x00,
        0x01, 0x00, 0x01, 0x02, 0x03, 0x04, 0x06, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07,
        0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10,
    ];

    /// <summary>Writes one signed modulo difference and the category's extra bits.</summary>
    /// <param name="writer">The active JPEG entropy stream.</param>
    /// <param name="difference">The sample minus its prediction, reduced modulo 65536.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(scoped ref JpegEntropyWriter<IBufferWriter<byte>> writer, short difference)
    {
        if (difference == short.MinValue)
        {
            // Category 16 represents the single difference 32768 modulo 65536.
            writer.Write(Codes[WrapCategory], 0, 0);
            return;
        }

        var category = JpegEncoderBlock.Category(difference);
        writer.Write(Codes[category], JpegEncoderBlock.Magnitude(difference, category), category);
    }

    /// <summary>Builds the lookup from the same definition written in each image.</summary>
    /// <returns>The canonical code of every possible category.</returns>
    private static uint[] MakeCodes()
    {
        var codes = new uint[WrapCategory + 1];
        JpegEncoderTables.AssignCodes(Definition, codes);
        return codes;
    }
}
