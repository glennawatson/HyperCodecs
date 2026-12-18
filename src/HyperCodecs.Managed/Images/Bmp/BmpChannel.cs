// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Identifies a contiguous bitfield within a packed bitmap sample.</summary>
/// <param name="Shift">The bit offset of the channel.</param>
/// <param name="Maximum">The largest sample value in the channel.</param>
internal readonly record struct BmpChannel(int Shift, uint Maximum)
{
    /// <summary>The divisor used to round normalised channel samples.</summary>
    private const uint Half = 2;

    /// <summary>Validates and normalises a channel mask.</summary>
    /// <param name="mask">The mask identifying the bits in the packed sample.</param>
    /// <returns>The channel's position and maximum.</returns>
    /// <exception cref="InvalidDataException">The mask includes gaps between its bits.</exception>
    internal static BmpChannel Create(uint mask)
    {
        var shift = BitOperations.TrailingZeroCount(mask);
        var maximum = mask >> shift;
        if ((maximum & (maximum + 1)) != 0)
        {
            throw new InvalidDataException("A BMP channel mask is not contiguous.");
        }

        return new(shift, maximum);
    }

    /// <summary>Expands a present channel to the full 8-bit range with rounding.</summary>
    /// <param name="sample">The packed pixel sample.</param>
    /// <returns>The normalised value.</returns>
    internal byte Extract(uint sample)
    {
        var scaled = (ulong)((sample >> Shift) & Maximum) * byte.MaxValue;
        return (byte)((scaled + (Maximum / Half)) / Maximum);
    }

    /// <summary>Expands a present channel to a byte without rounding the quotient.</summary>
    /// <param name="sample">The packed pixel sample.</param>
    /// <returns>The normalized value.</returns>
    internal byte ExtractTruncated(uint sample) => (byte)(((ulong)((sample >> Shift) & Maximum) * byte.MaxValue) / Maximum);
}
