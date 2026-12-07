// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds reverse-order tile grids using the project's original lossless grayscale codeword.</summary>
internal static class Jpeg2000TileInput
{
    /// <summary>The position of Xsiz after SOC, SIZ, Lsiz and Rsiz.</summary>
    private const int ImageDimensions = sizeof(uint) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The position of the SOT tile index relative to the marker.</summary>
    private const int TileIndex = sizeof(ushort) + sizeof(ushort);

    /// <summary>The position of Psot relative to the SOT marker.</summary>
    private const int TileLength = TileIndex + sizeof(ushort);

    /// <summary>The on-wire default coding style marker.</summary>
    private const ushort CodingMarker = 0xFF52;

    /// <summary>The position of the number of decompositions relative to COD.</summary>
    private const int Decompositions = sizeof(uint) + 5;

    /// <summary>The number of detail-band exponent bytes for one reversible decomposition.</summary>
    private const int DetailBands = 3;

    /// <summary>Copies the released block into tile zero, leaving the other tiles empty.</summary>
    /// <param name="source">The original zero-decomposition codestream.</param>
    /// <param name="grid">The grid dimensions in tiles.</param>
    /// <param name="wavelet">Whether to add a detail resolution at an odd reference-grid origin.</param>
    /// <param name="empty">Whether to omit all coefficients and use single-pixel tiles.</param>
    /// <param name="token">Cancels constructing the sample.</param>
    /// <returns>The generated codestream and offsets for marker mutations.</returns>
    internal static Jpeg2000TileInputSample Build(ReadOnlySpan<byte> source, ImageSize grid, bool wavelet, bool empty, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        var cursor = main.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, 1, token);
        var levels = wavelet ? 1 : 0;
        var baseSize = empty ? new(1, 1) : layout.Size;
        var tileSize = new ImageSize(baseSize.Width << levels, baseSize.Height << levels);
        var size = new ImageSize(tileSize.Width * grid.Width, tileSize.Height * grid.Height);
        var count = grid.Width * grid.Height;
        var headerSize = tile.Offset - main.FirstTile;
        var first = main.FirstTile + (levels * DetailBands);
        var packet = empty ? [] : source.Slice(tile.Offset, tile.Length);
        var data = new byte[first + (count * (headerSize + 1 + levels)) + Math.Max(0, packet.Length - 1) + sizeof(ushort)];
        WriteMainHeader(source, data, layout.Position, main, tileSize, size, wavelet);
        var second = WriteParts(source.Slice(main.FirstTile, headerSize), packet, data.AsSpan(first), count, levels, token);
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        return new(data, size, tileSize, first, first + second);
    }

    /// <summary>Writes tile-parts in reverse raster order, with only the last part using the supplied codeword.</summary>
    /// <param name="tileHeader">The original SOT through SOD.</param>
    /// <param name="packet">The tile-zero coefficient packet, or no bytes for an empty tile.</param>
    /// <param name="output">The generated stream beginning at the first SOT.</param>
    /// <param name="count">The number of tile-parts to write.</param>
    /// <param name="levels">The number of empty detail packets to write per tile.</param>
    /// <param name="token">Cancels writing the tile-parts.</param>
    /// <returns>The offset of the second SOT relative to the first.</returns>
    private static int WriteParts(ReadOnlySpan<byte> tileHeader, ReadOnlySpan<byte> packet, Span<byte> output, int count, int levels, CancellationToken token)
    {
        var cursor = 0;
        var second = 0;
        for (var index = count - 1; index >= 0; index--)
        {
            token.ThrowIfCancellationRequested();
            var payload = index == 0 ? packet : [];
            var partLength = tileHeader.Length + Math.Max(1, payload.Length) + levels;
            var part = output.Slice(cursor, partLength);
            tileHeader.CopyTo(part);
            BinaryPrimitives.WriteUInt16BigEndian(part[TileIndex..], (ushort)index);
            BinaryPrimitives.WriteInt32BigEndian(part[TileLength..], index == 0 ? 0 : partLength);
            payload.CopyTo(part[tileHeader.Length..]);
            cursor += partLength;
            if (index == count - 1)
            {
                second = cursor;
            }
        }

        return second;
    }

    /// <summary>Writes SIZ and, when lifting is enabled, adds one level in COD and three entries in QCD.</summary>
    /// <param name="source">The zero-decomposition input.</param>
    /// <param name="output">The generated codestream.</param>
    /// <param name="afterSize">The first marker after SIZ.</param>
    /// <param name="main">The input main header layout.</param>
    /// <param name="tile">The nominal tile dimensions.</param>
    /// <param name="image">The full image dimensions.</param>
    /// <param name="wavelet">Whether to write an odd origin and an extra resolution.</param>
    private static void WriteMainHeader(ReadOnlySpan<byte> source, Span<byte> output, int afterSize, in Jpeg2000HeaderMain main, ImageSize tile, ImageSize image, bool wavelet)
    {
        var origin = wavelet ? 1U : 0U;
        var afterQuantization = main.QuantizationOffset + main.QuantizationLength;
        source[..main.FirstTile].CopyTo(output);
        var fields = output[ImageDimensions..];
        WritePair(fields, (uint)image.Width + origin, (uint)image.Height + origin);
        WritePair(fields[(sizeof(uint) + sizeof(uint))..], origin, origin);
        fields = fields[(sizeof(uint) * sizeof(uint))..];
        WritePair(fields, (uint)tile.Width, (uint)tile.Height);
        WritePair(fields[(sizeof(uint) + sizeof(uint))..], origin, origin);
        if (!wavelet)
        {
            return;
        }

        AddWavelet(source, output, afterSize, afterQuantization, main);
    }

    /// <summary>Expands QCD and marks the additional decomposition in COD.</summary>
    /// <param name="source">The input codestream.</param>
    /// <param name="output">The generated codestream.</param>
    /// <param name="cursor">The first marker after SIZ.</param>
    /// <param name="afterQuantization">The end of the original QCD payload.</param>
    /// <param name="main">The original main header layout.</param>
    private static void AddWavelet(ReadOnlySpan<byte> source, Span<byte> output, int cursor, int afterQuantization, in Jpeg2000HeaderMain main)
    {
        source[afterQuantization..main.FirstTile].CopyTo(output[(afterQuantization + DetailBands)..]);
        output.Slice(afterQuantization, DetailBands).Fill(source[afterQuantization - 1]);
        BinaryPrimitives.WriteUInt16BigEndian(output[(main.QuantizationOffset - sizeof(ushort))..], (ushort)(sizeof(ushort) + main.QuantizationLength + DetailBands));
        while (BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]) != CodingMarker)
        {
            cursor += sizeof(ushort) + BinaryPrimitives.ReadUInt16BigEndian(source[(cursor + sizeof(ushort))..]);
        }

        output[cursor + Decompositions] = 1;
    }

    /// <summary>Writes two successive reference-grid coordinates.</summary>
    /// <param name="target">The coordinate fields.</param>
    /// <param name="x">The horizontal coordinate.</param>
    /// <param name="y">The vertical coordinate.</param>
    private static void WritePair(Span<byte> target, uint x, uint y)
    {
        BinaryPrimitives.WriteUInt32BigEndian(target, x);
        BinaryPrimitives.WriteUInt32BigEndian(target[sizeof(uint)..], y);
    }
}
