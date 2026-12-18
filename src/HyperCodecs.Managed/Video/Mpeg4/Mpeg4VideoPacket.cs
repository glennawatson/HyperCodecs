// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Finds and reads the resynchronisation markers that divide a picture into video packets (ISO/IEC 14496-2 section 6.3.5).</summary>
internal static class Mpeg4VideoPacket
{
    /// <summary>The number of zero bits of the marker of an intra picture, before its one.</summary>
    private const int IntraPrefixLength = 16;

    /// <summary>The number of zero bits of the marker beyond the range code.</summary>
    private const int RangeOffset = 15;

    /// <summary>The smallest range code the marker length of a bidirectional picture is based on.</summary>
    private const int MinimumBidirectionalCode = 2;

    /// <summary>The number of bits that are inspected to recognise a marker.</summary>
    private const int ProbeBits = 16;

    /// <summary>The number of bits at the end of the data that are only stuffing when they match.</summary>
    private const int TailBits = 8;

    /// <summary>The bits of the video packet header that must be left for the header and a macroblock.</summary>
    private const int MinimumHeaderBits = 20;

    /// <summary>The fewest bits that must follow the macroblock number of a marker for it to be accepted.</summary>
    private const int MinimumAfterNumber = 6;

    /// <summary>The bits of the intra dc threshold code.</summary>
    private const int ThresholdBits = 3;

    /// <summary>The bits of the picture coding type.</summary>
    private const int TypeBits = 2;

    /// <summary>The bits of a motion vector range code.</summary>
    private const int RangeBits = 3;

    /// <summary>The bits of a byte beyond the first, which the stuffing at the end of the data fills.</summary>
    private const int StuffingMask = 0x7F;

    /// <summary>The mask that gives the bit offset within a byte.</summary>
    private const int ByteBitMask = 7;

    /// <summary>Gets the stuffing bits that bring the position of the marker to a byte boundary, indexed by the bit offset, as the first sixteen bits that follow.</summary>
    private static ReadOnlySpan<ushort> Prefixes => [0x7F00, 0x7E00, 0x7C00, 0x7800, 0x7000, 0x6000, 0x4000, 0x0000];

    /// <summary>Looks for a resynchronisation marker after the last macroblock read.</summary>
    /// <param name="bits">The reader after the last macroblock; stuffing codes before a marker of an intra or predicted picture are skipped.</param>
    /// <param name="context">The picture state.</param>
    /// <returns>
    /// 0 when there is no marker, the number of the macroblock the next packet starts at, or -1 when the marker does not hold a valid number.
    /// When the data has ended with stuffing, the number of macroblocks.
    /// </returns>
    internal static int Find(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        if (context.Layer.ResynchronisationMarkersDisabled)
        {
            return 0;
        }

        var value = SkipStuffing(ref bits, context);
        var offset = (int)(bits.BitPosition & ByteBitMask);
        var layer = context.Layer;
        var count = layer.MacroblockColumns * layer.MacroblockRows;
        if (bits.BitsLeft <= TailBits)
        {
            var tail = (value >> TailBits) | (StuffingMask >> (ByteBitMask - offset));
            return tail == StuffingMask ? count : 0;
        }

        return value == Prefixes[offset] ? ReadMarker(ref bits, context, count) : 0;
    }

    /// <summary>Reads the header of the video packet that starts at the context's position.</summary>
    /// <param name="bits">The reader after the last macroblock of the previous packet.</param>
    /// <param name="context">The picture state, whose position and quantiser are set.</param>
    /// <exception cref="InvalidDataException">The marker is missing or the header is not valid.</exception>
    internal static void ReadHeader(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        bits.Skip(1);
        bits.Align();
        if (bits.BitsLeft < MinimumHeaderBits || bits.Peek(ProbeBits) != 0)
        {
            throw new InvalidDataException("An MPEG-4 video packet does not start with a resynchronisation marker.");
        }

        if (CountZeros(ref bits) != PrefixLength(context))
        {
            throw new InvalidDataException("An MPEG-4 resynchronisation marker does not match the motion vector range.");
        }

        var layer = context.Layer;
        var count = layer.MacroblockColumns * layer.MacroblockRows;
        var number = (int)bits.Read(NumberBits(count));
        if (number == 0 || number >= count)
        {
            throw new InvalidDataException("An MPEG-4 video packet starts at an invalid macroblock.");
        }

        context.Column = number % layer.MacroblockColumns;
        context.Row = number / layer.MacroblockColumns;
        var quantiser = (int)bits.Read(layer.QuantiserBits);
        if (quantiser != 0)
        {
            context.SetQuantiser(quantiser);
        }

        if (bits.ReadBit())
        {
            ReadExtension(ref bits, context);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("An MPEG-4 video packet header is truncated.");
        }
    }

    /// <summary>Skips the stuffing codes that an intra or predicted picture can have before a marker.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <returns>The next sixteen bits.</returns>
    private static int SkipStuffing(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var type = context.Header.Type;
        var value = (int)bits.Peek(ProbeBits);
        if (type == Mpeg4PictureType.Bidirectional || context.IsPartitioned)
        {
            return value;
        }

        var stuffingBits = TailBits + (int)type + 1;
        while (value <= byte.MaxValue && (value >> (TailBits - (int)type - 1)) == 1)
        {
            bits.Skip(stuffingBits);
            value = (int)bits.Peek(ProbeBits);
        }

        return value;
    }

    /// <summary>Gets the number of bits of a macroblock number in a video packet header.</summary>
    /// <param name="count">The number of macroblocks of a picture.</param>
    /// <returns>The number of bits.</returns>
    private static int NumberBits(int count) => System.Numerics.BitOperations.Log2((uint)Math.Max(count - 1, 1)) + 1;

    /// <summary>Gets the number of zero bits that a marker holds for the picture.</summary>
    /// <param name="context">The picture state.</param>
    /// <returns>The number of zero bits before the one that ends the marker.</returns>
    private static int PrefixLength(Mpeg4PictureContext context)
    {
        var header = context.Header;
        return header.Type switch
        {
            Mpeg4PictureType.Intra => IntraPrefixLength,
            Mpeg4PictureType.Bidirectional => Math.Max(Math.Max(header.ForwardCode, header.BackwardCode), MinimumBidirectionalCode) + RangeOffset,
            _ => header.ForwardCode + RangeOffset,
        };
    }

    /// <summary>Reads the macroblock number of a marker, without moving the reader.</summary>
    /// <param name="bits">The reader at the stuffing before the marker.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="count">The number of macroblocks of a picture.</param>
    /// <returns>The macroblock number, -1 when it is not valid, or 0 when the marker is too short.</returns>
    private static int ReadMarker(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int count)
    {
        var probe = bits;
        probe.Skip(1);
        probe.Align();
        var zeros = CountZeros(ref probe);
        var number = (int)probe.Read(NumberBits(count));
        if (number == 0 || number > count || probe.BitsLeft < MinimumAfterNumber)
        {
            number = -1;
        }

        return zeros >= PrefixLength(context) ? number : 0;
    }

    /// <summary>Counts the zero bits before the next one bit and consumes that bit.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The number of zero bits, at most 32.</returns>
    private static int CountZeros(scoped ref MostSignificantBitReader bits)
    {
        var zeros = 0;
        while (zeros < Mpeg4Constants.MaximumPrefixBits && !bits.ReadBit())
        {
            zeros++;
        }

        return zeros;
    }

    /// <summary>Counts the one bits before the next zero bit and consumes that bit.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The number of one bits.</returns>
    private static int CountOnes(scoped ref MostSignificantBitReader bits)
    {
        var ones = 0;
        while (bits.ReadBit())
        {
            ones++;
        }

        return ones;
    }

    /// <summary>Reads the header extension of a video packet, which repeats picture header fields.</summary>
    /// <param name="bits">The reader after the extension flag.</param>
    /// <param name="context">The picture state.</param>
    /// <exception cref="InvalidDataException">The sprite trajectory is not valid.</exception>
    private static void ReadExtension(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        _ = CountOnes(ref bits);
        bits.Skip(1);
        Mpeg4Bits.Skip(ref bits, context.Layer.TimeIncrementBits);
        bits.Skip(1);
        bits.Skip(TypeBits);
        bits.Skip(ThresholdBits);
        var type = context.Header.Type;
        if (context.UsesGlobalMotion)
        {
            context.ConfigureGlobalMotion(Mpeg4PlaneReader.ReadWarpPoints(ref bits, context.Layer.Sprite));
        }

        // The range codes repeat those of the picture header, which the decoder keeps.
        if (type != Mpeg4PictureType.Intra)
        {
            bits.Skip(RangeBits);
        }

        if (type == Mpeg4PictureType.Bidirectional)
        {
            bits.Skip(RangeBits);
        }
    }
}
