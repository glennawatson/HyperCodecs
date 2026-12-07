// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Owns reusable packet state and serialized data across all tiles.</summary>
internal ref struct Jpeg2000EncodeTilePacketsStorage
{
    /// <summary>The backing list of packet addresses.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsPacket> _packets;

    /// <summary>The optional layout of each component-resolution grid.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsGroup> _groups;

    /// <summary>The backing list of packet subbands.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsBand> _bands;

    /// <summary>The backing list of code-blocks.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsBlock> _blocks;

    /// <summary>The backing list of tree nodes.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000EncodeTagTreeNode> _trees;

    /// <summary>The backing buffer of staged words.</summary>
    private Jpeg2000LayerBuffer<byte> _codewords;

    /// <summary>The backing list of codeword segments.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000EncodeBlockSegment> _segments;

    /// <summary>The backing buffer of serialized packets.</summary>
    private Jpeg2000LayerBuffer<byte> _output;

    /// <summary>Gets or sets the next SOP packet number in this tile-part.</summary>
    internal ushort PacketNumber { readonly get; set; }

    /// <summary>Gets the optional packet grid table in resolution-major order.</summary>
    internal readonly ReadOnlySpan<Jpeg2000EncodeTilePacketsGroup> Groups => _groups.Items;

    /// <summary>Gets the packet addresses in resolution, component and precinct order.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsPacket> Packets => ref _packets;

    /// <summary>Gets the nonempty subband states in packet order.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsBand> Bands => ref _bands;

    /// <summary>Gets the persistent code-block states.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<Jpeg2000EncodeTilePacketsBlock> Blocks => ref _blocks;

    /// <summary>Gets the packed tag trees.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<Jpeg2000EncodeTagTreeNode> Trees => ref _trees;

    /// <summary>Gets the bytes staged for all codewords.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<byte> Codewords => ref _codewords;

    /// <summary>Gets the offsets and lengths of the staged codewords.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<Jpeg2000EncodeBlockSegment> Segments => ref _segments;

    /// <summary>Gets the serialized packet stream for one tile-part.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerBuffer<byte> Output => ref _output;

    /// <summary>Records the grid at the current packet staging position.</summary>
    /// <param name="grid">The precinct grid, or default for an empty resolution.</param>
    /// <param name="spacing">The component spacing on the full reference grid.</param>
    internal void AddGroup(in Jpeg2000PrecinctGrid grid, ImageSize spacing) => _ = _groups.Append(new(grid, spacing, _packets.Count));

    /// <summary>Reuses the owned buffers for a new tile.</summary>
    internal void Reset()
    {
        Packets.Reset();
        _groups.Reset();
        Bands.Reset();
        Blocks.Reset();
        Trees.Reset();
        Codewords.Reset();
        Segments.Reset();
        Output.Reset();
        PacketNumber = 0;
    }

    /// <summary>Returns all owned buffers to their pools.</summary>
    internal void Dispose()
    {
        Packets.Dispose();
        _groups.Dispose();
        Bands.Dispose();
        Blocks.Dispose();
        Trees.Dispose();
        Codewords.Dispose();
        Segments.Dispose();
        Output.Dispose();
    }
}
