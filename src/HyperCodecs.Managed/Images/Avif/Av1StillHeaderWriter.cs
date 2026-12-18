// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Writes the AV1 reduced-still sequence and combined-frame open bitstream unit headers.</summary>
internal static class Av1StillHeaderWriter
{
    /// <summary>The byte offset of the tile data after the sequence and frame headers.</summary>
    internal const int TileStart = SequenceBytes + FramePrefixBytes + FrameHeaderBytes;

    /// <summary>The AV1 level index for Main Level 2.0.</summary>
    internal const byte SequenceLevel = 0;

    /// <summary>The minimum coded dimension imposed by AV1 Annex A.3 level constraints.</summary>
    internal const int MinimumLevelDimension = 16;

    /// <summary>The fixed width of each dimension field for frames up to sixty-four pixels.</summary>
    private const int DimensionBits = 6;

    /// <summary>The width of each field that stores the dimension field width minus one.</summary>
    private const int DimensionWidthBits = 4;

    /// <summary>The size of the sequence header open bitstream unit payload including its trailing bits.</summary>
    private const int SequencePayloadBytes = 6;

    /// <summary>The sequence open bitstream unit header and one-byte length field.</summary>
    private const int SequencePrefixBytes = 2;

    /// <summary>The full size of the sequence header open bitstream unit.</summary>
    private const int SequenceBytes = SequencePrefixBytes + SequencePayloadBytes;

    /// <summary>The frame open bitstream unit header with its two-byte LEB128 size field.</summary>
    private const int FramePrefixBytes = 3;

    /// <summary>The byte-aligned uncompressed frame header length.</summary>
    private const int FrameHeaderBytes = 3;

    /// <summary>The bit for an open bitstream unit with a LEB128 length.</summary>
    private const int OpenBitstreamUnitLengthFlag = 0b10;

    /// <summary>The position of the open bitstream unit type field.</summary>
    private const int OpenBitstreamUnitTypeShift = 3;

    /// <summary>The LEB128 continuation bit.</summary>
    private const int Leb128Continuation = 0x80;

    /// <summary>The payload bits per LEB128 byte.</summary>
    private const int Leb128Bits = 7;

    /// <summary>Writes the sequence open bitstream unit and the combined frame header up to its tile bytes.</summary>
    /// <param name="packet">Storage for the AV1 packet, with tile data placed after the headers.</param>
    /// <param name="size">The coded dimensions.</param>
    /// <param name="tileLength">The arithmetic-coded tile length in bytes.</param>
    internal static void Write(Span<byte> packet, ImageSize size, int tileLength)
    {
        packet[0] = (Av1OpenBitstreamUnit.SequenceHeader << OpenBitstreamUnitTypeShift) | OpenBitstreamUnitLengthFlag;
        packet[1] = SequencePayloadBytes;
        WriteSequence(packet[SequencePrefixBytes..SequenceBytes], size);
        WriteFrame(packet[SequenceBytes..TileStart], tileLength);
    }

    /// <summary>Writes a Main-profile 8-bit monochrome reduced sequence for one small superblock.</summary>
    /// <param name="payload">The sequence open bitstream unit body.</param>
    /// <param name="size">The coded dimensions.</param>
    private static void WriteSequence(Span<byte> payload, ImageSize size)
    {
        const int ProfileBits = 3;
        const int LevelBits = 5;
        const int UnusedToolBits = 7;
        var bits = new Av1BitSink(payload);
        bits.Write(0, ProfileBits);
        bits.Write(1, 1); // still_picture
        bits.Write(1, 1); // reduced_still_picture_header
        bits.Write(SequenceLevel, LevelBits);
        bits.Write(DimensionBits - 1, DimensionWidthBits);
        bits.Write(DimensionBits - 1, DimensionWidthBits);
        bits.Write(size.Width - 1, DimensionBits);
        bits.Write(size.Height - 1, DimensionBits);
        bits.Write(0, UnusedToolBits); // 64x64 superblocks, no filters, no super-resolution, 8-bit.
        bits.Write(1, 1); // mono_chrome
        bits.Write(0, 1); // color_description_present_flag
        bits.Write(1, 1); // color_range
        bits.Write(0, 1); // film_grain_params_present
        bits.Write(1, 1); // trailing_one_bit
    }

    /// <summary>Writes a lossless key frame header with one tile and fixed cumulative distributions.</summary>
    /// <param name="frame">The frame open bitstream unit prefix and uncompressed header.</param>
    /// <param name="tileLength">The tile length in bytes.</param>
    private static void WriteFrame(Span<byte> frame, int tileLength)
    {
        var payloadLength = FrameHeaderBytes + tileLength;
        frame[0] = (Av1OpenBitstreamUnit.Frame << OpenBitstreamUnitTypeShift) | OpenBitstreamUnitLengthFlag;
        frame[1] = (byte)((payloadLength & (Leb128Continuation - 1)) | Leb128Continuation);
        frame[sizeof(ushort)] = (byte)(payloadLength >> Leb128Bits);

        const int ModeBits = 6;
        const int LosslessBits = 12;
        var bits = new Av1BitSink(frame[FramePrefixBytes..]);
        bits.Write(0b11_1001, ModeBits); // Fixed cumulative distributions, screen tools, integer vectors, unchanged render size, no intrabc, uniform tile.
        bits.Write(0, LosslessBits); // Quantizer zero; no quantizer delta, matrix, segmentation or reduced transform set.
    }
}
