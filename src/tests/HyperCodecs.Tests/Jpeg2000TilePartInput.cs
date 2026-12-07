// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Splits original wavelet tile packets into interleaved parts without embedding a binary fixture.</summary>
internal static class Jpeg2000TilePartInput
{
    /// <summary>The offset of TPsot from the SOT marker.</summary>
    internal const int NumberOffset = LengthOffset + sizeof(uint);

    /// <summary>The offset of TNsot from the SOT marker.</summary>
    internal const int CountOffset = NumberOffset + 1;

    /// <summary>The offset of Psot from the SOT marker.</summary>
    private const int LengthOffset = sizeof(uint) + sizeof(ushort);

    /// <summary>The supported generated packet configurations.</summary>
    internal enum Mode
    {
        /// <summary>Two parts per tile, one per resolution.</summary>
        WholePackets = 0,

        /// <summary>Each tile has an empty first part.</summary>
        LeadingEmpty = 1,

        /// <summary>Each tile has an empty part between its resolution packets.</summary>
        MiddleEmpty = 2,

        /// <summary>The final byte of the first nonempty packet is incorrectly moved to its next part.</summary>
        BrokenBoundary = 3,
    }

    /// <summary>Builds a codestream that groups the first parts of every tile before their continuation parts.</summary>
    /// <param name="source">The original one-block grayscale codestream.</param>
    /// <param name="dimensions">The grid size in tiles.</param>
    /// <param name="mode">The generated tile-part configuration.</param>
    /// <param name="token">Cancels constructing the codestream.</param>
    /// <returns>The interleaved codestream, the equivalent unsplit layout and offsets for mutations.</returns>
    internal static Jpeg2000TilePartInputSample Build(ReadOnlySpan<byte> source, ImageSize dimensions, Mode mode, CancellationToken token)
    {
        const int TwoParts = 2;
        var original = Jpeg2000TileInput.Build(source, dimensions, wavelet: true, empty: false, token);
        var layout = Jpeg2000Header.ReadSize(original.Data);
        var cursor = original.FirstTile;
        var first = Jpeg2000Header.ReadTilePart(original.Data, ref cursor, layout.Grid.Count, token);
        var headerSize = first.Offset - original.FirstTile;
        var parts = mode is Mode.LeadingEmpty or Mode.MiddleEmpty ? TwoParts + 1 : TwoParts;
        var output = new byte[original.Data.Length + ((parts - 1) * layout.Grid.Count * headerSize)];
        original.Data.AsSpan(0, original.FirstTile).CopyTo(output);
        var plan = new Plan(layout.Grid.Count, original.FirstTile, parts, mode);
        var offset = original.FirstTile;
        var secondRound = 0;
        var last = 0;
        for (var number = 0; number < parts; number++)
        {
            var round = WriteRound(original.Data, output.AsSpan(offset), plan, number, token);
            last = offset + round.LastPart;
            offset += round.Size;
            if (number == 0)
            {
                secondRound = offset;
            }
        }

        original.Data.AsSpan(original.Data.Length - sizeof(ushort)).CopyTo(output.AsSpan(offset));
        return new(output, original.Data, original.Size, original.FirstTile, secondRound, last);
    }

    /// <summary>Builds the maximum sequence of tile-parts, with a single packet in the last part.</summary>
    /// <param name="source">The released one-block codestream.</param>
    /// <param name="token">Cancels writing tile-parts.</param>
    /// <returns>The generated sample and the offset of the final SOT marker.</returns>
    internal static Jpeg2000TilePartInputLongSequence BuildLongSequence(byte[] source, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        var cursor = main.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, 1, token);
        var header = source.AsSpan(main.FirstTile, tile.Offset - main.FirstTile);
        var last = main.FirstTile + ((byte.MaxValue - 1) * header.Length);
        var output = new byte[source.Length + last - main.FirstTile];
        source.AsSpan(0, main.FirstTile).CopyTo(output);
        var offset = main.FirstTile;
        for (var number = 0; number < byte.MaxValue; number++)
        {
            token.ThrowIfCancellationRequested();
            var part = output.AsSpan(offset);
            header.CopyTo(part);
            part[NumberOffset] = (byte)number;
            part[CountOffset] = byte.MaxValue;
            BinaryPrimitives.WriteInt32BigEndian(part[LengthOffset..], offset == last ? 0 : header.Length);
            offset += header.Length;
        }

        source.AsSpan(tile.Offset).CopyTo(output.AsSpan(offset));
        return new(output, last);
    }

    /// <summary>Writes one part per tile in reverse raster order.</summary>
    /// <param name="original">The original single-part codestream.</param>
    /// <param name="output">The destination beginning at the first part of this round.</param>
    /// <param name="plan">The generated tile and part layout.</param>
    /// <param name="number">The tile-part number of all parts in this round.</param>
    /// <param name="token">Cancels moving the packets.</param>
    /// <returns>The bytes written and the position of the last part in this round.</returns>
    private static Round WriteRound(ReadOnlySpan<byte> original, Span<byte> output, in Plan plan, int number, CancellationToken token)
    {
        var cursor = plan.First;
        var offset = 0;
        var last = 0;
        for (var index = 0; index < plan.Tiles; index++)
        {
            var header = cursor;
            var part = Jpeg2000Header.ReadTilePart(original, ref cursor, plan.Tiles, token);
            var headerBytes = original[header..part.Offset];
            var payload = original.Slice(part.Offset, part.Length);
            var selected = SelectPackets(payload, plan.Mode, number, part.Index);
            var total = headerBytes.Length + selected.Length;
            var destination = output.Slice(offset, total);
            headerBytes.CopyTo(destination);
            selected.CopyTo(destination[headerBytes.Length..]);
            destination[NumberOffset] = (byte)number;
            destination[CountOffset] = part.Index != 0 && number == 0 ? (byte)0 : (byte)plan.Parts;
            BinaryPrimitives.WriteInt32BigEndian(destination[LengthOffset..], number == plan.Parts - 1 && part.Index == 0 ? 0 : total);
            last = offset;
            offset += total;
        }

        return new(offset, last);
    }

    /// <summary>Selects the one coarse or detail packet, or no packets for an empty part.</summary>
    /// <param name="packets">The original two-packet tile.</param>
    /// <param name="mode">Where to place any empty part or deliberately broken boundary.</param>
    /// <param name="number">The tile-part number.</param>
    /// <param name="tile">The raster tile number.</param>
    /// <returns>The payload of this tile-part.</returns>
    private static ReadOnlySpan<byte> SelectPackets(ReadOnlySpan<byte> packets, Mode mode, int number, int tile)
    {
        var emptyAt = mode switch
        {
            Mode.LeadingEmpty => 0,
            Mode.MiddleEmpty => 1,
            _ => -1,
        };
        if (number == emptyAt)
        {
            return [];
        }

        var boundary = packets.Length - 1;
        if (mode == Mode.BrokenBoundary && tile == 0)
        {
            boundary--;
        }

        return number == (mode == Mode.LeadingEmpty ? 1 : 0) ? packets[..boundary] : packets[boundary..];
    }

    /// <summary>The layout used when reading and rewriting the tile-parts.</summary>
    /// <param name="Tiles">The number of tiles.</param>
    /// <param name="First">The initial SOT marker offset.</param>
    /// <param name="Parts">The number of parts per tile.</param>
    /// <param name="Mode">The way the original packets are split.</param>
    private readonly record struct Plan(int Tiles, int First, int Parts, Mode Mode);

    /// <summary>The positions of a round of rewritten tile-parts.</summary>
    /// <param name="Size">The total number of bytes written.</param>
    /// <param name="LastPart">The relative offset of the last SOT marker in the round.</param>
    private readonly record struct Round(int Size, int LastPart);
}
