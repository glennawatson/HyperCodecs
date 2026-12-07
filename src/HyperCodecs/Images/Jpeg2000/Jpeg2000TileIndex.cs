// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Owns the tile-part ranges and packed header fragments for one decode (T.800 A.4.2 and A.7.4–5).</summary>
internal readonly ref struct Jpeg2000TileIndex
{
    /// <summary>The number of tile entries kept on the stack.</summary>
    internal const int StackTiles = 64;

    /// <summary>The number of continuation links kept on the stack.</summary>
    internal const int StackLinks = 16;

    /// <summary>The number of packed header fragments kept on the stack.</summary>
    internal const int StackFragments = 32;

    /// <summary>Space for both main-header marker payloads and indexed packet header fragments.</summary>
    internal const int StackHeaderScratch = StackFragments + StackFragments;

    /// <summary>The original codestream backing the indexed ranges.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The initial SOT entry for every tile.</summary>
    private readonly ReadOnlySpan<Jpeg2000TilePartsEntry> _entries;

    /// <summary>The links describing additional SOT entries.</summary>
    private readonly ReadOnlySpan<Jpeg2000TilePartsLink> _links;

    /// <summary>The original byte ranges of packed packet headers.</summary>
    private readonly ReadOnlySpan<Jpeg2000PackedHeadersFragment> _headers;

    /// <summary>The optional rental for tile entries.</summary>
    private readonly Jpeg2000TilePartsEntry[]? _rentedEntries;

    /// <summary>The optional rental for extra tile-part links.</summary>
    private readonly Jpeg2000TilePartsLink[]? _rentedLinks;

    /// <summary>The optional rental for packed header fragments.</summary>
    private readonly Jpeg2000PackedHeadersFragment[]? _rentedHeaders;

    /// <summary>The first POC marker that applies across tiles.</summary>
    private readonly int _progression;

    /// <summary>Whether main-header packed headers apply to every tile-part.</summary>
    private readonly bool _packed;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000TileIndex"/> struct.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="main">The main header defaults.</param>
    /// <param name="count">The tile count declared by SIZ.</param>
    /// <param name="scratch">The stack storage for small indices.</param>
    /// <param name="token">Cancels the header scan.</param>
    internal Jpeg2000TileIndex(ReadOnlySpan<byte> source, in Jpeg2000HeaderMain main, int count, Jpeg2000TileIndexScratch scratch, CancellationToken token)
    {
        _source = source;
        _progression = main.Progression;
        var headers = new Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment>(scratch.Headers[StackFragments..]);
        var packedMain = new Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment>(scratch.Headers[..StackFragments]);
        var entries = count <= scratch.Entries.Length ? scratch.Entries : (_rentedEntries = ArrayPool<Jpeg2000TilePartsEntry>.Shared.Rent(count)).AsSpan();
        _entries = entries[..count];
        try
        {
            if (main.PackedPackets != 0)
            {
                _ = Jpeg2000PackedHeaders.Collect(source[..main.FirstTile], main.PackedPackets, Jpeg2000Header.MainPackedPackets, 0, ref packedMain, token);
            }

            var runs = new Jpeg2000PackedHeadersMainRuns(packedMain.Items);
            _packed = runs.UsesPackedHeaders;
            var buffers = new Jpeg2000TilePartsIndexBuffers(entries[..count], scratch.Links) { AllowPhysicalEnd = scratch.AllowPhysicalEnd };
            var length = Jpeg2000TileParts.Index(source, main.FirstTile, buffers, ref _rentedLinks, ref runs, ref headers, token);
            _headers = headers.Detach(out _rentedHeaders);
            _links = _rentedLinks is null ? scratch.Links[..length] : _rentedLinks.AsSpan(0, length);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            headers.Dispose();
            packedMain.Dispose();
        }
    }

    /// <summary>Checks whether the index contains at least the tile's first part.</summary>
    /// <param name="index">The raster tile index.</param>
    /// <returns>Whether the indexed tile can be opened.</returns>
    internal bool HasParts(int index) => _entries[index].Count != 0;

    /// <summary>Opens the packet stream and the first tile-part's coding overrides.</summary>
    /// <param name="index">The raster tile index.</param>
    /// <param name="overrides">The tile's marker offsets.</param>
    /// <returns>The bounded packet stream up to the end of the tile's last part.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Jpeg2000PacketStream Open(int index, out Jpeg2000HeaderMarkerOffsets overrides)
    {
        ref readonly Jpeg2000TilePartsEntry entry = ref _entries[index];
        overrides = entry.Overrides;
        return new(_source, entry, _links, _headers, _packed, _progression);
    }

    /// <summary>Returns the index's pooled storage.</summary>
    internal void Dispose()
    {
        if (_rentedHeaders is not null)
        {
            ArrayPool<Jpeg2000PackedHeadersFragment>.Shared.Return(_rentedHeaders);
        }

        if (_rentedLinks is not null)
        {
            ArrayPool<Jpeg2000TilePartsLink>.Shared.Return(_rentedLinks);
        }

        if (_rentedEntries is not null)
        {
            ArrayPool<Jpeg2000TilePartsEntry>.Shared.Return(_rentedEntries);
        }
    }
}
