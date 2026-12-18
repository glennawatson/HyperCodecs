// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Owns one packed bitmap per distinct glyph across the input pages.</summary>
/// <param name="initialBytes">The first requested rental size for the bitmap arena.</param>
internal ref struct SharedSymbolAtlas(int initialBytes)
{
    /// <summary>The index of the first symbol for each content hash.</summary>
    private SymbolSegmentIndex<int> _hashes;

    /// <summary>The glyph records in discovery order.</summary>
    private DictionaryScratch<SharedSymbol> _symbols;

    /// <summary>The concatenated byte-aligned glyph bitmaps.</summary>
    private FaxPayloadStorage _bitmaps = new(initialBytes);

    /// <summary>The size of the most recently materialized full black bitmap.</summary>
    private ImageSize _solidSize;

    /// <summary>The retained identifier for the most recent full black bitmap.</summary>
    private int _solidIdentifier;

    /// <summary>Gets the known glyphs in discovery order.</summary>
    internal readonly ReadOnlySpan<SharedSymbol> Symbols => _symbols.Values;

    /// <summary>Gets the packed bitmap arena backing the retained symbols.</summary>
    internal readonly ReadOnlySpan<byte> Bitmaps => _bitmaps.WrittenSpan;

    /// <summary>Gets the packed bitmap retained for one symbol.</summary>
    /// <param name="symbol">The symbol's arena reference.</param>
    /// <returns>The exact byte-aligned black-one bitmap.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ReadOnlySpan<byte> GetBitmap(in SharedSymbol symbol) =>
        _bitmaps.WrittenSpan.Slice(symbol.Offset, symbol.Length);

    /// <summary>Reuses an exact glyph match or retains the bitmap as a new symbol.</summary>
    /// <param name="size">The trimmed bitmap dimensions.</param>
    /// <param name="pixels">The glyph's exact byte-aligned pixels.</param>
    /// <param name="cancellationToken">Cancels a search through hash collisions.</param>
    /// <returns>The discovery-order identifier of the glyph.</returns>
    internal int Intern(ImageSize size, scoped ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        HashCode hash = default;
        hash.Add(size);
        hash.AddBytes(pixels);
        return Intern((uint)hash.ToHashCode(), size, pixels, cancellationToken);
    }

    /// <summary>Reuses an exact glyph match among the glyphs that share a hash, or retains the bitmap as a new symbol.</summary>
    /// <param name="key">The hash of the size and pixels.</param>
    /// <param name="size">The trimmed bitmap dimensions.</param>
    /// <param name="pixels">The glyph's exact byte-aligned pixels.</param>
    /// <param name="cancellationToken">Cancels a search through hash collisions.</param>
    /// <returns>The discovery-order identifier of the glyph.</returns>
    internal int Intern(uint key, ImageSize size, scoped ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        var head = _hashes.TryGetValue(key, out var existing) ? existing : -1;
        for (var identifier = head; identifier >= 0;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref readonly var symbol = ref _symbols.Values[identifier];
            if (symbol.Size == size && GetBitmap(symbol).SequenceEqual(pixels))
            {
                return identifier;
            }

            identifier = symbol.Previous;
        }

        var next = _symbols.Count;
        var offset = _bitmaps.WrittenSpan.Length;
        pixels.CopyTo(_bitmaps.GetSpan(pixels.Length));
        _bitmaps.Advance(pixels.Length);
        var previous = head >= 0 ? _symbols.Values[head].Previous : -1;
        _symbols.Add(new(size, offset, pixels.Length, previous));
        if (head >= 0)
        {
            _symbols.Written[head] = _symbols.Values[head] with { Previous = next };
        }
        else
        {
            _ = _hashes.TryAdd(key, next);
        }

        return next;
    }

    /// <summary>Reuses or materializes a solid black glyph with canonical padding.</summary>
    /// <param name="size">The dimensions of the rectangle.</param>
    /// <param name="scratch">The temporary packed bitmap of exactly this size.</param>
    /// <param name="cancellationToken">Cancels raster preparation.</param>
    /// <returns>The retained glyph identifier.</returns>
    internal int InternSolid(ImageSize size, scoped Span<byte> scratch, CancellationToken cancellationToken)
    {
        if (size == _solidSize)
        {
            return _solidIdentifier;
        }

        const int Bits = PackedRegionRows.BytePixels;
        var mask = (byte)(byte.MaxValue << (-size.Width & (Bits - 1)));
        scratch.Fill(byte.MaxValue);
        if (mask != byte.MaxValue)
        {
            var stride = BilevelBitmap.GetStride(size.Width);
            for (var offset = stride - 1; offset < scratch.Length; offset += stride)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scratch[offset] = mask;
            }
        }

        _solidIdentifier = Intern(size, scratch, cancellationToken);
        _solidSize = size;
        return _solidIdentifier;
    }

    /// <summary>Returns the pooled dictionary and bitmap storage after encoding.</summary>
    internal void Release()
    {
        _hashes.Release();
        _symbols.Release();
        _bitmaps.Release();
    }
}
