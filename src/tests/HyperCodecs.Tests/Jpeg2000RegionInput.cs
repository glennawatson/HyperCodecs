// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds deterministic T.800 Annex H codestreams without storing image fixtures.</summary>
internal static class Jpeg2000RegionInput
{
    /// <summary>The exact nominal LL depth in the reversible header written for the fixtures.</summary>
    private const int NominalPlanes = Jpeg2000SamplePrecision.ByteBits + 1;

    /// <summary>Writes a grayscale tile whose supplied centred values already include the ROI scaling.</summary>
    /// <param name="values">The centred coded samples, stored as bytes with the unsigned bias restored.</param>
    /// <param name="size">The single-tile raster size.</param>
    /// <param name="shift">The RGN shift written in the main header.</param>
    /// <param name="layered">Whether to split the coding passes over two packets.</param>
    /// <param name="cancellationToken">Cancels building the codeword.</param>
    /// <returns>A grayscale JPEG 2000 Part 1 codestream.</returns>
    internal static byte[] Build(ReadOnlySpan<byte> values, ImageSize size, byte shift, bool layered, CancellationToken cancellationToken)
    {
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        for (var x = 0; x < values.Length; x++)
        {
            redGreenBlueAlpha[x * ImageSize.PixelBytes] = values[x];
        }

        var encoded = new byte[redGreenBlueAlpha.Length + Jpeg2000EncodePacket.MaximumHeaderBytes];
        var length = Jpeg2000EncodeBlock.Write(redGreenBlueAlpha, 0, new(size.Width, size.Height, size.Width * ImageSize.PixelBytes), encoded, cancellationToken);
        var band = new Jpeg2000TileBand(0, 0, size.Width, size.Height, Jpeg2000Tile.BandKind.Low, new(NominalPlanes, 0), default);
        Span<Jpeg2000Packet> codeword = stackalloc Jpeg2000Packet[1];
        _ = Jpeg2000Packet.Read(encoded.AsSpan(0, length), [band], codeword, requiresEndOfPacketHeader: false);
        var contribution = codeword[0];
        var total = contribution.Passes;
        var missing = NominalPlanes + shift - contribution.BitPlanes;
        return Assemble(size, encoded.AsSpan(contribution.Offset, contribution.Length), missing, total, new(shift, layered), cancellationToken);
    }

    /// <summary>Writes an ROI-only one-pixel block whose cumulative pass count exceeds 255.</summary>
    /// <param name="cancellationToken">Cancels writing its refinement passes.</param>
    /// <returns>The two-layer codestream.</returns>
    internal static byte[] BuildWide(CancellationToken cancellationToken)
    {
        const int Capacity = 128;
        const int SignContext = 9;
        const int FirstRefinement = 14;
        const int LaterRefinement = 16;
        const int RefinedPlanes = 100;
        Span<byte> storage = stackalloc byte[Capacity];
        Span<byte> contexts = stackalloc byte[Jpeg2000Block.ContextCount];
        Jpeg2000Block.ResetContexts(contexts);
        var mq = new Jpeg2000MqWriter(storage);
        mq.Write(ref contexts[0], 1);
        mq.Write(ref contexts[SignContext], 0);
        mq.Write(ref contexts[FirstRefinement], 0);
        for (var index = 1; index < RefinedPlanes; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            mq.Write(ref contexts[LaterRefinement], 0);
        }

        return Assemble(new(1, 1), mq.Finish(), NominalPlanes - 1, 1 + (RefinedPlanes * Jpeg2000CodingPasses.PassesPerPlane), new(byte.MaxValue, true), cancellationToken);
    }

    /// <summary>Writes the codestream with RGN and optional layer splitting.</summary>
    /// <param name="size">The raster size.</param>
    /// <param name="codeword">The complete MQ segment.</param>
    /// <param name="missing">The omitted leading zero magnitude planes.</param>
    /// <param name="passes">The total coding passes.</param>
    /// <param name="options">The shift and layer layout.</param>
    /// <param name="cancellationToken">Cancels reading the fixture layout.</param>
    /// <returns>The complete encoded input.</returns>
    private static byte[] Assemble(ImageSize size, ReadOnlySpan<byte> codeword, int missing, int passes, Options options, CancellationToken cancellationToken)
    {
        const int LayerCountOffset = sizeof(uint) + sizeof(ushort);
        const ushort Layers = 2;
        var packets = new ArrayBufferWriter<byte>();
        var lengthBits = Jpeg2000Packet.InitialLengthBits;
        var count = options.Layered ? passes / Layers : passes;
        var first = new Jpeg2000PacketHeaderWriter();
        first.Write(1, 1);
        first.Write(1, 1);
        first.Write(0, missing);
        first.Write(1, 1);
        first.WriteContribution(count, options.Layered ? 0 : codeword.Length, ref lengthBits);
        packets.Write(first.Complete());
        if (options.Layered)
        {
            var next = new Jpeg2000PacketHeaderWriter();
            next.Write(1, 1);
            next.Write(1, 1);
            next.WriteContribution(passes - count, codeword.Length, ref lengthBits);
            packets.Write(next.Complete());
        }

        packets.Write(codeword);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000EncodeHeaders.WriteMain(output, size, 1);
        output.Write<byte>([0xFF, 0x5E, 0x00, 0x05, 0x00, 0x00, options.Shift]);
        Jpeg2000EncodeHeaders.WriteTile(output, 0, packets.WrittenSpan);
        output.Write(Jpeg2000EncodeHeaders.EndMarker);
        var data = output.WrittenSpan.ToArray();
        if (options.Layered)
        {
            var layout = Jpeg2000Header.ReadSize(data);
            cancellationToken.ThrowIfCancellationRequested();
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(layout.Position + LayerCountOffset), Layers);
        }

        return data;
    }

    /// <summary>The fixture's Maxshift value and packet count.</summary>
    /// <param name="Shift">The RGN shift.</param>
    /// <param name="Layered">Whether to split the codeword.</param>
    private readonly record struct Options(byte Shift, bool Layered);
}
