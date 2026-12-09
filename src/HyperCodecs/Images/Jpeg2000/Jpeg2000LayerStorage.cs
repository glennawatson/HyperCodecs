// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Owns persistent tag trees, code-block headers and packet byte ranges until a tile is reconstructed.</summary>
internal ref struct Jpeg2000LayerStorage
{
    /// <summary>Precincts with at least one nonempty packet, in discovery order.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000LayerStoragePrecinct> _precincts;

    /// <summary>The persistent header state of code-blocks in active precincts.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000LayerStorageBlock> _blocks;

    /// <summary>The persistent inclusion and zero-bit-plane trees of active precincts.</summary>
    private Jpeg2000LayerBuffer<int> _trees;

    /// <summary>Ranges of code-block data in the original source.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000BlockSegmentsPiece> _ranges;

    /// <summary>Reusable storage for one reassembled codeword, only needed for disjoint contributions.</summary>
    private Jpeg2000LayerBuffer<byte> _codeword;

    /// <summary>The prior code-block headers for a packet ending at a damaged tile's physical bound.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000LayerStorageBlock> _checkpoint;

    /// <summary>Gets the active precincts in packet discovery order.</summary>
    internal readonly ReadOnlySpan<Jpeg2000LayerStoragePrecinct> Precincts => _precincts.Items;

    /// <summary>Gets the header state of the active code-blocks.</summary>
    internal readonly Span<Jpeg2000LayerStorageBlock> Blocks => _blocks.Items;

    /// <summary>Gets the persistent tag-tree nodes of the active precincts.</summary>
    internal readonly Span<int> Trees => _trees.Items;

    /// <summary>Copies the current block headers before attempting a possibly incomplete packet.</summary>
    /// <param name="headers">The affected live headers.</param>
    /// <returns>The earlier headers, borrowed until the next checkpoint.</returns>
    internal Span<Jpeg2000LayerStorageBlock> Checkpoint(scoped ReadOnlySpan<Jpeg2000LayerStorageBlock> headers)
    {
        var saved = _checkpoint.Scratch(headers.Length);
        headers.CopyTo(saved);
        return saved;
    }

    /// <summary>Creates persistent state for a precinct when its first nonempty packet arrives.</summary>
    /// <param name="address">The packet's precinct coordinates.</param>
    /// <param name="grids">The clipped code-block grid of each subband.</param>
    /// <returns>The precinct's one-based index in the active list.</returns>
    internal int AddPrecinct(Jpeg2000LayerStorageAddress address, scoped ReadOnlySpan<ImageSize> grids)
    {
        var blocks = 0;
        var nodes = 0;
        foreach (var grid in grids)
        {
            var size = grid.Width * grid.Height;
            if (size == 0)
            {
                continue;
            }

            blocks += size;
            var tree = Jpeg2000TagTree.Count(grid);
            nodes += tree + tree;
        }

        var firstBlock = _blocks.ReserveCleared(blocks);
        var firstNode = _trees.ReserveCleared(nodes);
        return _precincts.Append(new(address, firstBlock, firstNode)) + 1;
    }

    /// <summary>Records one positive-length contribution without moving its encoded bytes (T.800 B.10.7).</summary>
    /// <param name="index">The absolute index of the code-block state.</param>
    /// <param name="offset">The location of the contribution in the source.</param>
    /// <param name="length">The number of encoded bytes.</param>
    /// <param name="segment">The first pass in this codeword segment.</param>
    /// <param name="highThroughput">Whether a later cleanup replaces previously stored segments.</param>
    internal void AppendContribution(int index, int offset, int length, int segment, bool highThroughput)
    {
        ref Jpeg2000LayerStorageBlock block = ref _blocks.Items[index];
        if (highThroughput && block.First != 0 && Jpeg2000HighThroughputPacket.IsCleanup(segment))
        {
            _ranges.Items[block.First - 1] = new(offset, length, segment, 0);
            block = block with { Last = block.First, Bytes = length, Scratch = 0 };
            return;
        }

        var next = _ranges.Append(new(offset, length, segment, 0)) + 1;
        if (block.Last == 0)
        {
            block = block with { First = next, Last = next, Bytes = length };
            return;
        }

        ref Jpeg2000BlockSegmentsPiece previous = ref _ranges.Items[block.Last - 1];
        var continued = previous.Segment == segment;
        previous = previous with { Next = next };
        var bytes = continued ? block.Bytes + length : length;
        var scratch = continued ? Math.Max(block.Scratch, bytes) : block.Scratch;
        block = block with { Last = next, Bytes = bytes, Scratch = scratch };
    }

    /// <summary>Opens the codeword segment reader of one code-block.</summary>
    /// <param name="source">The backing codestream.</param>
    /// <param name="block">The block's header state and range list.</param>
    /// <returns>A reader of successive segments, using scratch only if a segment spans packets.</returns>
    internal Jpeg2000BlockSegments OpenSegments(ReadOnlySpan<byte> source, in Jpeg2000LayerStorageBlock block) =>
        new(source, _ranges.Items, block.Scratch == 0 ? [] : _codeword.Scratch(block.Scratch), block.First);

    /// <summary>Shares the retained packet segments and one reusable join buffer with a row reader.</summary>
    /// <param name="source">The original codestream.</param>
    /// <param name="scratch">The largest required segment join buffer.</param>
    /// <returns>The compressed block source for this tile.</returns>
    internal Jpeg2000LayerStorageCodewords Borrow(ReadOnlySpan<byte> source, int scratch) => new(source, Blocks, _ranges.Items, _codeword.Scratch(scratch));

    /// <summary>Frees the packet headers' scratch after the block catalog no longer needs it.</summary>
    internal void ReleaseHeaderState()
    {
        _checkpoint.Dispose();
        _trees.Dispose();
        _precincts.Dispose();
    }

    /// <summary>Reuses the persistent tables after the current precinct or resolution has been decoded.</summary>
    internal void Reset()
    {
        _ranges.Reset();
        _trees.Reset();
        _blocks.Reset();
        _precincts.Reset();
    }

    /// <summary>Returns the packet, codeword and precinct workspaces.</summary>
    internal void Dispose()
    {
        _codeword.Dispose();
        _ranges.Dispose();
        _blocks.Dispose();
        ReleaseHeaderState();
    }
}
