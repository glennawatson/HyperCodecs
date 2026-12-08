// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes an Annex B.10 packet for one layer and one precinct.</summary>
internal static class Jpeg2000EncodePacket
{
    /// <summary>Bounds the header for one block in each of up to three subbands, including FF stuffing.</summary>
    internal const int MaximumHeaderBytes = 32;

    /// <summary>The eight-bit no-quantization exponent plus two guard bits, less one (T.800 E-4).</summary>
    internal const int ByteNominalPlanes = Jpeg2000SamplePrecision.ByteBits + 1;

    /// <summary>Writes the header and compacts its MQ segments after it in subband order.</summary>
    /// <param name="destination">The reserved header followed by staged segments, each with an MQ dummy byte.</param>
    /// <param name="blocks">The coding state for the sole block of each populated subband.</param>
    /// <returns>The complete packet length, excluding scratch padding.</returns>
    internal static int Write(Span<byte> destination, ReadOnlySpan<Jpeg2000EncodePacketBlock> blocks)
    {
        var writer = new Jpeg2000EncodePacketHeaderWriter(destination);
        var present = false;
        foreach (var block in blocks)
        {
            present |= block.Length != 0;
        }

        writer.Write(present ? 1 : 0, 1);
        if (!present)
        {
            return writer.Finish();
        }

        foreach (var block in blocks)
        {
            if (block.NominalPlanes != 0)
            {
                WriteBlock(ref writer, block);
            }
        }

        var offset = writer.Finish();
        var body = MaximumHeaderBytes;
        foreach (var block in blocks)
        {
            if (block.Length == 0)
            {
                continue;
            }

            destination.Slice(body + 1, block.Length).CopyTo(destination[offset..]);
            body += block.Length + 1;
            offset += block.Length;
        }

        return offset;
    }

    /// <summary>Writes the Table B.4 code for a positive pass contribution.</summary>
    /// <param name="writer">The packed packet header writer.</param>
    /// <param name="passes">The number of contributed coding passes.</param>
    internal static void WritePassCount(scoped ref Jpeg2000EncodePacketHeaderWriter writer, int passes)
    {
        const int TwoPasses = 2;
        const int FirstShort = 3;
        const int FirstMedium = 6;
        const int FirstLong = 37;
        const int ShortWidth = 4;
        const int MediumWidth = 5;
        const int LongWidth = 7;
        if (passes == 1)
        {
            writer.Write(0, 1);
            return;
        }

        if (passes == TwoPasses)
        {
            writer.Write(0x02, TwoPasses);
            return;
        }

        if (passes < FirstMedium)
        {
            writer.Write(0x0C + (passes - FirstShort), ShortWidth);
            return;
        }

        writer.Write(0x0F, ShortWidth);
        if (passes < FirstLong)
        {
            writer.Write(passes - FirstMedium, MediumWidth);
            return;
        }

        writer.Write(0x1F, MediumWidth);
        writer.Write(passes - FirstLong, LongWidth);
    }

    /// <summary>Writes the inclusion trees and coding pass contribution for a populated subband.</summary>
    /// <param name="writer">The packet header writer.</param>
    /// <param name="block">The only code-block in this subband's precinct.</param>
    private static void WriteBlock(scoped ref Jpeg2000EncodePacketHeaderWriter writer, Jpeg2000EncodePacketBlock block)
    {
        const int DefaultLblock = 3;

        // With one block and one layer, both tag trees consist of one leaf.
        writer.Write(block.Length != 0 ? 1 : 0, 1);
        if (block.Length == 0)
        {
            return;
        }

        writer.Write(1, block.NominalPlanes - block.Planes + 1);
        var passes = 1 + ((block.Planes - 1) * Jpeg2000CodingPasses.PassesPerPlane);
        WritePassCount(ref writer, passes);
        var baseBits = DefaultLblock + BitOperations.Log2((uint)passes);
        var lengthBits = Math.Max(baseBits, BitOperations.Log2((uint)block.Length) + 1);
        var extra = lengthBits - baseBits;
        writer.Write((1 << extra) - 1, extra);
        writer.Write(0, 1);
        writer.Write(block.Length, lengthBits);
    }
}
