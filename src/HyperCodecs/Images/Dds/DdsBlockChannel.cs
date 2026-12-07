// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Dds;

/// <summary>Builds the endpoint and interpolation values shared by BC3 alpha, BC4, and BC5.</summary>
internal static class DdsBlockChannel
{
    /// <summary>The number of bytes in one interpolated channel block.</summary>
    internal const int BlockLength = 8;

    /// <summary>The number of entries in the channel palette.</summary>
    internal const int PaletteLength = 8;

    /// <summary>The number of bits per channel index.</summary>
    internal const int IndexBits = 3;

    /// <summary>Selects one channel palette entry.</summary>
    internal const int IndexMask = PaletteLength - 1;

    /// <summary>The signed endpoint magnitude that represents one.</summary>
    private const int SignedExtent = sbyte.MaxValue;

    /// <summary>Reads the 16 little-endian 3-bit indices in a channel block.</summary>
    /// <param name="block">The eight encoded bytes.</param>
    /// <returns>The indices in the low 48 bits.</returns>
    internal static ulong ReadIndices(ReadOnlySpan<byte> block) => BinaryPrimitives.ReadUInt64LittleEndian(block) >> (sizeof(ushort) * DdsBlockColor.ByteBits);

    /// <summary>Builds the channel palette from the Microsoft Block Compression guide, BC3 through BC5.</summary>
    /// <param name="block">The encoded endpoints followed by indices.</param>
    /// <param name="signed">Whether the endpoint bytes are signed normalized samples.</param>
    /// <param name="palette">The eight widened channel values.</param>
    internal static void BuildPalette(ReadOnlySpan<byte> block, bool signed, Span<byte> palette)
    {
        const int interpolatedOnly = 7;
        const int withExtrema = 5;
        var first = signed ? Math.Max((int)unchecked((sbyte)block[0]), -SignedExtent) : block[0];
        var second = signed ? Math.Max((int)unchecked((sbyte)block[1]), -SignedExtent) : block[1];
        palette[0] = ToByte(first, 1, signed);
        palette[1] = ToByte(second, 1, signed);
        var denominator = first > second ? interpolatedOnly : withExtrema;
        var outputIndex = sizeof(ushort);
        for (var weight = 1; weight < denominator; weight++)
        {
            var numerator = ((denominator - weight) * first) + (weight * second);
            palette[outputIndex] = ToByte(numerator, denominator, signed);
            outputIndex++;
        }

        if (outputIndex == PaletteLength)
        {
            return;
        }

        palette[PaletteLength - sizeof(ushort)] = 0;
        palette[PaletteLength - 1] = byte.MaxValue;
    }

    /// <summary>Maps a byte to the signed endpoint nearest the corresponding normalized value.</summary>
    /// <param name="value">The channel biased from minus one to plus one.</param>
    /// <returns>The signed endpoint represented as its wire byte.</returns>
    internal static byte ToSignedEndpoint(byte value)
    {
        const int range = SignedExtent + SignedExtent;
        const int rounding = byte.MaxValue / 2;
        return unchecked((byte)((((value * range) + rounding) / byte.MaxValue) - SignedExtent));
    }

    /// <summary>Expands a weighted sample to a byte, biasing signed values around mid-grey.</summary>
    /// <param name="numerator">The weighted endpoint total.</param>
    /// <param name="denominator">The sum of weights.</param>
    /// <param name="signed">Whether the weighted samples are signed.</param>
    /// <returns>The byte corresponding to the sample.</returns>
    private static byte ToByte(int numerator, int denominator, bool signed)
    {
        if (!signed)
        {
            return (byte)(numerator / denominator);
        }

        var midpoint = denominator * SignedExtent;
        return (byte)((((numerator + midpoint) * byte.MaxValue) + midpoint) / (midpoint + midpoint));
    }
}
