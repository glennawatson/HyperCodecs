// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reads the optional baseline group header at the start of a macroblock row.</summary>
internal static class H263GroupHeader
{
    /// <summary>The maximum picture, group, or macroblock quantizer.</summary>
    internal const int MaximumQuantizer = 31;

    /// <summary>The number of bits in a picture or group quantizer field.</summary>
    internal const int QuantizerBits = 5;

    /// <summary>The group start code is sixteen zeroes followed by a one.</summary>
    private const int GroupStartBits = 17;

    /// <summary>The width of the group number field.</summary>
    private const int GroupNumberBits = 5;

    /// <summary>The width of the group frame identifier.</summary>
    private const int FrameIdentifierBits = 2;

    /// <summary>The mask for the bit position within a byte.</summary>
    private const int ByteBitMask = 7;

    /// <summary>Reads the optional group header without consuming anything if it is absent.</summary>
    /// <param name="bits">The reader at the first macroblock of the group.</param>
    /// <param name="groupNumber">The one-based group number.</param>
    /// <param name="quantizer">The quantizer, updated when the header is present.</param>
    /// <returns>Whether a group header was consumed.</returns>
    /// <exception cref="InvalidDataException">A group header is malformed or names another group.</exception>
    internal static bool TryRead(scoped ref MostSignificantBitReader bits, int groupNumber, ref int quantizer)
    {
        var marker = bits;
        if (marker.Peek(GroupStartBits) != 1 && (!TrySkipAlignment(ref marker) || marker.Peek(GroupStartBits) != 1))
        {
            return false;
        }

        marker.Skip(GroupStartBits);
        if (marker.Read(GroupNumberBits) != groupNumber)
        {
            throw new InvalidDataException("The H.263 group header names the wrong row.");
        }

        marker.Skip(FrameIdentifierBits);
        quantizer = ReadQuantizer(ref marker);
        bits = marker;
        return true;
    }

    /// <summary>Reads a nonzero five-bit quantizer.</summary>
    /// <param name="bits">The reader at the start of the quantizer field.</param>
    /// <returns>The decoded quantizer.</returns>
    /// <exception cref="InvalidDataException">The field is zero or truncated.</exception>
    internal static int ReadQuantizer(scoped ref MostSignificantBitReader bits)
    {
        var quantizer = (int)bits.Read(QuantizerBits);
        return quantizer != 0 && !bits.IsOverrun ? quantizer : throw new InvalidDataException("Invalid H.263 quantizer.");
    }

    /// <summary>Consumes the zero fill before the next byte-aligned marker.</summary>
    /// <param name="bits">The reader before any zero fill.</param>
    /// <returns>Whether the alignment bits are all zero.</returns>
    internal static bool TrySkipAlignment(scoped ref MostSignificantBitReader bits) => bits.Read((int)(-bits.BitPosition & ByteBitMask)) == 0;
}
