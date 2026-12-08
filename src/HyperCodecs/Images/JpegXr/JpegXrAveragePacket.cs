// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Finds the sole DC-only tile packet after the index and profile information.</summary>
internal static class JpegXrAveragePacket
{
    /// <summary>The number of bits in each packet byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the tile index marker.</summary>
    private const int IndexStartBits = 16;

    /// <summary>The width of a tile packet marker.</summary>
    private const int TileStartBits = 24;

    /// <summary>The size of one profile and level entry.</summary>
    private const int ProfileEntryBytes = 4;

    /// <summary>Indicates a flexbit trim value in spatial packets.</summary>
    private const uint TrimFlexbitsFlag = 0x0010;

    /// <summary>Indicates frequency packets, where trim applies to the separate flexbit packet.</summary>
    private const uint FrequencyFlag = 0x4000;

    /// <summary>The width of a flexbit trim value.</summary>
    private const int TrimBits = 4;

    /// <summary>Positions the reader at the first coded macroblock and obtains its tile quantizers.</summary>
    /// <param name="reader">The byte-aligned bits following the plane header.</param>
    /// <param name="header">The image's index and trim flags.</param>
    /// <param name="plane">The primary average plane.</param>
    /// <returns>The quantizers for the sole tile.</returns>
    /// <exception cref="InvalidDataException">The tile packet start code is missing.</exception>
    internal static JpegXrCoefficients Open(ref MostSignificantBitReader reader, JpegXrImageHeader header, JpegXrAveragePlane plane)
    {
        if (JpegXrHeader.HasIndex(header))
        {
            ReadIndex(ref reader);
        }

        SkipProfile(ref reader);
        if (reader.Read(TileStartBits) != 1)
        {
            throw new InvalidDataException("The JPEG XR tile start code is missing.");
        }

        reader.Skip(ByteBits);
        if ((header.Flags & (FrequencyFlag | TrimFlexbitsFlag)) == TrimFlexbitsFlag)
        {
            reader.Skip(TrimBits);
        }

        var quantizers = plane.GetQuantizers(ref reader);
        CheckEnd(ref reader);
        return quantizers;
    }

    /// <summary>Rejects an entropy or header read that consumed bits past the codestream.</summary>
    /// <param name="reader">The bit reader to check after a bounded read.</param>
    /// <exception cref="InvalidDataException">The codestream is truncated.</exception>
    internal static void CheckEnd(ref MostSignificantBitReader reader)
    {
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("The JPEG XR codestream is truncated.");
        }
    }

    /// <summary>Checks that the only tile index points to the start of the packet area.</summary>
    /// <param name="reader">The byte-aligned bits at the index marker.</param>
    /// <exception cref="InvalidDataException">The index marker or packet offset is invalid.</exception>
    private static void ReadIndex(ref MostSignificantBitReader reader)
    {
        if (reader.Read(IndexStartBits) != 1 || ReadLength(ref reader) != 0)
        {
            throw new InvalidDataException("The index for the sole JPEG XR tile must point to the first packet.");
        }
    }

    /// <summary>Skips the bounded profile data before the packet area.</summary>
    /// <param name="reader">The bits at the variable-width profile length field.</param>
    /// <exception cref="InvalidDataException">The declared profile bytes do not fit in the remaining codestream.</exception>
    private static void SkipProfile(ref MostSignificantBitReader reader)
    {
        var size = ReadLength(ref reader);
        if (reader.IsOverrun || size > (ulong)(reader.BitsLeft / ByteBits) || size is > 0 and < ProfileEntryBytes)
        {
            throw new InvalidDataException("The JPEG XR codestream profile data is truncated or invalid.");
        }

        reader.Seek(reader.BitPosition + ((long)size * ByteBits));
    }

    /// <summary>Reads T.832's escaped variable-width index and length representation.</summary>
    /// <param name="reader">The byte-aligned field starting with its size prefix.</param>
    /// <returns>The stored value, or zero for the empty escape values.</returns>
    private static ulong ReadLength(ref MostSignificantBitReader reader)
    {
        const int wideEscape = 0xFB;
        const int longEscape = 0xFC;
        const int wideBits = 32;
        const int longBits = 64;
        var prefix = reader.Read(ByteBits);
        return prefix switch
        {
            < wideEscape => (prefix << ByteBits) | reader.Read(ByteBits),
            wideEscape => reader.Read(wideBits),
            longEscape => reader.ReadLong(longBits),
            _ => 0,
        };
    }
}
