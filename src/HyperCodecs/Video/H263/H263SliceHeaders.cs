// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and writes the two Annex K slice header forms.</summary>
internal static class H263SliceHeaders
{
    /// <summary>The two submode bits in the extended picture header.</summary>
    internal const int SubmodeBits = 2;

    /// <summary>The length of the slice start code and its first prevention bit.</summary>
    private const int SlicePrefixBits = 18;

    /// <summary>The right-aligned slice start code followed by the first prevention bit.</summary>
    private const uint SlicePrefix = 0b11;

    /// <summary>The width of the group or slice frame identifier.</summary>
    private const int FrameIdentifierBits = 2;

    /// <summary>The widest macroblock address that does not require a second prevention bit in a subsequent slice.</summary>
    private const int AddressBitsWithoutPrevention = 11;

    /// <summary>The mask for a bit's position in a byte.</summary>
    private const int ByteBitMask = 7;

    /// <summary>Checks for a byte-aligned slice prefix preceded by its zero fill, without consuming it.</summary>
    /// <param name="bits">The reader at a macroblock boundary.</param>
    /// <returns>Whether the next data begins with an aligned slice prefix.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool HasNext(scoped ref MostSignificantBitReader bits) => bits.Peek(SlicePrefixBits + Alignment(bits.BitPosition)) == SlicePrefix;

    /// <summary>Reads the first abbreviated header or a subsequent full header.</summary>
    /// <param name="bits">The reader before the slice header or its alignment fill.</param>
    /// <param name="format">The picture's coded macroblock dimensions.</param>
    /// <param name="mode">The signalled slice submodes.</param>
    /// <param name="pictureQuantizer">The picture quantizer used for the first slice.</param>
    /// <param name="first">Whether this slice follows the picture header.</param>
    /// <returns>The fields defining the slice's location and starting quantizer.</returns>
    /// <exception cref="InvalidDataException">The slice marker, address, width or quantizer is invalid.</exception>
    internal static H263SliceRegion Read(scoped ref MostSignificantBitReader bits, H263Format format, H263SliceMode mode, int pictureQuantizer, bool first)
    {
        var rectangular = (mode & H263SliceMode.Rectangular) != 0;
        var macroblocks = format.Columns * format.Rows;
        var addressBits = GetAddressBits(macroblocks);
        var address = ReadAddress(ref bits, addressBits, first, rectangular);
        var quantizer = first ? pictureQuantizer : H263GroupHeader.ReadQuantizer(ref bits);
        var columns = rectangular ? (int)bits.Read(GetWidthBits(format.Columns)) + 1 : 0;
        ReadPreventionBit(ref bits);
        var identifier = first ? -1 : (int)bits.Read(FrameIdentifierBits);

        if (bits.IsOverrun || address >= macroblocks || columns > format.Columns - (address % format.Columns))
        {
            throw new InvalidDataException("An H.263 slice header extends outside its picture.");
        }

        return new(address, columns, quantizer) { FrameIdentifier = identifier };
    }

    /// <summary>Signals the first abbreviated header or a subsequent full header.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="format">The picture's coded macroblock dimensions.</param>
    /// <param name="slice">The location, width and quantizer of the slice.</param>
    /// <param name="first">Whether this slice follows the picture header.</param>
    /// <param name="frameIdentifier">The slice-level frame identifier shared by the picture.</param>
    internal static void Write(scoped ref MostSignificantBitWriter writer, H263Format format, H263SliceRegion slice, bool first, uint frameIdentifier)
    {
        var rectangular = slice.Columns != 0;
        var addressBits = GetAddressBits(format.Columns * format.Rows);
        if (!first)
        {
            _ = writer.Complete();
        }

        writer.Write(first ? 1U : SlicePrefix, first ? 1 : SlicePrefixBits);
        writer.Write((uint)slice.FirstAddress, addressBits);
        if (first ? rectangular : addressBits > AddressBitsWithoutPrevention)
        {
            writer.Write(1, 1);
        }

        if (!first)
        {
            writer.Write((uint)slice.Quantizer, H263GroupHeader.QuantizerBits);
        }

        if (rectangular)
        {
            writer.Write((uint)(slice.Columns - 1), GetWidthBits(format.Columns));
        }

        writer.Write(1, 1);
        if (!first)
        {
            writer.Write(frameIdentifier, FrameIdentifierBits);
        }
    }

    /// <summary>Checks the header prefix and reads the first macroblock address.</summary>
    /// <param name="bits">The reader before the header or its zero fill.</param>
    /// <param name="addressBits">The width of the macroblock address.</param>
    /// <param name="first">Whether this is the abbreviated header.</param>
    /// <param name="rectangular">Whether the slice occupies a rectangular region.</param>
    /// <returns>The position in picture macroblock order.</returns>
    /// <exception cref="InvalidDataException">The start marker or a prevention bit is invalid.</exception>
    private static int ReadAddress(scoped ref MostSignificantBitReader bits, int addressBits, bool first, bool rectangular)
    {
        var prefixBits = first ? 1 : SlicePrefixBits + Alignment(bits.BitPosition);
        if (bits.Read(prefixBits) != (first ? 1U : SlicePrefix))
        {
            throw new InvalidDataException("An H.263 slice is missing its start marker.");
        }

        var address = (int)bits.Read(addressBits);
        if (first ? rectangular : addressBits > AddressBitsWithoutPrevention)
        {
            ReadPreventionBit(ref bits);
        }

        return address;
    }

    /// <summary>Checks one required start code prevention bit.</summary>
    /// <param name="bits">The reader at the required one bit.</param>
    /// <exception cref="InvalidDataException">The bit is zero or missing.</exception>
    private static void ReadPreventionBit(scoped ref MostSignificantBitReader bits)
    {
        if (!bits.ReadBit())
        {
            throw new InvalidDataException("An H.263 slice is missing an emulation prevention bit.");
        }
    }

    /// <summary>Looks up the width of a macroblock address in Table K.2.</summary>
    /// <param name="macroblocks">The total macroblocks in the picture.</param>
    /// <returns>The address width in bits.</returns>
    private static int GetAddressBits(int macroblocks)
    {
        const int SubQcifBlocks = 48;
        const int QcifBlocks = 99;
        const int CifBlocks = 396;
        const int FourCifBlocks = 1_584;
        const int SixteenCifBlocks = 6_336;
        const int SubQcifBits = 6;
        const int QcifBits = 7;
        const int CifBits = 9;
        const int SixteenCifBits = 13;
        const int MaximumBits = 14;
        return macroblocks switch
        {
            <= SubQcifBlocks => SubQcifBits,
            <= QcifBlocks => QcifBits,
            <= CifBlocks => CifBits,
            <= FourCifBlocks => AddressBitsWithoutPrevention,
            <= SixteenCifBlocks => SixteenCifBits,
            _ => MaximumBits,
        };
    }

    /// <summary>Looks up the width of the slice column field in Table K.3.</summary>
    /// <param name="columns">The total macroblock columns in the picture.</param>
    /// <returns>The width field size in bits.</returns>
    private static int GetWidthBits(int columns)
    {
        const int QcifColumns = 11;
        const int CifColumns = 22;
        const int FourCifColumns = 44;
        const int QcifBits = 4;
        const int CifBits = 5;
        const int FourCifBits = 6;
        const int MaximumBits = 7;
        return columns switch
        {
            <= QcifColumns => QcifBits,
            <= CifColumns => CifBits,
            <= FourCifColumns => FourCifBits,
            _ => MaximumBits,
        };
    }

    /// <summary>Finds the zero fill before the next byte-aligned code.</summary>
    /// <param name="bitPosition">The current position in the picture.</param>
    /// <returns>The required zero fill length in bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Alignment(long bitPosition) => (int)(-bitPosition & ByteBitMask);
}
