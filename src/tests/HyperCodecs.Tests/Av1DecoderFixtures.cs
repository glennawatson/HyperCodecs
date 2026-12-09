// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Creates small AV1 streams from header syntax and a known luma raster.</summary>
internal static class Av1DecoderFixtures
{
    /// <summary>The square fixture dimension, covering one SIMD luma lookup.</summary>
    internal const int Dimension = 16;

    /// <summary>The expected decoded plane length.</summary>
    internal const int Area = Dimension * Dimension;

    /// <summary>The darker native luma level.</summary>
    internal const byte Dark = 0x10;

    /// <summary>The lighter native luma level.</summary>
    internal const byte Light = 0xEB;

    /// <summary>The width and height fields for the fixture's sixteen samples.</summary>
    private const int DimensionBits = 4;

    /// <summary>The byte-aligned AV1 OBU header size for the small raw headers below.</summary>
    private const int OpenBitstreamUnitPrefix = 2;

    /// <summary>The OBU tag for a frame header combined with its tile group.</summary>
    private const byte FrameTag = 0x32;

    /// <summary>The OBU tag for an isolated frame header.</summary>
    private const byte FrameHeaderTag = 0x1A;

    /// <summary>The OBU tag for a single frame tile group.</summary>
    private const byte TileTag = 0x22;

    /// <summary>Gets the expected baseline reconstructed luma, beginning with the dark sample in each row.</summary>
    internal static ReadOnlySpan<byte> Stripe => [Dark, Light, Dark, Light, Dark, Light, Dark, Light, Dark, Light, Dark, Light, Dark, Light, Dark, Light];

    /// <summary>Gets the first temporal unit that libaom encoded from a constant 16-by-16 gray plane.</summary>
    internal static ReadOnlySpan<byte> IndependentKey => [0x12, 0x00, 0x0A, 0x09, 0x00, 0x00, 0x00, 0x01, 0x9F, 0xF8, 0xB4, 0xF2, 0x54, 0x32, 0x05, 0x10, 0x01, 0x80, 0x00, 0x32];

    /// <summary>Gets the second temporal unit, encoded using inter prediction with default contexts.</summary>
    internal static ReadOnlySpan<byte> IndependentInter => [0x12, 0x00, 0x32, 0x0C, 0x30, 0x03, 0xC0, 0x80, 0x00, 0x00, 0x47, 0x00, 0x08, 0x00, 0x76, 0x90];

    /// <summary>Gets the third temporal unit, whose primary reference is the preceding inter picture.</summary>
    internal static ReadOnlySpan<byte> IndependentPrimaryReference => [0x12, 0x00, 0x32, 0x0C, 0x30, 0x04, 0x01, 0x04, 0x00, 0x00, 0x47, 0x00, 0x08, 0x00, 0x79, 0x90];

    /// <summary>Gets the independently coded initial picture with temporal motion allowed by the sequence.</summary>
    internal static ReadOnlySpan<byte> IndependentMotionKey => [0x12, 0x00, 0x0A, 0x09, 0x00, 0x00, 0x00, 0x01, 0x9F, 0xF8, 0xB5, 0xF2, 0x54, 0x32, 0x05, 0x10, 0x01, 0x80, 0x00, 0x32];

    /// <summary>Gets the following independently coded picture, which looks for temporal fields in intra references.</summary>
    internal static ReadOnlySpan<byte> IndependentMotionScan => [0x12, 0x00, 0x32, 0x0C, 0x30, 0x03, 0xC0, 0x80, 0x00, 0x00, 0x47, 0x80, 0x04, 0x00, 0x76, 0x90];

    /// <summary>Gets a show-existing instruction for slot zero by itself.</summary>
    internal static ReadOnlySpan<byte> ShowSlotZero => [FrameHeaderTag, 0x01, 0x88];

    /// <summary>Creates a track with a monochrome av1C record and one sequence header OBU.</summary>
    /// <returns>The synthetic track.</returns>
    internal static MediaTrack Track()
    {
        const int ConfigurationLength = 4;
        const int SequenceStorage = 16;
        Span<byte> sequence = stackalloc byte[SequenceStorage];
        var length = WriteSequence(sequence);
        var configuration = new byte[ConfigurationLength + OpenBitstreamUnitPrefix + length];
        ReadOnlySpan<byte> prefix = [0x81, 0x00, 0x1C, 0x00, 0x0A];
        prefix.CopyTo(configuration);
        configuration[prefix.Length] = (byte)length;
        sequence[..length].CopyTo(configuration.AsSpan(prefix.Length + 1));
        return new(0, MediaTrackKind.Video, MediaCodec.Av1, 0, 0, 0, Dimension, Dimension, configuration);
    }

    /// <summary>Builds one monochrome keyframe carrying a two-colour palette.</summary>
    /// <param name="show">Whether the frame is immediately shown instead of saved for a later header.</param>
    /// <param name="separate">Whether to place the header and tile data in separate OBUs.</param>
    /// <param name="cancellationToken">Cancels palette encoding.</param>
    /// <returns>The packet payload.</returns>
    internal static byte[] Key(bool show, bool separate, CancellationToken cancellationToken)
    {
        const int HeaderStorage = 16;
        Span<byte> header = stackalloc byte[HeaderStorage];
        var count = WriteKeyHeader(header, show, separate);
        var size = new ImageSize(Dimension, Dimension);
        Span<byte> map = stackalloc byte[Area];
        for (var index = 0; index < map.Length; index++)
        {
            map[index] = (byte)(index & 1);
        }

        var tile = new byte[Av1PaletteWriter.MaximumTileBytes];
        var tileLength = Av1PaletteWriter.Write(tile, map, size, Dimension, [Dark, Light], cancellationToken);
        return PacketBytes(header[..count], tile.AsSpan(0, tileLength), separate);
    }

    /// <summary>Creates a predicted packet with whole-pixel horizontal displacement from slot zero.</summary>
    /// <param name="translate">Whether to signal a new motion vector instead of identity global motion.</param>
    /// <returns>The complete frame OBU.</returns>
    internal static byte[] Inter(bool translate)
    {
        const int Storage = 16;
        Span<byte> bytes = stackalloc byte[Storage];
        var headerLength = WriteInterHeader(bytes);
        var symbols = new Av1SymbolWriter(bytes[headerLength..]);
        symbols.WriteFirst(0x3CED, 0x0A); // partition_none at 16x16 with no neighbours
        symbols.WriteBit(0x7BB7, 1); // skip
        symbols.WriteBit(0x0326, 1); // is_inter
        symbols.WriteBit(0x424D, 0); // single_ref_p1: forward
        symbols.WriteBit(0x4CBF, 0); // single_ref_p3: LAST or LAST2
        symbols.WriteBit(0x60C5, 0); // single_ref_p4: LAST
        symbols.WriteBit(0x5DE3, translate ? 0 : 1); // new_mv
        WriteTestMotion(ref symbols, translate);
        var length = symbols.Finish();
        return PacketBytes(bytes[..headerLength], bytes.Slice(headerLength, length), separate: false);
    }

    /// <summary>Copies coded bytes into a reusable container packet.</summary>
    /// <param name="packet">The packet to populate.</param>
    /// <param name="bytes">The coded bytes.</param>
    /// <param name="time">The presentation timestamp in seconds.</param>
    /// <param name="key">Whether the packet is marked as a random access point.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Load(MediaPacket packet, ReadOnlySpan<byte> bytes, double time, bool key) =>
        bytes.CopyTo(packet.Begin(0, bytes.Length, time, 0, key));

    /// <summary>Writes the AV1 sequence header for a limited-range palette or prediction frame.</summary>
    /// <param name="header">The destination for raw header bits.</param>
    /// <returns>The byte length of the sequence header.</returns>
    private static int WriteSequence(Span<byte> header)
    {
        const int InitialZeroFields = 29;
        const int PredictionZeroFields = 9;
        const int ToolAndColorFields = 11;
        var bits = new Av1BitSink(header);
        bits.Write(0, InitialZeroFields); // Main video, no timing, a single level-zero operating point
        bits.Write(DimensionBits - 1, DimensionBits);
        bits.Write(DimensionBits - 1, DimensionBits);
        bits.Write(Dimension - 1, DimensionBits);
        bits.Write(Dimension - 1, DimensionBits);
        bits.Write(0, PredictionZeroFields); // No frame IDs, optional intra tools, compound/warped modes or order hints
        bits.Write(0b11000010001, ToolAndColorFields); // Select screen tools and integer MV, 8-bit monochrome, trailing one
        return bits.ByteLength;
    }

    /// <summary>Writes the uncompressed header for the palette seed picture.</summary>
    /// <param name="header">The destination for raw header bits.</param>
    /// <param name="show">Whether to show the keyframe immediately.</param>
    /// <param name="separate">Whether the header terminates its own OBU.</param>
    /// <returns>The byte length of the frame header.</returns>
    private static int WriteKeyHeader(Span<byte> header, bool show, bool separate)
    {
        const int ShowAndTypeBits = 3;
        const int CommonToolBits = 4;
        const int RefreshBits = 8;
        const int GeometryAndTileBits = 3;
        const int QuantizerAndTransformBits = 12;
        var bits = new Av1BitSink(header);
        bits.Write(0, ShowAndTypeBits); // show_existing_frame, frame_type KEY_FRAME
        bits.Write(show ? 1 : 0, 1);
        if (!show)
        {
            bits.Write(1, 1); // showable_frame
            bits.Write(1, 1); // error_resilient_mode
        }

        bits.Write(0b1110, CommonToolBits); // No CDF updates; allow screen tools; force integer MV; no size override
        if (!show)
        {
            bits.Write(1, RefreshBits); // Save hidden frame only to slot zero.
        }

        bits.Write(1, GeometryAndTileBits); // No render override or intra-block copy; uniform tile layout
        bits.Write(0, QuantizerAndTransformBits); // Lossless, no delta, matrix, segmentation or reduced transform set
        if (separate)
        {
            bits.Write(1, 1);
        }

        return bits.ByteLength;
    }

    /// <summary>Writes the inter-frame syntax for seven names selecting one existing picture.</summary>
    /// <param name="header">The destination for raw header bits.</param>
    /// <returns>The byte length of the inter header.</returns>
    private static int WriteInterHeader(Span<byte> header)
    {
        const int InitialBits = 9;
        const int ReferenceBits = 29;
        const int GeometryAndFilterBits = 4;
        const int QuantizerAndMotionBits = 20;
        var bits = new Av1BitSink(header);
        bits.Write(0b001111110, InitialBits); // Inter, shown, error resilient, no CDF updates, force integer MV
        bits.Write(0, ReferenceBits); // No refresh, all reference names point to slot zero
        bits.Write(0b0101, GeometryAndFilterBits); // Same render dimensions, switchable regular filter, one uniform tile
        bits.Write(0, QuantizerAndMotionBits); // Lossless, single reference, default global transforms
        return bits.ByteLength;
    }

    /// <summary>Writes identity or a new positive one-pixel horizontal motion vector.</summary>
    /// <param name="symbols">The tile writer after reference selection.</param>
    /// <param name="translate">Whether the motion vector is nonzero.</param>
    private static void WriteTestMotion(ref Av1SymbolWriter symbols, bool translate)
    {
        if (!translate)
        {
            symbols.WriteBit(0x087F, 0); // zero_mv
            return;
        }

        symbols.Write([0x1000, 0x2C00, 0x4B80, 0x8000], 1); // Horizontal component only
        symbols.WriteBit(0x4000, 0); // Positive direction
        symbols.WriteFirst(0x7000, 0x0B); // Class zero
        symbols.WriteBit(0x6C00, 0); // One pixel in integer motion mode
        symbols.WriteFirst(0x6E54, 0x03); // EIGHTTAP switchable filter
    }

    /// <summary>Combines coded header and tile bytes using the requested OBU wrapping.</summary>
    /// <param name="header">The raw header.</param>
    /// <param name="tile">The arithmetic-coded tile.</param>
    /// <param name="separate">Whether the two fields are carried in separate OBUs.</param>
    /// <returns>The packet bytes.</returns>
    private static byte[] PacketBytes(ReadOnlySpan<byte> header, ReadOnlySpan<byte> tile, bool separate)
    {
        var packet = new byte[OpenBitstreamUnitPrefix + header.Length + tile.Length + (separate ? OpenBitstreamUnitPrefix : 0)];
        packet[0] = separate ? FrameHeaderTag : FrameTag;
        packet[1] = (byte)(header.Length + (separate ? 0 : tile.Length));
        header.CopyTo(packet.AsSpan(OpenBitstreamUnitPrefix));
        var offset = OpenBitstreamUnitPrefix + header.Length;
        if (separate)
        {
            packet[offset] = TileTag;
            packet[offset + 1] = (byte)tile.Length;
            offset += OpenBitstreamUnitPrefix;
        }

        tile.CopyTo(packet.AsSpan(offset));
        return packet;
    }
}
