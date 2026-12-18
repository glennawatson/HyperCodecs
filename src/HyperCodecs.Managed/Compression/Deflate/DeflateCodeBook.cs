// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Deflate;

/// <summary>The direct lookup and canonical fallback for one Deflate alphabet.</summary>
/// <param name="lookup">Entries indexed by the first bits as they appear in the bit window.</param>
/// <param name="bits">The number of bits indexing the direct lookup.</param>
/// <param name="ranges">The canonical ranges by bit length, when a code can exceed the direct lookup.</param>
/// <param name="symbols">The symbols arranged by length and canonical code.</param>
internal readonly ref struct DeflateCodeBook(ReadOnlySpan<ushort> lookup, int bits, ReadOnlySpan<DeflateCodeRange> ranges, ReadOnlySpan<ushort> symbols)
{
    /// <summary>Gets the direct lookup, where zero denotes an unresolved prefix.</summary>
    internal ReadOnlySpan<ushort> Lookup { get; } = lookup;

    /// <summary>Gets the number of bits indexing the direct lookup.</summary>
    internal int Bits { get; } = bits;

    /// <summary>Gets the fallback ranges indexed by code length.</summary>
    internal ReadOnlySpan<DeflateCodeRange> Ranges { get; } = ranges;

    /// <summary>Gets the symbols in canonical order for the fallback.</summary>
    internal ReadOnlySpan<ushort> Symbols { get; } = symbols;
}
