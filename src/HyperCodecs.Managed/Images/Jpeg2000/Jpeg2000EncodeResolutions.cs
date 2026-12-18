// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Stages the reversible tile's LRCP packets, ordered by resolution and then component.</summary>
internal static class Jpeg2000EncodeResolutions
{
    /// <summary>Decomposes each tile component and writes all resolutions into the tile payload.</summary>
    /// <param name="pixels">The packed input beginning at the tile's top left.</param>
    /// <param name="tile">The tile size and input stride.</param>
    /// <param name="components">The number of components in each resolution.</param>
    /// <param name="levels">The number of dyadic decompositions.</param>
    /// <param name="planes">Reusable coefficient planes.</param>
    /// <param name="destination">Space for the staged tile packets.</param>
    /// <param name="token">Cancels between resolutions and blocks.</param>
    /// <returns>The payload length.</returns>
    internal static int Write(
        ReadOnlySpan<byte> pixels,
        Jpeg2000EncoderTile tile,
        int components,
        int levels,
        Span<short> planes,
        Span<byte> destination,
        CancellationToken token)
    {
        var size = new ImageSize(tile.Width, tile.Height);
        var area = tile.Width * tile.Height;
        for (var component = 0; component < components; component++)
        {
            var plane = planes.Slice(component * area, area);
            Jpeg2000EncodeSamples.ReadPlane(pixels, component, tile, plane, token);
            Jpeg2000Forward53.Decompose(plane, size, levels, token);
        }

        return WritePackets(planes, destination, size, components, levels, token);
    }

    /// <summary>Walks the tile's packets in T.800 B.12.1 LRCP order.</summary>
    /// <param name="planes">The transformed component planes.</param>
    /// <param name="destination">The tile payload.</param>
    /// <param name="size">The full tile dimensions.</param>
    /// <param name="components">The number of components.</param>
    /// <param name="levels">The number of dyadic decompositions.</param>
    /// <param name="token">Cancels writing a resolution or its blocks.</param>
    /// <returns>The payload length.</returns>
    private static int WritePackets(ReadOnlySpan<short> planes, Span<byte> destination, ImageSize size, int components, int levels, CancellationToken token)
    {
        var area = size.Width * size.Height;
        var tile = new Jpeg2000Bounds(0, 0, (uint)size.Width, (uint)size.Height);
        var blockSize = new ImageSize(Jpeg2000Encoder.TileSide, Jpeg2000Encoder.TileSide);
        var quantization = Jpeg2000EncodeHeaders.QuantizationFor(levels);
        Span<Jpeg2000TileBand> bands = stackalloc Jpeg2000TileBand[Jpeg2000Subbands.DetailBands];
        var offset = 0;
        for (var resolution = 0; resolution <= levels; resolution++)
        {
            token.ThrowIfCancellationRequested();
            var count = Jpeg2000Subbands.Prepare(tile.Reduce(levels - resolution), resolution, quantization, blockSize, bands);
            for (var component = 0; component < components; component++)
            {
                offset += WritePacket(planes.Slice(component * area, area), size.Width, bands[..count], destination[offset..], token);
            }
        }

        return offset;
    }

    /// <summary>Stages one MQ segment per nonempty subband, then packs the packet header and body.</summary>
    /// <param name="plane">One transformed component.</param>
    /// <param name="stride">The component row stride.</param>
    /// <param name="bands">The resolution's one or three subband rectangles.</param>
    /// <param name="destination">Space for this packet.</param>
    /// <param name="token">Cancels between blocks.</param>
    /// <returns>The packet length.</returns>
    private static int WritePacket(ReadOnlySpan<short> plane, int stride, ReadOnlySpan<Jpeg2000TileBand> bands, Span<byte> destination, CancellationToken token)
    {
        Span<Jpeg2000EncodePacketBlock> blocks = stackalloc Jpeg2000EncodePacketBlock[Jpeg2000Subbands.DetailBands];
        var offset = Jpeg2000EncodePacket.MaximumHeaderBytes;
        for (var band = 0; band < bands.Length; band++)
        {
            token.ThrowIfCancellationRequested();
            blocks[band] = Jpeg2000EncodeBlock.WriteBand(plane, stride, bands[band], destination[offset..], token);
            var length = blocks[band].Length;
            if (length != 0)
            {
                offset += length + 1;
            }
        }

        return Jpeg2000EncodePacket.Write(destination, blocks[..bands.Length]);
    }
}
