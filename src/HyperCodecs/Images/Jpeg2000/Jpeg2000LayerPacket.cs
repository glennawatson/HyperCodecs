// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads quality-layer packet headers and preserves code-block state (T.800 B.10.4–8).</summary>
internal static class Jpeg2000LayerPacket
{
    /// <summary>The number of codeword lengths kept on the stack.</summary>
    private const int StackPieces = 32;

    /// <summary>Reads the contributions in a nonempty packet using persistent tag trees and Lblock.</summary>
    /// <param name="packet">The bounded packet header and body.</param>
    /// <param name="layout">The band's geometry, the active precinct and the current layer.</param>
    /// <param name="requiresEndOfPacketHeader">Whether the header ends with EPH.</param>
    /// <param name="storage">The body's persistent state and reusable scratch.</param>
    /// <param name="token">Cancels reading code-block headers.</param>
    /// <returns>The consumed byte counts, or an incomplete result for a physical cut in the body.</returns>
    internal static Jpeg2000LayerPacketLength Read(
        scoped Jpeg2000PacketStreamPacket packet,
        scoped Jpeg2000LayerPacketLayout layout,
        bool requiresEndOfPacketHeader,
        scoped ref Jpeg2000LayerStorage storage,
        CancellationToken token)
    {
        var blockCount = 0;
        foreach (var grid in layout.Grids)
        {
            blockCount += grid.Width * grid.Height;
        }

        Span<Pending> initial = stackalloc Pending[StackPieces];
        scoped Jpeg2000PacketHeaderBits reader = new(packet.Header) { Abbreviated = packet.Abbreviated };
        scoped var pieces = new Jpeg2000LayerBuffer<Pending>(initial);
        var blocks = storage.Blocks.Slice(layout.Precinct.FirstBlock, blockCount);
        var saved = packet.Abbreviated ? storage.Checkpoint(blocks) : [];
        try
        {
            _ = reader.ReadBit();
            ReadHeaders(ref reader, layout, blocks, storage.Trees[layout.Precinct.FirstNode..], ref pieces, token);
            var header = reader.EndHeader(requiresEndOfPacketHeader);
            var body = packet.Packed ? 0 : header;
            if (packet.Abbreviated && !HasCompleteBody(packet.Body.Length - body, pieces.Items))
            {
                saved.CopyTo(blocks);
                return Jpeg2000LayerPacketLength.Incomplete;
            }

            return new(header, StoreBody(packet, layout, body, pieces.Items, ref storage));
        }
        catch (EndOfStreamException) when (packet.Abbreviated)
        {
            // No later packet will consume these tag trees, but earlier codewords still need their original block headers.
            saved.CopyTo(blocks);
            throw;
        }
        finally
        {
            pieces.Dispose();
        }
    }

    /// <summary>Reads segment lengths using the tile-component mode and the block's T.814 A.4 discriminator.</summary>
    /// <param name="bits">The packet-header cursor at the first length bit.</param>
    /// <param name="style">The tile-component block style.</param>
    /// <param name="window">The new coding passes and current Lblock.</param>
    /// <param name="cleanup">The block's prior high throughput or legacy state.</param>
    /// <param name="pieces">The positive-length contributions in packet order.</param>
    /// <returns>The block's updated packet state.</returns>
    internal static Jpeg2000HighThroughputPacket.Cleanup ReadBlockSegments(
        scoped ref Jpeg2000PacketHeaderBits bits,
        Jpeg2000BlockStyle style,
        SegmentWindow window,
        Jpeg2000HighThroughputPacket.Cleanup cleanup,
        scoped ref Jpeg2000LayerBuffer<Pending> pieces)
    {
        if ((style & Jpeg2000HighThroughputCoding.Style) == 0 || cleanup == Jpeg2000HighThroughputPacket.Cleanup.Legacy)
        {
            ReadSegments(ref bits, style & Jpeg2000BlockStyle.All, window, ref pieces);
            return cleanup;
        }

        if ((style & Jpeg2000HighThroughputCoding.MixedStyle) == 0 || cleanup != Jpeg2000HighThroughputPacket.Cleanup.Waiting || IsHighThroughputLength(bits, window.LengthBits))
        {
            return ReadHighThroughputSegments(ref bits, window, cleanup, ref pieces);
        }

        // Mixed Part 1 blocks cannot use bypass or termination on each pass, so their contributions share segment zero.
        var length = Jpeg2000Packet.ReadSegmentLength(ref bits, window.End - window.Start, window.LengthBits);
        if (length == 0)
        {
            return Jpeg2000HighThroughputPacket.Cleanup.Waiting;
        }

        _ = pieces.Append(new(window.Block, 0, length));
        return Jpeg2000HighThroughputPacket.Cleanup.Legacy;
    }

    /// <summary>Confirms the complete packet body is available before changing retained codeword ranges.</summary>
    /// <param name="available">The physical bytes after the header.</param>
    /// <param name="pieces">The contributions announced by this packet.</param>
    /// <returns>Whether every contribution fits.</returns>
    private static bool HasCompleteBody(int available, scoped ReadOnlySpan<Pending> pieces)
    {
        foreach (var piece in pieces)
        {
            if (piece.Length > available)
            {
                return false;
            }

            available -= piece.Length;
        }

        return true;
    }

    /// <summary>Indexes the complete body when the caller retains codewords, and counts the consumed bytes.</summary>
    /// <param name="packet">The packet view and source offsets.</param>
    /// <param name="layout">The block style and output selection.</param>
    /// <param name="body">The start of the body.</param>
    /// <param name="pieces">The contributions announced by this packet.</param>
    /// <param name="storage">The active code-blocks and persistent codeword ranges.</param>
    /// <returns>The length of the body.</returns>
    private static int StoreBody(
        scoped Jpeg2000PacketStreamPacket packet,
        scoped Jpeg2000LayerPacketLayout layout,
        int body,
        scoped ReadOnlySpan<Pending> pieces,
        scoped ref Jpeg2000LayerStorage storage)
    {
        var cursor = body;
        foreach (var piece in pieces)
        {
            Jpeg2000Packet.CheckBody(packet.Body, cursor, piece.Length);
            if (layout.KeepCoefficients)
            {
                var style = Jpeg2000HighThroughputCoding.ForBlock(layout.Style, storage.Blocks[piece.Block].HighThroughputCleanup);
                storage.AppendContribution(piece.Block, packet.Offset + cursor, piece.Length, piece.Segment, (style & Jpeg2000HighThroughputCoding.Style) != 0);
            }

            cursor += piece.Length;
        }

        return cursor - body;
    }

    /// <summary>Reads every subband's header before touching the contiguous packet body.</summary>
    /// <param name="bits">The packet-header cursor.</param>
    /// <param name="layout">The geometry and current quality layer.</param>
    /// <param name="blocks">The persistent code-block states of this precinct.</param>
    /// <param name="trees">The persistent precinct tag trees, followed by potential later precincts.</param>
    /// <param name="pieces">The transient lengths of nonempty segment contributions.</param>
    /// <param name="token">Cancels the header traversal.</param>
    private static void ReadHeaders(
        scoped ref Jpeg2000PacketHeaderBits bits,
        scoped Jpeg2000LayerPacketLayout layout,
        scoped Span<Jpeg2000LayerStorageBlock> blocks,
        scoped Span<int> trees,
        scoped ref Jpeg2000LayerBuffer<Pending> pieces,
        CancellationToken token)
    {
        var start = layout.Precinct.FirstBlock;
        for (var band = 0; band < layout.Bands.Length; band++)
        {
            var grid = layout.Grids[band];
            var count = grid.Width * grid.Height;
            if (count == 0)
            {
                continue;
            }

            var bandLayout = new BandLayout(grid, layout.Bands[band].Quantization.CodedBitPlanes, layout.Layer + 1, start, layout.Style);
            var usedNodes = ReadBand(ref bits, bandLayout, blocks[..count], trees, ref pieces, token);
            trees = trees[usedNodes..];
            blocks = blocks[count..];
            start += count;
        }
    }

    /// <summary>Reads subband contributions in raster order using both persistent trees.</summary>
    /// <param name="bits">The packet-header cursor.</param>
    /// <param name="layout">The clipped grid, magnitude depth and inclusion threshold.</param>
    /// <param name="blocks">The persistent code-block states for this subband.</param>
    /// <param name="trees">The packed trees beginning with this subband.</param>
    /// <param name="pieces">The nonempty segment contributions to append.</param>
    /// <param name="token">Cancels processing block rows.</param>
    /// <returns>The number of tree nodes occupied by this subband.</returns>
    private static int ReadBand(
        scoped ref Jpeg2000PacketHeaderBits bits,
        BandLayout layout,
        scoped Span<Jpeg2000LayerStorageBlock> blocks,
        scoped Span<int> trees,
        scoped ref Jpeg2000LayerBuffer<Pending> pieces,
        CancellationToken token)
    {
        Span<Jpeg2000TagTreeLevel> levelStorage = stackalloc Jpeg2000TagTreeLevel[Jpeg2000TagTree.MaximumLevels];
        var levels = levelStorage[..Jpeg2000TagTree.Describe(layout.Grid, levelStorage)];
        var nodes = levels[^1].Offset + 1;
        var tagTrees = new BandTrees(levels, trees[..nodes], trees.Slice(nodes, nodes));
        var index = 0;
        for (var row = 0; row < layout.Grid.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < layout.Grid.Width; column++)
            {
                var cell = new Cell(column, row, layout.FirstBlock + index);
                ReadBlock(ref bits, ref blocks[index], layout, cell, tagTrees, ref pieces);
                index++;
            }
        }

        return nodes + nodes;
    }

    /// <summary>Reads a first or subsequent code-block contribution, updating state across layers (T.800 B.10.4–7).</summary>
    /// <param name="bits">The packet-header cursor.</param>
    /// <param name="block">The code-block's persistent state.</param>
    /// <param name="layout">The nominal magnitude depth and current inclusion threshold.</param>
    /// <param name="cell">The block's location in the subband trees.</param>
    /// <param name="trees">The inclusion and zero-plane trees.</param>
    /// <param name="pieces">The nonempty segment contributions to append.</param>
    private static void ReadBlock(
        scoped ref Jpeg2000PacketHeaderBits bits,
        scoped ref Jpeg2000LayerStorageBlock block,
        BandLayout layout,
        Cell cell,
        scoped BandTrees trees,
        scoped ref Jpeg2000LayerBuffer<Pending> pieces)
    {
        var first = block.Passes == 0;
        var included = first
            ? Jpeg2000TagTree.Read(ref bits, trees.Inclusion, trees.Levels, cell.X, cell.Y, layout.Threshold, Jpeg2000TagTree.LayerKnown) < layout.Threshold
            : bits.ReadBit() != 0;
        if (!included)
        {
            return;
        }

        var planes = first
            ? layout.Planes - Jpeg2000TagTree.Read(ref bits, trees.Missing, trees.Levels, cell.X, cell.Y, layout.Planes, Jpeg2000TagTree.LayerKnown)
            : block.Planes;
        var passes = Jpeg2000Packet.ReadPasses(ref bits);
        var totalPasses = block.Passes + passes;
        Jpeg2000Packet.ValidatePasses(totalPasses, planes);
        var lengthBits = first ? Jpeg2000Packet.InitialLengthBits : block.LengthBits;
        Jpeg2000Packet.ReadLengthIncrement(ref bits, ref lengthBits);
        var window = new SegmentWindow(block.Passes, totalPasses, cell.Index, lengthBits);
        var cleanup = ReadBlockSegments(ref bits, layout.Style, window, block.HighThroughputCleanup, ref pieces);
        block = block with { Passes = (ushort)totalPasses, PackedPlanes = Jpeg2000LayerStorageBlock.PackPlanes(planes, cleanup), LengthBits = lengthBits };
    }

    /// <summary>Checks the Part 15 condition without consuming the first bit of the length field.</summary>
    /// <param name="bits">A copy of the current packet-header cursor.</param>
    /// <param name="lengthBits">The current Lblock value.</param>
    /// <returns>Whether the prefix and Lblock identify an high throughput contribution.</returns>
    private static bool IsHighThroughputLength(Jpeg2000PacketHeaderBits bits, int lengthBits) => lengthBits > Jpeg2000Packet.InitialLengthBits && bits.ReadBit() == 0;

    /// <summary>Reads one length for each terminated or partial Part 1 codeword segment (T.800 B.10.7.2).</summary>
    /// <param name="bits">The packet-header cursor.</param>
    /// <param name="style">The code-block style.</param>
    /// <param name="window">The cumulative range of passes to parse.</param>
    /// <param name="pieces">The positive-length pieces in packet order.</param>
    private static void ReadSegments(
        scoped ref Jpeg2000PacketHeaderBits bits,
        Jpeg2000BlockStyle style,
        SegmentWindow window,
        scoped ref Jpeg2000LayerBuffer<Pending> pieces)
    {
        int count;
        for (var pass = window.Start; pass < window.End; pass += count)
        {
            count = Jpeg2000CodingPasses.SegmentPasses(style, pass, window.End - pass);
            var length = Jpeg2000Packet.ReadSegmentLength(ref bits, count, window.LengthBits);
            if (length != 0)
            {
                _ = pieces.Append(new(window.Block, Jpeg2000CodingPasses.SegmentStart(style, pass), length));
            }
        }
    }

    /// <summary>Reads a placeholder contribution or the high throughput set lengths in this packet (T.814 Annex B).</summary>
    /// <param name="bits">The packet-header cursor.</param>
    /// <param name="window">The cumulative pass range and length state.</param>
    /// <param name="cleanup">The most recent cleanup state from preceding packets.</param>
    /// <param name="pieces">The positive-length pieces in packet order.</param>
    /// <returns>The most recent cleanup state, including when coefficient storage is skipped.</returns>
    private static Jpeg2000HighThroughputPacket.Cleanup ReadHighThroughputSegments(
        scoped ref Jpeg2000PacketHeaderBits bits,
        SegmentWindow window,
        Jpeg2000HighThroughputPacket.Cleanup cleanup,
        scoped ref Jpeg2000LayerBuffer<Pending> pieces)
    {
        var pass = window.Start;
        if (cleanup == Jpeg2000HighThroughputPacket.Cleanup.Waiting)
        {
            var first = Jpeg2000HighThroughputPacket.ReadFirst(ref bits, pass, window.End, window.LengthBits);
            if (first.Length == 0)
            {
                return cleanup;
            }

            cleanup = Jpeg2000HighThroughputPacket.CheckSegment(cleanup, first.Pass, first.Length);
            _ = pieces.Append(new(window.Block, first.Pass, first.Length));
            pass = first.Pass + 1;
        }

        const Jpeg2000BlockStyle HighThroughput = Jpeg2000HighThroughputCoding.Style;
        while (pass < window.End)
        {
            var count = Jpeg2000CodingPasses.SegmentPasses(HighThroughput, pass, window.End - pass);
            var length = Jpeg2000Packet.ReadSegmentLength(ref bits, count, window.LengthBits);
            cleanup = Jpeg2000HighThroughputPacket.CheckSegment(cleanup, pass, length);
            if (length != 0)
            {
                _ = pieces.Append(new(window.Block, Jpeg2000CodingPasses.SegmentStart(HighThroughput, pass), length));
            }

            pass += count;
        }

        return cleanup;
    }

    /// <summary>A contribution whose body position follows all packet header fields.</summary>
    /// <param name="Block">The code-block state index.</param>
    /// <param name="Segment">The first pass of its codeword segment.</param>
    /// <param name="Length">The byte length in this packet.</param>
    internal readonly record struct Pending(int Block, int Segment, int Length);

    /// <summary>The newly included coding pass range and its common length field state.</summary>
    /// <param name="Start">The first newly included pass.</param>
    /// <param name="End">The cumulative pass count after this packet.</param>
    /// <param name="Block">The absolute code-block state index.</param>
    /// <param name="LengthBits">The updated Lblock value.</param>
    internal readonly record struct SegmentWindow(int Start, int End, int Block, int LengthBits);

    /// <summary>The packet parameters shared by one subband.</summary>
    /// <param name="Grid">The clipped grid of code-blocks.</param>
    /// <param name="Planes">The band's nominal magnitude depth.</param>
    /// <param name="Threshold">One greater than the current quality layer index.</param>
    /// <param name="FirstBlock">The absolute state index of the band's first block.</param>
    /// <param name="Style">The tile's code-block style.</param>
    private readonly record struct BandLayout(ImageSize Grid, int Planes, int Threshold, int FirstBlock, Jpeg2000BlockStyle Style);

    /// <summary>A code-block's position in the tag trees.</summary>
    /// <param name="X">The code-block column.</param>
    /// <param name="Y">The code-block row.</param>
    /// <param name="Index">The code-block state index.</param>
    private readonly record struct Cell(int X, int Y, int Index);

    /// <summary>The two tag trees laid out with the same grid.</summary>
    /// <param name="levels">The common offsets and strides.</param>
    /// <param name="inclusion">The persistent first-inclusion-layer tree.</param>
    /// <param name="missing">The persistent zero-plane tree.</param>
    private readonly ref struct BandTrees(ReadOnlySpan<Jpeg2000TagTreeLevel> levels, Span<int> inclusion, Span<int> missing)
    {
        /// <summary>Gets the common layout.</summary>
        internal ReadOnlySpan<Jpeg2000TagTreeLevel> Levels { get; } = levels;

        /// <summary>Gets the persistent inclusion nodes.</summary>
        internal Span<int> Inclusion { get; } = inclusion;

        /// <summary>Gets the persistent zero-plane nodes.</summary>
        internal Span<int> Missing { get; } = missing;
    }
}
