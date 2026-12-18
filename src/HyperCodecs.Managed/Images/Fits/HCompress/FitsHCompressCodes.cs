// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Fits;

/// <summary>The fixed Huffman codes for the sixteen quadrant masks in White's section 4.</summary>
internal static class FitsHCompressCodes
{
    /// <summary>The widest prefix in the fixed tree.</summary>
    private const int LookupBits = 6;

    /// <summary>The number of bits in a quadrant mask.</summary>
    private const int MaskBits = 4;

    /// <summary>The low bits of a decoded lookup entry contain the mask.</summary>
    private const int Mask = 0xF;

    /// <summary>Gets the right-aligned code for each mask in numeric order.</summary>
    private static ReadOnlySpan<byte> Codes => [0x3E, 0x00, 0x01, 0x08, 0x02, 0x09, 0x1A, 0x1B, 0x03, 0x1C, 0x0A, 0x1D, 0x0B, 0x1E, 0x3F, 0x0C];

    /// <summary>Gets the length of each mask's code.</summary>
    private static ReadOnlySpan<byte> Lengths => [0x06, 0x03, 0x03, 0x04, 0x03, 0x04, 0x05, 0x05, 0x03, 0x05, 0x04, 0x05, 0x04, 0x05, 0x06, 0x04];

    /// <summary>Gets the mask and consumed prefix length from six bits of lookahead.</summary>
    private static ReadOnlySpan<byte> Lookup =>
    [
        0x31, 0x31, 0x31, 0x31, 0x31, 0x31, 0x31, 0x31,
        0x32, 0x32, 0x32, 0x32, 0x32, 0x32, 0x32, 0x32,
        0x34, 0x34, 0x34, 0x34, 0x34, 0x34, 0x34, 0x34,
        0x38, 0x38, 0x38, 0x38, 0x38, 0x38, 0x38, 0x38,
        0x43, 0x43, 0x43, 0x43, 0x45, 0x45, 0x45, 0x45,
        0x4A, 0x4A, 0x4A, 0x4A, 0x4C, 0x4C, 0x4C, 0x4C,
        0x4F, 0x4F, 0x4F, 0x4F, 0x56, 0x56, 0x57, 0x57,
        0x59, 0x59, 0x5B, 0x5B, 0x5D, 0x5D, 0x60, 0x6E,
    ];

    /// <summary>Reads the next mask from the fixed prefix tree.</summary>
    /// <param name="reader">The remaining bitplane stream.</param>
    /// <returns>The four occupancy bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Read(ref MostSignificantBitReader reader)
    {
        var entry = Lookup[(int)reader.Peek(LookupBits)];
        reader.Skip(entry >> MaskBits);
        return (byte)(entry & Mask);
    }

    /// <summary>Appends one quadrant mask using its fixed code.</summary>
    /// <param name="writer">The bitplane stream.</param>
    /// <param name="mask">The four occupancy bits.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(scoped ref MostSignificantBitWriter writer, int mask) => writer.Write(Codes[mask], Lengths[mask]);

    /// <summary>Gets the coded cost of one quadrant mask.</summary>
    /// <param name="mask">The four occupancy bits.</param>
    /// <returns>The code length in bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Length(int mask) => Lengths[mask];
}
