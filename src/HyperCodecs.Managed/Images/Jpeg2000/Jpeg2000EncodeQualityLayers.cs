// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes packets containing one quality increment of the staged code-blocks.</summary>
internal static class Jpeg2000EncodeQualityLayers
{
    /// <summary>Bounds the stuffed header bytes per block for up to 40 terminated passes and both trees.</summary>
    private const int HeaderBytesPerBlock = 128;

    /// <summary>Writes an empty packet or its packed header and corresponding body.</summary>
    /// <param name="packet">The precinct packet address.</param>
    /// <param name="layer">The quality layer, layer count and packet marker flags.</param>
    /// <param name="storage">The codewords and packet state.</param>
    internal static void WritePacket(Jpeg2000EncodeTilePacketsPacket packet, Jpeg2000EncodeQualityLayersLayer layer, scoped ref Jpeg2000EncodeTilePacketsStorage storage)
    {
        if ((layer.Markers & Jpeg2000PacketMarkers.Start) != 0)
        {
            WriteStart(ref storage);
        }

        var blocks = storage.Blocks.Items.Slice(packet.FirstBlock, packet.BlockCount);
        var present = HasContribution(blocks, layer);
        if (present)
        {
            WriteHeader(packet, layer, ref storage);
        }
        else
        {
            _ = storage.Output.Append(0);
        }

        if ((layer.Markers & Jpeg2000PacketMarkers.EndHeader) != 0)
        {
            storage.Output.AppendRange([0xFF, 0x92]);
        }

        if (present)
        {
            WriteBodies(blocks, layer, ref storage);
        }
    }

    /// <summary>Writes the SOP marker segment in T.800 A.8.1 and advances Nsop modulo 65536.</summary>
    /// <param name="storage">The tile-part packet output and sequence number.</param>
    private static void WriteStart(scoped ref Jpeg2000EncodeTilePacketsStorage storage)
    {
        var bytes = storage.Output.Tail(Jpeg2000PacketSequence.StartLength);
        BinaryPrimitives.WriteUInt32BigEndian(bytes, Jpeg2000PacketSequence.StartSegment);
        BinaryPrimitives.WriteUInt16BigEndian(bytes[sizeof(uint)..], storage.PacketNumber);
        storage.Output.Advance(Jpeg2000PacketSequence.StartLength);
        storage.PacketNumber = unchecked((ushort)(storage.PacketNumber + 1));
    }

    /// <summary>Writes a nonempty packet header with its tag-tree and codeword lengths.</summary>
    /// <param name="packet">The staged precinct packet.</param>
    /// <param name="layer">The quality layer and count.</param>
    /// <param name="storage">The code-blocks and header buffer.</param>
    private static void WriteHeader(Jpeg2000EncodeTilePacketsPacket packet, Jpeg2000EncodeQualityLayersLayer layer, scoped ref Jpeg2000EncodeTilePacketsStorage storage)
    {
        var headerSpace = checked(1 + (packet.BlockCount * HeaderBytesPerBlock));
        scoped Jpeg2000EncodePacketHeaderWriter writer = new Jpeg2000EncodePacketHeaderWriter(storage.Output.Tail(headerSpace));
        writer.Write(1, 1);
        var state = new BandState(storage.Blocks.Items, storage.Segments.Items, storage.Trees.Items);
        foreach (var band in storage.Bands.Items.Slice(packet.FirstBand, packet.BandCount))
        {
            WriteBand(ref writer, band, layer, state);
        }

        storage.Output.Advance(writer.Finish());
    }

    /// <summary>Tests whether the active layer carries any codeword passes for this precinct.</summary>
    /// <param name="blocks">The precinct's ordered code-blocks.</param>
    /// <param name="layer">The layer number and count.</param>
    /// <returns>Whether at least one block contributes.</returns>
    private static bool HasContribution(ReadOnlySpan<Jpeg2000EncodeTilePacketsBlock> blocks, Jpeg2000EncodeQualityLayersLayer layer)
    {
        foreach (var block in blocks)
        {
            // At most one quality layer per significant plane can have a contribution.
            if (block.Planes > layer.Index)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes both tag trees and the individual code-block contribution fields in scan order.</summary>
    /// <param name="writer">The packet-header bit writer.</param>
    /// <param name="band">The code-block grid and persistent tree offsets.</param>
    /// <param name="layer">The quality layer and count.</param>
    /// <param name="state">The precomputed segment lengths and block state.</param>
    private static void WriteBand(
        scoped ref Jpeg2000EncodePacketHeaderWriter writer,
        Jpeg2000EncodeTilePacketsBand band,
        Jpeg2000EncodeQualityLayersLayer layer,
        scoped BandState state)
    {
        var trees = state.Nodes.Slice(band.FirstNode, band.Nodes + band.Nodes);
        Span<Jpeg2000TagTreeLevel> levelStorage = stackalloc Jpeg2000TagTreeLevel[Jpeg2000TagTree.MaximumLevels];
        var levels = levelStorage[..Jpeg2000TagTree.Describe(band.Grid, levelStorage)];
        var tree = new Trees(trees[..band.Nodes], trees[band.Nodes..], levels);
        var index = band.FirstBlock;
        for (var row = 0; row < band.Grid.Height; row++)
        {
            for (var column = 0; column < band.Grid.Width; column++)
            {
                ref Jpeg2000EncodeTilePacketsBlock block = ref state.Blocks[index];
                var contribution = GetContribution(block, layer);
                WriteInclusion(ref writer, tree, new(column, row, band.NominalPlanes), layer, contribution.Passes != 0);
                if (contribution.Passes != 0)
                {
                    var width = WriteLengths(ref writer, contribution, block.LengthBits, state.Segments, layer);
                    block = block with { LengthBits = width };
                }

                index++;
            }
        }
    }

    /// <summary>Signals first inclusion and the zero-plane count, or later contribution presence.</summary>
    /// <param name="writer">The header bit writer.</param>
    /// <param name="trees">The persistent inclusion and zero-plane trees.</param>
    /// <param name="cell">The leaf coordinates and nominal precision.</param>
    /// <param name="layer">The current quality layer.</param>
    /// <param name="included">Whether any passes belong to the current layer.</param>
    private static void WriteInclusion(
        scoped ref Jpeg2000EncodePacketHeaderWriter writer,
        scoped Trees trees,
        Cell cell,
        Jpeg2000EncodeQualityLayersLayer layer,
        bool included)
    {
        var first = layer.Index == 0;
        var tree = trees.Inclusion;
        var levels = trees.Levels;
        var leaf = (cell.Y * levels[0].Width) + cell.X;
        if (first || tree[leaf].Value != 0)
        {
            Jpeg2000EncodeTagTree.Write(ref writer, tree, levels, cell.X, cell.Y, layer.Index + 1);
            if (included)
            {
                Jpeg2000EncodeTagTree.Write(ref writer, trees.Missing, levels, cell.X, cell.Y, cell.Planes);
            }

            return;
        }

        writer.Write(included ? 1 : 0, 1);
    }

    /// <summary>Signals one Lblock increment and the lengths of all the current codeword segments.</summary>
    /// <param name="writer">The header bit writer.</param>
    /// <param name="contribution">The range of new coding passes.</param>
    /// <param name="previousWidth">The preceding Lblock value.</param>
    /// <param name="segments">The current codeword segments.</param>
    /// <param name="layer">The active layer and its COD flags.</param>
    /// <returns>The updated Lblock value.</returns>
    [SkipLocalsInit]
    private static int WriteLengths(
        scoped ref Jpeg2000EncodePacketHeaderWriter writer,
        Contribution contribution,
        int previousWidth,
        scoped ReadOnlySpan<Jpeg2000EncodeBlockSegment> segments,
        Jpeg2000EncodeQualityLayersLayer layer)
    {
        Jpeg2000EncodePacket.WritePassCount(ref writer, contribution.Passes);
        Span<Codeword> words = stackalloc Codeword[Jpeg2000EncodeBlock.MaximumPasses];
        var wordCount = 0;
        var width = previousWidth;
        for (var pass = 0; pass < contribution.Passes;)
        {
            var word = GetCodeword(segments, contribution, layer, pass);
            width = Math.Max(width, BitOperations.Log2((uint)word.Length) + 1 - word.ExtraBits);
            words[wordCount] = word;
            wordCount++;
            pass += word.Passes;
        }

        var increment = width - previousWidth;
        writer.Write((1 << increment) - 1, increment);
        writer.Write(0, 1);
        foreach (var word in words[..wordCount])
        {
            writer.Write(word.Length, width + word.ExtraBits);
        }

        return width;
    }

    /// <summary>Copies the staged codewords, omitting each segment's MQ dummy byte (T.800 B.10.8).</summary>
    /// <param name="blocks">The precinct's block states in header order.</param>
    /// <param name="layer">The current quality layer.</param>
    /// <param name="storage">The codeword and packet buffers.</param>
    private static void WriteBodies(
        scoped ReadOnlySpan<Jpeg2000EncodeTilePacketsBlock> blocks,
        Jpeg2000EncodeQualityLayersLayer layer,
        scoped ref Jpeg2000EncodeTilePacketsStorage storage)
    {
        foreach (var block in blocks)
        {
            var contribution = GetContribution(block, layer);
            for (var pass = 0; pass < contribution.Passes;)
            {
                var word = GetCodeword(storage.Segments.Items, contribution, layer, pass);
                storage.Output.AppendRange(storage.Codewords.Items.Slice(word.Offset, word.Length));
                pass += word.Passes;
            }
        }
    }

    /// <summary>Splits significant planes monotonically across the earliest quality layers.</summary>
    /// <param name="block">The encoded code-block metadata.</param>
    /// <param name="layer">The quality layer and layer count.</param>
    /// <returns>The codeword range and its added pass count.</returns>
    private static Contribution GetContribution(Jpeg2000EncodeTilePacketsBlock block, Jpeg2000EncodeQualityLayersLayer layer)
    {
        var layers = Math.Min(layer.Count, block.Planes);
        if (layer.Index >= layers)
        {
            return default;
        }

        var before = Jpeg2000CodingPasses.Count((layer.Index * block.Planes) / layers);
        var after = Jpeg2000CodingPasses.Count(((layer.Index + 1) * block.Planes) / layers);
        return new(block.FirstSegment + before, before, after - before);
    }

    /// <summary>Finds the bytes in a single segment's contribution and the corresponding length width (T.800 B.10.7).</summary>
    /// <param name="segments">The staged pass ranges for the tile.</param>
    /// <param name="contribution">The passes contributed by this block.</param>
    /// <param name="layer">The layer and COD flags.</param>
    /// <param name="pass">The first pass of this contribution to a segment, relative to the packet.</param>
    /// <returns>The segment contribution and its pass count.</returns>
    private static Codeword GetCodeword(ReadOnlySpan<Jpeg2000EncodeBlockSegment> segments, Contribution contribution, Jpeg2000EncodeQualityLayersLayer layer, int pass)
    {
        var index = contribution.FirstSegment + pass;
        var first = segments[index];
        if (layer.Count == 1 && layer.Style == Jpeg2000BlockStyle.None)
        {
            return new(first.Offset, first.Length, contribution.Passes);
        }

        var passes = Jpeg2000CodingPasses.SegmentPasses(layer.Style, contribution.FirstPass + pass, contribution.Passes - pass);
        var last = segments[index + passes - 1];
        return new(first.Offset, last.Offset + last.Length - first.Offset, passes);
    }

    /// <summary>Identifies a block's codeword contribution at one layer.</summary>
    /// <param name="FirstSegment">The first codeword segment.</param>
    /// <param name="FirstPass">The block-relative pass index of the contribution.</param>
    /// <param name="Passes">The number of new coding passes.</param>
    private readonly record struct Contribution(int FirstSegment, int FirstPass, int Passes);

    /// <summary>A packet's contribution to one arithmetic or raw codeword.</summary>
    /// <param name="Offset">The first payload byte.</param>
    /// <param name="Length">The byte count.</param>
    /// <param name="Passes">The number of added passes sharing the segment.</param>
    private readonly record struct Codeword(int Offset, int Length, int Passes)
    {
        /// <summary>Gets the length field's extra width from its pass count (T.800 B-19).</summary>
        internal int ExtraBits => BitOperations.Log2((uint)Passes);
    }

    /// <summary>Identifies one leaf in the band's two tag trees.</summary>
    /// <param name="X">The horizontal leaf coordinate.</param>
    /// <param name="Y">The vertical leaf coordinate.</param>
    /// <param name="Planes">The nominal magnitude depth.</param>
    private readonly record struct Cell(int X, int Y, int Planes);

    /// <summary>The code-block metadata and trees used when writing band headers.</summary>
    /// <param name="blocks">The tile's code-block metadata.</param>
    /// <param name="segments">The tile's codeword segment boundaries.</param>
    /// <param name="nodes">The tile's packed tag-tree nodes.</param>
    private readonly ref struct BandState(
        Span<Jpeg2000EncodeTilePacketsBlock> blocks,
        ReadOnlySpan<Jpeg2000EncodeBlockSegment> segments,
        Span<Jpeg2000EncodeTagTreeNode> nodes)
    {
        /// <summary>Gets the code-block metadata.</summary>
        internal Span<Jpeg2000EncodeTilePacketsBlock> Blocks { get; } = blocks;

        /// <summary>Gets the codeword segment boundaries.</summary>
        internal ReadOnlySpan<Jpeg2000EncodeBlockSegment> Segments { get; } = segments;

        /// <summary>Gets the packed tag-tree nodes.</summary>
        internal Span<Jpeg2000EncodeTagTreeNode> Nodes { get; } = nodes;
    }

    /// <summary>The persistent trees and their common topology.</summary>
    /// <param name="inclusion">The first-inclusion-layer tree.</param>
    /// <param name="missing">The zero-plane tree.</param>
    /// <param name="levels">The shared offsets and row strides.</param>
    private readonly ref struct Trees(
        Span<Jpeg2000EncodeTagTreeNode> inclusion,
        Span<Jpeg2000EncodeTagTreeNode> missing,
        ReadOnlySpan<Jpeg2000TagTreeLevel> levels)
    {
        /// <summary>Gets the inclusion nodes.</summary>
        internal Span<Jpeg2000EncodeTagTreeNode> Inclusion { get; } = inclusion;

        /// <summary>Gets the zero-plane nodes.</summary>
        internal Span<Jpeg2000EncodeTagTreeNode> Missing { get; } = missing;

        /// <summary>Gets the common layout from leaves through root.</summary>
        internal ReadOnlySpan<Jpeg2000TagTreeLevel> Levels { get; } = levels;
    }
}
