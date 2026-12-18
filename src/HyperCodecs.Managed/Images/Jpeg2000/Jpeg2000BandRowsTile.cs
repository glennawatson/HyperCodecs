// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The cached stripes and original compressed blocks for an entire tile.</summary>
/// <param name="bands">The subband geometries.</param>
/// <param name="entries">The coded block references.</param>
/// <param name="codewords">The backing packet data and segment scratch.</param>
/// <param name="cache">The band's mutable slot ownership records.</param>
/// <param name="samples">The reusable cache of coefficients.</param>
internal readonly ref struct Jpeg2000BandRowsTile(
    ReadOnlySpan<Jpeg2000RowBlockIndexBand> bands,
    ReadOnlySpan<Jpeg2000RowBlockIndexEntry> entries,
    Jpeg2000LayerStorageCodewords codewords,
    Span<Jpeg2000BandRowCache> cache,
    Span<int> samples)
{
    /// <summary>Gets the complete native subband layouts.</summary>
    internal ReadOnlySpan<Jpeg2000RowBlockIndexBand> Bands { get; } = bands;

    /// <summary>Gets the nonempty blocks in band and row order.</summary>
    internal ReadOnlySpan<Jpeg2000RowBlockIndexEntry> Entries { get; } = entries;

    /// <summary>Gets the reader for the original compressed codewords.</summary>
    internal Jpeg2000LayerStorageCodewords Codewords { get; } = codewords;

    /// <summary>Gets each band's mutable cache state.</summary>
    internal Span<Jpeg2000BandRowCache> Cache { get; } = cache;

    /// <summary>Gets the shared coefficient cache.</summary>
    internal Span<int> Samples { get; } = samples;
}
